using System.Collections.Immutable;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Shared;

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
        _importedNames = new Dictionary<string, ImportInfo>();
        _referencedNames = new HashSet<string>();

        // First pass: collect imports from module body (imports are always top-level).
        // Unwrap suppress-decorated imports (#1124) so they are collected here and can still
        // warn SPY0452 — suppression is applied downstream by SuppressionCollector, not by making
        // the import invisible. Without this unwrap an @suppress-wrapped import with an unrelated
        // code would silently never warn.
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
                            var localName = alias.AsName ?? alias.Name;
                            _importedNames[localName] = new ImportInfo(
                                alias.Name, alias.LineStart, alias.ColumnStart, alias.Span);
                        }
                    }
                    break;

                case ImportStatement import:
                    foreach (var alias in import.Names)
                    {
                        var localName = alias.AsName ?? GetTopLevelName(alias.Name);
                        _importedNames[localName] = new ImportInfo(
                            alias.Name, alias.LineStart, alias.ColumnStart, alias.Span);
                    }
                    break;
                default:
                    // walker-default-contract: any kind not listed above is deliberately ignored by
                    // this walker (rostered in DispatchSiteInventoryTests).
                    break;
            }
        }

        // Second pass: walk all non-import AST nodes to collect references
        base.Validate(module, context);

        // A namespace import used ONLY by a bracket attribute (@[dll_import(...)]) has no identifier
        // reference, but it is what brings the attribute's type into scope. DecoratorValidator
        // (Order 60, runs before this Order 430) recorded, per bracket attribute, the imported .NET
        // namespace it resolved through. An import is used when its own namespace, spelled by
        // DottedModulePath, is one of those (#1429).
        var bracketAttributeNamespaces = new HashSet<string>(
            context.SemanticInfo.GetAllBracketAttributeResolvedNamespaces(), StringComparer.Ordinal);

        // Emit warnings for unused imports
        foreach (var (localName, info) in _importedNames)
        {
            if (_referencedNames.Contains(localName))
                continue;

            if (bracketAttributeNamespaces.Count > 0
                && bracketAttributeNamespaces.Contains(
                    ModuleIdentifiers.DottedModulePath(info.OriginalName)))
                continue;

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
        CollectDecoratorNames(node.Decorators);
        CollectReferencesFromParameters(node.Parameters);
        CollectReferencesFromTypeAnnotation(node.ReturnType);
        CollectReferencesFromTypeParameters(node.TypeParameters);
        base.VisitFunctionDef(node);
    }

    public override void VisitClassDef(ClassDef node)
    {
        CollectDecoratorNames(node.Decorators);
        foreach (var baseType in node.BaseClasses)
            CollectReferencesFromTypeAnnotation(baseType);
        CollectReferencesFromTypeParameters(node.TypeParameters);
        base.VisitClassDef(node);
    }

    public override void VisitStructDef(StructDef node)
    {
        CollectDecoratorNames(node.Decorators);
        foreach (var baseType in node.BaseClasses)
            CollectReferencesFromTypeAnnotation(baseType);
        CollectReferencesFromTypeParameters(node.TypeParameters);
        base.VisitStructDef(node);
    }

    public override void VisitInterfaceDef(InterfaceDef node)
    {
        CollectDecoratorNames(node.Decorators);
        foreach (var baseIface in node.BaseInterfaces)
            CollectReferencesFromTypeAnnotation(baseIface);
        CollectReferencesFromTypeParameters(node.TypeParameters);
        base.VisitInterfaceDef(node);
    }

    private void CollectDecoratorNames(ImmutableArray<Decorator> decorators)
    {
        foreach (var decorator in decorators)
            _referencedNames.Add(decorator.Name);
    }

    private void CollectReferencesFromParameters(ImmutableArray<Parameter> parameters)
    {
        foreach (var param in parameters)
            CollectReferencesFromTypeAnnotation(param.Type);
    }

    /// <summary>
    /// A type parameter's constraints and its PEP-696 default are type annotations like any other,
    /// but nothing walked them, so an import used ONLY in one of those positions was reported unused
    /// — <c>def widest[T: Shape](a: T)</c> and <c>class Box[T = Shape]</c> both warned. Unlike the
    /// dotted-name reduction in <see cref="CollectReferencesFromTypeAnnotation"/> this is a missing
    /// traversal, not a missing reduction: the BARE spelling was affected too, which is what a
    /// neutral control showed and what makes it a separate defect rather than the same one.
    /// </summary>
    private void CollectReferencesFromTypeParameters(ImmutableArray<TypeParameterDef> typeParameters)
    {
        foreach (var typeParam in typeParameters)
        {
            foreach (var constraint in typeParam.Constraints)
            {
                if (constraint is TypeConstraint typeConstraint)
                    CollectReferencesFromTypeAnnotation(typeConstraint.Type);
            }

            CollectReferencesFromTypeAnnotation(typeParam.DefaultType);
        }
    }

    public override void VisitVariableDeclaration(VariableDeclaration node)
    {
        CollectReferencesFromTypeAnnotation(node.Type);
        base.VisitVariableDeclaration(node);
    }

    public override void VisitTypeAlias(TypeAlias node)
    {
        CollectReferencesFromTypeAnnotation(node.Type);
        base.VisitTypeAlias(node);
    }

    public override void VisitPropertyDef(PropertyDef node)
    {
        CollectDecoratorNames(node.Decorators);
        CollectReferencesFromTypeAnnotation(node.Type);
        CollectReferencesFromTypeAnnotation(node.ReturnType);
        CollectReferencesFromParameters(node.Parameters);
        base.VisitPropertyDef(node);
    }

    public override void VisitEventDef(EventDef node)
    {
        CollectDecoratorNames(node.Decorators);
        CollectReferencesFromTypeAnnotation(node.Type);
        CollectReferencesFromParameters(node.Parameters);
        base.VisitEventDef(node);
    }

    public override void VisitTypeCoercion(TypeCoercion node)
    {
        CollectReferencesFromTypeAnnotation(node.TargetType);
        base.VisitTypeCoercion(node);
    }

    public override void VisitTypeCheck(TypeCheck node)
    {
        CollectReferencesFromTypeAnnotation(node.CheckType);
        base.VisitTypeCheck(node);
    }

    public override void VisitTryStatement(TryStatement node)
    {
        foreach (var handler in node.Handlers)
        {
            CollectReferencesFromTypeAnnotation(handler.ExceptionType);
        }
        base.VisitTryStatement(node);
    }

    public override void VisitTryExpression(TryExpression node)
    {
        foreach (var exceptionType in node.ExceptionTypes)
        {
            CollectReferencesFromTypeAnnotation(exceptionType);
        }
        base.VisitTryExpression(node);
    }

    /// <summary>
    /// For dotted import names like "geometry.shapes", get the top-level part ("geometry").
    /// </summary>
    private static string GetTopLevelName(string dottedName)
    {
        var dotIndex = dottedName.IndexOf('.', StringComparison.Ordinal);
        return dotIndex >= 0 ? dottedName[..dotIndex] : dottedName;
    }

    /// <summary>
    /// Collect references from type annotations (e.g., parameter types, return types, variable types).
    /// Imported types used in annotations should count as used.
    /// </summary>
    private void CollectReferencesFromTypeAnnotation(TypeAnnotation? typeAnnotation)
    {
        if (typeAnnotation == null)
            return;

        var typeName = typeAnnotation.Name;
        if (!string.IsNullOrEmpty(typeName))
        {
            _referencedNames.Add(typeName);

            // A module-qualified annotation (`genlib.Base`, `genlib.Holder[str]`) is recorded under
            // its written dotted name, but an `import genlib` is registered under the bare module
            // name — so every annotation-only use of an imported module was reported unused
            // (SPY0452). The value positions never had the bug: `genlib.Base()` walks a MemberAccess
            // whose object is the bare Identifier. Record the top-level segment too, the same
            // reduction GetTopLevelName applies on the import side.
            var topLevel = GetTopLevelName(typeName);
            if (topLevel.Length != typeName.Length)
                _referencedNames.Add(topLevel);
        }

        foreach (var typeArg in typeAnnotation.TypeArguments)
        {
            CollectReferencesFromTypeAnnotation(typeArg);
        }
    }

    private record ImportInfo(string OriginalName, int? Line, int? Column, Text.TextSpan? Span);
}
