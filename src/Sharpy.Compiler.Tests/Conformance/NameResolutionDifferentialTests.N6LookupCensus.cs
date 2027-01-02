using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sharpy.Compiler.Tests.Infrastructure;
using Xunit;

namespace Sharpy.Compiler.Tests.Conformance;

/// <summary>
/// P79b stage 0, the consumer axis's source (verify pass 1, F1 and M2; the owner's F1 answer, #2424 comment 7424075320: "Close all six"): every site of the
/// compiler that resolves a name by its spelling. Two kinds, one scan: a call of a <c>Lookup…</c> / <c>ResolveName</c> method of the symbol table, a scope,
/// the code-gen context or the services' symbol lookup (the positive filter is the bound method's containing type), and a name-keyed flow fact: a call of a
/// <see cref="Semantic.TypeNarrowingContext"/> method keyed by a string (qualified, conditional or unqualified), of the checker's <c>HasRemoveNoneFact</c>, and
/// every read of an AST node's string-typed property in <c>Analysis/ControlFlow/</c> (definite assignment, must-assign and the narrower key their sets by a
/// node's <c>Name</c>, a walrus's <c>Target</c>, …; plain or conditional access). A candidate whose symbol does not bind is reported unresolved, never
/// dropped (the review's Codex 1). Each site is mapped to the
/// <see cref="N6Consumer"/> whose cells reach it, or is out with the reason no declared name reaches it. A site the compiler gains is red until it has a row.
/// </summary>
public partial class NameResolutionDifferentialTests
{
    private const string SyntheticLookupFile = "SyntheticLookups.cs";

    private static readonly HashSet<string> LookupReceiverTypes = new(StringComparer.Ordinal)
    {
        "Sharpy.Compiler.Semantic.SymbolTable",
        "Sharpy.Compiler.Semantic.Scope",
        "Sharpy.Compiler.Semantic.IGlobalSymbolTable",
        "Sharpy.Compiler.CodeGen.CodeGenContext",
        "Sharpy.Compiler.Services.ISymbolLookup",
        "Sharpy.Compiler.Services.SymbolLookupAdapter",
        "Sharpy.Compiler.Services.CompilerServices",
    };

    private const string NarrowingContextType = "Sharpy.Compiler.Semantic.TypeNarrowingContext";

    private const string AstNamespace = "Sharpy.Compiler.Parser.Ast";

    private sealed record LookupSite(string Key, int Line, string Kind);

    private sealed record LookupScan(IReadOnlyList<LookupSite> Sites, IReadOnlyList<string> Unresolved);

    private static readonly Lazy<LookupScan> CompilerLookups = new(() =>
    {
        var csproj = Path.Combine(CompilerSourceDir(), "Sharpy.Compiler.csproj");
        var trees = CompilerSourceFiles().Select(f => ParseCSharp(File.ReadAllText(f), f)).ToList();
        trees.Add(ParseCSharp(DispatchSiteScan.BuildGlobalUsingsSource(csproj), "GlobalUsings.synthesized.cs"));
        var references = DispatchSiteScan.BuildReferences(DispatchSiteScan.ReadAliasMap(csproj), DispatchSiteScan.GetAssemblyName(csproj));
        return ScanLookups(trees, references);
    });

    /// <summary>A by-spelling method's name: <c>Lookup…</c>, <c>ResolveName</c>, and the symbol table's one name walk <c>Resolve(string)</c> (verify pass 2's
    /// W1; the receiver filter keeps only the lookup types', so a resolver of modules or CLR members is not a site).</summary>
    private static bool IsLookupName(string name) => name.StartsWith("Lookup", StringComparison.Ordinal) || name is "ResolveName" or "Resolve";

    /// <summary>The one classifier the compiler census and the synthetic control both run through: candidates by spelling, kept by the bound symbol.</summary>
    private static LookupScan ScanLookups(IReadOnlyList<SyntaxTree> trees, IEnumerable<MetadataReference> references)
    {
        var compilation = CSharpCompilation.Create("LookupSiteScan", trees, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary).WithNullableContextOptions(NullableContextOptions.Enable));
        var sites = new List<LookupSite>();
        var unresolved = new List<string>();
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);

        void Add(SyntaxNode at, string file, string text, string kind)
        {
            var baseKey = $"{file}:{EnclosingMethod(at)}({text})";
            var ordinal = seen[baseKey] = seen.GetValueOrDefault(baseKey) + 1;
            sites.Add(new LookupSite(ordinal == 1 ? baseKey : $"{baseKey}#{ordinal}", at.GetLocation().GetLineSpan().StartLinePosition.Line + 1, kind));
        }

        // The spellings a candidate is read by: every string-typed property of an AST type (a flow key's), every string-keyed method of the narrowing context.
        var astStringProperties = TypesIn(compilation.GlobalNamespace, AstNamespace)
            .SelectMany(t => t.GetMembers().OfType<IPropertySymbol>()).Where(p => p.Type.SpecialType == SpecialType.System_String)
            .Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        var narrowingMethods = compilation.GetTypeByMetadataName(NarrowingContextType)?.GetMembers().OfType<IMethodSymbol>()
            .Where(m => m.Parameters.FirstOrDefault()?.Type.SpecialType == SpecialType.System_String).Select(m => m.Name).ToHashSet(StringComparer.Ordinal)
            ?? new HashSet<string>(StringComparer.Ordinal);

        foreach (var tree in trees)
        {
            var file = Path.GetFileName(tree.FilePath);
            if (file == "GlobalUsings.synthesized.cs")
                continue;
            bool controlFlow = tree.FilePath.Replace('\\', '/').Contains("/Analysis/ControlFlow/", StringComparison.Ordinal) || file == SyntheticLookupFile;
            var root = tree.GetCompilationUnitRoot();
            var names = root.DescendantNodes().OfType<SimpleNameSyntax>()
                .Where(n => IsLookupName(n.Identifier.ValueText) || n.Identifier.ValueText == "HasRemoveNoneFact")
                .ToList();
            var flowKeys = controlFlow
                ? root.DescendantNodes().OfType<SimpleNameSyntax>().Where(n => astStringProperties.Contains(n.Identifier.ValueText) && IsAccessedMember(n)).ToList()
                : new List<SimpleNameSyntax>();
            var narrowingCalls = root.DescendantNodes().OfType<SimpleNameSyntax>()
                .Where(n => narrowingMethods.Contains(n.Identifier.ValueText) && !IsLookupName(n.Identifier.ValueText) && (IsAccessedMember(n) || InvocationOf(n) != null))
                .ToList();
            if (names.Count == 0 && flowKeys.Count == 0 && narrowingCalls.Count == 0)
                continue;
            var model = compilation.GetSemanticModel(tree);

            foreach (var name in flowKeys)
            {
                // A name-keyed flow fact: an AST node's spelling read in the control-flow analyses.
                var info = model.GetSymbolInfo(name);
                var symbol = info.Symbol ?? info.CandidateSymbols.FirstOrDefault();
                var access = name.Parent is MemberBindingExpressionSyntax binding ? binding.Parent!.ToString() : name.Parent!.ToString();
                if (symbol == null)
                    unresolved.Add($"{file}:{name.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: {access}");
                else if (symbol is IPropertySymbol { Type.SpecialType: SpecialType.System_String } property
                         && property.ContainingType.ContainingNamespace.ToDisplayString() == AstNamespace)
                    Add(name, file, access, "flow-key");
            }

            foreach (var name in names)
            {
                var info = model.GetSymbolInfo(name);
                var symbol = info.Symbol ?? info.CandidateSymbols.FirstOrDefault();
                var invocation = InvocationOf(name);
                if (symbol == null)
                {
                    if (invocation != null)
                        unresolved.Add($"{file}:{name.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: {invocation}");
                    continue;
                }
                if (symbol is not IMethodSymbol method)
                    continue;
                if (name.Identifier.ValueText == "HasRemoveNoneFact")
                {
                    if (method.ContainingType.Name == "TypeChecker")
                        Add(name, file, ArgumentText(invocation), "flow-key");
                    continue;
                }
                if (LookupReceiverTypes.Contains(method.ContainingType.ToDisplayString()))
                    Add(name, file, ArgumentText(invocation), "lookup");
            }

            foreach (var name in narrowingCalls)
            {
                var info = model.GetSymbolInfo(name);
                var symbol = info.Symbol ?? info.CandidateSymbols.FirstOrDefault();
                if (symbol == null)
                    unresolved.Add($"{file}:{name.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: {InvocationOf(name)}");
                else if (symbol is IMethodSymbol method
                         && method.ContainingType.ToDisplayString() == NarrowingContextType
                         && method.Parameters.FirstOrDefault()?.Type.SpecialType == SpecialType.System_String)
                    Add(name, file, $"{name.Identifier.ValueText}: {ArgumentText(InvocationOf(name))}", "flow-key");
            }
        }
        return new LookupScan(sites, unresolved);
    }

    /// <summary>A member read by plain (<c>a.N</c>) or conditional (<c>a?.N</c>) access.</summary>
    private static bool IsAccessedMember(SimpleNameSyntax n) =>
        n.Parent is MemberAccessExpressionSyntax m && m.Name == n || n.Parent is MemberBindingExpressionSyntax b && b.Name == n;

    private static IEnumerable<INamedTypeSymbol> TypesIn(INamespaceSymbol root, string ns)
    {
        var target = ns.Split('.').Aggregate((INamespaceSymbol?)root, (n, part) => n?.GetNamespaceMembers().FirstOrDefault(m => m.Name == part));
        return target?.GetTypeMembers() ?? Enumerable.Empty<INamedTypeSymbol>();
    }

    /// <summary>Why a by-spelling site is no consumer of a declared name: each names the population the site resolves, which a <c>global</c> /
    /// <c>nonlocal</c> declaration never names, or the place a declared name's own cells already reach it.</summary>
    internal enum LookupOut
    {
        /// <summary>The lookup API itself (the symbol table, a scope, the services' adapters): every consumer reaches it through a site of its own.</summary>
        Impl,

        /// <summary>A declaration's own name (name resolution, code-gen info, project phases, a declaration's emitter): the binding, not a use of it.</summary>
        Decl,

        /// <summary>A type position or a type's name: a declaration names no type (axis 13 refuses <c>global</c> over a type kind's store).</summary>
        Type,

        /// <summary>A decorator or bracket attribute's name.</summary>
        Decorator,

        /// <summary>A module or a module-qualified path: a declaration names a binding, never a module.</summary>
        Module,

        /// <summary>A fixed spelling: <c>self</c>, <c>Ok</c> / <c>Err</c> / <c>Some</c>, <c>ExceptionGroup</c>, a tagged union's case.</summary>
        Fixed,

        /// <summary>A constant's own resolution — a qualified constant, a constant's eligibility or position — where a declaration over a constant is
        /// refused at the declaration (SPY0225, measured @ 25462ae26). A BARE name's fold is a read (<c>FoldedConstOf</c>, through <c>LookupBySpelling</c>):
        /// a nearer <c>const x</c> is not the declared binding, so it was never this reason's (verify-implementation @ 16c454704).</summary>
        Const,

        /// <summary>An event's owner: #2400's class.</summary>
        Event,

        /// <summary>An inline <c>out v: T</c> declaration: axis 14's N6-inline-out (the owner's O2 ruling).</summary>
        InlineOut,

        /// <summary>A construct target or unpacking target that binds a name: axis 12's N6DeclaredTargets.</summary>
        DeclaredBinder,

        /// <summary>The declaration's own producer (<c>TypeChecker.N6Declarations.cs</c>): the fact every consumer reads.</summary>
        Declaration,

        /// <summary>Runs only when the spelling binds nothing on the scope chain (the class-body crossing's steer); a declaration names an existing binding
        /// (R-RK), so a declared spelling always binds.</summary>
        Unbound,

        /// <summary>A type body's own read position (an initializer, a default): no function hosts it, so no <c>global</c> / <c>nonlocal</c> governs a name
        /// there (R-SY's hosts).</summary>
        TypeBody,

        /// <summary>A member's name read through its receiver (<c>self.f = …</c>): a declaration names a bare binding, never an attribute.</summary>
        Attribute,
    }

    /// <summary>The census's rows: a file, a <c>file:Method</c> or a full site key, the most specific matching row wins, with the count of sites it holds
    /// (a literal, measured @ 25462ae26). Each is a consumer of <see cref="N6Consumer"/> or out with its <see cref="LookupOut"/>.</summary>
    internal static readonly IReadOnlyDictionary<string, (int Sites, object Image)> N6LookupSites = new Dictionary<string, (int, object)>(StringComparer.Ordinal)
    {
        ["AccessValidator.cs"] = (3, LookupOut.Module),
        ["CodeGenContext.cs"] = (1, LookupOut.Impl),
        ["CodeGenInfoComputer.cs"] = (15, LookupOut.Decl),
        ["CompilerServices.cs"] = (1, LookupOut.Impl),
        ["ConstEligibility.cs"] = (2, LookupOut.Const),
        ["ConstantPositionValidator.cs:ResolveConstSymbol"] = (1, LookupOut.Const),
        ["ConstantPositionValidator.cs:ValidateBracketAttributeArguments"] = (1, LookupOut.Decorator),
        ["ControlFlowGraphBuilder.cs:BuildMatch"] = (1, N6Consumer.Narrowing),
        ["ControlFlowGraphBuilder.cs:BuildTry"] = (3, N6Consumer.Narrowing),
        ["ControlFlowGraphBuilder.cs:CollectWithBindingKeys"] = (1, N6Consumer.Narrowing),
        ["DecoratorValidator.BracketAttributes.cs"] = (3, LookupOut.Decorator),
        ["DecoratorValidator.Tests.cs"] = (1, LookupOut.Decorator),
        ["DecoratorValidator.cs"] = (1, LookupOut.Decorator),
        ["DefiniteFieldAssignmentAnalysis.cs:IsSelfFieldAssignment"] = (1, LookupOut.Attribute),
        ["DunderSignatureValidator.cs"] = (1, LookupOut.Decl),
        ["FunctoolsPartialHelper.cs"] = (1, LookupOut.Module),
        ["GenericInstantiationWalker.cs"] = (1, LookupOut.Type),
        ["GenericReferenceResolver.cs"] = (3, LookupOut.Type),
        ["GenericTypeInferenceService.cs"] = (1, LookupOut.Type),
        ["ImportResolver.Symbols.cs"] = (5, LookupOut.Decl),
        ["InheritanceResolver.cs"] = (2, LookupOut.Type),
        ["InitializerCycleValidator.cs"] = (2, LookupOut.Decl),
        // plan-892fe0: which introduction of a spelling a use means, asked before the checker has a symbol; a narrowing's key and nothing else.
        ["IntroducedNames.cs"] = (10, N6Consumer.Narrowing),
        ["NameResolver.Declarations.cs"] = (3, LookupOut.Decl),
        ["NameResolver.Members.cs"] = (5, LookupOut.Decl),
        ["NameResolver.cs"] = (3, LookupOut.Decl),
        ["NarrowingFlowAnalysis.cs:DescribeTypeExpression"] = (2, LookupOut.Type),
        ["NarrowingFlowAnalysis.cs:IsAbout"] = (2, N6Consumer.Narrowing),
        ["NarrowingFlowAnalysis.cs:KillExpressionStores"] = (2, N6Consumer.Walrus),
        ["NarrowingFlowAnalysis.cs:KillTarget"] = (1, N6Consumer.Narrowing),
        ["NarrowingFlowAnalysis.cs:Of"] = (1, N6Consumer.Narrowing),
        // The two sides of an `in`: what the container holds of the names that a walrus or an inline `out` in the needle stores to.
        ["NarrowingFlowAnalysis.cs:NamesIn"] = (5, N6Consumer.Walrus),
        ["NarrowingFlowAnalysis.cs:StoredIn"] = (2, N6Consumer.Walrus),
        ["NarrowingFlowAnalysis.cs:StoresIn"] = (1, N6Consumer.Walrus),
        ["NestedTypeIndex.cs"] = (2, LookupOut.Type),
        ["ProjectCompiler.Generators.cs"] = (1, LookupOut.Decl),
        ["ProjectCompiler.Phases.cs"] = (5, LookupOut.Decl),
        ["PropertyValidator.cs"] = (1, LookupOut.Decl),
        ["ProtocolMembership.cs"] = (4, LookupOut.Type),
        ["RoslynEmitter.ClassMembers.LruCache.cs"] = (2, LookupOut.Decl),
        ["RoslynEmitter.CompilationUnit.cs"] = (3, LookupOut.Module),
        ["RoslynEmitter.Expressions.Access.Calls.cs:IsFunctionReference"] = (1, N6Consumer.Read),
        ["RoslynEmitter.Expressions.Access.cs:BuildModuleAccessExpression"] = (1, LookupOut.Module),
        ["RoslynEmitter.Expressions.Access.cs:GenerateCall(aliasId.Name)"] = (1, LookupOut.Type),
        ["RoslynEmitter.Expressions.Access.cs:GenerateCall(asyncioId.Name)"] = (1, LookupOut.Module),
        ["RoslynEmitter.Expressions.Access.cs:GenerateCall(funcName.Name)"] = (1, N6Consumer.Call),
        ["RoslynEmitter.Expressions.Access.cs:GenerateMemberAccess"] = (1, LookupOut.Type),
        ["RoslynEmitter.Expressions.Access.cs:ResolveModuleFromExpression"] = (1, LookupOut.Module),
        ["RoslynEmitter.Expressions.Access.cs:ResolveNestedTypeFromAccess"] = (2, LookupOut.Type),
        ["RoslynEmitter.Expressions.Access.cs:ResolveUnionFromAccessObject"] = (1, LookupOut.Type),
        ["RoslynEmitter.Expressions.Operators.cs:GeneratePipeCallTarget"] = (1, N6Consumer.PipeCall),
        ["RoslynEmitter.Expressions.Operators.cs:GeneratePipeForward"] = (1, N6Consumer.PipeCall),
        ["RoslynEmitter.Expressions.cs:GenerateIdentifierExpression"] = (1, N6Consumer.Read),
        ["RoslynEmitter.ModuleClass.cs"] = (3, LookupOut.Decl),
        ["RoslynEmitter.Patterns.cs:GenerateMatchPattern"] = (1, LookupOut.Type),
        ["RoslynEmitter.Statements.Assignments.cs:GenerateAssignment"] = (1, N6Consumer.Store),
        ["RoslynEmitter.Statements.Assignments.cs:GenerateGuardedModuleValue"] = (1, LookupOut.Decl),
        ["RoslynEmitter.Statements.Assignments.cs:GenerateModuleLevelField"] = (1, LookupOut.Decl),
        ["RoslynEmitter.Statements.Assignments.cs:GenerateVariableDeclaration"] = (2, LookupOut.Decl),
        ["RoslynEmitter.Statements.Assignments.cs:RuntimeAssignedFlagFor"] = (1, N6Consumer.Store),
        ["RoslynEmitter.Statements.Assignments.cs:StoreAssignsExistingSlot"] = (1, N6Consumer.Store),
        ["RoslynEmitter.Statements.ControlFlow.cs:QualifyExceptionTypeName"] = (1, LookupOut.Type),
        ["RoslynEmitter.Statements.LocalDeclarations.cs:DeclaredTargetSymbol"] = (1, N6Consumer.Store),
        ["RoslynEmitter.StaticValues.cs"] = (1, LookupOut.Decl),
        ["RoslynEmitter.TypeDeclarations.cs"] = (7, LookupOut.Decl),
        ["RoslynEmitter.cs:GetMangledVariableName"] = (1, N6Consumer.Read),
        ["RoslynEmitter.cs:TryGetCSharpNameFromCodeGenInfo"] = (1, N6Consumer.Read),
        ["Scope.cs"] = (3, LookupOut.Impl),
        ["SemanticContext.cs"] = (1, LookupOut.Type),
        ["SymbolLookupAdapter.cs"] = (5, LookupOut.Impl),
        ["SymbolTable.cs"] = (13, LookupOut.Impl),
        // plan-892fe0 D5: definite assignment resolves through the recorded binding; the spelling answers only for a store or a read the checker refused.
        ["TrackedLocals.cs:StoredBy"] = (4, N6Consumer.SiblingRead),
        ["TrackedLocals.cs:TrackIn"] = (2, LookupOut.Decl),
        ["TypeChecker.CalleeResolution.cs:OverloadListOf"] = (1, N6Consumer.Call),
        // plan-4f7aad T2: the callee, a delegate callee, the lambda body's callee and operand and functools.partial's target read the bare-read
        // binding (BareBindingOf): the identifier's recorded symbol, the declared binding under `global` / `nonlocal`. T9: before the read it asks the
        // read's own seam (LookupBySpelling, the escaped identity and a refused declaration included), so it holds no walk of its own.
        ["TypeChecker.CalleeResolution.cs:ResolveBareCallee"] = (1, N6Consumer.Call),
        ["TypeChecker.ClassScopeRule.cs:DescribeCrossedClassMember"] = (1, LookupOut.Type),
        ["TypeChecker.ClassScopeRule.cs:DescribeCrossedClassMember(name)"] = (1, LookupOut.Unbound),
        ["TypeChecker.ClassScopeRule.cs:IsBoundInTypeBody"] = (1, LookupOut.TypeBody),
        ["TypeChecker.ClassScopeRule.cs:IsBoundInsideTheReadPosition"] = (1, LookupOut.TypeBody),
        ["TypeChecker.ClassScopeRule.cs:RecordModuleAccessCrossingClassMember"] = (1, N6Consumer.Read),
        ["TypeChecker.ClassScopeRule.cs:SelfIsInScope"] = (1, LookupOut.Fixed),
        ["TypeChecker.DeclarationOrder.cs"] = (5, LookupOut.Decl),
        ["TypeChecker.Definitions.cs:CheckFunction"] = (1, LookupOut.Decl),
        ["TypeChecker.Definitions.cs:CheckMemberAttributeArguments"] = (1, LookupOut.Decorator),
        ["TypeChecker.Definitions.cs:CheckModuleProperty"] = (1, LookupOut.Decl),
        ["TypeChecker.Definitions.cs:DetectGeneratorAttributes"] = (1, LookupOut.Decorator),
        ["TypeChecker.Definitions.cs:LookupFunctionSymbol"] = (2, LookupOut.Decl),
        ["TypeChecker.Definitions.cs:LookupTypeDefinitionSymbol"] = (1, LookupOut.Decl),
        ["TypeChecker.Definitions.cs:ValidateTypeParameterDefaultReferences"] = (1, LookupOut.Type),
        ["TypeChecker.Expressions.Access.Calls.Overloads.cs:CallSyntaxOnlyFormOf"] = (1, N6Consumer.EscapedIdentity),
        ["TypeChecker.Expressions.Access.Calls.Overloads.cs:IsModuleQualifiedNamePath"] = (1, LookupOut.Module),
        ["TypeChecker.Expressions.Access.Calls.cs:CheckFunctionCallCore"] = (1, LookupOut.Fixed),
        ["TypeChecker.Expressions.Access.Calls.cs:ClassifyBareTypeNameOperand"] = (1, LookupOut.Type),
        ["TypeChecker.Expressions.Access.Calls.cs:GenericQualifierSymbol"] = (1, LookupOut.Type),
        ["TypeChecker.Expressions.Access.Calls.cs:IsSlotTypedConstruction"] = (1, LookupOut.Fixed),
        ["TypeChecker.Expressions.Access.Calls.cs:IsTypeNameExpression"] = (1, LookupOut.Type),
        ["TypeChecker.Expressions.Access.Calls.cs:MarkTypeFactoryArguments"] = (1, LookupOut.Type),
        ["TypeChecker.Expressions.Access.Calls.cs:RecordIterableArgumentMarks"] = (2, N6Consumer.EscapedIdentity),
        ["TypeChecker.Expressions.Access.Calls.cs:TryResolveGenericTypeSymbolFromIndexObject"] = (1, LookupOut.Type),
        ["TypeChecker.Expressions.Access.Calls.cs:TryResolveTypeSymbolFromMemberAccess"] = (1, LookupOut.Type),
        ["TypeChecker.Expressions.Access.cs:CheckIndexAccess"] = (1, N6Consumer.Narrowing),
        ["TypeChecker.Expressions.Access.cs:CheckMemberAccess"] = (1, N6Consumer.Narrowing),
        ["TypeChecker.Expressions.Access.cs:CheckMemberAccessCore"] = (1, LookupOut.Type),
        ["TypeChecker.Expressions.Access.cs:RecordTypeArgumentIdentifierSymbol"] = (1, LookupOut.Type),
        ["TypeChecker.Expressions.Access.cs:TryBuildTupleTypeReference"] = (1, LookupOut.Type),
        ["TypeChecker.Expressions.Access.cs:TryCheckTaggedUnionConstructor"] = (1, LookupOut.Fixed),
        ["TypeChecker.Expressions.Access.cs:TryReadGenericDefinition"] = (1, LookupOut.Type),
        ["TypeChecker.Expressions.Access.cs:TryResolveExpressionAsType"] = (1, LookupOut.Type),
        ["TypeChecker.Expressions.Operators.cs:CheckPipeForward"] = (2, N6Consumer.PipeCall),
        ["TypeChecker.Expressions.Operators.cs:CheckPipeForwardWithFunctionCall"] = (1, N6Consumer.PipeCall),
        // plan-4f7aad T5 (D3, R-TA): the narrowing sites keep their spelling keys (the facts and context entries are symbolic); each is gated by the
        // binding the read or the store resolved (NarrowsBinding: D1's record for `global`, the declaration's own target for `nonlocal`), which reads no
        // name, so no site moved and none was added.
        ["TypeChecker.Expressions.cs:CheckIdentifier"] = (1, N6Consumer.Narrowing),
        ["TypeChecker.Expressions.cs:CheckWalrusExpression"] = (1, N6Consumer.Walrus),
        ["TypeChecker.Expressions.cs:EndNarrowings"] = (1, N6Consumer.Narrowing),
        ["TypeChecker.Expressions.cs:IsNotNone"] = (3, N6Consumer.Narrowing),
        ["TypeChecker.Expressions.cs:ResolveModifiedOperandKind"] = (1, LookupOut.Type),
        ["TypeChecker.Expressions.cs:TryRefuseLoadTimeReadOfRedeclaredBuiltin"] = (3, N6Consumer.EscapedIdentity),
        ["TypeChecker.GenericHost.cs"] = (1, LookupOut.Type),
        // T9: + 1, the import-binding check that keeps 7430743614's refusal to the module's own def, class or struct (IsModulesOwnDefOrType).
        ["TypeChecker.N6Declarations.cs"] = (7, LookupOut.Declaration),
        ["TypeChecker.N6Stores.cs:ClassifyStoreReach"] = (2, N6Consumer.Store),
        ["TypeChecker.N6Stores.cs:InlineOutPredecessor"] = (2, LookupOut.InlineOut),
        // P79b's simplify pass: IsModuleBinding's module lookup is GlobalModuleBinding's (the N6Declarations.cs row), and the function's own
        // declaration, read by ClassifyStoreReach, is read by the store-validation and store-target readers through OwnN6Declaration.
        ["TypeChecker.N6Stores.cs:OwnN6Declaration"] = (1, N6Consumer.Store),
        ["TypeChecker.N6Stores.cs:StoreValidationBinding"] = (1, N6Consumer.Store),
        ["TypeChecker.N6Stores.cs:TryRefuseCrossingStore"] = (1, N6Consumer.Store),
        ["TypeChecker.N6Stores.cs:TryRefuseStore"] = (1, N6Consumer.Store),
        ["TypeChecker.Statements.Patterns.cs:BindRefusedCapture"] = (1, LookupOut.DeclaredBinder),
        ["TypeChecker.Statements.Patterns.cs:CheckMemberAccessPattern"] = (1, LookupOut.Module),
        ["TypeChecker.Statements.Patterns.cs:CheckPattern"] = (2, LookupOut.DeclaredBinder),
        ["TypeChecker.Statements.Patterns.cs:CheckTupleUnpackingElements"] = (1, N6Consumer.Narrowing),
        ["TypeChecker.Statements.Patterns.cs:ClassifyPatternClassTest"] = (1, LookupOut.Type),
        ["TypeChecker.Statements.Patterns.cs:GetTypeSymbolFromSemanticType"] = (1, LookupOut.Type),
        ["TypeChecker.Statements.Unpacking.cs"] = (2, LookupOut.DeclaredBinder),
        ["TypeChecker.Statements.cs:CheckAssignment(targetId.Name, targetId)"] = (1, N6Consumer.Narrowing),
        ["TypeChecker.Statements.cs:ClassifyExceptHandlerType"] = (1, LookupOut.Type),
        ["TypeChecker.Statements.cs:CheckTry"] = (1, LookupOut.Fixed),
        ["TypeChecker.Statements.cs:CheckVariableDeclaration"] = (2, LookupOut.Decl),
        ["TypeChecker.Statements.cs:IsImplementingInterface"] = (1, LookupOut.Type),
        ["TypeChecker.Statements.cs:LookupQualifiedConst"] = (1, LookupOut.Const),
        ["TypeChecker.Statements.cs:ModuleVariableDeclaredBelow"] = (3, N6Consumer.Read),
        ["TypeChecker.Statements.cs:StatementStorePredecessor"] = (2, N6Consumer.Store),
        ["TypeChecker.TypeDenotingReceiver.cs"] = (1, LookupOut.Type),
        ["TypeChecker.Utilities.cs:ClassifyTruthiness"] = (1, LookupOut.Type),
        ["TypeChecker.Utilities.cs:ClassifyTypeTestAnnotation"] = (1, LookupOut.Type),
        ["TypeChecker.Utilities.cs:DenotesBuiltinsModule"] = (1, LookupOut.Module),
        ["TypeChecker.Utilities.cs:LookupBySpelling"] = (1, N6Consumer.Read),
        ["TypeChecker.Utilities.cs:RecordIterationSourceFacts"] = (1, LookupOut.Type),
        ["TypeChecker.Utilities.cs:RegisterScopedTypeAlias"] = (2, LookupOut.Decl),
        ["TypeChecker.Utilities.cs:ResolveEventOwner"] = (1, LookupOut.Event),
        ["TypeChecker.Utilities.cs:ResolveNarrowedOperandType"] = (1, N6Consumer.Narrowing),
        ["TypeChecker.Utilities.cs:SharesItsBindings"] = (1, N6Consumer.Narrowing),
        ["TypeChecker.Utilities.cs:TryGetClrType"] = (1, LookupOut.Type),
        ["TypeChecker.Utilities.cs:TryReportNonVariableRedefinition"] = (2, N6Consumer.Store),
        ["TypeChecker.cs"] = (2, LookupOut.Const),
        ["TypeInferenceService.cs"] = (2, LookupOut.Type),
        ["TypeNarrowingContext.cs"] = (2, LookupOut.Impl),
        ["TypeResolver.cs"] = (10, LookupOut.Type),
        ["TypeSyntaxMapper.cs"] = (3, LookupOut.Type),
        ["VarianceValidator.cs"] = (1, LookupOut.Type),
    };

    /// <summary>The consumers no census site belongs to, each with the site its cells reach instead.</summary>
    internal static readonly IReadOnlyDictionary<N6Consumer, string> N6ConsumersWithNoSite = new Dictionary<N6Consumer, string>
    {
        [N6Consumer.LambdaBodyCall] = "InferParamTypesFromCall, before the read, asks the read's seam (LookupBySpelling, plan-4f7aad T2 / T9): Read's site",
        [N6Consumer.LambdaBodyOperand] = "TryResolveExpressionType, before the read, asks the read's seam (LookupBySpelling, plan-4f7aad T2 / T9): Read's site",
        [N6Consumer.PartialCall] = "CheckFunctoolsPartialCall reads the bare-read binding (BareBindingOf, plan-4f7aad T2): Call's site",
        [N6Consumer.Augmented] = "its in-parameter and const checks read the store-validation binding (StoreValidationBinding, plan-4f7aad T3): Store's site",
        [N6Consumer.Coalesce] = "its slot and const check read the store-validation binding (StoreValidationBinding, plan-4f7aad T3): Store's site",
        [N6Consumer.ArgumentAfterStore] = "reads the rebinding symbol the declared store records (TypeChecker.Statements.cs's store-target identifier): Store's sites",
        [N6Consumer.RefArgument] = "a `ref` argument's name is an identifier read (LookupBySpelling, GenerateIdentifierExpression): Read's sites",
        [N6Consumer.Steer] = "SPY0621's text is chosen at the refusal from the scope chain the declaration producer walks: Declaration's site",
        [N6Consumer.LspReferences] = "Sharpy.Lsp, outside the compiler assembly the census scans",
    };

    /// <summary>The census row a site key falls in: the full key, then its <c>file:Method</c>, then its file.</summary>
    private static string? N6LookupRowOf(string siteKey, IReadOnlyDictionary<string, (int Sites, object Image)> rows)
    {
        var noOrdinal = System.Text.RegularExpressions.Regex.Replace(siteKey, @"#\d+$", "");
        if (rows.ContainsKey(noOrdinal))
            return noOrdinal;
        int paren = noOrdinal.IndexOf('(');
        var method = paren < 0 ? noOrdinal : noOrdinal[..paren];
        if (rows.ContainsKey(method))
            return method;
        var file = method[..method.IndexOf(':')];
        return rows.ContainsKey(file) ? file : null;
    }

    /// <summary>F1 / M2 (verify pass 1): every by-spelling site of the compiler is a census row's, every row holds its pinned count of sites, and the consumer
    /// axis is the census's image: each <see cref="N6Consumer"/> is a row's or has no site with its reason. A site the compiler gains is red until mapped.</summary>
    [Fact]
    public void N6LookupCensus_EverySiteIsAConsumerOrOutWithItsReason()
    {
        var scan = CompilerLookups.Value;
        var problems = scan.Unresolved.Select(u => $"unresolved lookup candidate: {u}").ToList();
        var held = N6LookupSites.Keys.ToDictionary(k => k, _ => 0, StringComparer.Ordinal);
        foreach (var site in scan.Sites)
        {
            var row = N6LookupRowOf(site.Key, N6LookupSites);
            if (row == null)
                problems.Add($"{site.Key} (line {site.Line}, {site.Kind}): a by-spelling site with no census row");
            else
                held[row]++;
        }
        foreach (var (row, (sites, image)) in N6LookupSites)
        {
            if (held[row] != sites)
                problems.Add($"{row}: holds {held[row]} sites, the census pins {sites}");
            if (image is not (N6Consumer or LookupOut))
                problems.Add($"{row}: image {image} is neither a consumer nor an out reason");
        }
        var census = N6LookupSites.Values.Select(v => v.Image).OfType<N6Consumer>().ToHashSet();
        problems.AddRange(Roster.TotalityProblems("N6Consumer ← census", Enum.GetValues<N6Consumer>(), census.Concat(N6ConsumersWithNoSite.Keys)));
        foreach (var c in census.Intersect(N6ConsumersWithNoSite.Keys))
            problems.Add($"{c} is a census row's and listed as having no site");
        AssertNoProblems(problems, "every site that resolves a name by its spelling is a consumer of a declared name or out with its reason");

        scan.Sites.Should().HaveCount(295, "a measured literal @ 25462ae26: 286 lookups (11 of them the symbol table's Resolve, W1) and 38 flow keys "
            + "(10 since the review's Codex 1: six walrus targets, a member name, a second type key, an unqualified TryGetNarrowing, a second flat binding); "
            + "plan-4f7aad T2: 324 - 6 sites moved onto the bare-read binding and the declared store root + 1 (BareBindingOf's walk) = 319; "
            + "T3: 319 - 5 store-validation sites moved onto the declared binding (CheckAssignment's in-parameter and augmented const checks, "
            + "CheckNullCoalesceAssignment's slot, CheckWalrusExpression's two candidate lookups) + 1 (StoreValidationBinding's walk) = 315; "
            + "T4: 315 - 2 flow keys moved onto D1's record (DefiniteAssignmentAnalysis.Analyze's `global` / `nonlocal` name spellings) = 313; "
            + "T9: 313 + 1 (the declaration producer's import-binding check, 7430743614) - 1 (BareBindingOf's walk, now the read's seam) = 313; "
            + "simplify: 313 - 1 (IsModuleBinding's module lookup, now GlobalModuleBinding's) + 1 (OwnN6Declaration's own-declaration read) = 313; "
            + "verify: 313 - 4 (the bare constant folds LookupFoldedConst, ResolveConstant, MakeConstantResolver, ResolveConst, now FoldedConstOf on the read's seam) = 309; "
            + "plan-fc5ee1 DECL-9: 309 - 4 (the emitter's lookups of a declared type's own symbol, now DeclaredTypeSymbol's) = 305; "
            + "DECL-13: 305 - 1 (the second lookup of a named base interface) = 304; "
            + "EXPR-24: 304 - 1 (TryExtractModulePath's base lookup, now ResolveModuleFromExpression's) = 303; "
            + "plan-607bbb B5.2: 303 - 1 (the operator validator's enum lookup, now TypeInferenceService.IsEnumType's) = 302; "
            + "plan-961087: 302 - 1 (the second lookup of a qualifier's type in CheckMemberAccessCore) = 301; "
            + "plan-961087: 301 - 5 (Some/Ok/Err: the three constructors' lookups of a user's own name, now one) = 296; "
            + "plan-273798: 296 - 1 (TryResolveEventAccess's lookup of the receiver, now ResolveEventOwner's) = 295; "
            + "295 - 1 (RegisterScopedTypeAlias's second lookup of the alias's own name) = 294; "
            + "294 - 1 (the enum named as a source of iteration, looked up once for the statement and the comprehension) = 293; "
            + "plan-bbe06b: 293 - 2 (the look-ups of a class, a struct and an interface by its name, now one in ProcessTypeDef) = 291; "
            + "291 - 2 (a const by its spelling and escape, looked up in three places of ConstEligibility, now in ConstInScope) = 289; "
            + "289 - 2 (the look-ups of an enum's name in IsEnumType and IntBackedEnumOf, now EnumSymbolOf's) = 287; "
            + "287 - 1 (the bare callee of a generic reference, looked up once for the tuple arm and the rest) = 286; "
            + "286 - 1 (the module of a dotted alias, now looked up with a dotted type's, in QualifyingModuleOf) = 285; "
            + "285 - 7 (the eight declarations that ask whether their name is taken, now RefuseRedefinition's one lookup) = 278; "
            + "278 - 1 (the first part of a dotted base, looked up once for a module and for an outer type) = 277; "
            + "plan-892fe0 D5: 277 - 19 (definite assignment's flow keys, now the recorded bindings) + 6 (TrackedLocals, for a refused store or read) = 264; "
            + "D3, D6: 264 - 1 (an inline `out`'s second look at the name) + 1 (a store no function holds, by name) + 1 (the variable a second one repeats) = 265; "
            + "a narrowing is one binding's, and ends at each store of it: 265 - 4 (Kill's, a pattern's two and a store's keys) + 9 (IntroducedNames) "
            + "+ 13 (the narrowing facts' stores and their checker twins) = 283; "
            + "the two sides of an `in`: 283 + 7 (NamesIn and StoredIn) + 2 (SymbolTable.AsOf) + 2 (IsNotNone) + 1 (a target's parts, introduced in turn) = 295");
        N6LookupSites.Values.Sum(v => v.Sites).Should().Be(295);
    }

    /// <summary>The census's positive control (M2; the review's Codex 1): the scanner finds each kind and each call shape of site in a synthetic source — a
    /// qualified, a conditional (<c>?.</c>) and an unqualified narrowing call, a flow key read as a node's <c>Name</c>, as a walrus's <c>Target</c> and through
    /// <c>?.</c> — rejects a <c>Lookup</c> of a type outside the receiver set and a narrowing call keyed by an int, and reports an unbound flow key unresolved.</summary>
    [Fact]
    public void N6LookupCensus_FindsEveryKindOfSiteInASyntheticSource()
    {
        const string source = """
            namespace Sharpy.Compiler.Parser.Ast
            {
                public sealed class Identifier { public string Name { get; set; } = ""; }
                public sealed class WalrusExpression { public string Target { get; set; } = ""; }
            }
            namespace Sharpy.Compiler.Semantic
            {
                public sealed class SymbolTable { public object? Lookup(string n) => null; public object? Resolve(string n) => null; }
                public sealed class Scope { public object? ResolveName(string n) => null; }
                public sealed class TypeNarrowingContext
                {
                    public bool TryGetNarrowing(string n) => false;
                    public bool TryGetNarrowing(int n) => false;
                    public bool Probe() => TryGetNarrowing("g");
                }
                public sealed class TypeChecker
                {
                    private bool HasRemoveNoneFact(string n) => false;
                    void Uses(SymbolTable t, Scope s, TypeNarrowingContext c, TypeNarrowingContext? q, Sharpy.Compiler.Parser.Ast.Identifier id,
                        Sharpy.Compiler.Parser.Ast.WalrusExpression w, Sharpy.Compiler.Parser.Ast.Identifier? maybe, Other o)
                    {
                        t.Lookup("a"); t.Resolve("e"); s.ResolveName("b"); c.TryGetNarrowing("c"); c.TryGetNarrowing(1); HasRemoveNoneFact(id.Name); o.Lookup("d");
                        q?.TryGetNarrowing("f"); var k = w.Target; var m = maybe?.Name; var u = nowhere.Name;
                    }
                }
                public sealed class Other { public object? Lookup(string n) => null; }
            }
            """;
        var csproj = Path.Combine(CompilerSourceDir(), "Sharpy.Compiler.csproj");
        var references = DispatchSiteScan.BuildReferences(DispatchSiteScan.ReadAliasMap(csproj), DispatchSiteScan.GetAssemblyName(csproj));
        var scan = ScanLookups(new[] { ParseCSharp(source, SyntheticLookupFile) }, references);

        scan.Unresolved.Should().ContainSingle().Which.Should().EndWith(": nowhere.Name", "an unbound flow key is reported, never dropped");
        scan.Sites.Select(s => s.Key).Should().BeEquivalentTo(new[]
        {
            "SyntheticLookups.cs:Uses(\"a\")",
            "SyntheticLookups.cs:Uses(\"e\")",
            "SyntheticLookups.cs:Uses(\"b\")",
            "SyntheticLookups.cs:Uses(TryGetNarrowing: \"c\")",
            "SyntheticLookups.cs:Uses(TryGetNarrowing: \"f\")",
            "SyntheticLookups.cs:Probe(TryGetNarrowing: \"g\")",
            "SyntheticLookups.cs:Uses(id.Name)",
            "SyntheticLookups.cs:Uses(id.Name)#2",
            "SyntheticLookups.cs:Uses(w.Target)",
            "SyntheticLookups.cs:Uses(maybe?.Name)",
        }, "a Lookup of Other, a TryGetNarrowing keyed by an int are not by-spelling sites; id.Name is the flow key's read and HasRemoveNoneFact's argument");

        // The expression route's call shapes (ApplyNarrowingsSites): qualified, conditional and unqualified.
        const string route = """
            class C
            {
                void ApplyNarrowings(object e) { }
                void M(C c, C? q) { c.ApplyNarrowings(1); q?.ApplyNarrowings(2); ApplyNarrowings(3); }
            }
            """;
        ApplyNarrowingsCalls(new[] { (SyntheticLookupFile, route) }).Should().Equal("SyntheticLookups.cs:M", "SyntheticLookups.cs:M#2", "SyntheticLookups.cs:M#3");
    }

    /// <summary>F-C's source: every call of <c>ApplyNarrowings</c> in the compiler (the expression route's narrowing scope), keyed <c>file:Method</c> with an
    /// ordinal past the first, in source order. Syntactic: <see cref="Semantic.TypeNarrowingContext"/> is the one type that declares the name.</summary>
    private static readonly Lazy<IReadOnlyList<string>> ApplyNarrowingsSites = new(() =>
        ApplyNarrowingsCalls(CompilerSourceFiles().Select(path => (path, File.ReadAllText(path)))));

    /// <summary>Every invocation of <c>ApplyNarrowings</c> in the sources, qualified (<c>c.ApplyNarrowings</c>), conditional (<c>c?.ApplyNarrowings</c>) or
    /// unqualified (the review's Codex 1).</summary>
    private static IReadOnlyList<string> ApplyNarrowingsCalls(IEnumerable<(string Path, string Text)> sources)
    {
        var keys = new List<string>();
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (path, text) in sources)
        {
            if (!text.Contains("ApplyNarrowings", StringComparison.Ordinal))
                continue;
            foreach (var call in ParseCSharp(text, path).GetCompilationUnitRoot().DescendantNodes().OfType<InvocationExpressionSyntax>()
                         .Where(i => i.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ApplyNarrowings" }
                             or MemberBindingExpressionSyntax { Name.Identifier.ValueText: "ApplyNarrowings" }
                             or IdentifierNameSyntax { Identifier.ValueText: "ApplyNarrowings" }))
            {
                var baseKey = $"{Path.GetFileName(path)}:{EnclosingMethod(call)}";
                var ordinal = seen[baseKey] = seen.GetValueOrDefault(baseKey) + 1;
                keys.Add(ordinal == 1 ? baseKey : $"{baseKey}#{ordinal}");
            }
        }
        return keys;
    }

    /// <summary>F-D's source: each <c>Use(…)</c> call of <c>CheckN6DeclaredNameUses</c>, keyed by the case pattern of the walker section that holds it (the
    /// designation dropped). One key per call, so a section that gains a second call shows twice.</summary>
    private static readonly Lazy<IReadOnlyList<string>> N6UseSites = new(() =>
    {
        var path = Path.Combine(CompilerSourceDir(), "Semantic", "TypeChecker.N6Declarations.cs");
        var method = ParseCSharp(File.ReadAllText(path), path).GetCompilationUnitRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(m => m.Identifier.ValueText == "CheckN6DeclaredNameUses");
        return method.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where(i => i.Expression is IdentifierNameSyntax { Identifier.ValueText: "Use" })
            .Select(i => i.Ancestors().OfType<SwitchSectionSyntax>().FirstOrDefault() is { } section
                ? string.Join(" | ", section.Labels.Select(UseSectionLabel))
                : "<a Use call outside the walker's switch>")
            .ToList();
    });

    private static string UseSectionLabel(SwitchLabelSyntax label) => label switch
    {
        CasePatternSwitchLabelSyntax { Pattern: DeclarationPatternSyntax d } => d.Type.ToString(),
        CasePatternSwitchLabelSyntax { Pattern: RecursivePatternSyntax r } => $"{r.Type} {r.PropertyPatternClause}".Trim(),
        CasePatternSwitchLabelSyntax p => System.Text.RegularExpressions.Regex.Replace(p.Pattern.ToString(), @"\s+", " "),
        _ => label.ToString().Trim(),
    };
}
