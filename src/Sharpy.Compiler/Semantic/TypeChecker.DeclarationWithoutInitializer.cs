using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;

namespace Sharpy.Compiler.Semantic;

/// <summary>
/// TypeChecker partial class: R-QI (plan-777361 D7). A module variable, a <c>@static</c> field, and a
/// module or <c>@static</c> auto-property declared with no initializer is SPY0620 at its declaration,
/// whatever its declared type and host: nothing assigns that storage before its first read, so the read
/// would show a CLR default nobody wrote (rule N3). An instance field (a constructor gives it its value),
/// a local (definite assignment) and a property made only of accessor bodies (no storage) are untouched;
/// an <c>auto</c> declaration with no initializer keeps SPY0240.
/// </summary>
/// <remarks>
/// One producer. The declaration's kind and host come from its SYMBOL — the module variable
/// NameResolver declared for it, the field's or property's own record and its <c>IsStatic</c>, the
/// module property's <c>IsModuleProperty</c> — never from a name list; whether the storage has an
/// initializer is <see cref="StaticStorageFacts"/>' classification, the one <c>CodeGenInfoComputer</c>
/// records (<see cref="StaticStorage.Plain"/> is a value with none). A declaration that owns no symbol
/// (a second module declaration of the name, #2125's; a member the seam refused) keeps today's verdict.
/// </remarks>
internal partial class TypeChecker
{
    /// <summary>
    /// SPY0620 for <paramref name="varDecl"/> when it declares module or <c>@static</c> storage with no
    /// initializer. Called from <see cref="CheckVariableDeclaration"/> once the declared type resolved
    /// (an unresolved annotation was already reported, and <c>auto</c> is SPY0240's).
    /// </summary>
    private void RefuseStorageWithoutInitializer(VariableDeclaration varDecl, SemanticType declaredType)
    {
        if (varDecl.IsConst || declaredType is UnknownType
            || StaticStorageFacts.Classify(varDecl.InitialValue != null, isCSharpConst: false) != StaticStorage.Plain)
            return;

        string? kind = null;
        if (IsModuleVariableDeclaration(varDecl) && DeclaredModuleVariable(varDecl) != null)
            kind = "Module variable";
        else if (_currentClass?.Fields.FirstOrDefault(f => f.IsDeclaredAt(varDecl)) is { IsStatic: true, IsConstant: false })
            kind = "'@static' field";

        if (kind != null)
            ReportDeclarationWithoutInitializer(kind, prefix: "", varDecl.Name, declaredType,
                varDecl.LineStart, varDecl.ColumnStart, varDecl.Span);
    }

    /// <summary>
    /// SPY0620 for a module auto-property with no initializer on any of its auto halves (split
    /// accessors are one property), reported once, at its first auto half.
    /// </summary>
    private void RefuseModulePropertyWithoutInitializer(PropertyDef propDef, VariableSymbol propSymbol, SemanticType propertyType)
    {
        if (!propSymbol.IsModuleProperty || _loadTimeModuleBody.IsDefault)
            return;
        var halves = _loadTimeModuleBody.Select(s => s.UnwrapDecorated()).OfType<PropertyDef>()
            .Where(p => p.MemberKey() == propDef.MemberKey());
        RefusePropertyWithoutInitializer(propDef, halves, "Module property", propertyType);
    }

    /// <summary>
    /// SPY0620 for a <c>@static</c> auto-property of the current type with no initializer on any of
    /// its auto halves, reported once, at its first auto half. An instance property is untouched, and so
    /// is a property one of whose halves the member seam refused: the name already has its one verdict
    /// (SPY0204, SPY0617), and the property it would have been is not decided.
    /// </summary>
    private void RefuseStaticPropertyWithoutInitializer(PropertyDef propDef, PropertySymbol? propSymbol, SemanticType propertyType)
    {
        if (_currentClass is not { } host || propSymbol is not { IsStatic: true } || _currentTypeBody.IsDefault)
            return;
        var halves = _currentTypeBody.OfType<PropertyDef>().Where(p => p.MemberKey() == propDef.MemberKey()).ToList();
        if (halves.Any(host.RefusedDeclarations.Contains))
            return;
        RefusePropertyWithoutInitializer(propDef, halves, "'@static' property", propertyType);
    }

    private void RefusePropertyWithoutInitializer(PropertyDef propDef, IEnumerable<PropertyDef> halves, string kind,
        SemanticType propertyType)
    {
        var defs = halves.ToList();
        if (propertyType is UnknownType || StaticStorageFacts.ForProperty(defs) != StaticStorage.Plain)
            return;
        // Once per property: at its first auto half, the one this check is running for.
        if (!ReferenceEquals(defs.FirstOrDefault(d => !d.IsFunctionStyle), propDef))
            return;
        ReportDeclarationWithoutInitializer(kind, prefix: "property ", propDef.Name, propertyType,
            propDef.LineStart, propDef.ColumnStart, propDef.Span);
    }

    private void ReportDeclarationWithoutInitializer(string kind, string prefix, string name, SemanticType declaredType,
        int line, int column, Text.TextSpan? span)
    {
        var declared = $"{prefix}{name}: {declaredType.GetDisplayName()}";
        var absent = declaredType is NullableType ? $"'{declared} = None'" : $"'{declared} | None = None'";
        AddError(
            $"{kind} '{name}' is declared without an initializer: nothing assigns it before it is read, so the " +
            $"read would see a default value nobody wrote. Give it a value, '{declared} = <value>', " +
            $"or make the absence explicit, {absent}",
            line, column, code: DiagnosticCodes.SemanticOverflow.DeclarationWithoutInitializer, span: span);
    }
}
