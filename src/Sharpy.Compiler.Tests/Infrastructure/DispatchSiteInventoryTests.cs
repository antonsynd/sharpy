using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;
using Xunit.Abstractions;

namespace Sharpy.Compiler.Tests.Infrastructure;

/// <summary>
/// Standing inventory of hand-rolled AST/IrNode dispatch switches in the compiler and LSP.
/// Every site must carry a rostered justification; a new unguarded dispatch
/// fails this test, preventing the #1694/#1709 vacuity class from recurring.
///
/// The scan is a Roslyn COMPILATION (plan-950124 Phase 0): it resolves every switch
/// scrutinee's type and reports those deriving from <c>Node</c> or <c>IrNode</c>,
/// regardless of scrutinee spelling. LSP sites are keyed "Sharpy.Lsp/path::Type.Method".
/// The old name-scoped identifier scan is retired.
///
/// Scope: AST-typed and IrNode-typed scrutinees in both src/Sharpy.Compiler and
/// src/Sharpy.Lsp (Design Decision 2). Roster matching is exact-key, both directions:
/// an unrostered site fails, and a phantom roster row (site gone) fails —
/// entries drain on fix.
/// </summary>
public class DispatchSiteInventoryTests
{
    private readonly ITestOutputHelper _output;

    public DispatchSiteInventoryTests(ITestOutputHelper output) => _output = output;

    /// <summary>
    /// Maps "relative_path::Type.Method" → justification category. Every category is a claim
    /// that a fact below checks (verify-round T10: before that, walker-default-contract and
    /// documented-by-design rows were never checked — 113 of 184 rows were unfalsifiable):
    ///   guarded-by:&lt;TestClass&gt;      — a totality test asserts scan-vs-roster for the site;
    ///                                  the class must exist and its source must scan the site
    ///   documented-by-design:&lt;path&gt;:&lt;Method|Type&gt;
    ///                                — deliberately partial dispatch; the cited file must exist
    ///                                  (compiler-relative, or "Sharpy.Lsp/…"), declare a method
    ///                                  or type with that identifier, and that declaration must
    ///                                  carry a contract comment (a /// doc comment or a //
    ///                                  comment in the body) containing one of the markers in
    ///                                  <see cref="ContractMarkers"/>
    ///   walker-default-contract      — validator whose default-ignore is contractual; every
    ///                                  switch at the site must HAVE a default/discard arm
    ///   refusal-net:&lt;TestClass&gt;      — a conformance net covers the dispatch; the class must exist,
    ///                                  or name a sharded test GROUP: a namespace whose last
    ///                                  segment is the name, holding ≥1 concrete test class, every
    ///                                  one of which derives from one abstract base declared in that
    ///                                  namespace (FileBasedIntegrationTests.Shard0..7, #2179)
    ///   pending-guard:#&lt;issue&gt;       — no guard/contract/net yet; the row cites its tracking
    ///                                  issue and drains when one lands (allowlist discipline)
    /// </summary>
    private static readonly Dictionary<string, string> Roster = new()
    {
        // ══════════════════════════════════════════════════════════════════════
        // guarded-by: a totality test asserts scan-vs-roster for the method
        // ══════════════════════════════════════════════════════════════════════

        // AstVisitor — visitor pattern over every Node kind
        ["Parser/Ast/AstVisitor.cs::AstVisitor.Visit"] = "guarded-by:AstVisitorTotalityTests",
        ["Parser/Ast/AstVisitor.cs::AstVisitor`1.Visit"] = "guarded-by:AstVisitorTotalityTests",

        // ControlFlowGraphBuilder — CFG construction
        ["Analysis/ControlFlow/ControlFlowGraphBuilder.cs::ControlFlowGraphBuilder.BuildStatement"] = "guarded-by:CfgStatementTotalityTests",
        ["Analysis/ControlFlow/ControlFlowGraphBuilder.cs::ControlFlowGraphBuilder.CollectPatternBindingKeysInto"] = "guarded-by:CfgPatternBindingTotalityTests",

        // CodeGenInfoComputer — code generation info over module/type members
        // ConstEligibility — the ONE walk over every const host (#1791). Collect dispatches on
        // statement kind; IsOperandTypeIndependentNativeOperator on the cross-module operator roster.
        ["Semantic/ConstEligibility.cs::ConstEligibility.Collect"] = "guarded-by:ConstEligibleTypeTotalityTests",
        ["Semantic/ConstEligibility.cs::ConstEligibility.IsOperandTypeIndependentNativeOperator"] = "guarded-by:ConstEligibleTypeTotalityTests",
        ["Semantic/CodeGenInfoComputer.cs::CodeGenInfoComputer.ComputeForModule"] = "guarded-by:CodeGenInfoComputerTotalityTests",
        ["Semantic/CodeGenInfoComputer.cs::CodeGenInfoComputer.SetDeclaredTypeNames"] = "guarded-by:CodeGenInfoComputerTotalityTests",
        ["Semantic/CodeGenInfoComputer.cs::CodeGenInfoComputer.DetectModuleLevelCollisions"] = "guarded-by:CodeGenInfoComputerTotalityTests",
        ["Semantic/CodeGenInfoComputer.cs::CodeGenInfoComputer.ProcessTypeMembers"] = "guarded-by:CodeGenInfoComputerTotalityTests",
        ["Semantic/CodeGenInfoComputer.cs::CodeGenInfoComputer.ProcessModuleLevelDeclarations"] = "guarded-by:CodeGenInfoComputerTotalityTests",
        ["Semantic/CodeGenInfoComputer.cs::CodeGenInfoComputer.EnumerateMemberNames"] = "guarded-by:CodeGenInfoComputerTotalityTests",
        ["Semantic/CodeGenInfoComputer.cs::CodeGenInfoComputer.FindMemberPosition"] = "guarded-by:CodeGenInfoComputerTotalityTests",
        // #2039: the recorded module layout's sibling bit and the module-namespace seed collisions.
        ["Semantic/CodeGenInfoComputer.cs::CodeGenInfoComputer.MarkNamespaceSiblings"] = "guarded-by:CodeGenInfoComputerTotalityTests",
        ["Semantic/CodeGenInfoComputer.cs::CodeGenInfoComputer.DetectLayoutSeedCollisions"] = "guarded-by:CodeGenInfoComputerTotalityTests",
        // #1871: SPY0525's nested host names only the two kinds CS0542 applies to (class, struct);
        // a nested union's cases are walked by DetectUnionEnclosingTypeCollisions, every other kind
        // has no member namespace of its own.
        ["Semantic/CodeGenInfoComputer.cs::CodeGenInfoComputer.DetectNestedEnclosingTypeCollisions"] = "refusal-net:MemberEnclosingTypeCollisionMatrixTests",
        // Audit R4: a union body's member names, spelled as the emitter spells them; the kinds a
        // body can hold that emit no member (pass, docstring, alias) contribute no name.
        ["Semantic/CodeGenInfoComputer.cs::CodeGenInfoComputer.UnionBodyMemberNames"] = "refusal-net:MemberEnclosingTypeCollisionMatrixTests",

        // ExhaustivenessHelper — pattern exhaustiveness/irrefutability
        ["Shared/ExhaustivenessHelper.cs::ExhaustivenessHelper.CollectCoveredCases"] = "guarded-by:ExhaustivenessHelperTotalityTests",
        // IsIrrefutable is now an alias for IsTotal (no switch); the switch it held lives in IsTotal.
        ["Shared/ExhaustivenessHelper.cs::ExhaustivenessHelper.IsTotal"] = "guarded-by:ExhaustivenessHelperTotalityTests",
        // PatternHead.TryGet — the ONE switch on the three class-pattern head kinds (P13 DD8).
        ["Shared/PatternHead.cs::PatternHead.TryGet"] = "guarded-by:ExhaustivenessHelperTotalityTests",
        // DeclarationPosition.Of — a diagnostic's name-token position per declaration kind (#2032)
        ["Shared/DeclarationPosition.cs::DeclarationPosition.Of"] = "guarded-by:DeclarationPositionTotalityTests",
        // TopLevelMemberIdentifiers — the pre-analysis member spelling SPY0526 refusal 2 compares
        // (#1948); deliberately partial (a statement that declares no module-class member yields
        // nothing), pinned against the emitted members by ModulePathAuthorityTests.
        ["Shared/ModuleIdentifiers.cs::ModuleIdentifiers.TopLevelMemberIdentifiers"] = "documented-by-design:Shared/ModuleIdentifiers.cs:TopLevelMemberIdentifiers",

        // ModuleLoader — symbol extraction
        ["Semantic/ModuleLoader.cs::ModuleLoader.ExtractExportedSymbol"] = "guarded-by:ModuleLoaderTotalityTests",
        ["Semantic/ModuleLoader.cs::ModuleLoader.CreateStubModuleInfo"] = "guarded-by:ModuleLoaderTotalityTests",

        // NameResolver — declaration resolution
        ["Semantic/NameResolver.Declarations.cs::NameResolver.ResolveDeclaration"] = "guarded-by:NameResolverDeclarationsTotalityTests",
        ["Semantic/NameResolver.Declarations.cs::NameResolver.ResolveNestedTypeDeclaration"] = "guarded-by:NameResolverDeclarationsTotalityTests",
        // The one type-body member dispatcher (P21g D2, #2360).
        ["Semantic/NameResolver.Members.cs::NameResolver.ResolveTypeBodyMember"] = "guarded-by:NameResolverDeclarationsTotalityTests",

        // NarrowingFlowAnalysis — narrowing recognizers
        ["Analysis/ControlFlow/NarrowingFlowAnalysis.cs::NarrowingConditionInterpreter.Recognize"] = "guarded-by:NarrowingFlowAnalysisTotalityTests",
        ["Analysis/ControlFlow/NarrowingFlowAnalysis.cs::NarrowingConditionInterpreter.RecognizeLeaf"] = "guarded-by:NarrowingFlowAnalysisTotalityTests",
        ["Analysis/ControlFlow/NarrowingFlowAnalysis.cs::NarrowingFlowAnalysis.CollectAssignedKeys"] = "guarded-by:NarrowingFlowAnalysisTotalityTests",

        // ══════════════════════════════════════════════════════════════════════
        // documented-by-design: deliberately partial dispatch, contract at cited location
        // ══════════════════════════════════════════════════════════════════════

        // IrNode rewriters — the IrNode kind set is closed by design; the contract is the
        // TypeAnnotation doc comment ("Deliberately not reachable from Node.GetChildNodes …
        // the lowering-IR rewriter and optimization passes … would silently take their default arms")
        // P93 D2: the literal-only test is partial on purpose; every other form falls to `false`, the bound (always correct) path.
        ["CodeGen/RoslynEmitter.Expressions.Operators.cs::RoslynEmitter.IsLiteralOnly"] = "documented-by-design:CodeGen/RoslynEmitter.Expressions.Operators.cs:IsLiteralOnly",
        ["Semantic/TypeChecker.Expressions.Operators.cs::TypeChecker.IsConstantNeedle"] = "documented-by-design:Semantic/TypeChecker.Expressions.Operators.cs:IsConstantNeedle",
        ["Lowering/IrTreeRewriter.cs::IrTreeRewriter.RewriteNode"] = "documented-by-design:Parser/Ast/Types.cs:TypeAnnotation",
        ["Lowering/Passes/ComprehensionFusionPass.cs::ComprehensionFusionPass.RewriteNode"] = "documented-by-design:Parser/Ast/Types.cs:TypeAnnotation",
        ["Lowering/Passes/ConstFoldPass.cs::ConstFoldPass.RewriteNode"] = "documented-by-design:Parser/Ast/Types.cs:TypeAnnotation",
        ["Lowering/Passes/StackCollectionsPass.cs::StackCollectionsPass.RewriteNode"] = "documented-by-design:Parser/Ast/Types.cs:TypeAnnotation",

        // CheckExpression — HandleUnrecognizedExpression default
        ["Semantic/TypeChecker.Expressions.cs::TypeChecker.CheckExpression"] = "documented-by-design:Semantic/TypeChecker.Expressions.cs:HandleUnrecognizedExpression",

        // ══════════════════════════════════════════════════════════════════════
        // walker-default-contract: validator whose default-ignore is contractual
        // ══════════════════════════════════════════════════════════════════════

        ["Semantic/Validation/ConstantDefaultClassifier.cs::ConstantDefaultClassifier.Classify"] = "guarded-by:ParameterDefaultConstantMatrixTests",
        ["Semantic/Validation/ConstantDefaultClassifier.cs::ConstantDefaultClassifier.RootsInIdentifier"] = "guarded-by:ParameterDefaultConstantMatrixTests",
        ["Semantic/Validation/ConstantPositionValidator.cs::ConstantPositionValidator.CollectIdentifierNamesInto"] = "walker-default-contract",
        // plan-777361 D8: the value an admitted attribute argument passes, for an argument the checker did not type
        // (#2779's hosts); every shape the classifier admits that is no decimal answers false.
        ["Semantic/Validation/ConstantPositionValidator.cs::ConstantPositionValidator.PassesDecimal"] = "documented-by-design:Semantic/Validation/ConstantPositionValidator.cs:PassesDecimal",
        // The F1 order rule's "which bare member name does this type-body statement declare": a
        // statement kind that declares no member (a nested type, an alias, a pass) names none, so
        // it is never a sibling's declaration (P21h, owner ruling F1 2026-10-29).
        // (Moved into TypeBodyMembership by P75 — one anchor rule for F1 and the retired StaticInitializerOrderValidator.)
        ["Semantic/TypeBodyMembership.cs::TypeBodyMembership.DeclaredMemberName"] = "documented-by-design:Semantic/TypeBodyMembership.cs:DeclaredMemberName",
        // P78 review F2b (#2425 interim): the block-scoped bindings of one function body, and its top-level
        // declarations and nested defs. Each switch is deliberately partial — the statement kinds that open a
        // block or bind, the target shapes that bind a name, the pattern kinds that capture — and the
        // scoping/later_module_read_*_2425 and read_past_block_of_later_module_variable_*_2425 fixtures (every
        // block kind, every top-level declaration form and a nested def, a tuple target, a capture, and each
        // read position the 91-cell generator found running) with their controls (a sibling's block, a nested
        // def's own block and declaration, a comprehension, a declaration before the read) are the net over
        // every arm.
        ["Semantic/FunctionBlockBindings.cs::FunctionBlockBindings.Collect"] = "refusal-net:FileBasedIntegrationTests",
        ["Semantic/FunctionBlockBindings.cs::FunctionBlockBindings.AddTarget"] = "refusal-net:FileBasedIntegrationTests",
        ["Semantic/FunctionBlockBindings.cs::FunctionBlockBindings.AddCaptures"] = "refusal-net:FileBasedIntegrationTests",
        // plan-775c50 D6 (P77 T6): which uses of a Guarded value in an `async def` body take the ensure
        // arm. Each switch is deliberately partial — a scope kind, the two value spellings, the receiver
        // and element-path kinds, the store sites with a target — and the generated use × spelling cells
        // (positive, plain-store, read and non-async controls) are the net over every arm.
        ["Semantic/AsyncGuardedUseAnalyzer.cs::AsyncGuardedUseAnalyzer.Walk"] = "refusal-net:AsyncGuardedUseFactTests",
        ["Semantic/AsyncGuardedUseAnalyzer.cs::AsyncGuardedUseAnalyzer.IsReceiverOf"] = "refusal-net:AsyncGuardedUseFactTests",
        ["Semantic/AsyncGuardedUseAnalyzer.cs::AsyncGuardedUseAnalyzer.IsStoreTarget"] = "refusal-net:AsyncGuardedUseFactTests",
        ["Semantic/AsyncGuardedUseAnalyzer.cs::AsyncGuardedUseAnalyzer.IsElementOf"] = "refusal-net:AsyncGuardedUseFactTests",
        // The D6 totality guard's structural reading of a receiver (a type name, a module's exported
        // type, a nested type, a constructed generic, a recorded type reference): deliberately partial —
        // a receiver it cannot read is no type-denoting spelling — and the spelling generator's cells
        // (each Guarded spelling an `out` operand across an `await`) are the net over every arm.
        ["Semantic/AsyncGuardedUseAnalyzer.cs::AsyncGuardedUseAnalyzer.StructuralType"] = "refusal-net:AsyncGuardedOutCallPathTests",
        // plan-775c50 (review 6): the receiver chain of a static nested under a generic (`G[int].N.s`),
        // walked through its member-access and index segments to close the field's type by each
        // constructed enclosing generic; any other node ends the chain. The spelling generator's
        // nested-under-generic cells (an `out` operand, an augmented assignment, a mutating call and
        // a store, across an `await` and in a plain def) are the net.
        ["Semantic/TypeChecker.TypeDenotingReceiver.cs::TypeChecker.ClosedByReceiverChain"] = "refusal-net:AsyncGuardedStaticSpellingTests",
        // plan-775c50 D4/D6: a Guarded value's own spelling, by its two value spellings (a name, a member
        // access); any other node is an internal error. The run generator crosses every narrowing form.
        ["CodeGen/RoslynEmitter.StaticValues.cs::RoslynEmitter.GuardedValueSpelling"] = "refusal-net:AsyncGuardedNarrowedUseTests",
        // plan-775c50 D8 (P77 T9): the cycle graph. Its slot walk over the Expression subclasses is total and
        // equal to the stage-0 generator's map (CycleGraph_SlotMapAndNodeKinds_AreTheGenerators); the node,
        // read, pattern and store switches are covered by the generator's Slot family and the order matrix.
        ["Semantic/Validation/InitializerCycleValidator.cs::InitializerCycleValidator.SlotsOf"] = "refusal-net:InitializerDependencyDifferentialTests",
        ["Semantic/Validation/InitializerCycleValidator.cs::InitializerCycleValidator.Clauses"] = "refusal-net:InitializerDependencyDifferentialTests",
        ["Semantic/Validation/InitializerCycleValidator.cs::InitializerCycleValidator.CollectModule"] = "refusal-net:InitializerDependencyDifferentialTests",
        ["Semantic/Validation/InitializerCycleValidator.cs::InitializerCycleValidator.CollectType"] = "refusal-net:StaticInitializerOrderMatrixTests",
        ["Semantic/Validation/InitializerCycleValidator.cs::InitializerCycleValidator.CollectStores"] = "refusal-net:InitializerDependencyDifferentialTests",
        ["Semantic/Validation/InitializerCycleValidator.cs::InitializerCycleValidator.StoreLeaves"] = "refusal-net:InitializerDependencyDifferentialTests",
        ["Semantic/Validation/InitializerCycleValidator.cs::InitializerCycleValidator.ValueRead"] = "refusal-net:InitializerDependencyDifferentialTests",
        ["Semantic/Validation/InitializerCycleValidator.cs::InitializerCycleValidator.WalkInitializer"] = "refusal-net:InitializerDependencyDifferentialTests",
        ["Semantic/Validation/InitializerCycleValidator.cs::InitializerCycleValidator.WalkPattern"] = "refusal-net:InitializerDependencyDifferentialTests",
        ["Semantic/Validation/InitializerCycleValidator.cs::InitializerCycleValidator.WalkStoreTarget"] = "refusal-net:InitializerDependencyDifferentialTests",
        // IsMutableDefault (both copies) folded onto ConstantDefaultClassifier's
        // Collection/Comprehension kinds (#1684, R-A) — the shape-switching dispatch these two rows
        // named is gone, drained here rather than left phantom.
        ["Semantic/Validation/EqualityContractValidator.cs::EqualityContractValidator.Validate"] = "walker-default-contract",
        ["Semantic/Validation/EventValidator.cs::EventValidator.TypeStatementName"] = "walker-default-contract",
        ["Semantic/Validation/EventValidator.cs::EventValidator.ValidateTypeStatement"] = "walker-default-contract",
        ["Semantic/Validation/FinalFieldValidator.cs::FinalFieldValidator.GetChildStatements"] = "walker-default-contract",
        ["Semantic/Validation/FinalFieldValidator.cs::FinalFieldValidator.ValidateModuleStatement"] = "walker-default-contract",
        ["Semantic/Validation/FrozenDataclassValidator.cs::FrozenDataclassValidator.GetChildStatements"] = "walker-default-contract",
        ["Semantic/Validation/FrozenDataclassValidator.cs::FrozenDataclassValidator.ValidateClassBody"] = "walker-default-contract",
        ["Semantic/Validation/FrozenDataclassValidator.cs::FrozenDataclassValidator.ValidateModuleStatement"] = "walker-default-contract",
        ["Semantic/Validation/GeneratorValidator.cs::GeneratorValidator.Validate"] = "walker-default-contract",
        // CoversItsRecordedType and IsTypeTotalPattern no longer switch on the pattern node — they
        // route through the ONE classifier PatternHead.TryGet (P13 DD8/DD9); GetPatternRecordedType
        // keeps a LiteralPattern arm for the later (non-head) arm it compares against.
        ["Semantic/Validation/MatchArmOrderValidator.cs::MatchArmOrderValidator.GetPatternRecordedType"] = "walker-default-contract",
        ["Semantic/Validation/ModuleLevelValidator.cs::ModuleLevelValidator.Validate"] = "walker-default-contract",
        ["Semantic/Validation/PropertyValidator.cs::PropertyValidator.GetChildStatements"] = "walker-default-contract",
        ["Semantic/Validation/SignatureValidator.cs::SignatureValidator.ValidateInterfaceMemberName"] = "walker-default-contract",
        ["Semantic/Validation/SignatureValidator.cs::SignatureValidator.ValidateTypeDeclaration"] = "walker-default-contract",
        ["Semantic/Validation/UnusedVariableValidator.cs::UnusedVariableValidator.CollectDefinitionsFromPattern"] = "walker-default-contract",
        ["Semantic/Validation/UnusedVariableValidator.cs::UnusedVariableValidator.CollectFromStatement"] = "walker-default-contract",
        ["Semantic/Validation/VarianceValidator.cs::VarianceValidator.Validate"] = "walker-default-contract",
        ["Semantic/Validation/VarianceValidator.cs::VarianceValidator.WalkFunctionsForVariance"] = "walker-default-contract",
        // New walker-default-contract sites found by typed census
        ["Semantic/Validation/DecoratorValidator.BracketAttributes.cs::DecoratorValidator.CollectImportedClrNamespaces"] = "walker-default-contract",
        ["Semantic/Validation/UnusedImportValidator.cs::UnusedImportValidator.Validate"] = "walker-default-contract",
        // AbstractMemberValidator.ValidateClass: pinned in the declaration-kind family (see the guarded-by rows)
        ["Semantic/Validation/LocalNameCollisionValidator.cs::LocalNameCollisionValidator.DeclareTarget"] = "walker-default-contract",
        ["Semantic/Validation/NamingConventionValidator.cs::NamingConventionValidator.CheckForTarget"] = "walker-default-contract",

        // ══════════════════════════════════════════════════════════════════════
        // refusal-net: a named conformance/behavioral net covers the dispatch
        // ══════════════════════════════════════════════════════════════════════

        // Emitter dispatch — FileBasedIntegrationTests covers via running fixtures
        // #1938: the struct constructor roster ranges over the two roster-bearing member kinds
        // (instance field, defaulted auto-property); every other statement is not a roster member.
        ["CodeGen/RoslynEmitter.ClassMembers.Constructors.cs::RoslynEmitter.StructConstructorRoster"] = "refusal-net:StructHostMemberMatrixTests",
        // The SPY0488 message names the covered handler by shape (bare, tuple, one type); each arm's
        // text is asserted by the hand cells (#2363).
        ["Semantic/Validation/ExceptHandlerOrderValidator.cs::ExceptHandlerOrderValidator.DescribeHandler"] = "refusal-net:ExceptHandlerReachabilityTests",
        ["CodeGen/RoslynEmitter.ClassMembers.cs::RoslynEmitter.GenerateClassMembers"] = "refusal-net:FileBasedIntegrationTests",
        ["CodeGen/RoslynEmitter.ClassMembers.cs::RoslynEmitter.GenerateInterfaceMembersCore"] = "refusal-net:FileBasedIntegrationTests",
        // plan-775c50 D4: a store or `out` target names a Guarded variable through the symbol the checker
        // bound on a bare name or a qualified one; every other target is no Guarded value. The generated
        // Location cells write each store site on both spellings.
        ["Semantic/SemanticInfo.cs::SemanticInfo.GetBoundValueSymbol"] = "refusal-net:InitializerDependencyDifferentialTests",
        ["CodeGen/RoslynEmitter.Expressions.Access.Calls.cs::RoslynEmitter.IsMethodGroup"] = "refusal-net:FileBasedIntegrationTests",
        ["CodeGen/RoslynEmitter.Expressions.Access.Calls.cs::RoslynEmitter.IsMethodGroupOrLambda"] = "refusal-net:FileBasedIntegrationTests",
        ["CodeGen/RoslynEmitter.Expressions.cs::RoslynEmitter.GenerateExpressionCore"] = "refusal-net:FileBasedIntegrationTests",
        // Partial classifier over top-level statement kinds collecting the library-mode extracted
        // type names into the module shape (#1802); `_ => null` default is benign (non-type
        // statements contribute no name). Extraction correctness is covered by the library-mode
        // FileBasedIntegrationTests fixtures.
        ["CodeGen/RoslynEmitter.ModuleClass.cs::RoslynEmitter.ComputeModuleShape"] = "refusal-net:FileBasedIntegrationTests",
        ["CodeGen/RoslynEmitter.ModuleClass.cs::RoslynEmitter.GenerateModuleMembers"] = "refusal-net:FileBasedIntegrationTests",
        ["CodeGen/RoslynEmitter.ModuleClass.cs::RoslynEmitter.GenerateParametrizeMemberDataProperties"] = "refusal-net:FileBasedIntegrationTests",
        ["CodeGen/RoslynEmitter.ModuleClass.cs::RoslynEmitter.GenerateStatement"] = "refusal-net:FileBasedIntegrationTests",
        // The operand pair of a reported node (#1699, 94e87ff99; moved out of OperandSpellings in
        // 414009c45 so the #1819 augmented-store arm reads the same switch): a switch over the
        // reported node's shape (binary operation / augmented assignment) that names the two
        // operands. OperandSpellings (the cast steer) and OperandValueNode (the `or`/`and` steer)
        // both read it; the NarrowWidthArithmeticMatrixTests refused cells assert the cast-steer
        // text for both shapes (mutation B-M9, steer returns null, reddens them) and the
        // LogicalResultSteerMatrixTests augmented cells assert the value-node route.
        ["Semantic/TypeChecker.Expressions.Operators.cs::TypeChecker.OperandNodes"] = "refusal-net:NarrowWidthArithmeticMatrixTests",
        // plan-775c50 D7 (SPY0389): a ref/out/in operand is refused by the symbol it resolves to, on a
        // bare name or a qualified one; every other operand (a local, a parameter, an element) is no
        // refused kind, and the message names it as "the operand". The generated Operand cells refuse
        // each kind on every spelling and run each accepted one.
        ["Semantic/TypeChecker.Expressions.cs::TypeChecker.ResolveModifiedOperandKind"] = "refusal-net:InitializerDependencyDifferentialTests",
        ["Semantic/TypeChecker.Expressions.cs::TypeChecker.DescribeOperand"] = "refusal-net:InitializerDependencyDifferentialTests",
        // The chaining-call target switch: super() names the base's constructors, self names the
        // class's own, any other receiver is not a chaining call. The route x order x shape
        // differential runs both arms against the construction route.
        ["Semantic/TypeChecker.Expressions.Access.Calls.cs::TypeChecker.ChainingInitializerSetOwner"] = "refusal-net:InitializerCallRouteParityTests",
        // ContainsSuperExpressionInExpression/InStatement deleted (#1740): the kind-enumerating
        // super() walker is gone, replaced by the materialized OperatorLowering/RequiresInstanceImpl
        // facts RoslynEmitter.Expressions.Access.cs and RoslynEmitter.Operators.cs's
        // RequiresInstanceImplSplit read. Drained on fix, not re-added.
        ["CodeGen/RoslynEmitter.Patterns.cs::RoslynEmitter.GenerateMatchPattern"] = "refusal-net:FileBasedIntegrationTests",
        ["CodeGen/RoslynEmitter.Statements.Assignments.cs::RoslynEmitter.IsRepeatableOperand"] = "refusal-net:FileBasedIntegrationTests",
        ["CodeGen/RoslynEmitter.Statements.cs::RoslynEmitter.GenerateBodyStatements"] = "refusal-net:FileBasedIntegrationTests",
        ["CodeGen/RoslynEmitter.TypeDeclarations.cs::RoslynEmitter.GenerateAttributeArgumentExpression"] = "refusal-net:FileBasedIntegrationTests",
        ["Parser/Parser.cs::Parser.ParseDecoratedStatement"] = "refusal-net:FileBasedIntegrationTests",
        ["Parser/Parser.Primaries.cs::Parser.ContainsPlaceholderIdentifier"] = "refusal-net:FileBasedIntegrationTests",
        ["Parser/Parser.Primaries.cs::Parser.ReplacePlaceholders"] = "refusal-net:FileBasedIntegrationTests",
        ["Pretty/UnparseVisitor.cs::UnparseVisitor.GetExpressionPrecedence"] = "refusal-net:UnparseIdempotencePropertyTests",
        // The decorator-carrying statement kinds whose decorators the trivia cursor anchors before
        // the header (P22b, #2077): a kind missing here writes its header comment on the decorator
        // line, which the sweep's commentMoved oracle (O4b) reports on every decorated fixture.
        ["Pretty/UnparseVisitor.cs::UnparseVisitor.DecoratorsOf"] = "refusal-net:FormatterMeaningPreservationSweepTests",
        ["Semantic/IntegerConstantEvaluator.cs::IntegerConstantEvaluator.TryGetConstantInteger"] = "refusal-net:IntegerConstantEvaluatorTests",
        // The `/` divisor-evaluation switch (#2517): every arm (literal, signed literal, underflowing literal,
        // const name, zero) is a cell of the generated divisor axis there.
        ["Semantic/TrueDivisionRules.cs::TrueDivisionRules.TryEvaluate"] = "refusal-net:OperatorLoweringRecordingTests",
        // New emitter sites found by typed census
        // (GenerateDictSpreadComprehension / GenerateImperativeComprehension: comprehension-clause family, see guarded-by rows)
        ["CodeGen/RoslynEmitter.Expressions.Comprehensions.cs::RoslynEmitter.BindComprehensionLoopTarget"] = "refusal-net:FileBasedIntegrationTests",
        ["CodeGen/RoslynEmitter.Expressions.Comprehensions.cs::RoslynEmitter.TargetBoundNames"] = "refusal-net:FileBasedIntegrationTests",
        ["CodeGen/RoslynEmitter.Statements.Assignments.cs::RoslynEmitter.GenerateStore"] = "refusal-net:FileBasedIntegrationTests",
        ["CodeGen/RoslynEmitter.Statements.ControlFlow.cs::RoslynEmitter.GenerateAssertThrowsStatements"] = "refusal-net:FileBasedIntegrationTests",
        ["CodeGen/RoslynEmitter.Statements.ControlFlow.cs::RoslynEmitter.GenerateTestAssert"] = "refusal-net:FileBasedIntegrationTests",
        ["CodeGen/RoslynEmitter.Statements.cs::RoslynEmitter.TryGetUnittestAssertionName"] = "refusal-net:FileBasedIntegrationTests",
        ["CodeGen/RoslynEmitter.Statements.cs::RoslynEmitter.IsAssertAlmostEqualCall"] = "refusal-net:FileBasedIntegrationTests",
        ["CodeGen/RoslynEmitter.Statements.cs::RoslynEmitter.IsAssertCountEqualCall"] = "refusal-net:FileBasedIntegrationTests",
        ["CodeGen/RoslynEmitter.Statements.cs::RoslynEmitter.IsAssertRegexCall"] = "refusal-net:FileBasedIntegrationTests",
        ["CodeGen/RoslynEmitter.TypeDeclarations.cs::RoslynEmitter.GenerateParametrizeAttributes"] = "refusal-net:FileBasedIntegrationTests",
        // Callee-shape resolvers — refusal via metamorphic ParensWrapCalleeTransform
        ["Semantic/TypeChecker.Expressions.Access.Calls.cs::TypeChecker.CalleeDenotesOverloadSet"] = "refusal-net:MetamorphicCorpusSweepTests",
        ["Semantic/TypeChecker.Expressions.Access.Calls.cs::TypeChecker.CalleeDisplayName"] = "walker-default-contract",
        ["Semantic/TypeChecker.Expressions.Access.Calls.Overloads.cs::TypeChecker.ResolveReferencedCallableOverloads"] = "refusal-net:MetamorphicCorpusSweepTests",
        // Semantic callee/reference helpers
        ["Semantic/GenericReferenceResolver.cs::TypeChecker.LookupNestedTypeSymbol"] = "refusal-net:FileBasedIntegrationTests",
        ["Semantic/GenericReferenceResolver.cs::TypeChecker.LookupQualifierTypeSymbol"] = "refusal-net:FileBasedIntegrationTests",
        // Lowering pass — dispatch over AST/IrNode types in lowering
        ["Lowering/LoweringPass.cs::LoweringPass.LowerChildren"] = "refusal-net:FileBasedIntegrationTests",
        ["Lowering/LoweringPass.cs::LoweringPass.LowerExpression"] = "refusal-net:FileBasedIntegrationTests",
        // P82 tranche 1 (#2443): the unpacking arm pairs tuple-literal elements with their targets (D1 (b)); the
        // store-wrap fixtures and IrTotalityTests exercise every arm, the snapshot corpus is the net.
        ["Lowering/LoweringPass.cs::LoweringPass.MarkWrappedTupleElements"] = "refusal-net:FileBasedIntegrationTests",
        // __qualname__ scopes (#2057): only class/struct/interface/enum/function statements open one.
        ["Lowering/LoweringPass.cs::LoweringPass.LowerStatement"] = "documented-by-design:Lowering/LoweringPass.cs:LowerStatement",
        // #2443: decorators are not child nodes; the switch names every decorated statement type so
        // their arguments lower (the emitter's required IR reads reach bracket-attribute arguments).
        ["Lowering/LoweringPass.cs::LoweringPass.DecoratorsOf"] = "guarded-by:DecoratorCoverageTests",
        ["Lowering/Passes/ConstFoldPass.cs::ConstFoldPass.TryFoldExpression"] = "refusal-net:FileBasedIntegrationTests",
        // Parser internals
        ["Parser/Parser.cs::Parser.DelSteerFor"] = "refusal-net:FileBasedIntegrationTests",
        ["Parser/AstDumper.cs::AstDumper.DumpComprehensionClause"] = "refusal-net:FileBasedIntegrationTests",
        // P21a (#1974): the `let` target-shape refusal. Arms admit exactly the binding shapes (a name,
        // a tuple of targets, a starred or sole-spread name); the default arm IS the refusal
        // (SPY0107 at the offending element). The refusal matrix in LetStatementParserTests asserts
        // code and @line:col for member, index, self-member, call, tuple-element and annotated
        // targets (per-guard mutation 742849c21 M18: default arm bypassed -> 7 red).
        ["Parser/Parser.Definitions.cs::Parser.RefuseNonNameLetTarget"] = "refusal-net:LetStatementParserTests",
        // P21a (#1974): the one type-body statement classifier (class/struct/interface/union). Its
        // `let` arms refuse with SPY0340 and are netted by LetPositionRefusalTests (exactly one
        // diagnostic per host x spelling). The default arm is NOT a contractual ignore — executable
        // statements still fall through to the emitter's SPY0510 ICE — so the row is a refusal-net
        // for the arms that exist, and the default's remaining gap is TODO(#2148) at the site.
        ["Semantic/Validation/TypeBodyStatementValidator.cs::TypeBodyStatementValidator.ClassifyTypeBodyStatement"] = "refusal-net:LetPositionRefusalTests",
        // P21e (#2063, #2319, #2314): the one declaration-position classifier. Its arms refuse a type
        // definition outside the module body / a type body and an import outside the module body
        // (SPY0708), a builtin-named alias at a non-declaring position (SPY0212), and a nested def
        // re-declaring a name of the same function (SPY0204); the default arm is the declaring
        // positions (NameResolver's) and every non-declaration statement. P21f (#2362, #2360) adds a
        // member arm per kind — a property outside a type body and the module body, an event outside
        // a type body (SPY0708 naming the kind; R-IK) — and widens the nested-def arm to a same-block
        // type alias name (SPY0204, D2b; also in a module block). Netted per kind x position x name (the six member kinds
        // included), per nested-def block relation and per alias-redeclaration relation x position, by
        // the exact-error-set oracle of TypeDefinitionOwnSymbolMatrixTests; its import-binding
        // sub-matrix nets the import seam, which is not this classifier.
        ["Semantic/Validation/DeclarationPositionValidator.cs::DeclarationPositionValidator.ClassifyDeclaration"] = "refusal-net:TypeDefinitionOwnSymbolMatrixTests",
        // Import resolution
        ["Semantic/ImportResolver.ModuleLoading.cs::ImportResolver.ResolveModuleImports"] = "refusal-net:FileBasedIntegrationTests",
        // Package resolution
        ["Semantic/PackageResolver.cs::PackageResolver.ResolvePackage"] = "refusal-net:FileBasedIntegrationTests",

        // ══════════════════════════════════════════════════════════════════════
        // pending-guard: no guard, no documented contract, no named net
        // ══════════════════════════════════════════════════════════════════════

        // --- Original #1716 pending-guard rows ---
        // GeneratorContextBuilder.ExtractLiteralValue: dispatch moved to AstHelper.TryGetLiteralValue (#1716)
        ["Project/ProjectCompiler.Generators.cs::ProjectCompiler.IntegrateGeneratedSource"] = "guarded-by:DeclarationKindDispatchTotalityTests",
        ["Semantic/ModuleLoader.cs::ModuleLoader.ExtractNestedTypes"] = "guarded-by:DeclarationKindDispatchTotalityTests",

        ["Semantic/TypeChecker.Expressions.Access.Calls.cs::TypeChecker.DescribeTypeOperand"] = "documented-by-design:Semantic/TypeChecker.Expressions.Access.Calls.cs:DescribeTypeOperand",
        ["Semantic/TypeChecker.Expressions.Access.Calls.cs::TypeChecker.IterableArgumentOperationNoun"] = "documented-by-design:Semantic/TypeChecker.Expressions.Access.Calls.cs:IterableArgumentOperationNoun",
        ["Semantic/TypeChecker.Expressions.Access.Lambdas.cs::TypeChecker.InferParamTypesFromSubExpression"] = "refusal-net:LambdaTypeInferenceTests",
        ["Semantic/TypeChecker.Expressions.Access.Lambdas.cs::TypeChecker.TryResolveExpressionType"] = "refusal-net:LambdaTypeInferenceTests",
        ["Semantic/TypeChecker.Statements.cs::TypeChecker.ReportEscapingControlTransfer"] = "guarded-by:DeferBodyControlFlowTotalityTests",
        ["Semantic/TypeChecker.Statements.Patterns.cs::TypeChecker.CheckPattern"] = "guarded-by:CheckPatternTotalityTests",
        ["Services/CompilerInvariants.cs::CompilerInvariants.WarnIfUnknownTypes"] = "documented-by-design:Services/CompilerInvariants.cs:WarnIfUnknownTypes",
        // ContainsWalrusExpression — drained: switch replaced by structural descendant walk (Phase 3a)
        ["Shared/AstHelper.cs::AstHelper.ExtractNarrowingKey"] = "guarded-by:NarrowingKeyTotalityTests",
        ["Shared/AstHelper.cs::AstHelper.TryGetLiteralValue"] = "guarded-by:LiteralValueClassifierTests",
        // #1170 canonical-form seam (332f88156): the parser strips redundant parentheses from store targets once
        ["Shared/AstHelper.cs::AstHelper.CanonicalizeStoreTarget"] = "guarded-by:StoreTargetCanonicalizationTests",
        ["Shared/ExhaustivenessHelper.cs::ExhaustivenessHelper.DescribeIrrefutable"] = "guarded-by:ExhaustivenessHelperTotalityTests",

        // --- New pending-guard rows found by typed census (residue issue) ---
        ["Analysis/ControlFlow/ControlFlowGraphBuilder.cs::ControlFlowGraphBuilder.BuildTry"] = "documented-by-design:Analysis/ControlFlow/ControlFlowGraphBuilder.cs:BuildTry",
        ["Analysis/ControlFlow/ControlFlowGraphBuilder.cs::ControlFlowGraphBuilder.CollectBindingKeysInto"] = "guarded-by:AssignmentTargetDispatchTotalityTests",
        ["Analysis/ControlFlow/DefiniteAssignmentAnalysis.cs::DefiniteAssignmentAnalysis.CollectAssignedNames"] = "guarded-by:AssignmentTargetDispatchTotalityTests",
        ["Analysis/ControlFlow/DefiniteAssignmentAnalysis.cs::DefiniteAssignmentAnalysis.CollectTargetReads"] = "guarded-by:AssignmentTargetDispatchTotalityTests",
        ["Analysis/ControlFlow/DefiniteAssignmentAnalysis.cs::DefiniteAssignmentAnalysis.CollectDeferredTargetReads"] = "guarded-by:AssignmentTargetDispatchTotalityTests",
        // ScopedChildren / CollectBodyFlatBindings: the ONE binding-form roster the deferred-read,
        // flow-positioned-read and write-through walks all descend through (#1910). An arm per
        // construct that BINDS a name; a construct that binds nothing takes the default and passes
        // the shadow set through. A missing arm is exactly the defect these guard — it makes a
        // deferred body's own binding look like a read of a same-named outer local.
        ["Analysis/ControlFlow/DefiniteAssignmentAnalysis.cs::DefiniteAssignmentAnalysis.ScopedChildren"] = "guarded-by:ScopeBindingFormMatrixTests",
        ["Analysis/ControlFlow/DefiniteAssignmentAnalysis.cs::DefiniteAssignmentAnalysis.CollectBodyFlatBindings"] = "guarded-by:ScopeBindingFormMatrixTests",
        // ComputeWalrusWhenTrueFalse: one arm per construct that evaluates a sub-expression
        // conditionally (and/or/not, ternary, comparison chain, `??`, comprehension, lambda, walrus)
        // plus a default arm that unions every child. The default arm is the SAFE direction for an
        // unlisted kind — it credits the walrus, which is what the pre-existing behaviour did — so
        // partiality cannot refuse a legal program; the behaviour of the cells that MUST be
        // conditional is pinned by the DA rows of HoistProducerContextMatrixTests.
        ["Analysis/ControlFlow/DefiniteAssignmentAnalysis.cs::DefiniteAssignmentAnalysis.ComputeWalrusWhenTrueFalse"] = "documented-by-design:Analysis/ControlFlow/DefiniteAssignmentAnalysis.cs:ComputeWalrusWhenTrueFalse",
        // TryGetConstantTruth: the constant-operand rule of C# §9.4.4 (?:, and, or) keys on a boolean
        // literal or `not` of one — deliberately NOT a general fold, because this is a reachability
        // judgement and a fold that disagreed with the emitter's would refuse a program that runs;
        // the default arm returns null and the general formula applies (the safe direction).
        ["Analysis/ControlFlow/DefiniteAssignmentAnalysis.cs::DefiniteAssignmentAnalysis.TryGetConstantTruth"] = "documented-by-design:Analysis/ControlFlow/DefiniteAssignmentAnalysis.cs:TryGetConstantTruth",
        // AddWithTargetBaseReads: an assignment-target-shape dispatch, the same universe the other
        // target walkers range over.
        ["Analysis/ControlFlow/ControlFlowGraphBuilder.cs::ControlFlowGraphBuilder.AddWithTargetBaseReads"] = "guarded-by:AssignmentTargetDispatchTotalityTests",
        ["Analysis/ControlFlow/NarrowingFlowAnalysis.cs::NarrowingConditionInterpreter.DescribeTupleTypeExpression"] = "documented-by-design:Analysis/ControlFlow/NarrowingFlowAnalysis.cs:DescribeTupleTypeExpression",
        // ValueIsDefinitelyNotNone — the RemoveNone-survival predicate of Kill (plan-757fbb Decision 4): a
        // shape it does not list answers "possibly None" and kills, so partiality is the safe direction.
        ["Analysis/ControlFlow/NarrowingFlowAnalysis.cs::NarrowingFlowAnalysis.ValueIsDefinitelyNotNone"] = "documented-by-design:Analysis/ControlFlow/NarrowingFlowAnalysis.cs:ValueIsDefinitelyNotNone",
        ["Analysis/ControlFlow/NarrowingFlowAnalysis.cs::NarrowingConditionInterpreter.DescribeTypeExpression"] = "documented-by-design:Analysis/ControlFlow/NarrowingFlowAnalysis.cs:DescribeTypeExpression",
        // GetLruCacheMaxSize deleted: emitter reads FunctionSymbol.CacheMaxSize (#1716)
        ["Semantic/TypeChecker.cs::TypeChecker.CheckStatementCore"] = "guarded-by:CheckStatementCoreTotalityTests",
        ["Semantic/TypeChecker.Definitions.cs::TypeChecker.DetectGeneratorAttributes"] = "guarded-by:DeclarationKindDispatchTotalityTests",
        // plan-777361 D2: the pre-pass reaches a class, struct or union body (and module variables and properties);
        // every other declaration is resolved by its own checker, as before.
        ["Semantic/TypeChecker.DeclarationOrder.cs::TypeChecker.CollectDeclarationSites"] = "documented-by-design:Semantic/TypeChecker.DeclarationOrder.cs:CollectDeclarationSites",
        ["Semantic/TypeChecker.DeclarationOrder.cs::TypeChecker.ResolveDeclaredTypesBeforeBodies"] = "documented-by-design:Semantic/TypeChecker.DeclarationOrder.cs:ResolveDeclaredTypesBeforeBodies",
        ["Semantic/TypeChecker.DeclarationOrder.cs::TypeChecker.ResolveOwnTypeDeclarations"] = "documented-by-design:Semantic/TypeChecker.DeclarationOrder.cs:ResolveOwnTypeDeclarations",
        // TypeChecker.ExtractCacheConfig: dispatch moved to AstHelper.TryGetLiteralValue (#1716)
        ["Semantic/TypeChecker.Expressions.Access.Calls.cs::TypeChecker.MarkTypeFactoryArguments"] = "refusal-net:FileBasedIntegrationTests",
        ["Semantic/TypeChecker.Expressions.Access.Calls.cs::TypeChecker.RecordIterableArgumentMarks"] = "refusal-net:FileBasedIntegrationTests",
        ["Semantic/TypeChecker.Expressions.Access.Calls.cs::TypeChecker.TakesContextualCollectionType"] = "walker-default-contract",
        ["Semantic/TypeChecker.Expressions.Access.Calls.cs::TypeChecker.TryResolveGenericTypeSymbolFromIndexObject"] = "refusal-net:FileBasedIntegrationTests",
        ["Semantic/TypeChecker.Expressions.Access.Calls.cs::TypeChecker.ClrStaticCallType"] = "refusal-net:InteropConformanceTests",
        ["Semantic/TypeChecker.Expressions.Access.Calls.cs::TypeChecker.ValidateClosedExtensionArguments"] = "refusal-net:FileBasedIntegrationTests",
        ["Semantic/TypeChecker.Expressions.Access.Calls.cs::TypeChecker.ValidateSelectedGenericOverloadArguments"] = "refusal-net:FileBasedIntegrationTests",
        ["Semantic/TypeChecker.Expressions.Access.Calls.Overloads.cs::TypeChecker.DescribeMemberPath"] = "documented-by-design:Semantic/TypeChecker.Expressions.Access.Calls.Overloads.cs:DescribeMemberPath",
        ["Semantic/TypeChecker.Expressions.Access.Calls.Overloads.cs::TypeChecker.DescribeReference"] = "documented-by-design:Semantic/TypeChecker.Expressions.Access.Calls.Overloads.cs:DescribeReference",
        ["Semantic/TypeChecker.Expressions.Access.cs::TypeChecker.ClassifyListBacking"] = "walker-default-contract",
        ["Semantic/TypeChecker.Expressions.Access.cs::TypeChecker.TryFlattenDottedName"] = "documented-by-design:Semantic/TypeChecker.Expressions.Access.cs:TryFlattenDottedName",
        ["Semantic/TypeChecker.Expressions.Access.cs::TypeChecker.TryRefuseQualifiedBuiltinCase"] = "walker-default-contract",
        ["Semantic/TypeChecker.Expressions.Access.Lambdas.cs::TypeChecker.TryInferLambdaParamTypesFromBody"] = "refusal-net:LambdaTypeInferenceTests",
        ["Semantic/TypeChecker.Expressions.Literals.cs::TypeChecker.CheckComprehensionClauses"] = "guarded-by:ComprehensionClauseDispatchTotalityTests",
        ["Semantic/TypeChecker.Statements.cs::ReassignmentFinder.TargetBindsName"] = "guarded-by:AssignmentTargetDispatchTotalityTests",
        ["Semantic/TypeChecker.Statements.Patterns.cs::TypeChecker.CollectPatternBindingNames"] = "walker-default-contract",
        ["Semantic/TypeChecker.Utilities.cs::TypeChecker.GetAssignmentTargetDescription"] = "documented-by-design:Semantic/TypeChecker.Utilities.cs:GetAssignmentTargetDescription",
        ["Semantic/TypeChecker.Utilities.cs::TypeChecker.FirstInvalidAssignmentTarget"] = "guarded-by:AssignmentTargetDispatchTotalityTests",
        // The SPY0225 message switch — a bare starred group takes python's wording, every other
        // invalid target reads "Cannot assign to {desc}"; the UnpackingPositionMatrix SPY0225 cells
        // assert both spellings (#1845, 5492fad00).
        ["Semantic/TypeChecker.Utilities.cs::TypeChecker.InvalidAssignmentTargetMessage"] = "refusal-net:UnpackingPositionMatrixTests",
        // The one unpacking-leaf binder: star / identifier / nested tuple / complex-store dispatch,
        // exercised across every target shape by the UnpackingPositionMatrix (#1846, 5492fad00).
        ["Semantic/TypeChecker.Statements.Unpacking.cs::TypeChecker.BindUnpackingLeaf"] = "refusal-net:UnpackingPositionMatrixTests",
        // N6's declaration walk (plan-074752 D2): collects `global` / `nonlocal` names, refuses every binder of a
        // declared name, and reads a construct target's names; each arm is a refusal or run cell there.
        ["Semantic/TypeChecker.N6Declarations.cs::TypeChecker.N6DeclaredNamesIn"] = "refusal-net:N6DeclarationTests",
        ["Semantic/TypeChecker.N6Declarations.cs::TypeChecker.CheckN6DeclaredNameUses"] = "refusal-net:N6DeclarationTests",
        ["Semantic/TypeChecker.N6Declarations.cs::TypeChecker.TargetIdentifiers"] = "refusal-net:N6DeclarationTests",
        // plan-4f7aad T1 (D1): the pre-pass's walk over every function and accessor body.
        ["Semantic/TypeChecker.N6Declarations.cs::TypeChecker.RecordN6BodyDeclarations"] = "refusal-net:N6BodyDeclarationsRecordTests",
        // DecoratorValidator.ValidateLruCacheMaxSizeValue: dispatch moved to AstHelper.TryGetLiteralValue (#1716)
        ["Semantic/Validation/EventValidator.cs::EventValidator.EnumerateAllEvents"] = "guarded-by:MemberKindValidatorTotalityTests",
        ["Semantic/Validation/EventValidator.cs::EventValidator.ValidateInterfaceEvents"] = "guarded-by:MemberKindValidatorTotalityTests",
        ["Semantic/Validation/EventValidator.cs::EventValidator.ValidateTypeBody"] = "guarded-by:MemberKindValidatorTotalityTests",
        ["Semantic/Validation/FinalFieldValidator.cs::FinalFieldValidator.ValidateTypeBody"] = "guarded-by:MemberKindValidatorTotalityTests",
        ["Semantic/Validation/MustUseValidator.cs::MustUseValidator.ElidedMethodGroupMessage"] = "documented-by-design:Semantic/Validation/MustUseValidator.cs:ElidedMethodGroupMessage",
        ["Semantic/Validation/NestedTypeIndex.cs::NestedTypeIndex.TypeDeclarationOf"] = "guarded-by:DeclarationKindDispatchTotalityTests",
        ["Semantic/Validation/AbstractMemberValidator.cs::AbstractMemberValidator.ValidateClass"] = "guarded-by:DeclarationKindDispatchTotalityTests",
        ["Semantic/Validation/PropertyValidator.cs::PropertyValidator.EnumerateAllProperties"] = "guarded-by:MemberKindValidatorTotalityTests",
        ["Semantic/Validation/PropertyValidator.cs::PropertyValidator.ValidateTypeBody"] = "guarded-by:MemberKindValidatorTotalityTests",
        ["Semantic/Validation/PropertyValidator.cs::PropertyValidator.ValidateTypeStatement"] = "guarded-by:MemberKindValidatorTotalityTests",
        ["Semantic/NameResolver.Declarations.cs::NameResolver.NestedTypeDecorators"] = "guarded-by:DeclarationKindDispatchTotalityTests",
        ["Shared/MemberClassification.cs::MemberClassification.IsTypeDeclarationNameBacktickEscaped"] = "guarded-by:DeclarationKindDispatchTotalityTests",
        ["Semantic/NameResolver.Declarations.cs::NameResolver.RefuseBuiltinTypeNameShadowing"] = "guarded-by:DeclarationKindDispatchTotalityTests",
        ["Project/ProjectCompiler.Generators.cs::ProjectCompiler.GetDeclarationName"] = "guarded-by:DeclarationKindDispatchTotalityTests",
        ["Services/ReplSession.cs::ReplSession.IsModuleLevelStatement"] = "guarded-by:DeclarationKindDispatchTotalityTests",
        // The REPL's prompt-store walk (verify round of plan-074752): a store or binder of a prompt
        // input names a module variable the synthesized main() declares `global`; partial by contract.
        ["Services/ReplSession.cs::ReplSession.PromptGlobalDeclaration"] = "documented-by-design:Services/ReplSession.cs:PromptGlobalDeclaration",
        ["Services/ReplSession.cs::ReplSession.CollectPromptStores"] = "documented-by-design:Services/ReplSession.cs:CollectPromptStores",
        ["Services/ReplSession.cs::ReplSession.TargetNames"] = "documented-by-design:Services/ReplSession.cs:TargetNames",
        ["Shared/AssertRaisesForm.cs::AssertRaisesForm.NamesTheMarker"] = "walker-default-contract",
        ["Shared/AstHelper.cs::AstHelper.ExtractIndexComponentKey"] = "guarded-by:NarrowingKeyTotalityTests",
        ["Pretty/StructuralEqualityComparer.cs::StructuralEqualityComparer.Equals"] = "guarded-by:StructuralEqualityComparerTotalityTests",
        ["Pretty/UnparseVisitor.cs::UnparseVisitor.NeedsTrailingCommaInParens"] = "refusal-net:UnparseIdempotencePropertyTests",
        ["Lowering/Passes/ComprehensionFusionPass.cs::ComprehensionFusionPass.QualifiesForProductPreallocation"] = "guarded-by:ComprehensionClauseDispatchTotalityTests",
        // Emitter members of the comprehension-clause family (verify-round finding P4.3); the second one
        // holds two clauses[i] switches under one key and is pinned per switch as well as by union.
        ["CodeGen/RoslynEmitter.Expressions.Comprehensions.cs::RoslynEmitter.GenerateDictSpreadComprehension"] = "guarded-by:ComprehensionClauseDispatchTotalityTests",
        ["CodeGen/RoslynEmitter.Expressions.Comprehensions.cs::RoslynEmitter.GenerateImperativeComprehension"] = "guarded-by:ComprehensionClauseDispatchTotalityTests",

        // The seven-kind nested-declaration classifier (#1729, R-I, P6 Phase 1 Tasks 1 + T).
        // NestedDeclarationMatrixTests exercises the host×kind×route×use matrix AND scans this
        // classifier's switch arms against a literal roster of the seven type-declaring AST kinds
        // (Classifier_ArmSet_EqualsSevenTypeDeclaringKinds_ByLiteralRoster), so the row upgraded from
        // pending-guard:#1729 to guarded-by when the P1.T matrix landed.
        ["Parser/Ast/StatementExtensions.cs::StatementExtensions.TryGetNestedDeclaration"] = "guarded-by:NestedDeclarationMatrixTests",

        // ══════════════════════════════════════════════════════════════════════
        // LSP sites — all keyed with "Sharpy.Lsp/" prefix
        // ══════════════════════════════════════════════════════════════════════

        // Cursor resolvers — walker-default: unknown node under cursor → no result
        ["Sharpy.Lsp/Handlers/CallHierarchyPrepareHandler.cs::SharpyCallHierarchyPrepareHandler.ResolveSymbol"] = "walker-default-contract",
        ["Sharpy.Lsp/Handlers/DefinitionHandler.cs::SharpyDefinitionHandler.ResolveSymbol"] = "walker-default-contract",
        ["Sharpy.Lsp/Handlers/ImplementationHandler.cs::SharpyImplementationHandler.ResolveSymbol"] = "walker-default-contract",
        ["Sharpy.Lsp/Handlers/TypeDefinitionHandler.cs::SharpyTypeDefinitionHandler.ResolveType"] = "walker-default-contract",
        // AnnotationsOf lists only the declaration kinds this handler's callers reach; every other
        // kind yields nothing and the caller falls through to the expression route. Rostered as a
        // net rather than a totality guard because the navigation tests, not a scan, are what cover
        // it — WP-LSP can upgrade the row to guarded-by once TypeDefinitionTests scans the site.
        ["Sharpy.Lsp/Handlers/TypeDefinitionHandler.cs::SharpyTypeDefinitionHandler.AnnotationsOf"] = "refusal-net:TypeDefinitionTests",
        ["Sharpy.Lsp/Handlers/TypeHierarchyPrepareHandler.cs::SharpyTypeHierarchyPrepareHandler.ResolveTypeSymbol"] = "walker-default-contract",
        // DeclarationCursorMatrixTests (src/Sharpy.Lsp.Tests) exercises the resolver behaviorally:
        // rename/references parity across the declaration-cursor matrix.
        ["Sharpy.Lsp/Handlers/DeclarationCursorResolver.cs::DeclarationCursorResolver.Resolve"] = "refusal-net:DeclarationCursorMatrixTests",
        // plan-074752 A8 (N6): the binding a store target names (an identifier's symbol, a walrus's
        // record); any other node binds nothing, so a declared name's go-to falls through.
        ["Sharpy.Lsp/Handlers/DeclarationCursorResolver.cs::DeclarationCursorResolver.StoreTargetBinding"] = "walker-default-contract",
        // plan-4f7aad T11 (c16): the binder nodes whose recorded binding joins a declared tree;
        // N6DeclaredBindingSetLspTests' rename / references cells go red when it misses one.
        ["Sharpy.Lsp/Handlers/DeclarationCursorResolver.cs::DeclarationCursorResolver.BoundVariables"] = "refusal-net:N6DeclaredBindingSetLspTests",
        // plan-074752 A8 (N6): the function-like bodies where `global` / `nonlocal` complete
        // (FunctionDef, PropertyDef and its observers, EventDef); any other node has none.
        ["Sharpy.Lsp/Handlers/CompletionHandler.cs::SharpyCompletionHandler.FunctionLikeBodies"] = "walker-default-contract",

        // Refactoring providers — documented-by-design partial dispatch
        ["Sharpy.Lsp/Refactoring/ConvertFormsProvider.cs::ConvertFormsProvider.FormatLiteral"] = "documented-by-design:Sharpy.Lsp/Refactoring/ConvertFormsProvider.cs:FormatLiteral",
        // P47 P2.T5c (#2232): the decorators attached above a top-level statement, for Extract method's insertion line.
        ["Sharpy.Lsp/Refactoring/ExtractMethodProvider.cs::ExtractMethodProvider.DecoratorsOf"] = "documented-by-design:Sharpy.Lsp/Refactoring/ExtractMethodProvider.cs:DecoratorsOf",
        ["Sharpy.Lsp/Refactoring/ImplementInterfaceProvider.cs::ImplementInterfaceProvider.GetCodeActionsAsync"] = "documented-by-design:Sharpy.Lsp/Refactoring/ImplementInterfaceProvider.cs:GetCodeActionsAsync",
        // P47 (#2232): blocks under a statement, for "a declaration alone in its block is not inlined"; not found → refused.
        ["Sharpy.Lsp/Refactoring/InlineProvider.cs::InlineProvider.BodiesOf"] = "documented-by-design:Sharpy.Lsp/Refactoring/InlineProvider.cs:BodiesOf",
        ["Sharpy.Lsp/Refactoring/InlineProvider.cs::InlineProvider.CheckReassignmentInStatement"] = "walker-default-contract",
        ["Sharpy.Lsp/Refactoring/InlineProvider.cs::InlineProvider.IsSideEffectFree"] = "walker-default-contract",
        // P47 (#2232): Organize Imports moves import units verbatim; the module-name key is rendering-only.
        ["Sharpy.Lsp/Refactoring/OrganizeImportsProvider.cs::OrganizeImportsProvider.SortKey"] = "documented-by-design:Sharpy.Lsp/Refactoring/OrganizeImportsProvider.cs:SortKey",
        // P47 (#2232): the names of an import statement; every other kind (a decorated import included) has none.
        ["Sharpy.Lsp/Refactoring/ImportNames.cs::ImportNames.Of"] = "walker-default-contract",
        ["Sharpy.Lsp/Refactoring/ScopeAnalyzer.cs::SelectionVisitor.CollectAssignmentTargets"] = "guarded-by:AssignmentTargetDispatchTotalityTests",
        ["Sharpy.Lsp/Refactoring/SelectionAnalyzer.cs::SelectionAnalyzer.GetStatementBody"] = "walker-default-contract",
        // Chore R-GP (#2296): the decorators attached above a moved region's first statement; a kind with none is
        // whole. Netted by ParseSafetyTests' nested-declaration rows (a decorated nested def is not offered).
        ["Sharpy.Lsp/Refactoring/SelectionAnalyzer.cs::SelectionAnalyzer.LeavesADecoratorBehind"] = "refusal-net:ParseSafetyTests",

        // Coverage-critical handlers — Phase 2 totality guards
        ["Sharpy.Lsp/Handlers/SemanticTokensHandler.cs::SharpySemanticTokensHandler.CollectStatementTokens"] = "guarded-by:SemanticTokensDispatchTotalityTests",
        ["Sharpy.Lsp/Handlers/SemanticTokensHandler.cs::SharpySemanticTokensHandler.CollectExpressionTokens"] = "guarded-by:SemanticTokensDispatchTotalityTests",
        ["Sharpy.Lsp/Handlers/SemanticTokensHandler.cs::SharpySemanticTokensHandler.CollectComprehensionClauseTokens"] = "guarded-by:SemanticTokensDispatchTotalityTests",
        // P21a (#1974): declaration tokens under a `let` target. Arms mirror the shapes the parser
        // admits (RefuseNonNameLetTarget: name, tuple, star, sole spread); the default arm is
        // unreachable from the parser and falls back to the keywordless expression walk. Netted by
        // SemanticTokensTests' let region (name, annotated, starred and nested-tuple targets).
        ["Sharpy.Lsp/Handlers/SemanticTokensHandler.cs::SharpySemanticTokensHandler.CollectLetTargetTokens"] = "refusal-net:SemanticTokensTests",
        ["Sharpy.Lsp/Handlers/CodeLensHandler.cs::SharpyCodeLensHandler.Handle"] = "guarded-by:CodeLensDocumentLinkDispatchTotalityTests",
        ["Sharpy.Lsp/Handlers/DocumentSymbolHandler.cs::SharpyDocumentSymbolHandler.ConvertStatement"] = "guarded-by:DocumentSymbolDispatchTotalityTests",
        ["Sharpy.Lsp/Handlers/DocumentSymbolHandler.cs::SharpyDocumentSymbolHandler.ConvertClassMember"] = "guarded-by:DocumentSymbolDispatchTotalityTests",
        ["Sharpy.Lsp/Handlers/FoldingRangeHandler.cs::SharpyFoldingRangeHandler.CollectStatementRanges"] = "guarded-by:FoldingRangeDispatchTotalityTests",
        ["Sharpy.Lsp/Handlers/InlayHintHandler.cs::SharpyInlayHintHandler.CollectInlayHints"] = "guarded-by:InlayHintDispatchTotalityTests",
        ["Sharpy.Lsp/Handlers/BindingScopeWalker.cs::BindingScopeWalker.MarkPatternBound"] = "guarded-by:InlayHintDispatchTotalityTests",
        ["Sharpy.Lsp/Handlers/BindingScopeWalker.cs::BindingScopeWalker.MarkTargetBound"] = "guarded-by:AssignmentTargetDispatchTotalityTests",
        ["Sharpy.Lsp/Handlers/DocumentSymbolHandler.cs::SharpyDocumentSymbolHandler.CollectOutlineSymbols"] = "refusal-net:DocumentSymbolTests",
        ["Sharpy.Lsp/Handlers/DocumentSymbolHandler.cs::SharpyDocumentSymbolHandler.MarkNamedDeclaration"] = "refusal-net:DocumentSymbolTests",
        ["Sharpy.Lsp/Handlers/DocumentLinkHandler.cs::SharpyDocumentLinkHandler.CollectLinks"] = "guarded-by:CodeLensDocumentLinkDispatchTotalityTests",
        ["Sharpy.Lsp/HoverService.cs::HoverService.GetHoverMarkdownForNode"] = "guarded-by:HoverDispatchTotalityTests",
        ["Sharpy.Lsp/HoverService.cs::HoverService.TryNarrowHighlight"] = "guarded-by:HoverDispatchTotalityTests",
        ["Sharpy.Lsp/HoverService.cs::HoverService.TryNarrowToKeyword"] = "guarded-by:HoverDispatchTotalityTests",
        ["Sharpy.Lsp/HoverService.cs::HoverService.GetBody"] = "guarded-by:HoverDispatchTotalityTests",
        ["Sharpy.Lsp/HoverService.cs::HoverService.GetDecorators"] = "guarded-by:HoverDispatchTotalityTests",
    };

    /// <summary>One typed census per test run: both roots, scanned once and shared by the facts.</summary>
    private static readonly Lazy<(DispatchSiteScan.ScanResult Compiler, DispatchSiteScan.ScanResult Lsp)> Scans = new(() => (
        DispatchSiteScan.Scan("src/Sharpy.Compiler", "src/Sharpy.Compiler/Sharpy.Compiler.csproj"),
        DispatchSiteScan.Scan("src/Sharpy.Lsp", "src/Sharpy.Lsp/Sharpy.Lsp.csproj", keyPrefix: "Sharpy.Lsp")));

    private static IReadOnlyList<DispatchSiteScan.DispatchSite> AllSites
        => Scans.Value.Compiler.Sites.Concat(Scans.Value.Lsp.Sites).ToList();

    [Fact]
    public void AllDispatchSites_MatchRosterExactly()
    {
        var (compilerResult, lspResult) = Scans.Value;

        var sites = compilerResult.SiteCountByKey.Keys
            .Concat(lspResult.SiteCountByKey.Keys)
            .ToHashSet();

        var missing = sites.Except(Roster.Keys).OrderBy(s => s).ToList();
        var phantom = Roster.Keys.Except(sites).OrderBy(s => s).ToList();

        foreach (var site in missing)
            _output.WriteLine($"UNROSTERED: {site}");
        foreach (var row in phantom)
            _output.WriteLine($"PHANTOM ROSTER ROW: {row}");

        _output.WriteLine($"Census: {compilerResult.SiteCountByKey.Count} compiler keys + " +
            $"{lspResult.SiteCountByKey.Count} LSP keys = {sites.Count} total");
        _output.WriteLine($"Roster: {Roster.Count} rows");

        Assert.True(missing.Count == 0 && phantom.Count == 0,
            $"Dispatch-site scan and roster differ.\n" +
            $"Unrostered sites (add a row with a justification):\n  {string.Join("\n  ", missing)}\n" +
            $"Phantom roster rows (site no longer exists — drain the row):\n  {string.Join("\n  ", phantom)}");
    }

    [Fact]
    public void EveryJustificationCategory_HasAtLeastOneSite_AndAllJustificationsWellFormed()
    {
        // The four categories that always have at least one site. pending-guard is allowed
        // but not required — once #1716 drains, zero pending-guard rows is valid.
        string[] required = { "guarded-by", "documented-by-design", "walker-default-contract", "refusal-net" };
        string[] allowed = { "guarded-by", "documented-by-design", "walker-default-contract", "refusal-net", "pending-guard" };

        var byCategory = Roster.Values
            .GroupBy(v => v.Split(':')[0])
            .ToDictionary(g => g.Key, g => g.Count());

        // Census (T10 ruling 3): refusal-net rows are checked for class existence only, so their
        // count is reported here to stay visible; they drain to guarded-by over time.
        _output.WriteLine("CENSUS rows-per-category: " + string.Join(" ",
            byCategory.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{kv.Key}={kv.Value}"))
            + $" total={Roster.Count}");

        foreach (var category in required)
            Assert.True(byCategory.ContainsKey(category), $"Category '{category}' has no rostered site.");

        foreach (var (site, justification) in Roster)
        {
            var category = justification.Split(':')[0];
            Assert.True(allowed.Contains(category),
                $"Roster row '{site}' has malformed justification '{justification}'.");
            if (category is "guarded-by" or "refusal-net" or "documented-by-design")
            {
                Assert.True(justification.Contains(':') && justification.Split(':', 2)[1].Length > 0,
                    $"Roster row '{site}' category '{category}' must name its guard/contract.");
            }
            if (category is "pending-guard")
            {
                Assert.True(justification.Contains(":#"),
                    $"Roster row '{site}' is pending-guard and must cite its tracking issue (e.g. pending-guard:#1716).");
            }
            if (category is "documented-by-design")
            {
                Assert.True(DesignCitationPattern.IsMatch(justification.Split(':', 2)[1]),
                    $"Roster row '{site}' documented-by-design citation '{justification}' must be '<path>.cs:<Method|Type>'.");
            }
        }
    }

    /// <summary><c>&lt;path&gt;.cs:&lt;Identifier&gt;</c> — the only accepted documented-by-design spelling.</summary>
    private static readonly Regex DesignCitationPattern = new(@"^[A-Za-z0-9_./]+\.cs:[A-Za-z_][A-Za-z0-9_]*$");

    // ══════════════════════════════════════════════════════════════════════
    // T10: documented-by-design / walker-default-contract / refusal-net are claims, not labels
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Words that mark a comment as a dispatch CONTRACT — what the switch deliberately does not
    /// handle, or that it only renders text and no semantic decision keys on it ("no semantic
    /// decision" is the codebase's own renderer idiom; ruled in for T10).
    /// </summary>
    internal static readonly string[] ContractMarkers =
    {
        "render", "contract", "deliberately", "documented-by-design", "no semantic decision",
    };

    /// <summary>
    /// (1) Every <c>documented-by-design:&lt;path&gt;.cs:&lt;Identifier&gt;</c> row resolves to an
    /// existing file under src/ that declares a method or type with that identifier, and that
    /// declaration carries a contract comment (see <see cref="ContractMarkers"/>). Before this
    /// fact, repointing a citation at <c>NoSuchFileZZ.cs:NoSuchMethodZZ</c> stayed green.
    /// </summary>
    [Fact]
    public void DesignCitations_ResolveToContractComments()
    {
        var violations = CollectDesignCitationViolations(Roster);
        foreach (var v in violations)
            _output.WriteLine($"DESIGN VIOLATION: {v}");
        Assert.True(violations.Count == 0,
            $"documented-by-design rows without a resolvable contract:\n  {string.Join("\n  ", violations)}");
    }

    /// <summary>
    /// (2) A <c>walker-default-contract</c> row claims the site ignores unknown kinds BY CONTRACT;
    /// a switch with no default/discard arm makes that claim false (a switch expression throws,
    /// a switch statement falls through by accident or by design — indistinguishable). Every
    /// switch at the site must have one.
    /// </summary>
    [Fact]
    public void WalkerDefaultContractRows_HaveDefaultArms()
    {
        var violations = CollectWalkerDefaultViolations(Roster, AllSites);
        foreach (var v in violations)
            _output.WriteLine($"WALKER VIOLATION: {v}");
        Assert.True(violations.Count == 0,
            $"walker-default-contract rows whose site has a switch without a default arm:\n  {string.Join("\n  ", violations)}");
    }

    // (3) refusal-net: ruled (T10, option a) to stay at class existence — a net is keyed by
    // behavior (fixtures, a property corpus, a matrix), never by production file, so 54 of 55
    // rows failed a "cited source names the site's file" rule when measured. The rows are made
    // visible by the per-category census in EveryJustificationCategory_… and drain to
    // guarded-by over time.

    /// <summary>
    /// Positive control for (1), file level: a missing file, a missing member, a malformed
    /// citation and a legacy spelling are each rejected with their own reason, while a real
    /// renderer (compiler-relative and LSP-prefixed) resolves cleanly.
    /// </summary>
    [Fact]
    public void DesignCitations_SyntheticRoster_RejectsMissingFileMemberAndMalformedSpelling()
    {
        const string noFile = "Synthetic/A.cs::A.NoFile";
        const string noMember = "Synthetic/A.cs::A.NoMember";
        const string legacy = "Synthetic/A.cs::A.Legacy";
        const string ok = "Synthetic/A.cs::A.Ok";
        const string lspOk = "Sharpy.Lsp/Synthetic/B.cs::B.Ok";

        var synthetic = new Dictionary<string, string>
        {
            [noFile] = "documented-by-design:NoSuchFileZZ.cs:NoSuchMethodZZ",
            [noMember] = "documented-by-design:Semantic/TypeChecker.Expressions.Access.Calls.cs:NoSuchMethodZZ",
            [legacy] = "documented-by-design:HandleUnrecognizedExpression-default",
            [ok] = "documented-by-design:Semantic/TypeChecker.Expressions.Access.Calls.cs:DescribeTypeOperand",
            [lspOk] = "documented-by-design:Sharpy.Lsp/Refactoring/OrganizeImportsProvider.cs:SortKey",
        };

        var violations = CollectDesignCitationViolations(synthetic);
        foreach (var v in violations)
            _output.WriteLine($"SYNTHETIC DESIGN VIOLATION: {v}");

        Assert.Contains(violations, v => v.StartsWith(noFile, StringComparison.Ordinal) && v.Contains("file not found"));
        Assert.Contains(violations, v => v.StartsWith(noMember, StringComparison.Ordinal) && v.Contains("no method or type named 'NoSuchMethodZZ'"));
        Assert.Contains(violations, v => v.StartsWith(legacy, StringComparison.Ordinal) && v.Contains("malformed"));
        Assert.DoesNotContain(violations, v => v.StartsWith(ok, StringComparison.Ordinal));
        Assert.DoesNotContain(violations, v => v.StartsWith(lspOk, StringComparison.Ordinal));
        Assert.Equal(3, violations.Count);
    }

    /// <summary>
    /// Positive control for (1), syntax level: the contract-comment probe on parsed snippets —
    /// a marker in the doc comment or in a body comment passes; a doc comment without a marker,
    /// a body comment on a TYPE citation (only the type's own doc counts), and a missing member
    /// fail. Independent of any production file, so it cannot rot when comments move.
    /// </summary>
    [Theory]
    [InlineData("class C { /// <summary>Renders the name.</summary>\n void M() {} }", "M", null)]
    [InlineData("class C { void M() { // deliberately partial: leaves fall through\n } }", "M", null)]
    [InlineData("class C { void M() { /* documented-by-design */ } }", "M", null)]
    [InlineData("/// <summary>Deliberately closed set.</summary>\nrecord R;", "R", null)]
    [InlineData("class C { /// <summary>Gets the thing.</summary>\n void M() {} }", "M", "no contract comment")]
    [InlineData("class C { void M() {} }", "M", "no contract comment")]
    [InlineData("class C { void M() { // contract\n } }", "C", "no contract comment")]
    [InlineData("class C { void Other() {} }", "M", "no method or type named 'M'")]
    public void ContractCommentProbe_OnSnippets(string source, string identifier, string? expectedReasonFragment)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetCompilationUnitRoot();
        var verdict = ContractCommentVerdict(root, identifier);
        _output.WriteLine($"  {identifier}: {verdict ?? "ok"}");
        if (expectedReasonFragment == null)
            Assert.Null(verdict);
        else
            Assert.Contains(expectedReasonFragment, verdict);
    }

    /// <summary>
    /// Positive control for (2): a real site with a switch lacking a default arm, re-cited as
    /// walker-default-contract, is rejected; a real site whose every switch has one is accepted.
    /// Both are chosen from the live census so the control cannot rot.
    /// </summary>
    [Fact]
    public void WalkerDefault_SyntheticRoster_RejectsSiteWithoutDefaultArm()
    {
        var byKey = AllSites.GroupBy(s => s.Key).ToDictionary(g => g.Key, g => g.ToList());
        var bareKey = byKey.First(kv => kv.Value.Any(s => !s.HasDefaultArm)).Key;
        var coveredKey = byKey.First(kv => kv.Value.All(s => s.HasDefaultArm)).Key;
        _output.WriteLine($"  no-default site: {bareKey}");
        _output.WriteLine($"  all-default site: {coveredKey}");

        var synthetic = new Dictionary<string, string>
        {
            [bareKey] = "walker-default-contract",
            [coveredKey] = "walker-default-contract",
        };

        var violations = CollectWalkerDefaultViolations(synthetic, AllSites);
        foreach (var v in violations)
            _output.WriteLine($"SYNTHETIC WALKER VIOLATION: {v}");

        Assert.Single(violations);
        Assert.StartsWith(bareKey, violations[0], StringComparison.Ordinal);
        Assert.Contains("no default/discard arm", violations[0]);
    }

    private static string ResolveRosterPath(string rosterRelativePath)
    {
        var repoRoot = DispatchSiteScan.FindRepoRoot();
        const string lspPrefix = "Sharpy.Lsp/";
        return rosterRelativePath.StartsWith(lspPrefix, StringComparison.Ordinal)
            ? Path.Combine(repoRoot, "src", "Sharpy.Lsp", rosterRelativePath[lspPrefix.Length..])
            : Path.Combine(repoRoot, "src", "Sharpy.Compiler", rosterRelativePath);
    }

    /// <summary>
    /// The contract-comment probe: null when a method or type named <paramref name="identifier"/>
    /// carries a comment with a marker, else the reason. Method citations read the declaration's
    /// doc comment and every comment in its body; type citations read only the type's own doc
    /// comment (a comment somewhere inside a type body is not that type's contract).
    /// </summary>
    internal static string? ContractCommentVerdict(CompilationUnitSyntax root, string identifier)
    {
        var methods = root.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Where(m => m.Identifier.Text == identifier).ToList();
        var types = root.DescendantNodes().OfType<BaseTypeDeclarationSyntax>()
            .Where(t => t.Identifier.Text == identifier).ToList();
        if (methods.Count == 0 && types.Count == 0)
            return $"no method or type named '{identifier}'";

        var comments = new List<string>();
        foreach (var method in methods)
            comments.AddRange(CommentTexts(method.DescendantTrivia()));
        foreach (var type in types)
            comments.AddRange(CommentTexts(type.GetLeadingTrivia()));

        var text = string.Join("\n", comments);
        var hit = ContractMarkers.FirstOrDefault(m => text.Contains(m, StringComparison.OrdinalIgnoreCase));
        return hit == null
            ? $"'{identifier}' has no contract comment (no /// or // comment containing any of: {string.Join(", ", ContractMarkers)})"
            : null;
    }

    private static IEnumerable<string> CommentTexts(IEnumerable<SyntaxTrivia> trivia)
        => trivia
            .Where(t => t.IsKind(SyntaxKind.SingleLineCommentTrivia)
                     || t.IsKind(SyntaxKind.MultiLineCommentTrivia)
                     || t.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia)
                     || t.IsKind(SyntaxKind.MultiLineDocumentationCommentTrivia))
            .Select(t => t.ToFullString());

    private static List<string> CollectDesignCitationViolations(IReadOnlyDictionary<string, string> roster)
    {
        var violations = new List<string>();
        var parsed = new Dictionary<string, CompilationUnitSyntax>(StringComparer.Ordinal);

        foreach (var (site, justification) in roster)
        {
            var parts = justification.Split(':', 2);
            if (parts[0] != "documented-by-design")
                continue;
            var citation = parts[1];

            if (!DesignCitationPattern.IsMatch(citation))
            {
                violations.Add($"{site} cites '{citation}' — malformed; expected <path>.cs:<Method|Type>");
                continue;
            }

            var sep = citation.LastIndexOf(':');
            var path = citation[..sep];
            var identifier = citation[(sep + 1)..];

            var fullPath = ResolveRosterPath(path);
            if (!File.Exists(fullPath))
            {
                violations.Add($"{site} cites '{citation}' — file not found: {path}");
                continue;
            }

            if (!parsed.TryGetValue(fullPath, out var root))
            {
                root = CSharpSyntaxTree.ParseText(File.ReadAllText(fullPath)).GetCompilationUnitRoot();
                parsed[fullPath] = root;
            }

            var verdict = ContractCommentVerdict(root, identifier);
            if (verdict != null)
                violations.Add($"{site} cites '{citation}' — {verdict}");
        }

        return violations;
    }

    private static List<string> CollectWalkerDefaultViolations(
        IReadOnlyDictionary<string, string> roster,
        IEnumerable<DispatchSiteScan.DispatchSite> sites)
    {
        var byKey = sites.GroupBy(s => s.Key).ToDictionary(g => g.Key, g => g.ToList());
        var violations = new List<string>();

        foreach (var (site, justification) in roster)
        {
            if (justification != "walker-default-contract")
                continue;
            if (!byKey.TryGetValue(site, out var switches))
                continue; // a phantom row is AllDispatchSites_MatchRosterExactly's finding

            var bare = switches.Where(s => !s.HasDefaultArm).ToList();
            if (bare.Count > 0)
            {
                violations.Add($"{site} claims walker-default-contract but {bare.Count} of {switches.Count} switch(es) has no default/discard arm: "
                    + string.Join("; ", bare.Select(s => $"{s.Form} on '{s.ScrutineeText}' at line {s.Line}")));
            }
        }

        return violations;
    }

    /// <summary>
    /// The source file declaring <paramref name="className"/>: LSP test sources first for
    /// LSP-keyed sites, then compiler test sources. Null when neither declares it.
    /// </summary>
    private static string? FindTestSourceFile(string className, string siteKey)
    {
        var repoRoot = DispatchSiteScan.FindRepoRoot();
        var compilerTestsDir = Path.Combine(repoRoot, "src", "Sharpy.Compiler.Tests");
        var lspTestsDir = Path.Combine(repoRoot, "src", "Sharpy.Lsp.Tests");

        if (siteKey.StartsWith("Sharpy.Lsp/", StringComparison.Ordinal) && Directory.Exists(lspTestsDir))
        {
            var lspHit = TestSourceIndex.For(lspTestsDir).FirstFileContainingClass(className);
            if (lspHit != null)
                return lspHit;
        }

        return TestSourceIndex.For(compilerTestsDir).FirstFileContainingClass(className);
    }

    /// <summary>
    /// Every non-bin/obj <c>.cs</c> file of one test project, enumerated and read ONCE per test
    /// run and indexed by the identifiers that follow <c>class </c> (#2176). The citation check
    /// used to re-enumerate and re-read the whole test tree for every roster citation — about 213
    /// citations × 1,100 files, 322 s for one [Fact] — while the tree does not change during a run.
    /// </summary>
    /// <remarks>
    /// The lookup keeps the verdict of the per-citation scan it replaced, cell for cell:
    /// <list type="bullet">
    /// <item>Files are kept in <see cref="Directory.GetFiles(string, string, SearchOption)"/> order,
    /// so the first matching file is the file the old <c>FirstOrDefault</c> returned.</item>
    /// <item>The old predicate was the SUBSTRING test <c>text.Contains($"class {className}")</c>
    /// (so <c>class FooTests</c> satisfies "Foo", and so does a comment saying "class Foo"). For an
    /// identifier <c>X</c> that is exactly "some identifier run following an occurrence of
    /// <c>class </c> starts with X": X's characters are all run characters, so the occurrence that
    /// matches <c>class X</c> is followed by a run at least as long as X that starts with X, and
    /// conversely. Every occurrence is indexed, overlapping ones included. A name with any other
    /// character falls back to the old predicate on the cached text.</item>
    /// </list>
    /// </remarks>
    private sealed class TestSourceIndex
    {
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, TestSourceIndex> Cache =
            new(StringComparer.Ordinal);

        private readonly List<(string Path, string Text, HashSet<string> ClassRuns)> _files = new();

        private TestSourceIndex(string dir)
        {
            var sources = Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                         && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"));
            foreach (var path in sources)
            {
                var text = File.ReadAllText(path);
                _files.Add((path, text, ClassRuns(text)));
            }
        }

        internal static TestSourceIndex For(string dir) => Cache.GetOrAdd(dir, d => new TestSourceIndex(d));

        /// <summary>The first file whose text contains <c>class {className}</c>, or null.</summary>
        internal string? FirstFileContainingClass(string className)
        {
            if (className.Length > 0 && className.All(IsRunChar))
            {
                foreach (var (path, _, runs) in _files)
                {
                    if (runs.Any(run => run.StartsWith(className, StringComparison.Ordinal)))
                        return path;
                }

                return null;
            }

            foreach (var (path, text, _) in _files)
            {
                if (text.Contains($"class {className}"))
                    return path;
            }

            return null;
        }

        private static bool IsRunChar(char c) => char.IsLetterOrDigit(c) || c == '_';

        /// <summary>The identifier run after every occurrence of <c>class </c> (empty when none follows).</summary>
        private static HashSet<string> ClassRuns(string text)
        {
            const string marker = "class ";
            var runs = new HashSet<string>(StringComparer.Ordinal);
            for (var at = text.IndexOf(marker, StringComparison.Ordinal);
                 at >= 0;
                 at = text.IndexOf(marker, at + 1, StringComparison.Ordinal))
            {
                var start = at + marker.Length;
                var end = start;
                while (end < text.Length && IsRunChar(text[end]))
                    end++;
                runs.Add(text.Substring(start, end - start));
            }

            return runs;
        }
    }

    /// <summary>
    /// A justification is a claim, not a label: <c>guarded-by:X</c>/<c>refusal-net:X</c> must name
    /// a test class that EXISTS, and a <c>guarded-by</c> test must actually scan the site it is
    /// credited with. For LSP-keyed rows, cited classes are resolved from <c>src/Sharpy.Lsp.Tests</c>
    /// sources in addition to the compiler test assembly.
    /// </summary>
    [Fact]
    public void GuardCitations_ResolveToRealTests_AndGuardedByTestsScanTheirSite()
    {
        var violations = CollectGuardCitationViolations(Roster);

        foreach (var v in violations)
            _output.WriteLine($"VIOLATION: {v}");

        Assert.True(violations.Count == 0,
            $"Unbacked guard citations:\n  {string.Join("\n  ", violations)}");
    }

    /// <summary>
    /// Positive control for the citation check (verify-round finding P1.1): the real roster is
    /// all-green, so nothing above proves a bad citation is REJECTED. A synthetic roster proves
    /// each arm of the existence check by direction:
    /// (a) an LSP-keyed row citing a class that exists in NEITHER test project → exactly one
    ///     violation, from the existence check ("no such test class");
    /// (b) a compiler-keyed row citing a class that exists ONLY in <c>src/Sharpy.Lsp.Tests</c>
    ///     (<c>HoverTests</c>) → violation — LSP sources are consulted only for LSP-keyed rows;
    /// (c) an LSP-keyed row citing that same LSP-only class → no violation.
    /// The messages are asserted verbatim so that skipping the existence check (which would
    /// route (a) to the weaker "test source not found" arm) reads as red, not as a relabeling.
    /// </summary>
    [Fact]
    public void GuardCitations_SyntheticRoster_RejectsUnknownAndCrossProjectClasses()
    {
        const string lspOnlyClass = "HoverTests";
        const string unknownClass = "NoSuchTestClassAnywhere";
        const string lspRowUnknown = "Sharpy.Lsp/Handlers/Synthetic.cs::Synthetic.CitesUnknown";
        const string compilerRowLspClass = "Semantic/Synthetic.cs::Synthetic.CitesLspOnlyClass";
        const string lspRowLspClass = "Sharpy.Lsp/Handlers/Synthetic.cs::Synthetic.CitesLspOnlyClass";

        // Preconditions on the fixtures themselves: the LSP-only class really is LSP-only, and
        // the unknown class really is unknown to both projects.
        var repoRoot = DispatchSiteScan.FindRepoRoot();
        var lspHoverSource = Path.Combine(repoRoot, "src", "Sharpy.Lsp.Tests", "HoverTests.cs");
        Assert.True(File.Exists(lspHoverSource), $"fixture precondition: {lspHoverSource} must exist");
        Assert.Contains($"class {lspOnlyClass}", File.ReadAllText(lspHoverSource));
        Assert.DoesNotContain(typeof(DispatchSiteInventoryTests).Assembly.GetTypes(),
            t => t.Name == lspOnlyClass);
        Assert.DoesNotContain(typeof(DispatchSiteInventoryTests).Assembly.GetTypes(),
            t => t.Name == unknownClass);

        var synthetic = new Dictionary<string, string>
        {
            [lspRowUnknown] = $"guarded-by:{unknownClass}",
            [compilerRowLspClass] = $"refusal-net:{lspOnlyClass}",
            [lspRowLspClass] = $"refusal-net:{lspOnlyClass}",
        };

        var violations = CollectGuardCitationViolations(synthetic);
        foreach (var v in violations)
            _output.WriteLine($"SYNTHETIC VIOLATION: {v}");

        var unknownViolations = violations.Where(v => v.StartsWith(lspRowUnknown, StringComparison.Ordinal)).ToList();
        Assert.True(unknownViolations.Count == 1,
            $"(a) expected exactly one violation for {lspRowUnknown}, got {unknownViolations.Count}");
        Assert.Contains($"'{unknownClass}'", unknownViolations[0]);
        Assert.Contains("no such test class in any test assembly", unknownViolations[0]);

        var crossProjectViolations = violations.Where(v => v.StartsWith(compilerRowLspClass, StringComparison.Ordinal)).ToList();
        Assert.True(crossProjectViolations.Count == 1,
            $"(b) expected exactly one violation for {compilerRowLspClass} (LSP sources are consulted only for LSP-keyed rows), got {crossProjectViolations.Count}");
        Assert.Contains($"'{lspOnlyClass}'", crossProjectViolations[0]);
        Assert.Contains("no such test class in any test assembly", crossProjectViolations[0]);

        Assert.DoesNotContain(violations, v => v.StartsWith(lspRowLspClass, StringComparison.Ordinal));
        Assert.Equal(2, violations.Count);
    }

    /// <summary>
    /// A sharded test group is citable (#2179): <c>FileBasedIntegrationTests</c> is no longer a
    /// class but the namespace of its <c>Shard0..7</c> classes, and a refusal-net row citing it
    /// resolves. The rule is not "any namespace word": <c>Transforms</c>
    /// (<c>Properties.Metamorphic.Transforms</c>) is a namespace of helpers with no test class, and
    /// <c>Integration</c> holds many unrelated test classes with no shared base — rows citing either
    /// are refused as unknown classes. <c>LetEmissionInvarianceTests</c> (shards + a non-shard
    /// <c>Controls</c> class) is refused too, recording the strict choice. A guarded-by row citing a
    /// group is refused by name: a group has no one source that scans the site.
    /// </summary>
    [Fact]
    public void GuardCitations_SyntheticRoster_ResolvesAShardedTestGroup_ButNotABroadOrHelperNamespace()
    {
        const string group = "FileBasedIntegrationTests";
        const string helperNamespace = "Transforms";
        const string broadNamespace = "Integration";
        const string mixedNamespace = "LetEmissionInvarianceTests";
        const string refusalRowGroup = "CodeGen/Synthetic.cs::Synthetic.CitesTestGroup";
        const string refusalRowHelpers = "CodeGen/Synthetic.cs::Synthetic.CitesHelperNamespace";
        const string guardedRowGroup = "CodeGen/Synthetic.cs::Synthetic.GuardedByTestGroup";
        const string refusalRowBroad = "CodeGen/Synthetic.cs::Synthetic.CitesBroadNamespace";
        const string refusalRowMixed = "CodeGen/Synthetic.cs::Synthetic.CitesMixedNamespace";

        // Preconditions: the group is a namespace of test classes and NOT a type name; the helper
        // namespace exists, holds types, none of them a test class, and is not a type name either.
        var types = typeof(DispatchSiteInventoryTests).Assembly.GetTypes();
        Assert.DoesNotContain(types, t => t.Name == group);
        Assert.Contains(types, t => t.Namespace?.EndsWith("." + group, StringComparison.Ordinal) == true
            && t.GetMethods().Any(m => m.IsDefined(typeof(FactAttribute), inherit: true)));
        var helpers = types.Where(t => t.Namespace?.EndsWith("." + helperNamespace, StringComparison.Ordinal) == true).ToList();
        Assert.NotEmpty(helpers);
        Assert.DoesNotContain(helpers, t => t.GetMethods().Any(m => m.IsDefined(typeof(FactAttribute), inherit: true)));
        Assert.DoesNotContain(types, t => t.Name == helperNamespace);
        static bool IsTestClass(Type t) => t is { IsClass: true, IsAbstract: false }
            && t.GetMethods().Any(m => m.IsDefined(typeof(FactAttribute), inherit: true));
        Assert.True(types.Count(t => t.Namespace == "Sharpy.Compiler.Tests." + broadNamespace && IsTestClass(t)) > 1,
            "fixture precondition: Integration holds several test classes");
        Assert.DoesNotContain(types, t => t.Name == broadNamespace || t.Name == mixedNamespace);
        Assert.Contains(types, t => t.Namespace?.EndsWith("." + mixedNamespace, StringComparison.Ordinal) == true && IsTestClass(t));

        var synthetic = new Dictionary<string, string>
        {
            [refusalRowGroup] = $"refusal-net:{group}",
            [refusalRowHelpers] = $"refusal-net:{helperNamespace}",
            [guardedRowGroup] = $"guarded-by:{group}",
            [refusalRowBroad] = $"refusal-net:{broadNamespace}",
            [refusalRowMixed] = $"refusal-net:{mixedNamespace}",
        };

        var violations = CollectGuardCitationViolations(synthetic);
        foreach (var v in violations)
            _output.WriteLine($"SYNTHETIC VIOLATION: {v}");

        Assert.DoesNotContain(violations, v => v.StartsWith(refusalRowGroup, StringComparison.Ordinal));
        var helperViolation = Assert.Single(violations, v => v.StartsWith(refusalRowHelpers, StringComparison.Ordinal));
        Assert.Contains("no such test class in any test assembly", helperViolation);
        var guardedViolation = Assert.Single(violations, v => v.StartsWith(guardedRowGroup, StringComparison.Ordinal));
        Assert.Contains("a sharded test group, which backs only a refusal-net row", guardedViolation);
        foreach (var refused in new[] { refusalRowBroad, refusalRowMixed })
        {
            var violation = Assert.Single(violations, v => v.StartsWith(refused, StringComparison.Ordinal));
            Assert.Contains("no such test class in any test assembly", violation);
        }

        Assert.Equal(4, violations.Count);
    }

    /// <summary>
    /// The last namespace segment of every namespace that has the SHARD shape: it holds ≥1 concrete
    /// test class (a non-abstract class with a <c>[Fact]</c>/<c>[Theory]</c> method, inherited ones
    /// included) and every concrete test class in it derives from one abstract base declared in that
    /// same namespace. A test corpus sharded into K classes keeps its old class name as that namespace
    /// (#2179: <c>Integration.FileBasedIntegrationTests</c> = <c>CompilerFixtureShard</c> +
    /// <c>Shard0..7</c>), so citing the name still denotes one set of tests. A namespace of unrelated
    /// test classes (<c>Integration</c>, <c>Semantic</c>) is not a group: citing it would be a vague claim.
    /// </summary>
    /// <remarks>
    /// Deliberately strict: a namespace with ANY test class outside the shared base is not a group.
    /// <c>Conformance.LetEmissionInvarianceTests</c> fails it — its <c>Controls</c> class (the census
    /// and controls, which run once) does not derive from <c>LetTwinShard</c> — and nothing cites that
    /// name today. Relax to "at most one non-shard controls class" only when a row needs it.
    /// </remarks>
    private static HashSet<string> TestGroupNames(IEnumerable<Type> types)
        => types
            .Where(t => t is { IsClass: true, IsAbstract: false, Namespace: not null }
                && t.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
                    .Any(m => m.IsDefined(typeof(FactAttribute), inherit: true)))
            .GroupBy(t => t.Namespace!, StringComparer.Ordinal)
            .Where(g => SharesAnAbstractBaseDeclaredIn(g.Key, g.ToList()))
            .Select(g => g.Key[(g.Key.LastIndexOf('.') + 1)..])
            .ToHashSet(StringComparer.Ordinal);

    private static bool SharesAnAbstractBaseDeclaredIn(string ns, List<Type> testClasses)
    {
        for (var candidate = testClasses[0].BaseType; candidate != null; candidate = candidate.BaseType)
        {
            if (candidate.IsAbstract && candidate.Namespace == ns
                && testClasses.All(t => candidate.IsAssignableFrom(t)))
                return true;
        }

        return false;
    }

    /// <summary>
    /// The citation validator's body, parameterized on the roster so the real roster and a
    /// synthetic one go through the same predicate. Returns the violation list (empty = clean).
    /// </summary>
    private static List<string> CollectGuardCitationViolations(IReadOnlyDictionary<string, string> roster)
    {
        var repoRoot = DispatchSiteScan.FindRepoRoot();
        var lspTestsDir = Path.Combine(repoRoot, "src", "Sharpy.Lsp.Tests");
        var testTypes = typeof(DispatchSiteInventoryTests).Assembly.GetTypes();
        var testAssemblyTypes = testTypes
            .Select(t => t.Name)
            .ToHashSet();
        var testGroups = TestGroupNames(testTypes);

        bool ClassExistsInAnyTestProject(string className, string siteKey)
        {
            if (testAssemblyTypes.Contains(className))
                return true;

            // For LSP rows, also search LSP test assembly via source scan (read once, #2176)
            if (siteKey.StartsWith("Sharpy.Lsp/") && Directory.Exists(lspTestsDir))
            {
                return TestSourceIndex.For(lspTestsDir).FirstFileContainingClass(className) != null;
            }

            return false;
        }

        var violations = new List<string>();
        foreach (var (site, justification) in roster)
        {
            var parts = justification.Split(':', 2);
            if (parts[0] is not ("guarded-by" or "refusal-net"))
                continue;
            var cited = parts[1];

            var isClass = ClassExistsInAnyTestProject(cited, site);
            if (!isClass && !testGroups.Contains(cited))
            {
                violations.Add($"{site} cites '{cited}' — no such test class in any test assembly");
                continue;
            }

            if (!isClass && parts[0] == "guarded-by")
            {
                violations.Add($"{site} cites '{cited}' — a sharded test group, which backs only a "
                    + "refusal-net row: a guarded-by claim must cite the one test class whose source scans the site");
                continue;
            }

            if (parts[0] == "guarded-by")
            {
                var sourcePath = FindTestSourceFile(cited, site);
                if (sourcePath == null)
                {
                    violations.Add($"{site} cites '{cited}' — test source not found");
                    continue;
                }
                var testSource = File.ReadAllText(sourcePath);
                var pathPart = site.Split("::")[0];
                var fileName = Path.GetFileName(pathPart);
                var methodName = site.Split("::")[1].Split('.')[^1];
                if (!testSource.Contains(fileName) || !testSource.Contains($"\"{methodName}\""))
                {
                    violations.Add($"{site} cites '{cited}' — that test's source does not scan "
                        + $"{fileName} :: \"{methodName}\" (unbacked guarded-by claim)");
                }
            }
        }

        return violations;
    }

    // ══════════════════════════════════════════════════════════════════════
    // The callee resolver's census (plan-777361 D5, A4, M4)
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>The overload lookups a bare callee used to be resolved by, one name each.</summary>
    private static readonly string[] BareCalleeLookupNames = { "LookupFunctionOverloads", "GetFunction", "GetFunctionOverloads" };

    private const string CalleeResolverFile = "TypeChecker.CalleeResolution.cs";

    /// <summary>
    /// Every direct overload lookup left in the TypeChecker (each file declaring <c>partial class
    /// TypeChecker</c>), keyed "file::method" with its count: the resolver's own, and the remainder
    /// that is no bare-callee resolution, each with its reason. Measured @ 0125fb930: 33 sites in
    /// <c>TypeChecker*.cs</c> plus 1 in <c>GenericReferenceResolver.cs</c> (a TypeChecker partial
    /// the plan's count left out); 21 went behind the resolver, 2 were a dead helper's
    /// (<c>NameDenotesMultipleDeclarations</c>, deleted), 11 remain.
    /// </summary>
    private static readonly Dictionary<string, (int Count, string Reason)> BareCalleeLookupRoster = new()
    {
        [$"{CalleeResolverFile}::BareCalleeOf"] = (1, "the resolver: the builtin registry's set, for a name that denotes the builtin"),
        [$"{CalleeResolverFile}::OverloadListOf"] = (1, "the resolver: the overload list the bound user function belongs to"),
        ["TypeChecker.ClassScopeRule.cs::IsBoundOutsideTheTypeBody"] = (1, "a class-body READ's fact (N2's outer binding), not a callee; D3's seam (T4)"),
        ["TypeChecker.Definitions.cs::LookupFunctionSymbol"] = (1, "a declaration site: the symbol a def declared, not a call of it"),
        ["TypeChecker.Expressions.Access.Calls.Overloads.cs::ConstructorReferenceFamilyOf"] = (2, "a resolved builtin TYPE's conversion family, keyed on the TypeSymbol the reference bound"),
        ["TypeChecker.Expressions.Access.Calls.Overloads.cs::ConversionSignatureSatisfies"] = (1, "an already classified constructor reference's conversions (registry by design)"),
        ["TypeChecker.Expressions.Access.Calls.Overloads.cs::ConstructorReferenceShapes"] = (1, "the same reference's conversions, for a diagnostic's candidate list"),
        ["TypeChecker.Expressions.Access.Calls.cs::TryResolveBuiltinsQualifiedType"] = (1, "a qualified `builtins.X`: the registry by design, immune to shadowing (#1322)"),
        ["TypeChecker.Expressions.Access.Calls.cs::CheckBuiltinsQualifiedCall"] = (1, "a qualified `builtins.X(...)` call: the registry by design (#1322)"),
        ["TypeChecker.Expressions.Access.cs::CheckMemberAccessCore"] = (1, "a qualified `builtins.X` member in callee position (#1667)"),
        ["TypeChecker.Expressions.cs::SynthesizePrimitiveFunctionType"] = (1, "a resolved builtin TYPE's conversions, keyed on the TypeSymbol"),
        ["TypeChecker.Expressions.cs::TryRefuseLoadTimeReadOfRedeclaredBuiltin"] = (2, "a module-level READ's facts (N2 at load, D6): whether the name is also a builtin, and where the module's declarations of a def stand; not a callee (T6)"),
        ["TypeChecker.Utilities.cs::LookupBySpelling"] = (1, "the bare read's own spelling rule (the builtin behind an escape-declared shadow): the walk the resolver calls"),
    };

    /// <summary>
    /// D5's census: a bare callee resolves through ONE resolver, so the direct overload lookups left
    /// in the TypeChecker are the resolver's own and the rostered remainder, exactly. A site sent back
    /// to <c>LookupFunctionOverloads</c> or to the registry is an unrostered key (or a count above its
    /// row); a remainder that goes behind the resolver is a phantom row.
    /// </summary>
    [Fact]
    public void BareCalleeLookups_AreTheResolversOwnOrARosteredRemainder()
    {
        var semanticDir = Path.Combine(DispatchSiteScan.FindRepoRoot(), "src", "Sharpy.Compiler", "Semantic");
        Assert.True(Directory.Exists(semanticDir), $"the semantic source directory must be locatable ({semanticDir})");

        var found = new Dictionary<string, int>(StringComparer.Ordinal);
        int partialFiles = 0;
        foreach (var file in Directory.GetFiles(semanticDir, "*.cs", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
        {
            var root = CSharpSyntaxTree.ParseText(File.ReadAllText(file)).GetRoot();
            var checker = root.DescendantNodes().OfType<ClassDeclarationSyntax>()
                .Where(c => c.Identifier.ValueText == "TypeChecker").ToList();
            if (checker.Count == 0)
                continue;
            partialFiles++;

            foreach (var invocation in checker.SelectMany(c => c.DescendantNodes().OfType<InvocationExpressionSyntax>()))
            {
                if (invocation.Expression is not MemberAccessExpressionSyntax member
                    || !BareCalleeLookupNames.Contains(member.Name.Identifier.ValueText, StringComparer.Ordinal))
                {
                    continue;
                }

                var method = invocation.Ancestors().OfType<MemberDeclarationSyntax>().FirstOrDefault() switch
                {
                    MethodDeclarationSyntax m => m.Identifier.ValueText,
                    PropertyDeclarationSyntax p => p.Identifier.ValueText,
                    ConstructorDeclarationSyntax => ".ctor",
                    var other => other?.Kind().ToString() ?? "?",
                };
                var key = $"{Path.GetFileName(file)}::{method}";
                found[key] = found.GetValueOrDefault(key) + 1;
            }
        }

        Assert.True(partialFiles > 10, $"the scan is vacuous: it found {partialFiles} TypeChecker partial files");
        Assert.True(found.ContainsKey($"{CalleeResolverFile}::BareCalleeOf"), "the scan is vacuous: it does not see the resolver's own lookup");

        var violations = new List<string>();
        foreach (var (key, count) in found.OrderBy(e => e.Key, StringComparer.Ordinal))
        {
            _output.WriteLine($"{key} x{count}");
            if (!BareCalleeLookupRoster.TryGetValue(key, out var row))
                violations.Add($"UNROSTERED: {key} x{count} — a bare callee goes through ResolveBareCallee (D5); a lookup that is no bare-callee resolution needs a row with its reason");
            else if (row.Count != count)
                violations.Add($"COUNT: {key} x{count}, rostered x{row.Count}");
        }

        foreach (var key in BareCalleeLookupRoster.Keys.Where(k => !found.ContainsKey(k)).OrderBy(k => k, StringComparer.Ordinal))
            violations.Add($"PHANTOM: {key} — the site is gone; drain the row");

        _output.WriteLine($"Census: {found.Values.Sum()} lookups in {found.Count} methods across {partialFiles} TypeChecker partial files");
        Assert.True(violations.Count == 0, "The bare-callee lookup census differs from its roster:\n  " + string.Join("\n  ", violations));
    }
}
