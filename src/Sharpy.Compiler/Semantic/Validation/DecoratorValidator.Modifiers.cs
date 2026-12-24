using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Modifier and access-modifier decorator validation: @virtual, @override, @final,
/// @readonly, @static, and the access modifiers (@public/@protected/@private/@internal).
/// </summary>
internal partial class DecoratorValidator
{
    private static readonly HashSet<string> AccessModifierDecorators = new()
    {
        DecoratorNames.Public,
        DecoratorNames.Protected,
        DecoratorNames.Private,
        DecoratorNames.Internal,
    };

    /// <summary>
    /// Validates access modifier decorators: no conflicts, no access modifiers on dunders.
    /// </summary>
    private void ValidateAccessModifierDecorators(IEnumerable<Decorator> decorators, string memberName, string definitionName)
    {
        using var orderProbe24 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.Modifiers.cs:25");
        orderProbe24.At(26);
        var accessDecorators = decorators.Where(d => AccessModifierDecorators.Contains(d.Name)).ToList();

        // Check for conflicting access modifiers
        orderProbe24.At(29);
        if (accessDecorators.Count > 1)
        {
            using var orderProbe29 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.Modifiers.cs:30");
            orderProbe29.At(31);
            var names = string.Join(", ", accessDecorators.Select(d => $"@{d.Name}"));
            orderProbe29.At(32);
            var second = accessDecorators[1];
            orderProbe29.At(33);
            AddError(
                $"Conflicting access modifier decorators on '{definitionName}': {names}. Only one access modifier is allowed.",
                second.LineStart,
                second.ColumnStart,
                code: DiagnosticCodes.Validation.ConflictingAccessModifiers,
                span: second.Span);
        }

        // Check for access modifiers on dunder methods
        orderProbe24.At(42);
        if (accessDecorators.Count > 0 && DunderDetector.IsDunderMethod(memberName))
        {
            using var orderProbe42 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.Modifiers.cs:43");
            orderProbe42.At(44);
            var decorator = accessDecorators[0];
            orderProbe42.At(45);
            AddError(
                $"Access modifier '@{decorator.Name}' cannot be applied to dunder method '{memberName}'. " +
                "Dunder methods are protocol methods and their access level is determined by convention.",
                decorator.LineStart,
                decorator.ColumnStart,
                code: DiagnosticCodes.Validation.AccessModifierOnDunder,
                span: decorator.Span);
        }

        orderProbe24.At(54);
        ValidateProtectedOnStructMember(decorators, definitionName);
    }

    /// <summary>
    /// Validates that <c>@protected</c> is not used on a struct member (method, field, property,
    /// event, nested type). A struct is implicitly sealed, so there is no derived type to protect
    /// for — C# refuses the modifier outright (CS0666). The <c>_name</c> convention maps to
    /// <c>private</c> in a struct (<c>MemberClassification.ClassifyAccess</c>, #1937); an EXPLICIT
    /// decorator is refused rather than silently rewritten. The sibling of
    /// <see cref="ValidateVirtualOnStruct"/>, and it shares its code: both are the "inheritance-only
    /// modifier on a struct member" refusal.
    /// </summary>
    private void ValidateProtectedOnStructMember(IEnumerable<Decorator> decorators, string definitionName)
    {
        using var orderProbe66 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.Modifiers.cs:67");
        orderProbe66.At(68);
        if (_containingType?.Kind != ContainingTypeKind.Struct)
            return;

        orderProbe66.At(71);
        var protectedDecorator = decorators.FirstOrDefault(d =>
            !d.IsBracketAttribute && d.Name == DecoratorNames.Protected);
        orderProbe66.At(73);
        if (protectedDecorator == null)
            return;

        orderProbe66.At(76);
        AddError(
            $"Struct member '{definitionName}' cannot be @protected. " +
            "Structs are sealed; use @private or the _name convention.",
            protectedDecorator.LineStart,
            protectedDecorator.ColumnStart,
            code: DiagnosticCodes.Validation.VirtualOnStructMethod,
            span: protectedDecorator.Span);
    }

    /// <summary>
    /// Validates that @virtual is not used on struct methods (structs are sealed in C#).
    /// </summary>
    private void ValidateVirtualOnStruct(FunctionDef method, string typeName)
    {
        using var orderProbe88 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.Modifiers.cs:89");
        orderProbe88.At(90);
        var virtualDecorator = method.Decorators.FirstOrDefault(d => d.Name == DecoratorNames.Virtual);
        orderProbe88.At(91);
        if (virtualDecorator != null)
        {
            AddError(
                $"Struct method '{method.Name}' in '{typeName}' cannot be @virtual. " +
                "Struct methods cannot be virtual because structs are implicitly sealed.",
                virtualDecorator.LineStart,
                virtualDecorator.ColumnStart,
                code: DiagnosticCodes.Validation.VirtualOnStructMethod,
                span: virtualDecorator.Span);
        }
    }

    /// <summary>
    /// Warns when @virtual is used on dunder methods that always generate 'override'
    /// (e.g., __str__ -> ToString(), __hash__ -> GetHashCode()).
    /// </summary>
    private void ValidateVirtualOnObjectOverride(FunctionDef method, string typeName)
    {
        using var orderProbe107 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.Modifiers.cs:108");
        orderProbe107.At(109);
        if (!method.Decorators.Any(d => d.Name == DecoratorNames.Virtual))
            return;

        // These dunders always generate 'override' on Object methods
        orderProbe107.At(113);
        string? csharpName = method.Name switch
        {
            DunderNames.Str => "Object.ToString()",
            DunderNames.Hash => "Object.GetHashCode()",
            _ => null
        };

        // __eq__ with object parameter also overrides Object.Equals
        orderProbe107.At(121);
        if (csharpName == null && method.Name == DunderNames.Eq
            && method.Parameters.Any(p =>
                p.Name != PythonNames.Self
                && p.Type?.Name == BuiltinNames.Object))
        {
            csharpName = "Object.Equals()";
        }

        orderProbe107.At(129);
        if (csharpName != null)
        {
            using var orderProbe129 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.Modifiers.cs:130");
            orderProbe129.At(131);
            var virtualDecorator = method.Decorators.FirstOrDefault(d => d.Name == DecoratorNames.Virtual);
            orderProbe129.At(132);
            if (virtualDecorator == null)
                return;
            orderProbe129.At(134);
            AddWarning(
                $"@virtual is redundant on '{method.Name}' in '{typeName}' — " +
                $"it always overrides {csharpName}. The @virtual decorator will be ignored.",
                virtualDecorator.LineStart,
                virtualDecorator.ColumnStart,
                code: DiagnosticCodes.Validation.VirtualOnObjectOverride,
                span: virtualDecorator.Span);
        }
    }

    /// <summary>
    /// Validates that @final on an event is always accompanied by @override.
    /// </summary>
    private void ValidateEventFinalRequiresOverride(EventDef eventDef, string typeName)
    {
        using var orderProbe147 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.Modifiers.cs:148");
        orderProbe147.At(149);
        bool hasFinal = eventDef.Decorators.Any(d => d.Name == DecoratorNames.Final);
        orderProbe147.At(150);
        bool hasOverride = eventDef.Decorators.Any(d => d.Name == DecoratorNames.Override);

        orderProbe147.At(152);
        if (hasFinal && !hasOverride)
        {
            using var orderProbe152 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.Modifiers.cs:153");
            orderProbe152.At(154);
            var finalDecorator = eventDef.Decorators.First(d => d.Name == DecoratorNames.Final);
            orderProbe152.At(155);
            AddError(
                $"Event '{eventDef.Name}' in '{typeName}' is marked @final but not @override. " +
                "The @final decorator prevents further overriding and requires @override.",
                finalDecorator.LineStart,
                finalDecorator.ColumnStart,
                code: DiagnosticCodes.Validation.FinalWithoutOverride,
                span: finalDecorator.Span);
        }
    }

    /// <summary>
    /// Validates that @final on a method is always accompanied by @override.
    /// @final prevents further overriding, so it only makes sense on an override method.
    /// </summary>
    private void ValidateFinalRequiresOverride(FunctionDef method, string typeName)
    {
        using var orderProbe169 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.Modifiers.cs:170");
        orderProbe169.At(171);
        bool hasFinal = method.Decorators.Any(d => d.Name == DecoratorNames.Final);
        orderProbe169.At(172);
        bool hasOverride = method.Decorators.Any(d => d.Name == DecoratorNames.Override);

        orderProbe169.At(174);
        if (hasFinal && !hasOverride)
        {
            using var orderProbe174 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.Modifiers.cs:175");
            orderProbe174.At(176);
            var finalDecorator = method.Decorators.First(d => d.Name == DecoratorNames.Final);
            orderProbe174.At(177);
            AddError(
                $"Method '{method.Name}' in '{typeName}' is marked @final but not @override. " +
                "The @final decorator prevents further overriding and requires @override.",
                finalDecorator.LineStart,
                finalDecorator.ColumnStart,
                code: DiagnosticCodes.Validation.FinalWithoutOverride,
                span: finalDecorator.Span);
        }
    }

    private void ValidateReadonlyOnProperty(PropertyDef propDef, string definitionName)
    {
        using var orderProbe187 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.Modifiers.cs:188");
        orderProbe187.At(189);
        var readonlyDecorator = propDef.Decorators.FirstOrDefault(d => d.Name == DecoratorNames.Readonly);
        orderProbe187.At(190);
        if (readonlyDecorator == null)
            return;

        orderProbe187.At(193);
        if (propDef.Accessor == PropertyAccessor.Set)
        {
            AddError(
                $"'@readonly' cannot be combined with 'property set' on '{definitionName}'. " +
                "A write-only property cannot be readonly.",
                readonlyDecorator.LineStart,
                readonlyDecorator.ColumnStart,
                code: DiagnosticCodes.Semantic.InvalidDecoratorUsage,
                span: readonlyDecorator.Span);
        }
    }

    private void ValidateReadonlyNotOnNonProperty(IEnumerable<Decorator> decorators, string definitionName, string kind)
    {
        using var orderProbe205 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.Modifiers.cs:206");
        orderProbe205.At(207);
        var readonlyDecorator = decorators.FirstOrDefault(d => d.Name == DecoratorNames.Readonly);
        orderProbe205.At(208);
        if (readonlyDecorator != null)
        {
            AddError(
                $"'@readonly' cannot be applied to {kind} '{definitionName}'. " +
                "Use @readonly on property declarations only.",
                readonlyDecorator.LineStart,
                readonlyDecorator.ColumnStart,
                code: DiagnosticCodes.Semantic.InvalidDecoratorUsage,
                span: readonlyDecorator.Span);
        }
    }
}
