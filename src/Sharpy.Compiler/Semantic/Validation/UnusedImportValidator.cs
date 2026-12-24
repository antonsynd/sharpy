using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Warns about imported names that are never referenced in the module.
/// Skips wildcard imports (from X import *) since tracking individual usage is complex.
/// </summary>
internal class UnusedImportValidator : ValidatingAstWalker
{
    public override string Name => "UnusedImportValidator";
    public override int Order => 430;

    private Dictionary<string, ImportInfo> _importedNames = null!;
    private HashSet<string> _referencedNames = null!;

    public override void Validate(Module module, SemanticContext context)
    {
        using var orderProbe18 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedImportValidator.cs:19");
        orderProbe18.At(20);
        _importedNames = new Dictionary<string, ImportInfo>();
        orderProbe18.At(21);
        _referencedNames = new HashSet<string>();

        // First pass: collect imports from module body (imports are always top-level).
        // Unwrap suppress-decorated imports (#1124) so they are collected here and can still
        // warn SPY0452 — suppression is applied downstream by SuppressionCollector, not by making
        // the import invisible. Without this unwrap an @suppress-wrapped import with an unrelated
        // code would silently never warn.
        orderProbe18.At(28);
        foreach (var stmt in module.Body)
        {
            switch (stmt.UnwrapDecorated())
            {
                case FromImportStatement fromImport:
                    // `from __future__ import <feature>` is a compiler directive: the imported
                    // name is consumed by the import itself (it enables the feature for this
                    // file), so it can never have an identifier reference and must not draw
                    // SPY0452 (#1616).
                    if (fromImport.Module == "__future__")
                        break;
                    if (!fromImport.ImportAll)
                    {
                        foreach (var alias in fromImport.Names)
                        {
                            using var orderProbe41 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedImportValidator.cs:42");
                            orderProbe41.At(43);
                            var localName = alias.AsName ?? alias.Name;
                            orderProbe41.At(44);
                            _importedNames[localName] = new ImportInfo(
                                alias.Name, localName, alias.LineStart, alias.ColumnStart, alias.Span);
                        }
                    }
                    break;

                case ImportStatement import:
                    foreach (var alias in import.Names)
                    {
                        using var orderProbe51 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedImportValidator.cs:52");
                        orderProbe51.At(53);
                        var localName = alias.AsName ?? GetTopLevelName(alias.Name);
                        orderProbe51.At(54);
                        _importedNames[localName] = new ImportInfo(
                            alias.Name, localName, alias.LineStart, alias.ColumnStart, alias.Span);
                    }
                    break;
                default:
                    // walker-default-contract: any kind not listed above is deliberately ignored by
                    // this walker (rostered in DispatchSiteInventoryTests).
                    break;
            }
        }

        // Second pass: walk all non-import AST nodes to collect references
        orderProbe18.At(66);
        base.Validate(module, context);

        // A namespace import used ONLY by a bracket attribute (@[dll_import(...)]) has no identifier
        // reference, but it is what brings the attribute's type into scope. DecoratorValidator
        // (Order 60, runs before this Order 430) recorded, per bracket attribute, the imported .NET
        // namespace it resolved through; an import whose C# namespace is one of those is used (#1429).
        orderProbe18.At(72);
        var bracketAttributeNamespaces = new HashSet<string>(
            context.SemanticInfo.GetAllBracketAttributeResolvedNamespaces(), StringComparer.Ordinal);

        // Emit warnings for unused imports
        orderProbe18.At(76);
        foreach (var (localName, info) in _importedNames)
        {
            using var orderProbe76 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedImportValidator.cs:77");
            orderProbe76.At(78);
            if (_referencedNames.Contains(localName))
                continue;

            orderProbe76.At(81);
            if (bracketAttributeNamespaces.Count > 0
                && bracketAttributeNamespaces.Contains(
                    DecoratorValidator.ConvertModuleNameToNamespace(info.OriginalName)))
                continue;

            orderProbe76.At(86);
            AddWarning(
                $"Imported name '{info.OriginalName}' is never used",
                info.Line, info.Column,
                code: DiagnosticCodes.Validation.UnusedImport,
                span: info.Span);
        }
    }

    // Skip traversal into import statements — we already collected them above
    public override void VisitFromImportStatement(FromImportStatement node) { }
    public override void VisitImportStatement(ImportStatement node) { }

    // Collect identifier references
    public override void VisitIdentifier(Identifier node)
    {
        _referencedNames.Add(node.Name);
    }

    // Collect decorator names and type annotation references
    public override void VisitFunctionDef(FunctionDef node)
    {
        using var orderProbe105 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedImportValidator.cs:106");
        orderProbe105.At(107);
        foreach (var decorator in node.Decorators)
            _referencedNames.Add(decorator.Name);
        orderProbe105.At(109);
        foreach (var param in node.Parameters)
        {
            if (param.Type != null)
                CollectReferencesFromTypeAnnotation(param.Type, _referencedNames);
        }
        orderProbe105.At(114);
        if (node.ReturnType != null)
            CollectReferencesFromTypeAnnotation(node.ReturnType, _referencedNames);
        orderProbe105.At(116);
        CollectReferencesFromTypeParameters(node.TypeParameters);
        orderProbe105.At(117);
        base.VisitFunctionDef(node);
    }

    public override void VisitClassDef(ClassDef node)
    {
        using var orderProbe120 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedImportValidator.cs:121");
        orderProbe120.At(122);
        foreach (var decorator in node.Decorators)
            _referencedNames.Add(decorator.Name);
        orderProbe120.At(124);
        foreach (var baseType in node.BaseClasses)
            CollectReferencesFromTypeAnnotation(baseType, _referencedNames);
        orderProbe120.At(126);
        CollectReferencesFromTypeParameters(node.TypeParameters);
        orderProbe120.At(127);
        base.VisitClassDef(node);
    }

    public override void VisitStructDef(StructDef node)
    {
        using var orderProbe130 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedImportValidator.cs:131");
        orderProbe130.At(132);
        foreach (var decorator in node.Decorators)
            _referencedNames.Add(decorator.Name);
        orderProbe130.At(134);
        foreach (var baseType in node.BaseClasses)
            CollectReferencesFromTypeAnnotation(baseType, _referencedNames);
        orderProbe130.At(136);
        CollectReferencesFromTypeParameters(node.TypeParameters);
        orderProbe130.At(137);
        base.VisitStructDef(node);
    }

    public override void VisitInterfaceDef(InterfaceDef node)
    {
        using var orderProbe140 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedImportValidator.cs:141");
        orderProbe140.At(142);
        foreach (var baseIface in node.BaseInterfaces)
            CollectReferencesFromTypeAnnotation(baseIface, _referencedNames);
        orderProbe140.At(144);
        CollectReferencesFromTypeParameters(node.TypeParameters);
        orderProbe140.At(145);
        base.VisitInterfaceDef(node);
    }

    /// <summary>
    /// A type parameter's constraints and its PEP-696 default are type annotations like any other,
    /// but nothing walked them, so an import used ONLY in one of those positions was reported unused
    /// — <c>def widest[T: Shape](a: T)</c> and <c>class Box[T = Shape]</c> both warned. Unlike the
    /// dotted-name reduction in <see cref="CollectReferencesFromTypeAnnotation"/> this is a missing
    /// traversal, not a missing reduction: the BARE spelling was affected too, which is what a
    /// neutral control showed and what makes it a separate defect rather than the same one.
    /// </summary>
    private void CollectReferencesFromTypeParameters(
        System.Collections.Immutable.ImmutableArray<TypeParameterDef> typeParameters)
    {
        foreach (var typeParam in typeParameters)
        {
            using var orderProbe159 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedImportValidator.cs:160");
            orderProbe159.At(161);
            foreach (var constraint in typeParam.Constraints)
            {
                if (constraint is TypeConstraint typeConstraint)
                    CollectReferencesFromTypeAnnotation(typeConstraint.Type, _referencedNames);
            }

            orderProbe159.At(167);
            if (typeParam.DefaultType != null)
                CollectReferencesFromTypeAnnotation(typeParam.DefaultType, _referencedNames);
        }
    }

    public override void VisitVariableDeclaration(VariableDeclaration node)
    {
        using var orderProbe172 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedImportValidator.cs:173");
        orderProbe172.At(174);
        if (node.Type != null)
            CollectReferencesFromTypeAnnotation(node.Type, _referencedNames);
        orderProbe172.At(176);
        base.VisitVariableDeclaration(node);
    }

    public override void VisitTypeAlias(TypeAlias node)
    {
        using var orderProbe179 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedImportValidator.cs:180");
        orderProbe179.At(181);
        if (node.Type != null)
            CollectReferencesFromTypeAnnotation(node.Type, _referencedNames);
        orderProbe179.At(183);
        base.VisitTypeAlias(node);
    }

    public override void VisitPropertyDef(PropertyDef node)
    {
        using var orderProbe186 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedImportValidator.cs:187");
        orderProbe186.At(188);
        foreach (var decorator in node.Decorators)
            _referencedNames.Add(decorator.Name);
        orderProbe186.At(190);
        if (node.Type != null)
            CollectReferencesFromTypeAnnotation(node.Type, _referencedNames);
        orderProbe186.At(192);
        if (node.ReturnType != null)
            CollectReferencesFromTypeAnnotation(node.ReturnType, _referencedNames);
        orderProbe186.At(194);
        foreach (var param in node.Parameters)
        {
            if (param.Type != null)
                CollectReferencesFromTypeAnnotation(param.Type, _referencedNames);
        }
        orderProbe186.At(199);
        base.VisitPropertyDef(node);
    }

    public override void VisitEventDef(EventDef node)
    {
        using var orderProbe202 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedImportValidator.cs:203");
        orderProbe202.At(204);
        foreach (var decorator in node.Decorators)
            _referencedNames.Add(decorator.Name);
        orderProbe202.At(206);
        if (node.Type != null)
            CollectReferencesFromTypeAnnotation(node.Type, _referencedNames);
        orderProbe202.At(208);
        foreach (var param in node.Parameters)
        {
            if (param.Type != null)
                CollectReferencesFromTypeAnnotation(param.Type, _referencedNames);
        }
        orderProbe202.At(213);
        base.VisitEventDef(node);
    }

    public override void VisitTypeCoercion(TypeCoercion node)
    {
        using var orderProbe216 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedImportValidator.cs:217");
        orderProbe216.At(218);
        CollectReferencesFromTypeAnnotation(node.TargetType, _referencedNames);
        orderProbe216.At(219);
        base.VisitTypeCoercion(node);
    }

    public override void VisitTypeCheck(TypeCheck node)
    {
        using var orderProbe222 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedImportValidator.cs:223");
        orderProbe222.At(224);
        CollectReferencesFromTypeAnnotation(node.CheckType, _referencedNames);
        orderProbe222.At(225);
        base.VisitTypeCheck(node);
    }

    public override void VisitTryStatement(TryStatement node)
    {
        using var orderProbe228 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedImportValidator.cs:229");
        orderProbe228.At(230);
        foreach (var handler in node.Handlers)
        {
            if (handler.ExceptionType != null)
                CollectReferencesFromTypeAnnotation(handler.ExceptionType, _referencedNames);
        }
        orderProbe228.At(235);
        base.VisitTryStatement(node);
    }

    public override void VisitTryExpression(TryExpression node)
    {
        using var orderProbe238 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedImportValidator.cs:239");
        orderProbe238.At(240);
        foreach (var exceptionType in node.ExceptionTypes)
        {
            CollectReferencesFromTypeAnnotation(exceptionType, _referencedNames);
        }
        orderProbe238.At(244);
        base.VisitTryExpression(node);
    }

    /// <summary>
    /// For dotted import names like "geometry.shapes", get the top-level part ("geometry").
    /// </summary>
    private static string GetTopLevelName(string dottedName)
    {
        using var orderProbe250 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedImportValidator.cs:251");
        orderProbe250.At(252);
        var dotIndex = dottedName.IndexOf('.', StringComparison.Ordinal);
        orderProbe250.At(253);
        return dotIndex >= 0 ? dottedName[..dotIndex] : dottedName;
    }

    /// <summary>
    /// Collect references from type annotations (e.g., parameter types, return types, variable types).
    /// Imported types used in annotations should count as used.
    /// </summary>
    private static void CollectReferencesFromTypeAnnotation(TypeAnnotation typeAnnotation, HashSet<string> refs)
    {
        using var orderProbe260 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedImportValidator.cs:261");
        orderProbe260.At(262);
        var typeName = typeAnnotation.Name;
        orderProbe260.At(263);
        if (!string.IsNullOrEmpty(typeName))
        {
            using var orderProbe263 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedImportValidator.cs:264");
            orderProbe263.At(265);
            refs.Add(typeName);

            // A module-qualified annotation (`genlib.Base`, `genlib.Holder[str]`) is recorded under
            // its written dotted name, but an `import genlib` is registered under the bare module
            // name — so every annotation-only use of an imported module was reported unused
            // (SPY0452). The value positions never had the bug: `genlib.Base()` walks a MemberAccess
            // whose object is the bare Identifier. Record the top-level segment too, the same
            // reduction GetTopLevelName applies on the import side.
            orderProbe263.At(273);
            var topLevel = GetTopLevelName(typeName);
            orderProbe263.At(274);
            if (topLevel.Length != typeName.Length)
                refs.Add(topLevel);
        }

        orderProbe260.At(278);
        foreach (var typeArg in typeAnnotation.TypeArguments)
        {
            CollectReferencesFromTypeAnnotation(typeArg, refs);
        }
    }

    private record ImportInfo(string OriginalName, string LocalName, int? Line, int? Column, Text.TextSpan? Span);
}
