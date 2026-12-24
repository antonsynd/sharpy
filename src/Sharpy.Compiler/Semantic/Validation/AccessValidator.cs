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
        using var orderProbe26 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("AccessValidator.cs:27");
        orderProbe26.At(28);
        _logger = context.Logger;
        orderProbe26.At(29);
        _logger.LogDebug("Starting access validation");
        orderProbe26.At(30);
        base.Validate(module, context);
    }

    public override void VisitClassDef(ClassDef node)
    {
        using var orderProbe33 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("AccessValidator.cs:34");
        // One resolution, shared with every other validator (#1461). The hand-rolled
        // `Traversal.CurrentClass?.NestedTypes` fallback that used to sit here is deleted rather
        // than left beside it: this validator had independently arrived at the right answer for
        // nested classes while eleven others had not, and two spellings of one resolution is how
        // the answers drift apart.
        orderProbe33.At(40);
        var classSymbol = Context.LookupDeclaredType(node, node.Name);
        orderProbe33.At(41);
        using (Context.Traversal.EnterClass(classSymbol))
        {
            base.VisitClassDef(node);
        }
    }

    public override void VisitStructDef(StructDef node)
    {
        using var orderProbe47 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("AccessValidator.cs:48");
        orderProbe47.At(49);
        var structSymbol = Context.LookupDeclaredType(node, node.Name);
        orderProbe47.At(50);
        using (Context.Traversal.EnterClass(structSymbol))
        {
            base.VisitStructDef(node);
        }
    }

    // A union's methods and an interface's default methods are inside their own hierarchy exactly
    // like a class's (#2041): without these arms `Traversal.CurrentClass` inside the body is null
    // (or the ENCLOSING class, for a nested union), so `self._m()` was refused as an outside access.
    public override void VisitUnionDef(UnionDef node)
    {
        using var orderProbe59 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("AccessValidator.cs:60");
        orderProbe59.At(61);
        var unionSymbol = Context.LookupDeclaredType(node, node.Name);
        orderProbe59.At(62);
        using (Context.Traversal.EnterClass(unionSymbol))
        {
            base.VisitUnionDef(node);
        }
    }

    public override void VisitInterfaceDef(InterfaceDef node)
    {
        using var orderProbe68 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("AccessValidator.cs:69");
        orderProbe68.At(70);
        var interfaceSymbol = Context.LookupDeclaredType(node, node.Name);
        orderProbe68.At(71);
        using (Context.Traversal.EnterClass(interfaceSymbol))
        {
            base.VisitInterfaceDef(node);
        }
    }

    public override void VisitMemberAccess(MemberAccess node)
    {
        using var orderProbe77 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("AccessValidator.cs:78");
        orderProbe77.At(79);
        ValidateMemberAccess(node);
        orderProbe77.At(80);
        base.VisitMemberAccess(node);
    }

    private void ValidateMemberAccess(MemberAccess memberAccess)
    {
        using var orderProbe83 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("AccessValidator.cs:84");
        // Get the type of the object being accessed
        orderProbe83.At(86);
        var objectType = Context.SemanticInfo.GetExpressionType(memberAccess.Object);

        // A module FUNCTION reached by qualification has the access level it is emitted with — the
        // level a from-import of it reads (#2033). A private one (`__g`) was refused as
        // `from lib import __g` (SPY0283) but reached codegen as `lib.__g()` and failed behind
        // SPY0908 CS0122. Module variables and types are emitted public whatever their spelling, so
        // `lib.__w` runs today and is not refused here (its from-import twin still is — reported).
        orderProbe83.At(93);
        var receiverModule = (objectType as ModuleType)?.Symbol
            ?? (memberAccess.Object is Identifier moduleId
                ? (Context.SemanticInfo.GetIdentifierSymbol(moduleId) ?? Context.SymbolTable.Lookup(moduleId.Name)) as ModuleSymbol
                : null);
        orderProbe83.At(97);
        if (receiverModule is { IsNetModule: false } module
            && module.Exports.TryGetValue(memberAccess.Member, out var moduleMember)
            && moduleMember is FunctionSymbol
            && AccessLevelConventions.OfModuleMember(moduleMember) == AccessLevel.Private)
        {
            using var orderProbe100 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("AccessValidator.cs:101");
            orderProbe100.At(102);
            AddError(
                $"Cannot access private symbol '{memberAccess.Member}' of module '{module.Name}'",
                memberAccess.LineStart, memberAccess.ColumnStart, code: DiagnosticCodes.Semantic.AccessViolation,
                span: memberAccess.Span);
            orderProbe100.At(106);
            return;
        }

        // Get the owning type symbol
        orderProbe83.At(110);
        TypeSymbol? owningType = null;
        orderProbe83.At(111);
        if (objectType is UserDefinedType udt)
        {
            owningType = udt.Symbol ?? Context.SymbolTable.LookupType(udt.Name);
        }
        else if (memberAccess.Object is Identifier objectId)
        {
            owningType = Context.SymbolTable.LookupType(objectId.Name);
        }

        orderProbe83.At(120);
        if (owningType == null)
            return;

        orderProbe83.At(123);
        ValidateMemberAccess(memberAccess.Member, owningType,
            memberAccess.LineStart, memberAccess.ColumnStart, memberAccess.Span);
    }

    private void ValidateMemberAccess(string memberName, TypeSymbol owningType, int? lineStart, int? columnStart,
        TextSpan? span = null)
    {
        using var orderProbe128 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("AccessValidator.cs:129");
        // Try to find the member symbol for explicit access level override
        orderProbe128.At(131);
        var memberSymbol = FindMemberSymbol(memberName, owningType);
        orderProbe128.At(132);
        var accessLevel = DetermineAccessLevel(
            memberName, memberSymbol, IsMemberNameBacktickEscaped(memberName, owningType, memberSymbol));

        orderProbe128.At(135);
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
        using var orderProbe166 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("AccessValidator.cs:167");
        // If the symbol has an explicit access level from a decorator, use it
        orderProbe166.At(169);
        if (symbol?.ExplicitAccessLevel != null)
            return symbol.ExplicitAccessLevel.Value;

        // Fall back to name-based convention — which an escaped declaration does not carry (#2033)
        orderProbe166.At(173);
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
        using var orderProbe189 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("AccessValidator.cs:190");
        // Check methods
        orderProbe189.At(192);
        var method = owningType.Methods.FirstOrDefault(m => m.Name == memberName);
        orderProbe189.At(193);
        if (method != null)
            return method;

        // Check fields
        orderProbe189.At(197);
        var field = owningType.Fields.FirstOrDefault(f => f.Name == memberName);
        orderProbe189.At(198);
        if (field != null)
            return field;

        // Check nested types
        orderProbe189.At(202);
        var nestedType = owningType.NestedTypes.FirstOrDefault(n => n.Name == memberName);
        orderProbe189.At(203);
        if (nestedType != null)
            return nestedType;

        orderProbe189.At(206);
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
        using var orderProbe215 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("AccessValidator.cs:216");
        orderProbe215.At(217);
        if (currentClass == targetClass)
            return true;

        // Check if currentClass is a subclass of targetClass
        orderProbe215.At(221);
        foreach (var ancestor in TypeHierarchyService.GetAllBaseTypes(currentClass, Context.SemanticBinding))
        {
            if (TypeHierarchyService.IsSameType(ancestor, targetClass))
                return true;
        }

        // Check if targetClass is a subclass of currentClass
        orderProbe215.At(228);
        foreach (var ancestor in TypeHierarchyService.GetAllBaseTypes(targetClass, Context.SemanticBinding))
        {
            if (TypeHierarchyService.IsSameType(ancestor, currentClass))
                return true;
        }

        orderProbe215.At(234);
        return false;
    }

    private static bool IsNestedWithin(TypeSymbol? currentClass, TypeSymbol owningType)
    {
        using var orderProbe237 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("AccessValidator.cs:238");
        orderProbe237.At(239);
        var declaring = currentClass?.DeclaringType;
        orderProbe237.At(240);
        while (declaring != null)
        {
            using var orderProbe240 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("AccessValidator.cs:241");
            orderProbe240.At(242);
            if (ReferenceEquals(declaring, owningType) || declaring.Name == owningType.Name)
                return true;
            orderProbe240.At(244);
            declaring = declaring.DeclaringType;
        }
        orderProbe237.At(246);
        return false;
    }
}
