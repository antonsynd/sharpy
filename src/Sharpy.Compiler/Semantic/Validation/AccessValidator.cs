using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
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

    // The type whose body is being walked; null at module level.
    private TypeSymbol? _currentClass;

    public override void Validate(Module module, SemanticContext context)
    {
        // A visitor that threw did not restore the field, and the pipeline goes on after SPY0909.
        _currentClass = null;
        _storeTargets.Clear();
        context.Logger.LogDebug("Starting access validation");
        base.Validate(module, context);
    }

    public override void VisitClassDef(ClassDef node)
    {
        // One resolution, shared with every other validator (#1461). The hand-rolled
        // fallback over the enclosing type's NestedTypes that used to sit here is deleted rather
        // than left beside it: this validator had independently arrived at the right answer for
        // nested classes while eleven others had not, and two spellings of one resolution is how
        // the answers drift apart.
        VisitTypeBody(node, node.Name);
    }

    public override void VisitStructDef(StructDef node) => VisitTypeBody(node, node.Name);

    // A union's methods and an interface's default methods are inside their own hierarchy exactly
    // like a class's (#2041): without these arms `_currentClass` inside the body is null
    // (or the ENCLOSING class, for a nested union), so `self._m()` was refused as an outside access.
    public override void VisitUnionDef(UnionDef node) => VisitTypeBody(node, node.Name);

    public override void VisitInterfaceDef(InterfaceDef node) => VisitTypeBody(node, node.Name);

    private void VisitTypeBody(Statement node, string name)
    {
        var enclosing = _currentClass;
        _currentClass = Context.LookupDeclaredType(node, name);
        VisitStatement(node);
        _currentClass = enclosing;
    }

    /// <summary>The member accesses that a node visited so far stores to, and whether it reads them too.</summary>
    private readonly Dictionary<MemberAccess, bool> _storeTargets = new(ReferenceEqualityComparer.Instance);

    public override void Visit(Node node)
    {
        foreach (var target in InitializerCycleValidator.StoreTargetsOf(node))
            CollectStoreTargets(target, isRead: node is Assignment { Operator: not AssignmentOperator.Assign });
        base.Visit(node);
    }

    private void CollectStoreTargets(Expression target, bool isRead)
    {
        if (InitializerCycleValidator.StoreTargetParts(target) is { } parts)
        {
            foreach (var part in parts)
                CollectStoreTargets(part, isRead);
        }
        else if (target is MemberAccess access)
        {
            _storeTargets[access] = isRead;
        }
    }

    public override void VisitMemberAccess(MemberAccess node)
    {
        ValidateMemberAccess(node);
        base.VisitMemberAccess(node);
    }

    /// <returns>Whether the access was refused.</returns>
    private bool ValidateModuleMember(MemberAccess memberAccess, bool stores)
    {
        // A module FUNCTION or PROPERTY reached by qualification has the access level a from-import of
        // it reads (#2033). This is the only refusal of a private one (`lib.__g()`): it is emitted
        // `internal`, so that the module's own classes reach it (#2998), and C# lets every module of
        // the assembly read it. Module variables and types are emitted public whatever their spelling,
        // so `lib.__w` runs today and is not refused here (its from-import twin still is — reported).
        var receiverModule = (Context.SemanticInfo.GetExpressionType(memberAccess.Object) as ModuleType)?.Symbol
            ?? (memberAccess.Object is Identifier moduleId
                ? (Context.SemanticInfo.GetIdentifierSymbol(moduleId) ?? Context.SymbolTable.Lookup(moduleId.Name)) as ModuleSymbol
                : null);
        if (receiverModule is { IsNetModule: false } module
            && module.Exports.TryGetValue(memberAccess.Member, out var moduleMember)
            && moduleMember is FunctionSymbol or VariableSymbol { IsModuleProperty: true }
            && LevelOf(moduleMember) == AccessLevel.Private)
        {
            AddError(
                $"Cannot access private symbol '{memberAccess.Member}' of module '{module.Name}'",
                memberAccess, code: DiagnosticCodes.Semantic.AccessViolation);
            return true;
        }

        return false;

        AccessLevel LevelOf(Symbol member)
            => stores && member is VariableSymbol { PropertySetterAccessLevel: { } setter }
                ? setter
                : AccessLevelConventions.OfModuleMember(member);
    }

    private void ValidateMemberAccess(MemberAccess memberAccess)
    {
        // A module property has an access level per accessor: a store asks for the setter's, a read for the
        // getter's, an augmented store for both.
        var isStored = _storeTargets.TryGetValue(memberAccess, out var isRead);
        if ((isStored && ValidateModuleMember(memberAccess, stores: true))
            || ((!isStored || isRead) && ValidateModuleMember(memberAccess, stores: false)))
        {
            return;
        }

        // Get the type of the object being accessed
        var objectType = Context.SemanticInfo.GetExpressionType(memberAccess.Object);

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
        // A decorator's explicit level wins over the name-based convention, which an escaped
        // declaration does not carry (#2033).
        var memberSymbol = FindMemberSymbol(memberName, owningType);
        var accessLevel = memberSymbol?.ExplicitAccessLevel
            ?? AccessLevelConventions.FromName(
                memberName, IsMemberNameBacktickEscaped(memberName, owningType, memberSymbol));

        switch (accessLevel)
        {
            case AccessLevel.Private:
                if (_currentClass != owningType &&
                    !IsNestedWithin(_currentClass, owningType))
                {
                    AddError(
                        $"Cannot access private member '{memberName}' of '{owningType.Name}' from outside the class",
                        lineStart, columnStart, code: DiagnosticCodes.Semantic.AccessViolation,
                        span: span);
                }
                break;

            case AccessLevel.Protected:
                if (_currentClass == null ||
                    (!IsInHierarchy(_currentClass, owningType) &&
                     !IsNestedWithin(_currentClass, owningType)))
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
        => owningType.Methods.FirstOrDefault(m => m.Name == memberName)
            ?? (Symbol?)owningType.Fields.FirstOrDefault(f => f.Name == memberName)
            ?? owningType.NestedTypes.FirstOrDefault(n => n.Name == memberName);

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
