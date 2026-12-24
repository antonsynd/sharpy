using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic.Collections;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Validates that classes and structs implement all required interface methods.
/// This includes methods from directly implemented interfaces, base interfaces,
/// and interfaces implemented by base classes.
/// Abstract classes are exempt from this check.
/// </summary>
internal class InterfaceImplementationValidator : ValidatingAstWalker
{
    public override string Name => "InterfaceImplementationValidator";
    public override int Order => 480;

    private ICompilerLogger _logger = NullLogger.Instance;

    public override void Validate(Module module, SemanticContext context)
    {
        using var orderProbe22 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("InterfaceImplementationValidator.cs:23");
        orderProbe22.At(24);
        _logger = context.Logger;
        orderProbe22.At(25);
        base.Validate(module, context);
    }

    public override void VisitClassDef(ClassDef node)
    {
        using var orderProbe28 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("InterfaceImplementationValidator.cs:29");
        orderProbe28.At(30);
        var classSymbol = Context.LookupDeclaredType(node, node.Name);
        orderProbe28.At(31);
        if (classSymbol != null && !classSymbol.IsAbstract)
        {
            ValidateInterfaceImplementations(classSymbol, node.LineStart, node.ColumnStart, node.Span);
        }
        orderProbe28.At(35);
        base.VisitClassDef(node);
    }

    public override void VisitStructDef(StructDef node)
    {
        using var orderProbe38 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("InterfaceImplementationValidator.cs:39");
        orderProbe38.At(40);
        var structSymbol = Context.LookupDeclaredType(node, node.Name);
        orderProbe38.At(41);
        if (structSymbol != null)
        {
            ValidateInterfaceImplementations(structSymbol, node.LineStart, node.ColumnStart, node.Span);
        }
        orderProbe38.At(45);
        base.VisitStructDef(node);
    }

    private void ValidateInterfaceImplementations(
        TypeSymbol typeSymbol, int? declarationLine, int? declarationColumn,
        Text.TextSpan? declarationSpan = null)
    {
        using var orderProbe50 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("InterfaceImplementationValidator.cs:51");
        orderProbe50.At(52);
        var allInterfaces = CollectAllInterfaces(typeSymbol);
        orderProbe50.At(53);
        if (allInterfaces.Count == 0)
            return;

        orderProbe50.At(56);
        _logger.LogDebug($"Validating interface implementations for '{typeSymbol.Name}': {allInterfaces.Count} interfaces");

        orderProbe50.At(58);
        var implementedMethodsByName = CollectImplementedMethodsByName(typeSymbol);

        orderProbe50.At(60);
        foreach (var iface in allInterfaces)
        {
            using var orderProbe60 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("InterfaceImplementationValidator.cs:61");
            orderProbe60.At(62);
            foreach (var interfaceMethod in iface.Methods)
            {
                using var orderProbe62 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("InterfaceImplementationValidator.cs:63");
                orderProbe62.At(64);
                if (!interfaceMethod.IsAbstract)
                    continue;

                orderProbe62.At(67);
                if (!implementedMethodsByName.TryGetValue(interfaceMethod.Name, out var classMethod))
                {
                    using var orderProbe67 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("InterfaceImplementationValidator.cs:68");
                    orderProbe67.At(69);
                    AddError(
                        $"Class '{typeSymbol.Name}' does not implement interface method '{iface.Name}.{interfaceMethod.Name}'",
                        declarationLine,
                        declarationColumn,
                        code: DiagnosticCodes.Semantic.InterfaceMethodNotImplemented,
                        span: declarationSpan);
                    orderProbe67.At(75);
                    continue;
                }

                // A mixed-escape implementation emits a different C# name than the interface member
                // it is meant to implement (#2033) — refused here, by name, not as CS0535.
                orderProbe62.At(80);
                if (iface.ClrType == null
                    && MemberClassification.MethodSpellingsDiffer(
                        interfaceMethod.Name, interfaceMethod.IsNameBacktickEscaped, classMethod.IsNameBacktickEscaped))
                {
                    using var orderProbe82 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("InterfaceImplementationValidator.cs:83");
                    orderProbe82.At(84);
                    AddError(
                        $"Class '{typeSymbol.Name}' does not implement interface method '{iface.Name}.{interfaceMethod.Name}': "
                        + $"it is declared as {MemberClassification.Spelling(interfaceMethod.Name, interfaceMethod.IsNameBacktickEscaped)} "
                        + $"but implemented as {MemberClassification.Spelling(classMethod.Name, classMethod.IsNameBacktickEscaped)}; "
                        + "implement it with the same spelling",
                        declarationLine,
                        declarationColumn,
                        code: DiagnosticCodes.Semantic.InterfaceMethodNotImplemented,
                        span: declarationSpan);
                    orderProbe82.At(93);
                    continue;
                }

                orderProbe62.At(96);
                var interfaceParams = interfaceMethod.Parameters.Where(p => p.Name != PythonNames.Self).ToList();
                orderProbe62.At(97);
                var classParams = classMethod.Parameters.Where(p => p.Name != PythonNames.Self).ToList();

                orderProbe62.At(99);
                if (interfaceParams.Count != classParams.Count)
                {
                    AddError(
                        $"Class '{typeSymbol.Name}' method '{interfaceMethod.Name}' has {classParams.Count} parameters but interface '{iface.Name}' requires {interfaceParams.Count}",
                        declarationLine,
                        declarationColumn,
                        code: DiagnosticCodes.Semantic.IncompatibleOverride,
                        span: declarationSpan);
                }
            }

            orderProbe60.At(110);
            if (iface.ClrType != null)
                continue;

            // Properties and events are named by the method rule too (NameCasing.ResolveMethod), so a
            // mixed-escape implementation misses its interface member exactly as a method does — the
            // method arm above refused it by name while the property and event twins reached C# as
            // CS0535 behind SPY0908 (#2033). Checked whatever the member's abstractness: an auto
            // property or event on an interface is abstract in C# but not flagged IsAbstract here,
            // and against a DEFAULT-bodied property the mismatched member silently failed to
            // implement it (the interface's default answered). The method twin of that cell is
            // already refused (SPY0248, a default method needs @override).
            orderProbe60.At(121);
            foreach (var interfaceProperty in iface.Properties)
            {
                using var orderProbe121 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("InterfaceImplementationValidator.cs:122");
                // By name, explicit members included: an explicit `property IFoo.x` implements the
                // interface property as a bare `x` does (P21h D5, R-JH).
                orderProbe121.At(125);
                var (classProperty, _) = TypeHierarchyService.FindMember(
                    typeSymbol, interfaceProperty.Name, t => t.Properties, searchInterfaces: false, Context.SemanticBinding);
                orderProbe121.At(127);
                if (classProperty != null)
                {
                    ReportMixedEscapeImplementation(typeSymbol, iface, "property", interfaceProperty.Name,
                        interfaceProperty.IsNameBacktickEscaped, classProperty.IsNameBacktickEscaped,
                        declarationLine, declarationColumn, declarationSpan);
                }
            }

            orderProbe60.At(135);
            foreach (var interfaceEvent in iface.Events)
            {
                using var orderProbe135 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("InterfaceImplementationValidator.cs:136");
                orderProbe135.At(137);
                var classEvent = new[] { typeSymbol }
                    .Concat(TypeHierarchyService.GetAllBaseTypes(typeSymbol, Context.SemanticBinding))
                    .SelectMany(t => t.Events)
                    .FirstOrDefault(e => e.Name == interfaceEvent.Name);
                orderProbe135.At(141);
                if (classEvent != null)
                {
                    ReportMixedEscapeImplementation(typeSymbol, iface, "event", interfaceEvent.Name,
                        interfaceEvent.IsNameBacktickEscaped, classEvent.IsNameBacktickEscaped,
                        declarationLine, declarationColumn, declarationSpan);
                }
            }
        }
    }

    private void ReportMixedEscapeImplementation(
        TypeSymbol typeSymbol, TypeSymbol iface, string memberKind, string name,
        bool declaredEscaped, bool implementedEscaped,
        int? declarationLine, int? declarationColumn, Text.TextSpan? declarationSpan)
    {
        using var orderProbe154 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("InterfaceImplementationValidator.cs:155");
        orderProbe154.At(156);
        if (!MemberClassification.MethodSpellingsDiffer(name, declaredEscaped, implementedEscaped))
            return;

        orderProbe154.At(159);
        AddError(
            $"Class '{typeSymbol.Name}' does not implement interface {memberKind} '{iface.Name}.{name}': "
            + $"it is declared as {MemberClassification.Spelling(name, declaredEscaped)} "
            + $"but implemented as {MemberClassification.Spelling(name, implementedEscaped)}; "
            + "implement it with the same spelling",
            declarationLine,
            declarationColumn,
            code: DiagnosticCodes.Semantic.InterfaceMethodNotImplemented,
            span: declarationSpan);
    }

    private TypeSymbolSet CollectAllInterfaces(TypeSymbol type)
    {
        using var orderProbe170 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("InterfaceImplementationValidator.cs:171");
        orderProbe170.At(172);
        var all = TypeHierarchyService.GetAllInterfaces(type, Context.SemanticBinding);
        orderProbe170.At(173);
        var result = new TypeSymbolSet();
        orderProbe170.At(174);
        foreach (var iface in all)
            result.Add(iface);
        orderProbe170.At(176);
        return result;
    }

    private Dictionary<string, FunctionSymbol> CollectImplementedMethodsByName(TypeSymbol type)
        => TypeHierarchyService.CollectAllMethods(type, Context.SemanticBinding);
}
