using System.Collections.Immutable;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Validates decorator usage across all definitions.
///
/// Currently validates:
/// - @staticmethod is not supported (methods without 'self' are automatically static)
/// - @final without @override on methods (SPY0412)
///
/// This validator runs early (Order 60) to catch decorator errors before
/// other validators attempt to process the decorated definitions.
/// </summary>
internal partial class DecoratorValidator : ValidatingAstWalker
{
    public override string Name => "DecoratorValidator";
    public override int Order => 60; // After ModuleLevelValidator (50), before SignatureValidator (150)

    private ICompilerLogger _logger = NullLogger.Instance;

    /// <summary>
    /// Tracks the containing type context during traversal.
    /// Null at module level; set to the type name/kind when inside a class, struct, or interface.
    /// </summary>
    private ContainingTypeInfo? _containingType;

    /// <summary>
    /// Set of decorators that are explicitly unsupported with their error messages.
    /// </summary>
    private static readonly Dictionary<string, string> UnsupportedDecorators = new()
    {
        [DecoratorNames.StaticMethod] = "The '@staticmethod' decorator is not supported in Sharpy: " +
                           "a method without a 'self' parameter is already static, so the decorator " +
                           "has nothing to add. Remove it (and the 'self' parameter, if the method " +
                           "has one). ('@static' may mark a method without 'self', but is optional.)",
        [DecoratorNames.ClassMethod] = "The '@classmethod' decorator is not supported in Sharpy: " +
                          "a method without a 'self' parameter is already static, so the decorator " +
                          "has nothing to add. Remove it (and the 'self' parameter, if the method " +
                          "has one). ('@static' may mark a method without 'self', but is optional.)",
    };

    public override void Validate(Module module, SemanticContext context)
    {
        using var orderProbe47 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.cs:48");
        orderProbe47.At(49);
        _logger = context.Logger;
        orderProbe47.At(50);
        _logger.LogDebug("Starting decorator validation");
        orderProbe47.At(51);
        _containingType = null;
        orderProbe47.At(52);
        _importedClrNamespaces = CollectImportedClrNamespaces(module);
        orderProbe47.At(53);
        base.Validate(module, context);
    }

    public override void VisitFunctionDef(FunctionDef node)
    {
        using var orderProbe56 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.cs:57");
        orderProbe56.At(58);
        var definitionName = _containingType != null
            ? $"{_containingType.Name}.{node.Name}"
            : node.Name;
        orderProbe56.At(61);
        ValidateDecorators(node.Decorators, definitionName);
        orderProbe56.At(62);
        ValidateAccessModifierDecorators(node.Decorators, node.Name, definitionName);
        orderProbe56.At(63);
        ValidateReadonlyNotOnNonProperty(node.Decorators, definitionName, "function");
        orderProbe56.At(64);
        ValidateLruCacheArguments(node.Decorators, definitionName);
        orderProbe56.At(65);
        ValidateTestDecorator(node.Decorators, node.Name, isDunder: DunderDetector.IsDunderMethod(node.Name));
        orderProbe56.At(66);
        ValidateTestParametrizeDecorator(node, definitionName);
        orderProbe56.At(67);
        ValidateTestSkipDecorators(node.Decorators, definitionName);
        orderProbe56.At(68);
        ValidateTestFixtureDecorator(node, definitionName, isInsideType: _containingType != null);
        orderProbe56.At(69);
        ValidateTestMarkDecorators(node.Decorators, definitionName, hasTestDecorator: HasAnyTestMarker(node.Decorators));
        orderProbe56.At(70);
        ValidateTestCollectionDecorator(node.Decorators, definitionName, "function", allowOnThisKind: false);

        orderProbe56.At(72);
        if (_containingType != null)
        {
            using var orderProbe72 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.cs:73");
            orderProbe72.At(74);
            ValidateStaticWithoutSelf(node.Decorators, node.Parameters);
            orderProbe72.At(75);
            ValidateFinalRequiresOverride(node, _containingType.Name);

            orderProbe72.At(77);
            if (_containingType.Kind == ContainingTypeKind.Class)
            {
                ValidateVirtualOnObjectOverride(node, _containingType.Name);
            }
            else if (_containingType.Kind == ContainingTypeKind.Struct)
            {
                ValidateVirtualOnStruct(node, _containingType.Name);
            }
        }

        orderProbe56.At(87);
        base.VisitFunctionDef(node);
    }

    public override void VisitClassDef(ClassDef node)
    {
        using var orderProbe90 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.cs:91");
        orderProbe90.At(92);
        ValidateDecorators(node.Decorators, node.Name);
        orderProbe90.At(93);
        ValidateDataclassArguments(node.Decorators, node.Name);
        orderProbe90.At(94);
        ValidateReadonlyNotOnNonProperty(node.Decorators, node.Name, "class");
        orderProbe90.At(95);
        ValidateLruCacheNotOnNonFunction(node.Decorators, node.Name, "class");
        orderProbe90.At(96);
        ValidateTestDecoratorNotOnType(node.Decorators, node.Name, "class");
        orderProbe90.At(97);
        ValidateTestCollectionDecorator(node.Decorators, node.Name, "class", allowOnThisKind: true);

        orderProbe90.At(99);
        ValidateProtectedOnStructMember(node.Decorators, NestedDefinitionName(node.Name));

        orderProbe90.At(101);
        var previousType = _containingType;
        orderProbe90.At(102);
        _containingType = new ContainingTypeInfo(node.Name, ContainingTypeKind.Class);
        orderProbe90.At(103);
        base.VisitClassDef(node);
        orderProbe90.At(104);
        _containingType = previousType;
    }

    public override void VisitStructDef(StructDef node)
    {
        using var orderProbe107 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.cs:108");
        orderProbe107.At(109);
        ValidateDecorators(node.Decorators, node.Name);
        orderProbe107.At(110);
        ValidateDataclassOnNonClass(node.Decorators, node.Name, "struct");
        orderProbe107.At(111);
        ValidateLruCacheNotOnNonFunction(node.Decorators, node.Name, "struct");
        orderProbe107.At(112);
        ValidateTestDecoratorNotOnType(node.Decorators, node.Name, "struct");
        orderProbe107.At(113);
        ValidateTestCollectionDecorator(node.Decorators, node.Name, "struct", allowOnThisKind: false);

        orderProbe107.At(115);
        ValidateProtectedOnStructMember(node.Decorators, NestedDefinitionName(node.Name));

        orderProbe107.At(117);
        var previousType = _containingType;
        orderProbe107.At(118);
        _containingType = new ContainingTypeInfo(node.Name, ContainingTypeKind.Struct);
        orderProbe107.At(119);
        base.VisitStructDef(node);
        orderProbe107.At(120);
        _containingType = previousType;
    }

    public override void VisitInterfaceDef(InterfaceDef node)
    {
        using var orderProbe123 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.cs:124");
        orderProbe123.At(125);
        ValidateDecorators(node.Decorators, node.Name);
        orderProbe123.At(126);
        ValidateDataclassOnNonClass(node.Decorators, node.Name, "interface");
        orderProbe123.At(127);
        ValidateLruCacheNotOnNonFunction(node.Decorators, node.Name, "interface");
        orderProbe123.At(128);
        ValidateTestDecoratorNotOnType(node.Decorators, node.Name, "interface");
        orderProbe123.At(129);
        ValidateTestCollectionDecorator(node.Decorators, node.Name, "interface", allowOnThisKind: false);
        orderProbe123.At(130);
        ValidateInterfaceDecorators(node);

        orderProbe123.At(132);
        ValidateProtectedOnStructMember(node.Decorators, NestedDefinitionName(node.Name));

        orderProbe123.At(134);
        var previousType = _containingType;
        orderProbe123.At(135);
        _containingType = new ContainingTypeInfo(node.Name, ContainingTypeKind.Interface);
        orderProbe123.At(136);
        base.VisitInterfaceDef(node);
        orderProbe123.At(137);
        _containingType = previousType;
    }

    public override void VisitEnumDef(EnumDef node)
    {
        using var orderProbe140 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.cs:141");
        orderProbe140.At(142);
        ValidateDecorators(node.Decorators, node.Name);
        orderProbe140.At(143);
        ValidateDataclassOnNonClass(node.Decorators, node.Name, "enum");
        orderProbe140.At(144);
        ValidateLruCacheNotOnNonFunction(node.Decorators, node.Name, "enum");
        orderProbe140.At(145);
        ValidateTestDecoratorNotOnType(node.Decorators, node.Name, "enum");
        orderProbe140.At(146);
        ValidateTestCollectionDecorator(node.Decorators, node.Name, "enum", allowOnThisKind: false);
        orderProbe140.At(147);
        ValidateProtectedOnStructMember(node.Decorators, NestedDefinitionName(node.Name));
        orderProbe140.At(148);
        base.VisitEnumDef(node);
    }

    public override void VisitUnionDef(UnionDef node)
    {
        using var orderProbe151 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.cs:152");
        orderProbe151.At(153);
        ValidateProtectedOnStructMember(node.Decorators, NestedDefinitionName(node.Name));
        orderProbe151.At(154);
        base.VisitUnionDef(node);
    }

    private string NestedDefinitionName(string name)
        => _containingType != null ? $"{_containingType.Name}.{name}" : name;

    public override void VisitPropertyDef(PropertyDef node)
    {
        using var orderProbe160 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.cs:161");
        orderProbe160.At(162);
        var definitionName = _containingType != null
            ? $"{_containingType.Name}.{node.Name}"
            : node.Name;
        orderProbe160.At(165);
        ValidateDecorators(node.Decorators, definitionName);
        orderProbe160.At(166);
        ValidateAccessModifierDecorators(node.Decorators, node.Name, definitionName);
        orderProbe160.At(167);
        ValidateReadonlyOnProperty(node, definitionName);
        orderProbe160.At(168);
        if (_containingType != null)
            ValidateStaticWithoutSelf(node.Decorators, node.Parameters);
        orderProbe160.At(170);
        ValidateTestDecoratorNotOnType(node.Decorators, definitionName, "property");
        orderProbe160.At(171);
        ValidateMustUseNotOnTarget(node.Decorators, definitionName, "property");
        orderProbe160.At(172);
        base.VisitPropertyDef(node);
    }

    public override void VisitEventDef(EventDef node)
    {
        using var orderProbe175 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.cs:176");
        orderProbe175.At(177);
        var definitionName = _containingType != null
            ? $"{_containingType.Name}.{node.Name}"
            : node.Name;
        orderProbe175.At(180);
        ValidateDecorators(node.Decorators, definitionName);
        orderProbe175.At(181);
        ValidateAccessModifierDecorators(node.Decorators, node.Name, definitionName);
        orderProbe175.At(182);
        ValidateTestDecoratorNotOnType(node.Decorators, definitionName, "event");
        orderProbe175.At(183);
        ValidateMustUseNotOnTarget(node.Decorators, definitionName, "event");

        orderProbe175.At(185);
        if (_containingType != null)
        {
            using var orderProbe185 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.cs:186");
            orderProbe185.At(187);
            ValidateStaticWithoutSelf(node.Decorators, node.Parameters);
            orderProbe185.At(188);
            ValidateEventFinalRequiresOverride(node, _containingType.Name);
        }

        orderProbe175.At(191);
        base.VisitEventDef(node);
    }

    public override void VisitVariableDeclaration(VariableDeclaration node)
    {
        using var orderProbe194 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.cs:195");
        orderProbe194.At(196);
        if (node.Decorators.Length > 0)
        {
            if (_containingType != null)
            {
                using var orderProbe198 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.cs:199");
                orderProbe198.At(200);
                ValidateFieldDecorators(node, _containingType.Name);
                orderProbe198.At(201);
                var definitionName = $"{_containingType.Name}.{node.Name}";
                orderProbe198.At(202);
                ValidateAccessModifierDecorators(node.Decorators, node.Name, definitionName);
            }
            else
            {
                // Decorated variables at module level are not allowed —
                // @static only makes sense on class/struct fields
                ValidateModuleLevelFieldDecorators(node);
            }
        }

        orderProbe194.At(212);
        base.VisitVariableDeclaration(node);
    }

    /// <summary>
    /// '@static' on a type member whose FIRST parameter is <c>self</c> is refused (#2026,
    /// decorators.md / static_methods.md): <c>self</c> makes it an instance member, so the two
    /// contradict. One arm for every member kind that carries parameters — method, property
    /// accessor, event accessor — in every host (class, struct, interface). The predicate is the
    /// TypeChecker's (<c>TypeChecker.Definitions.cs</c> "first parameter named self"); other
    /// "has self" spellings diverge from it (#2051). Reported regardless of whether the checker
    /// already refused a call to the member.
    /// </summary>
    private void ValidateStaticWithoutSelf(IEnumerable<Decorator> decorators, ImmutableArray<Parameter> parameters)
    {
        using var orderProbe224 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.cs:225");
        orderProbe224.At(226);
        if (parameters.Length == 0 || parameters[0].Name != PythonNames.Self)
            return;

        orderProbe224.At(229);
        foreach (var decorator in decorators)
        {
            using var orderProbe229 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.cs:230");
            orderProbe229.At(231);
            if (decorator.IsBracketAttribute || decorator.Name != DecoratorNames.Static)
                continue;

            orderProbe229.At(234);
            AddError(
                "'@static' cannot be applied to a member whose first parameter is 'self' — "
                + "remove '@static' or drop 'self'",
                decorator.LineStart,
                decorator.ColumnStart,
                code: DiagnosticCodes.Semantic.InvalidDecoratorUsage,
                span: decorator.Span);
        }
    }

    /// <summary>
    /// Validates that @must_use is not applied to targets where it has no effect (#1022).
    /// Valid targets are functions and type definitions (class/struct/interface/enum/union);
    /// anywhere else the flag would be silently ignored, so reject it loudly instead.
    /// </summary>
    private void ValidateMustUseNotOnTarget(IEnumerable<Decorator> decorators, string definitionName, string targetKind)
    {
        foreach (var decorator in decorators)
        {
            using var orderProbe251 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.cs:252");
            orderProbe251.At(253);
            if (decorator.Name != DecoratorNames.MustUse)
                continue;

            orderProbe251.At(256);
            AddError(
                $"'@must_use' cannot be applied to {targetKind} '{definitionName}'. " +
                "It is only valid on functions and type definitions.",
                decorator.LineStart,
                decorator.ColumnStart,
                code: DiagnosticCodes.Semantic.InvalidDecoratorUsage,
                span: decorator.Span);
        }
    }

    /// <summary>
    /// Validates that member-level modifier decorators are not applied to interface definitions.
    /// Only custom attribute decorators (and access modifiers) are valid on interfaces.
    /// </summary>
    private static readonly HashSet<string> InvalidOnInterface = new()
    {
        DecoratorNames.Virtual,
        DecoratorNames.Override,
        DecoratorNames.Abstract,
        DecoratorNames.Static,
        DecoratorNames.Final,
    };

    private void ValidateInterfaceDecorators(InterfaceDef interfaceDef)
    {
        foreach (var decorator in interfaceDef.Decorators)
        {
            if (InvalidOnInterface.Contains(decorator.Name))
            {
                AddError(
                    $"Decorator '@{decorator.Name}' is not valid on interface '{interfaceDef.Name}'. " +
                    "Only custom attribute decorators and access modifiers are allowed on interfaces.",
                    decorator.LineStart,
                    decorator.ColumnStart,
                    code: DiagnosticCodes.Semantic.InvalidDecoratorUsage,
                    span: decorator.Span);
            }
        }
    }

    /// <summary>
    /// All known Sharpy decorator names (modifiers + attribute decorators + special built-ins).
    /// Any @decorator not in this set is rejected with SPY0444.
    /// </summary>
    private static readonly HashSet<string> AllKnownDecorators = new(
        DecoratorNames.KnownModifierDecorators
            .Union(DecoratorNames.KnownAttributeDecorators)
            .Union(DecoratorNames.KnownTestDecorators)
            .Append(DecoratorNames.Dataclass)
            .Append(DecoratorNames.LruCache)
            .Append(DecoratorNames.Cache)
            .Append(DecoratorNames.StaticMethod)
            .Append(DecoratorNames.ClassMethod)
            // @suppress is a compile-time-only diagnostic decorator (scoped warning suppression).
            .Append(DecoratorNames.Suppress)
            // @must_use is a compile-time-only marker (its produced value must not be discarded).
            .Append(DecoratorNames.MustUse)
            // @test.mark is supplementary metadata: not in KnownTestDecorators
            // (so ValidateTestDecoratorNotOnType doesn't reject it on classes for collection use),
            // but still must pass the unknown-decorator check.
            .Append(DecoratorNames.TestMark)
            // @test.collection is a class-level decorator (maps to xUnit [Collection]).
            // Not in KnownTestDecorators because it's only valid on classes.
            .Append(DecoratorNames.TestCollection));

    private void ValidateDecorators(IEnumerable<Decorator> decorators, string definitionName)
    {
        foreach (var decorator in decorators)
        {
            using var orderProbe323 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.cs:324");
            // Bracket attributes (@[...]) are usually C# attributes whose
            // arguments must be compile-time constants. Source generator
            // bracket attributes are different — their arguments are runtime
            // values passed to the generator at compile time and may be any
            // expression. Delegate validation of generator bracket attributes
            // to SourceGeneratorValidator (Order 65).
            orderProbe323.At(331);
            if (decorator.IsBracketAttribute)
            {
                using var orderProbe331 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.cs:332");
                orderProbe331.At(333);
                if (!IsSourceGeneratorBracketAttribute(decorator))
                {
                    // Constant-argument validation is handled by ConstantPositionValidator (Order 250).
                    ValidateBracketAttributeResolves(decorator);
                }
                orderProbe331.At(338);
                continue;
            }

            orderProbe323.At(341);
            if (UnsupportedDecorators.TryGetValue(decorator.Name, out var errorMessage))
            {
                using var orderProbe341 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.cs:342");
                orderProbe341.At(343);
                _logger.LogDebug($"Found unsupported decorator '@{decorator.Name}' on '{definitionName}'");
                orderProbe341.At(344);
                AddError(errorMessage, decorator.LineStart, decorator.ColumnStart, code: DiagnosticCodes.Semantic.InvalidDecoratorUsage,
                    span: decorator.Span);
                orderProbe341.At(346);
                continue;
            }

            // Known modifier decorators must not have arguments
            orderProbe323.At(350);
            if (DecoratorNames.KnownModifierDecorators.Contains(decorator.Name)
                && (decorator.Arguments.Length > 0 || decorator.KeywordArguments.Length > 0))
            {
                AddError(
                    $"Built-in decorator '@{decorator.Name}' does not accept arguments",
                    decorator.LineStart,
                    decorator.ColumnStart,
                    code: DiagnosticCodes.Semantic.InvalidDecoratorUsage,
                    span: decorator.Span);
            }

            // @deprecated requires exactly one positional string argument
            orderProbe323.At(362);
            if (decorator.Name == DecoratorNames.Deprecated)
            {
                using var orderProbe362 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.cs:363");
                orderProbe362.At(364);
                ValidateDeprecatedArguments(decorator, definitionName);
                orderProbe362.At(365);
                continue;
            }

            // @suppress requires one or more positional string-literal diagnostic codes
            orderProbe323.At(369);
            if (decorator.Name == DecoratorNames.Suppress)
            {
                using var orderProbe369 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.cs:370");
                orderProbe369.At(371);
                ValidateSuppressArguments(decorator, definitionName);
                orderProbe369.At(372);
                continue;
            }

            // @must_use takes no arguments
            orderProbe323.At(376);
            if (decorator.Name == DecoratorNames.MustUse)
            {
                using var orderProbe376 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.cs:377");
                orderProbe376.At(378);
                if (decorator.Arguments.Length > 0 || decorator.KeywordArguments.Length > 0)
                {
                    AddError(
                        "Built-in decorator '@must_use' does not accept arguments",
                        decorator.LineStart,
                        decorator.ColumnStart,
                        code: DiagnosticCodes.Semantic.InvalidDecoratorUsage,
                        span: decorator.Span);
                }
                orderProbe376.At(387);
                continue;
            }

            // Reject unknown decorators — C# attributes must use @[...] syntax
            orderProbe323.At(391);
            if (!AllKnownDecorators.Contains(decorator.Name))
            {
                using var orderProbe391 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.cs:392");
                orderProbe391.At(393);
                var suggestedName = SuggestBracketSyntax(decorator);
                orderProbe391.At(394);
                AddError(
                    $"Unknown decorator '@{decorator.Name}'. To apply a .NET attribute, use {suggestedName} syntax.",
                    decorator.LineStart,
                    decorator.ColumnStart,
                    code: DiagnosticCodes.Validation.UnknownDecorator,
                    span: decorator.Span);
                orderProbe391.At(400);
                continue;
            }
        }
    }

    private static string SuggestBracketSyntax(Decorator decorator)
    {
        return $"@[{decorator.Name}]";
    }

    /// <summary>
    /// Returns true if the bracket attribute's name resolves to a type symbol
    /// whose <see cref="TypeSymbol.IsSourceGenerator"/> flag is set.
    /// IsSourceGenerator is populated by <c>NameResolver.ResolveInheritance</c>
    /// (Pass 1b), so the flag is reliably available by the time validators
    /// run. Source generator attributes accept arbitrary runtime arguments
    /// and are validated separately by <see cref="SourceGeneratorValidator"/>.
    /// </summary>
    private bool IsSourceGeneratorBracketAttribute(Decorator decorator)
    {
        using var orderProbe418 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.cs:419");
        orderProbe418.At(420);
        var symbol = Context.SymbolTable.LookupType(decorator.Name);
        orderProbe418.At(421);
        return symbol is { IsSourceGenerator: true };
    }

    /// <summary>
    /// Validates that module-level variable declarations cannot have decorators.
    /// Decorators like @static only make sense on class/struct fields.
    /// </summary>
    private void ValidateModuleLevelFieldDecorators(VariableDeclaration varDecl)
    {
        foreach (var decorator in varDecl.Decorators)
        {
            AddError(
                $"Decorators cannot be applied to module-level variable declarations. " +
                $"'@{decorator.Name}' on '{varDecl.Name}' is only valid inside a class or struct body.",
                decorator.LineStart,
                decorator.ColumnStart,
                code: DiagnosticCodes.Semantic.InvalidDecoratorUsage,
                span: decorator.Span);
        }
    }

    /// <summary>
    /// Validates decorators on field declarations. Only @static, @final, and access modifiers are allowed.
    /// </summary>
    private void ValidateFieldDecorators(VariableDeclaration varDecl, string typeName)
    {
        using var orderProbe445 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.cs:446");
        orderProbe445.At(447);
        foreach (var decorator in varDecl.Decorators)
        {
            using var orderProbe447 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.cs:448");
            // Bracket attributes are always allowed on fields (they're C# attributes) — but the
            // name still has to denote something (#1427).
            orderProbe447.At(451);
            if (decorator.IsBracketAttribute)
            {
                using var orderProbe451 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.cs:452");
                orderProbe451.At(453);
                if (!IsSourceGeneratorBracketAttribute(decorator))
                {
                    ValidateBracketAttributeResolves(decorator);
                }
                orderProbe451.At(457);
                continue;
            }

            orderProbe447.At(460);
            if (decorator.Name != DecoratorNames.Static
                && decorator.Name != DecoratorNames.Final
                && !AccessModifierDecorators.Contains(decorator.Name))
            {
                AddError(
                    $"Decorator '@{decorator.Name}' is not valid on field '{varDecl.Name}' in '{typeName}'. " +
                    "Only @static, @final, and access modifier decorators are allowed on field declarations.",
                    decorator.LineStart,
                    decorator.ColumnStart,
                    code: DiagnosticCodes.Semantic.InvalidDecoratorUsage,
                    span: decorator.Span);
            }
        }

        orderProbe445.At(474);
        ValidateDeprecatedOnVariable(varDecl, $"{typeName}.{varDecl.Name}");
    }

    private enum ContainingTypeKind
    {
        Class,
        Struct,
        Interface,
    }

    private sealed record ContainingTypeInfo(string Name, ContainingTypeKind Kind);
}
