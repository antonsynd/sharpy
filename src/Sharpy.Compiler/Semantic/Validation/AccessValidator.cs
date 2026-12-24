using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Shared;
using Sharpy.Compiler.Text;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Validates access level rules in Sharpy code:
/// - Private members (__name) only accessible within the same class
/// - Protected members (_name) only accessible within class hierarchy
/// - Public members accessible everywhere
///
/// This is the pipeline-compatible version of AccessValidator.
/// Unlike the legacy version which is called during expression type-checking,
/// this validator performs a post-pass over the AST.
/// </summary>
internal class AccessValidator : ValidatingAstWalker
{
    public override string Name => "AccessValidator";
    public override int Order => 450; // After control flow (400)

    private ICompilerLogger _logger = NullLogger.Instance;

    public override void Validate(Module module, SemanticContext context)
    {
        _logger = context.Logger;
        _logger.LogDebug("Starting access validation");
        base.Validate(module, context);
    }

    public override void VisitClassDef(ClassDef node)
    {
        // One resolution, shared with every other validator (#1461). The hand-rolled
        // `Traversal.CurrentClass?.NestedTypes` fallback that used to sit here is deleted rather
        // than left beside it: this validator had independently arrived at the right answer for
        // nested classes while eleven others had not, and two spellings of one resolution is how
        // the answers drift apart.
        var classSymbol = Context.LookupDeclaredType(node, node.Name);
        using (Context.Traversal.EnterClass(classSymbol))
        {
            if (MutationSwitch.On(0)) base.VisitClassDef(node);
        }
    }

    public override void VisitStructDef(StructDef node)
    {
        var structSymbol = Context.LookupDeclaredType(node, node.Name);
        using (Context.Traversal.EnterClass(structSymbol))
        {
            if (MutationSwitch.On(1)) base.VisitStructDef(node);
        }
    }

    // A union's methods and an interface's default methods are inside their own hierarchy exactly
    // like a class's (#2041): without these arms `Traversal.CurrentClass` inside the body is null
    // (or the ENCLOSING class, for a nested union), so `self._m()` was refused as an outside access.
    public override void VisitUnionDef(UnionDef node)
    {
        var unionSymbol = Context.LookupDeclaredType(node, node.Name);
        using (Context.Traversal.EnterClass(unionSymbol))
        {
            if (MutationSwitch.On(2)) base.VisitUnionDef(node);
        }
    }

    public override void VisitInterfaceDef(InterfaceDef node)
    {
        var interfaceSymbol = Context.LookupDeclaredType(node, node.Name);
        using (Context.Traversal.EnterClass(interfaceSymbol))
        {
            if (MutationSwitch.On(3)) base.VisitInterfaceDef(node);
        }
    }

    public override void VisitMemberAccess(MemberAccess node)
    {
        ValidateMemberAccess(node);
        if (MutationSwitch.On(4)) base.VisitMemberAccess(node);
    }

    private void ValidateMemberAccess(MemberAccess memberAccess)
    {
        // Get the type of the object being accessed
        var objectType = Context.SemanticInfo.GetExpressionType(memberAccess.Object);

        // A module FUNCTION reached by qualification has the access level it is emitted with — the
        // level a from-import of it reads (#2033). A private one (`__g`) was refused as
        // `from lib import __g` (SPY0283) but reached codegen as `lib.__g()` and failed behind
        // SPY0908 CS0122. Module variables and types are emitted public whatever their spelling, so
        // `lib.__w` runs today and is not refused here (its from-import twin still is — reported).
        var receiverModule = (objectType as ModuleType)?.Symbol
            ?? (memberAccess.Object is Identifier moduleId
                ? (Context.SemanticInfo.GetIdentifierSymbol(moduleId) ?? Context.SymbolTable.Lookup(moduleId.Name)) as ModuleSymbol
                : null);
        if (receiverModule is { IsNetModule: false } module
            && module.Exports.TryGetValue(memberAccess.Member, out var moduleMember)
            && moduleMember is FunctionSymbol
            && AccessLevelConventions.OfModuleMember(moduleMember) == AccessLevel.Private)
        {
            AddError(
                $"Cannot access private symbol '{memberAccess.Member}' of module '{module.Name}'",
                memberAccess.LineStart, memberAccess.ColumnStart, code: DiagnosticCodes.Semantic.AccessViolation,
                span: memberAccess.Span);
            return;
        }

        // Get the owning type symbol
        TypeSymbol? owningType = null;
        if (objectType is UserDefinedType udt)
        {
            owningType = udt.Symbol ?? Context.SymbolTable.LookupType(udt.Name);
        }
        else if (memberAccess.Object is Identifier objectId)
        {
            owningType = Context.SymbolTable.LookupType(objectId.Name);
        }

        if (owningType == null)
            return;

        ValidateMemberAccess(memberAccess.Member, owningType,
            memberAccess.LineStart, memberAccess.ColumnStart, memberAccess.Span);
    }

    private void ValidateMemberAccess(string memberName, TypeSymbol owningType, int? lineStart, int? columnStart,
        TextSpan? span = null)
    {
        // Try to find the member symbol for explicit access level override
        var memberSymbol = FindMemberSymbol(memberName, owningType);
        var accessLevel = DetermineAccessLevel(
            memberName, memberSymbol, IsMemberNameBacktickEscaped(memberName, owningType, memberSymbol));

        switch (accessLevel)
        {
            case AccessLevel.Private:
                if (Context.Traversal.CurrentClass != owningType &&
                    !IsNestedWithin(Context.Traversal.CurrentClass, owningType))
                {
                    AddError(
                        $"Cannot access private member '{memberName}' of '{owningType.Name}' from outside the class",
                        lineStart, columnStart, code: DiagnosticCodes.Semantic.AccessViolation,
                        span: span);
                }
                break;

            case AccessLevel.Protected:
                if (Context.Traversal.CurrentClass == null ||
                    (!IsInHierarchy(Context.Traversal.CurrentClass, owningType) &&
                     !IsNestedWithin(Context.Traversal.CurrentClass, owningType)))
                {
                    AddError(
                        $"Cannot access protected member '{memberName}' of '{owningType.Name}' from outside the class hierarchy",
                        lineStart, columnStart, code: DiagnosticCodes.Semantic.AccessViolation,
                        span: span);
                }
                break;

            case AccessLevel.Public:
                // Public members accessible everywhere
                break;
        }
    }

    private AccessLevel DetermineAccessLevel(string name, Symbol? symbol, bool isBacktickEscaped)
    {
        // If the symbol has an explicit access level from a decorator, use it
        if (symbol?.ExplicitAccessLevel != null)
            return symbol.ExplicitAccessLevel.Value;

        // Fall back to name-based convention — which an escaped declaration does not carry (#2033)
        return AccessLevelConventions.FromName(name, isBacktickEscaped);
    }

    /// <summary>
    /// Whether the member's DECLARATION spelled its name with backticks (a literal, public). Properties
    /// and events are not <see cref="Symbol"/>s, so they are consulted by name beside the symbol.
    /// </summary>
    private static bool IsMemberNameBacktickEscaped(string memberName, TypeSymbol owningType, Symbol? symbol)
        => symbol?.IsNameBacktickEscaped
            ?? owningType.FindOwnProperty(memberName)?.IsNameBacktickEscaped
            ?? owningType.Events.FirstOrDefault(e => e.Name == memberName)?.IsNameBacktickEscaped
            ?? false;

    /// <summary>
    /// Finds the symbol for a member in the owning type (method, field, property, or event).
    /// </summary>
    private static Symbol? FindMemberSymbol(string memberName, TypeSymbol owningType)
    {
        // Check methods
        var method = owningType.Methods.FirstOrDefault(m => m.Name == memberName);
        if (method != null)
            return method;

        // Check fields
        var field = owningType.Fields.FirstOrDefault(f => f.Name == memberName);
        if (field != null)
            return field;

        // Check nested types
        var nestedType = owningType.NestedTypes.FirstOrDefault(n => n.Name == memberName);
        if (nestedType != null)
            return nestedType;

        return null;
    }

    /// <summary>
    /// Check whether two types are in the same class hierarchy (one inherits from the other).
    /// Only walks the base class chain — interface relationships do not grant protected access.
    /// Does not use <see cref="TypeHierarchyService.InheritsFrom"/> because that also checks
    /// interfaces, which would incorrectly grant protected access through interface relationships.
    /// </summary>
    private bool IsInHierarchy(TypeSymbol currentClass, TypeSymbol targetClass)
    {
        if (currentClass == targetClass)
            return true;

        // Check if currentClass is a subclass of targetClass
        foreach (var ancestor in TypeHierarchyService.GetAllBaseTypes(currentClass, Context.SemanticBinding))
        {
            if (TypeHierarchyService.IsSameType(ancestor, targetClass))
                return true;
        }

        // Check if targetClass is a subclass of currentClass
        foreach (var ancestor in TypeHierarchyService.GetAllBaseTypes(targetClass, Context.SemanticBinding))
        {
            if (TypeHierarchyService.IsSameType(ancestor, currentClass))
                return true;
        }

        return false;
    }

    private static bool IsNestedWithin(TypeSymbol? currentClass, TypeSymbol owningType)
    {
        var declaring = currentClass?.DeclaringType;
        while (declaring != null)
        {
            if (ReferenceEquals(declaring, owningType) || declaring.Name == owningType.Name)
                return true;
            declaring = declaring.DeclaringType;
        }
        return false;
    }
}
