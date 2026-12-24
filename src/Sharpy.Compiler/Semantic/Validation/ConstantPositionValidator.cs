using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Shared;
using Sharpy.Compiler.Text;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// One validator for every constant position — def/lambda/__init__/dataclass parameter defaults,
/// bracket-attribute arguments, and match-case constant patterns — replacing the former per-default
/// validator (deleted, #1949) and absorbing <c>DecoratorValidator.ValidateDecoratorArgumentsAreConstants</c>.
///
/// <para>The classifier reads the SHAPE of the expression; two facts a shape alone cannot carry are
/// supplied by the caller:
/// <list type="bullet">
/// <item><c>constResolver</c> — whether an <see cref="Identifier"/> names a compile-time constant.
/// Uses <see cref="SemanticInfo.GetIdentifierSymbol"/> (scope-correct, set during type checking) rather
/// than <c>SymbolTable.Lookup</c> (scope-blind).</item>
/// <item><c>operatorLowersToConstant</c> — whether an operator node lowers to a C# constant operator.
/// Reuses <see cref="ConstEligibility.LowersToConstantExpression(Expression, SemanticInfo)"/>.</item>
/// </list>
/// </para>
/// </summary>
internal class ConstantPositionValidator : ValidatingAstWalker
{
    public override string Name => "ConstantPositionValidator";
    // The one constant-position validator the default pipeline registers, in the slot the superseded
    // per-default validator used to occupy (deleted, #1949).
    public override int Order => 250; // Before type checking (300)

    private ICompilerLogger _logger = NullLogger.Instance;

    public override void Validate(Module module, SemanticContext context)
    {
        _logger = context.Logger;
        _logger.LogDebug("Starting constant-position validation");
        _orderScopeAmbiguityPositions = null;

        base.Validate(module, context);
    }

    /// <summary>
    /// The positions of the checker's SPY0619 errors (N2), read from the diagnostics once per run, on first need
    /// (<see cref="ReadsOrderScopeAmbiguity"/>). Only the TypeChecker reports SPY0619, and it has finished before any
    /// validator runs, so the set is whole when it is built.
    /// </summary>
    private HashSet<(int Line, int Column)>? _orderScopeAmbiguityPositions;

    private HashSet<(int Line, int Column)> OrderScopeAmbiguityPositions()
    {
        if (_orderScopeAmbiguityPositions != null)
            return _orderScopeAmbiguityPositions;

        var positions = new HashSet<(int Line, int Column)>();
        foreach (var error in Context.Diagnostics.GetErrors())
        {
            if (error.Code == DiagnosticCodes.SemanticOverflow.OrderScopeAmbiguousRead
                && error.Line is { } line && error.Column is { } column)
                positions.Add((line, column));
        }

        return _orderScopeAmbiguityPositions = positions;
    }

    // ── Parameter defaults ──────────────────────────────────────────────

    public override void VisitFunctionDef(FunctionDef node)
    {
        ValidateFunctionDefaults(node);
        ValidateBracketAttributeArguments(node.Decorators);
        if (MutationSwitch.On(29)) base.VisitFunctionDef(node);
    }

    public override void VisitLambdaExpression(LambdaExpression node)
    {
        ValidateLambdaDefaults(node);
        if (MutationSwitch.On(30)) base.VisitLambdaExpression(node);
    }

    public override void VisitClassDef(ClassDef node)
    {
        _enclosingTypes.Push(Context.DeclaredTypes?.SymbolFor(node, node.Name, Context.SymbolTable));
        ValidateDataclassFieldDefaults(node);
        ValidateBracketAttributeArguments(node.Decorators);
        if (MutationSwitch.On(31)) base.VisitClassDef(node);
        _enclosingTypes.Pop();
    }

    public override void VisitStructDef(StructDef node)
    {
        _enclosingTypes.Push(Context.DeclaredTypes?.SymbolFor(node, node.Name, Context.SymbolTable));
        ValidateStructFieldDefaults(node);
        ValidateBracketAttributeArguments(node.Decorators);
        if (MutationSwitch.On(32)) base.VisitStructDef(node);
        _enclosingTypes.Pop();
    }

    /// <summary>
    /// The class or struct whose body the walk is in, innermost on top — what a default's bare
    /// identifier is a member of (<see cref="ReadsRefusedInstanceMember"/>).
    /// </summary>
    private readonly Stack<TypeSymbol?> _enclosingTypes = new();

    // An interface and a union are type bodies too (plan-777361 D8, A10): a default in one of their methods that reads
    // an instance member the checker refused is that refusal's alone, as in a class or a struct.
    public override void VisitInterfaceDef(InterfaceDef node)
    {
        _enclosingTypes.Push(Context.DeclaredTypes?.SymbolFor(node, node.Name, Context.SymbolTable));
        ValidateBracketAttributeArguments(node.Decorators);
        if (MutationSwitch.On(33)) base.VisitInterfaceDef(node);
        _enclosingTypes.Pop();
    }

    public override void VisitUnionDef(UnionDef node)
    {
        _enclosingTypes.Push(Context.DeclaredTypes?.SymbolFor(node, node.Name, Context.SymbolTable));
        if (MutationSwitch.On(34)) base.VisitUnionDef(node);
        _enclosingTypes.Pop();
    }

    public override void VisitEnumDef(EnumDef node)
    {
        ValidateBracketAttributeArguments(node.Decorators);
        ValidateEnumMemberValues(node);
        if (MutationSwitch.On(35)) base.VisitEnumDef(node);
    }

    public override void VisitPropertyDef(PropertyDef node)
    {
        ValidateBracketAttributeArguments(node.Decorators);
        if (MutationSwitch.On(36)) base.VisitPropertyDef(node);
    }

    public override void VisitEventDef(EventDef node)
    {
        ValidateBracketAttributeArguments(node.Decorators);
        if (MutationSwitch.On(37)) base.VisitEventDef(node);
    }

    public override void VisitVariableDeclaration(VariableDeclaration node)
    {
        ValidateBracketAttributeArguments(node.Decorators);
        if (MutationSwitch.On(38)) base.VisitVariableDeclaration(node);
    }

    // ── Match-case constant patterns ────────────────────────────────────

    public override void VisitBindingPattern(BindingPattern node)
    {
        ValidateConstantPattern(node);
        if (MutationSwitch.On(39)) base.VisitBindingPattern(node);
    }

    // ── DefaultSlot machinery ───────────────────────────────────────────

    /// <summary>
    /// One constant-position slot — a def/lambda parameter or a <c>@dataclass</c> field. The hosts
    /// share every rule; they differ only in how a diagnostic names the slot (<see cref="Subject"/>
    /// in <see cref="Host"/>), the noun the None steer uses, and where the steer says to initialize
    /// instead (<see cref="BodySteer"/>).
    /// </summary>
    private sealed record DefaultSlot(
        string Name,
        TypeAnnotation? Type,
        Expression DefaultValue,
        int LineStart,
        int ColumnStart,
        TextSpan? Span,
        string Subject,
        string Host,
        string Noun,
        string BodySteer,
        string CaseConstructorSteer,
        string Lead = "Default value for");

    private static DefaultSlot ParameterSlot(Parameter param, string functionName) => new(
        param.Name,
        param.Type,
        param.DefaultValue!,
        param.LineStart,
        param.ColumnStart,
        param.Span,
        Subject: $"parameter '{param.Name}'",
        Host: $"function '{functionName}'",
        Noun: "parameter",
        BodySteer: "the function body",
        CaseConstructorSteer:
            $"Use 'def {functionName}({param.Name}: {TypeSpelling(param.Type)} = None()) -> ...: {param.Name} ??= Some(...)' instead.");

    private static DefaultSlot DataclassFieldSlot(VariableDeclaration field, string className) => new(
        field.Name,
        field.Type,
        field.InitialValue!,
        field.LineStart,
        field.ColumnStart,
        field.Span,
        Subject: $"field '{field.Name}'",
        Host: $"dataclass '{className}'",
        Noun: "field",
        BodySteer: "__post_init__",
        CaseConstructorSteer:
            $"Use '{field.Name}: {TypeSpelling(field.Type)} = None()' and assign 'self.{field.Name} ??= Some(...)' in __post_init__ instead.");

    /// <summary>
    /// A <c>struct</c> field default is the same constant-position slot a dataclass field is
    /// (#1684): the synthesized struct constructor (<c>GenerateStructAutoConstructors</c>) hands the
    /// field's initializer to the same <c>GenerateParameterDefault</c> a def/lambda/dataclass default
    /// uses, so an unvalidated default reached Roslyn as a parameter default and ICEd CS1736 while
    /// its dataclass twin was a clean SPY0400/SPY0401. Structs have no <c>__post_init__</c> hook, so
    /// the steer names an explicit <c>__init__</c> instead — defining one suppresses
    /// <see cref="ValidateStructFieldDefaults"/> entirely (the field becomes an ordinary
    /// constructor-body assignment, where any expression is legal).
    /// </summary>
    private static DefaultSlot StructFieldSlot(VariableDeclaration field, string structName) => new(
        field.Name,
        field.Type,
        field.InitialValue!,
        field.LineStart,
        field.ColumnStart,
        field.Span,
        Subject: $"field '{field.Name}'",
        Host: $"struct '{structName}'",
        Noun: "field",
        BodySteer: "__init__",
        CaseConstructorSteer:
            $"Use '{field.Name}: {TypeSpelling(field.Type)} = None()' and assign 'self.{field.Name} ??= Some(...)' in __init__ instead.");

    /// <summary>
    /// An int enum's member value is a C# enum member's initializer (plan-777361 D8): a constant position with no
    /// default to steer to, judged by <see cref="AdmissionTable.EnumMemberValue"/>.
    /// </summary>
    private static DefaultSlot EnumMemberSlot(EnumMember member, string enumName) => new(
        member.Name,
        Type: null,
        member.Value!,
        member.LineStart,
        member.ColumnStart,
        member.Span,
        Subject: $"member '{member.Name}'",
        Host: $"enum '{enumName}'",
        Noun: "member",
        BodySteer: "a literal or a 'const'",
        CaseConstructorSteer: $"Use a literal or a 'const' for '{member.Name}' instead.",
        Lead: "The value of");

    /// <summary>
    /// The annotation's SOURCE spelling (<c>int?</c>, <c>list[int]</c>, <c>str | None</c>) for a
    /// steer that quotes it.
    /// </summary>
    private static string TypeSpelling(TypeAnnotation? type) =>
        type != null ? TypeAnnotationHelper.GetName(type) : "T?";

    // ── Core validation ─────────────────────────────────────────────────

    /// <summary>
    /// A <c>@dataclass</c> field default IS a constructor-parameter default: DataclassSynthesis
    /// orders the fields into the synthesized <c>__init__</c>'s parameter vector. A <c>const</c>
    /// declaration is excluded (#1900): it is not a constructor parameter, and is already validated
    /// — more permissively, via <c>AdmissionTable.ConstInitializer</c> — by
    /// <see cref="ConstEligibility"/>; double-validating it against this stricter table refused a
    /// dataclass whose const had a non-foldable initializer (<c>const K: int = max(1, 4)</c>) even
    /// though the const itself is a perfectly legal <c>static readonly</c> field.
    /// </summary>
    private void ValidateDataclassFieldDefaults(ClassDef classDef)
    {
        if (DataclassSynthesis.ReadOptions(classDef) == null)
            return;
        if (classDef.Body.OfType<FunctionDef>().Any(f => f.Name == DunderNames.Init))
            return;

        foreach (var field in classDef.Body.OfType<VariableDeclaration>())
        {
            if (field.InitialValue == null || field.Type == null || !MemberClassification.IsInstanceField(field))
                continue;

            ValidateDefaultValue(DataclassFieldSlot(field, classDef.Name), AdmissionTable.PerInstanceFieldDefault);
        }
    }

    /// <summary>
    /// The struct twin of <see cref="ValidateDataclassFieldDefaults"/> (#1684): a struct field
    /// default becomes the synthesized auto-constructor's parameter default
    /// (<c>GenerateStructAutoConstructors</c>), so it is validated the same way — unless the struct
    /// declares its own <c>__init__</c>, which suppresses the synthesis (and this check) entirely.
    /// A <c>const</c> declaration is excluded for the same reason as its dataclass twin (#1900).
    /// </summary>
    private void ValidateStructFieldDefaults(StructDef structDef)
    {
        if (structDef.Body.OfType<FunctionDef>().Any(f => f.Name == DunderNames.Init))
            return;

        foreach (var field in structDef.Body.OfType<VariableDeclaration>())
        {
            if (field.InitialValue == null || field.Type == null || !MemberClassification.IsInstanceField(field))
                continue;

            ValidateDefaultValue(StructFieldSlot(field, structDef.Name), AdmissionTable.PerInstanceFieldDefault);
        }
    }

    /// <summary>
    /// An int enum's member values (plan-777361 D8): each is a C# enum member's initializer, which C# admits only as a
    /// constant (CS0133 behind SPY0908 before). A string enum's member is a singleton object whose value any expression
    /// may build, and a value of no integer type is <see cref="EnumRulesValidator"/>'s refusal; neither is judged here.
    /// A value typed Unknown with no refusal behind it (a `@static` property, a field whose type is inferred later) is
    /// judged. A value whose name or operator the checker already refused is that refusal's alone (an operator: P78
    /// review F5, `ALL = Perm.RW | 4` is SPY0222 alone, as at cd2d9cd40).
    /// </summary>
    private void ValidateEnumMemberValues(EnumDef enumDef)
    {
        var symbol = Context.DeclaredTypes?.SymbolFor(enumDef, enumDef.Name, Context.SymbolTable);
        if (symbol?.IsStringEnum ?? NameResolver.IsStringEnum(enumDef))
            return;

        foreach (var member in enumDef.Members)
        {
            if (member.Value == null
                || Context.SemanticInfo.GetExpressionType(member.Value) is not { } valueType
                || (valueType is not UnknownType && !Registry.PrimitiveCatalog.IsSharpyInteger(valueType))
                || ReadsErrorRecovery(member.Value, Context.SemanticInfo)
                || AppliesRefusedOperator(member.Value, Context.SemanticInfo))
                continue;

            ValidateDefaultValue(EnumMemberSlot(member, enumDef.Name), AdmissionTable.EnumMemberValue);
        }
    }

    /// <summary>Whether <paramref name="node"/> is, or holds at any depth, a binary operator the checker refused (SPY0222),
    /// marked error recovery. The mark is <c>CheckExpression</c>'s propagation: a refused operator is Unknown after a
    /// reported error, which marks the BinaryOp (P78 review F5).</summary>
    private static bool AppliesRefusedOperator(Node node, SemanticInfo semanticInfo)
        => (node is BinaryOp binOp && semanticInfo.IsErrorRecoveryType(binOp))
            || node.GetChildNodes().Any(child => AppliesRefusedOperator(child, semanticInfo));

    /// <summary>Whether <paramref name="expression"/> holds a name the checker refused, marked error recovery. A type-name
    /// qualifier (<c>T</c> of <c>T.v</c>) is left Unknown on purpose for its member access to resolve (#1676), and is no
    /// refusal.</summary>
    private static bool ReadsErrorRecovery(Node expression, SemanticInfo semanticInfo)
        => ContainsIdentifier(expression, id => semanticInfo.IsErrorRecoveryType(id) && !semanticInfo.IsTypeReference(id)
            && semanticInfo.GetIdentifierSymbol(id) is not (TypeSymbol or TypeAliasSymbol));

    private void ValidateFunctionDefaults(FunctionDef functionDef)
    {
        foreach (var param in functionDef.Parameters)
        {
            if (param.DefaultValue == null)
                continue;

            if (param.IsLateBound)
            {
                ValidateLateBoundDefault(param, functionDef);
            }
            else
            {
                ValidateDefaultValue(ParameterSlot(param, functionDef.Name), AdmissionTable.ParameterDefault);
            }
        }
    }

    private void ValidateLambdaDefaults(LambdaExpression lambda)
    {
        foreach (var param in lambda.Parameters)
        {
            if (param.DefaultValue == null || param.IsLateBound)
                continue;

            ValidateDefaultValue(ParameterSlot(param, "lambda"), AdmissionTable.LambdaParameterDefault);
        }
    }

    private void ValidateLateBoundDefault(Parameter param, FunctionDef functionDef)
    {
        var referencedNames = CollectIdentifierNames(param.DefaultValue!);

        if (referencedNames.Contains(param.Name))
        {
            AddError(
                $"Late-bound default for parameter '{param.Name}' in function '{functionDef.Name}' cannot reference itself.",
                param.LineStart,
                param.ColumnStart,
                code: DiagnosticCodes.Validation.LateBoundSelfReference,
                span: param.Span);
            return;
        }

        bool foundSelf = false;
        foreach (var other in functionDef.Parameters)
        {
            if (!foundSelf)
            {
                if (other.Name == param.Name)
                    foundSelf = true;
                continue;
            }
            if (referencedNames.Contains(other.Name))
            {
                AddError(
                    $"Late-bound default for parameter '{param.Name}' in function '{functionDef.Name}' cannot reference later parameter '{other.Name}'.",
                    param.LineStart,
                    param.ColumnStart,
                    code: DiagnosticCodes.Validation.LateBoundForwardReference,
                    span: param.Span);
                return;
            }
        }
    }

    private static HashSet<string> CollectIdentifierNames(Expression expr)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        CollectIdentifierNamesInto(expr, names);
        return names;
    }

    private static void CollectIdentifierNamesInto(Expression expr, HashSet<string> names)
    {
        switch (expr)
        {
            case Identifier id:
                names.Add(id.Name);
                break;
            case BinaryOp bin:
                CollectIdentifierNamesInto(bin.Left, names);
                CollectIdentifierNamesInto(bin.Right, names);
                break;
            case UnaryOp unary:
                CollectIdentifierNamesInto(unary.Operand, names);
                break;
            case Parenthesized paren:
                CollectIdentifierNamesInto(paren.Expression, names);
                break;
            case ConditionalExpression cond:
                CollectIdentifierNamesInto(cond.Test, names);
                CollectIdentifierNamesInto(cond.ThenValue, names);
                CollectIdentifierNamesInto(cond.ElseValue, names);
                break;
            case FunctionCall call:
                CollectIdentifierNamesInto(call.Function, names);
                foreach (var arg in call.Arguments)
                    CollectIdentifierNamesInto(arg, names);
                foreach (var kwarg in call.KeywordArguments)
                    CollectIdentifierNamesInto(kwarg.Value, names);
                break;
            case MemberAccess memberAccess:
                CollectIdentifierNamesInto(memberAccess.Object, names);
                break;
            case IndexAccess indexAccess:
                CollectIdentifierNamesInto(indexAccess.Object, names);
                CollectIdentifierNamesInto(indexAccess.Index, names);
                break;
            case TupleLiteral tuple:
                foreach (var elem in tuple.Elements)
                    CollectIdentifierNamesInto(elem, names);
                break;
            case ListLiteral list:
                foreach (var elem in list.Elements)
                    CollectIdentifierNamesInto(elem, names);
                break;
            default:
                // walker-default-contract: literals and other leaf nodes contribute no
                // identifiers — any kind not listed above is deliberately ignored by this walker
                // (rostered in DispatchSiteInventoryTests).
                break;
        }
    }

    /// <summary>
    /// Validates a single slot's default value against the host's admission table.
    /// Uses the scope-correct <see cref="SemanticInfo.GetIdentifierSymbol"/> binding and
    /// the <see cref="ConstEligibility.LowersToConstantExpression(Expression, SemanticInfo)"/>
    /// operator hook.
    /// </summary>
    private void ValidateDefaultValue(DefaultSlot slot, AdmissionTable table)
    {
        var defaultValue = slot.DefaultValue;
        var semanticInfo = Context.SemanticInfo;

        // A default that reads an INSTANCE member of the enclosing type by bare name was already
        // refused by the checker with the one SPY0200 whose steer names the position (P21h D8, R-JJ):
        // C# does not resolve an instance member there at all (CS0236 / CS1736 on a name it cannot
        // bind), so a constant-position verdict on top of it is a second report of one defect. So is
        // a member at or after the reader under an outer binding: N2's SPY0619, judged before the
        // constant position (plan-777361 D3). A @static member the checker binds DOES resolve and is
        // not skipped — SPY0401 is its one verdict.
        if (ReadsRefusedInstanceMember(defaultValue, semanticInfo))
            return;
        // N2 at module level (plan-777361 D6, R-LJ) has no enclosing-type member to find. A load-time read of a builtin its
        // module declares at or after the reader is refused with SPY0619 at the read, in a module function's default as in
        // any other initializer. That read is judged before the constant position, as D3's is.
        if (ReadsOrderScopeAmbiguity(defaultValue, semanticInfo))
            return;
        var kind = ConstantDefaultClassifier.Classify(
            defaultValue,
            constResolver: id => IsConstReferenceAdmissible(id, semanticInfo),
            operatorLowersToConstant: node =>
                ConstEligibility.LowersToConstantExpression(node, semanticInfo),
            memberConstResolver: member => IsMemberConstAdmissible(member, semanticInfo));

        // The mutable-collection family (a list/dict/set literal, a list()/dict()/set() call, or a
        // list/dict/set comprehension) is never a compile-time constant, so it is never admitted by
        // ParameterDefault/LambdaParameterDefault/DecoratorArgument/ConstInitializer — a function
        // parameter, a decorator argument and a const initializer refuse it unconditionally (R-R).
        // PerInstanceFieldDefault admits it (#1684, R-A): a dataclass/struct field of this shape is a
        // per-instance initializer in the synthesized constructor, not a C# default-parameter value.
        var isMutableCollectionFamily =
            kind is EmittableConstantKind.Collection or EmittableConstantKind.Comprehension;

        if (!ConstantDefaultClassifier.IsAdmitted(kind, table))
        {
            if (isMutableCollectionFamily)
            {
                AddMutableDefaultError(slot);
                return;
            }

            var reason = DescribeRefusalReason(kind, defaultValue, semanticInfo, slot.Noun);
            var refusal = $"{slot.Lead} {slot.Subject} in {slot.Host} must be a compile-time constant expression";
            var steer = kind switch
            {
                EmittableConstantKind.CaseConstructor when IsResultConstructor(slot.DefaultValue) =>
                    $"{refusal}. A Result is not a compile-time constant: make the {slot.Noun} required and pass Ok(...)/Err(...) at the call site.",
                EmittableConstantKind.CaseConstructor => $"{refusal}. {slot.CaseConstructorSteer}",
                EmittableConstantKind.TupleLiteral =>
                    $"{refusal}. Tuple literals are not emittable as parameter defaults; initialize in {slot.BodySteer} instead.",
                _ when reason != null => $"{refusal} ({reason})",
                _ => refusal,
            };

            AddError(
                steer,
                slot.LineStart,
                slot.ColumnStart, code: DiagnosticCodes.Validation.NonConstDefault,
                span: slot.Span);
            return;
        }

        // Admitted by PerInstanceFieldDefault: a nullable-typed field keeps the refusal (#1684, R-A)
        // — the `arg ?? <default>` sentinel this lowering needs would collide with a caller who
        // legitimately passes None for that field.
        if (isMutableCollectionFamily)
        {
            var slotType = Context.TypeResolver.ResolveTypeAnnotation(slot.Type, AnnotationPosition.Value);
            if (slotType is NullableType or OptionalType)
            {
                AddMutableDefaultError(slot);
            }

            return;
        }

        // Check None assignment to non-nullable types
        if (defaultValue is NoneLiteral)
        {
            var slotType = Context.TypeResolver.ResolveTypeAnnotation(slot.Type, AnnotationPosition.Value);

            if (slotType is not NullableType and not OptionalType && slotType is not UnknownType)
            {
                AddError(
                    $"Cannot use 'None' as default value for non-nullable {slot.Subject} of type '{slotType.GetDisplayName()}' in {slot.Host}. " +
                    $"Use '{slotType.GetDisplayName()}?' to make the {slot.Noun} nullable.",
                    slot.LineStart,
                    slot.ColumnStart, code: DiagnosticCodes.Semantic.InvalidDefaultValue,
                    span: slot.Span);
            }
        }

        // Check None() assignment to non-optional types
        if (defaultValue is FunctionCall { Function: NoneLiteral } noneCall
            && noneCall.Arguments.Length == 0 && noneCall.KeywordArguments.Length == 0)
        {
            var slotType = Context.TypeResolver.ResolveTypeAnnotation(slot.Type, AnnotationPosition.Value);

            if (slotType is not OptionalType && slotType is not UnknownType)
            {
                AddError(
                    $"Cannot use 'None()' as default value for non-optional {slot.Subject} of type '{slotType.GetDisplayName()}' in {slot.Host}. " +
                    $"Use '{slotType.GetDisplayName()}?' to make the {slot.Noun} optional.",
                    slot.LineStart,
                    slot.ColumnStart, code: DiagnosticCodes.Semantic.InvalidDefaultValue,
                    span: slot.Span);
            }
        }
    }

    /// <summary>
    /// Whether <paramref name="expression"/> contains a bare identifier the checker REFUSED as a
    /// class-body sibling read — marked error recovery, and naming a member of the enclosing type by
    /// the same membership predicate the checker asked (<see cref="TypeBodyMembership"/>): an
    /// instance member (C# resolves none in a constant position), or a member at or after the reader
    /// under an outer binding (N2, plan-777361 D3). An identifier the checker BOUND as a read (a
    /// module variable, a parameter, a local, an admitted @static sibling) carries no mark and is
    /// never skipped: whatever it names, the constant-position rule judges it.
    /// </summary>
    private bool ReadsRefusedInstanceMember(Expression expression, SemanticInfo semanticInfo)
    {
        if (_enclosingTypes.Count == 0 || _enclosingTypes.Peek() is not { } enclosing)
            return false;

        // The error-recovery mark is the refusal's own record. A refused callee may still carry the symbol the call's
        // resolution bound afterwards (`abs(-3)` over a later `@static abs` under the builtin, plan-777361 D3's SPY0619),
        // so the mark decides, never the symbol. A nested type is the one member whose bare read carries a mark that is
        // no refusal: a type-name qualifier (`T` of `T.v`) is left Unknown on purpose, for the member access to resolve
        // (TypeChecker.CheckIdentifier, #1676). Its read is never refused by kind, and its N2 refusal is
        // ReadsOrderScopeAmbiguity's, so the constant position judges every nested-type read the checker bound.
        return ContainsIdentifier(expression, id => semanticInfo.IsErrorRecoveryType(id)
            && TypeBodyMembership.FindMember(enclosing, id.Name, reachableThroughSelf: false)
                is { Kind: not TypeBodyMemberKind.NestedType });
    }

    /// <summary>
    /// Whether <paramref name="expression"/> contains a bare identifier the checker refused under rule N2: marked error
    /// recovery, with the checker's SPY0619 at its position. That error is the refusal's own record. The skip reads the
    /// error, not the name, so it re-derives none of the rule.
    /// </summary>
    private bool ReadsOrderScopeAmbiguity(Expression expression, SemanticInfo semanticInfo)
        => ContainsIdentifier(expression, id => semanticInfo.IsErrorRecoveryType(id)
            && OrderScopeAmbiguityPositions().Contains((id.LineStart, id.ColumnStart)));

    /// <summary>Whether <paramref name="node"/> is, or holds at any depth, an identifier <paramref name="matches"/>
    /// accepts: the one walk the error-recovery and refusal skips read an expression with.</summary>
    private static bool ContainsIdentifier(Node node, Func<Identifier, bool> matches)
        => (node is Identifier id && matches(id))
            || node.GetChildNodes().Any(child => ContainsIdentifier(child, matches));

    /// <summary>
    /// The constResolver, for every constant position: an <see cref="Identifier"/> resolves iff the
    /// symbol the CHECKER bound to it is a <c>const</c> with the same backtick-escape spelling and
    /// that const's compile-time fact is true.
    ///
    /// <para>The binding comes from <see cref="SemanticInfo.GetIdentifierSymbol"/>, which is
    /// scope-correct — a local const in an enclosing function, or a class const read from a method's
    /// signature, is the symbol the checker actually bound. <c>SymbolTable.Lookup</c> answers at
    /// MODULE scope and cannot see either; it survives only as the fallback for an identifier the
    /// checker never visited (a decorator argument on a declaration it skipped).</para>
    ///
    /// <para>The fact itself is <see cref="ConstEligibility"/>'s, for every host and every route —
    /// this validator computes no eligibility of its own (#1791).</para>
    /// </summary>
    private bool IsConstReferenceAdmissible(Identifier id, SemanticInfo semanticInfo)
    {
        var sym = ResolveConstSymbol(id, semanticInfo);
        return sym != null && ConstEligibility.IsCompileTimeConstant(Context.SemanticBinding, sym);
    }

    /// <summary>
    /// The qualified-name twin of <see cref="IsConstReferenceAdmissible"/>: the member hook's one answer for the member
    /// the checker bound (plan-777361 D8, <see cref="ConstEligibility.ResolvesToCompileTimeMember"/>). Null when the
    /// checker bound none, where the shape rule stands. A <c>const decimal</c> of a referenced type is a constant except
    /// at an attribute argument.
    /// </summary>
    private bool? IsMemberConstAdmissible(MemberAccess member, SemanticInfo semanticInfo, bool atAttributeArgument = false)
        => ConstEligibility.ResolvesToCompileTimeMember(member, semanticInfo, Context.SemanticBinding, atAttributeArgument);

    /// <summary>
    /// The <c>const</c> symbol an identifier in a constant position denotes, or null.
    /// </summary>
    private VariableSymbol? ResolveConstSymbol(Identifier id, SemanticInfo semanticInfo)
    {
        if (semanticInfo.GetIdentifierSymbol(id) is VariableSymbol { IsConstant: true } bound
            && bound.IsNameBacktickEscaped == id.IsNameBacktickEscaped)
        {
            return bound;
        }

        // The module-scope fallback is for an identifier the checker never visited. One it bound —
        // to any symbol, or as a class-body sibling read whose member (a property) has no symbol —
        // denotes what the checker said, never a module const of the same spelling: an own
        // `@static S` under `const S` at module level is the member (an earlier one, D3), and admitting it as the
        // module constant emitted a bare `S` that C# binds to the member (CS1736; P21h verify CLASS-A).
        if (semanticInfo.GetIdentifierSymbol(id) != null || semanticInfo.GetClassBodySiblingRead(id) != null)
            return null;

        return Context.SymbolTable.Lookup(id.Name) is VariableSymbol { IsConstant: true } fallback
            && fallback.IsNameBacktickEscaped == id.IsNameBacktickEscaped
                ? fallback
                : null;
    }

    /// <summary>
    /// Produces a human-readable reason for why a constant position was refused, naming the specific
    /// non-constant element. Returns null when no specific reason can be given.
    ///
    /// <para>An identifier's reason comes from the CAUSE <see cref="ConstEligibility"/> recorded with
    /// the fact, so the refusal and the analysis cannot tell different stories.</para>
    /// </summary>
    private string? DescribeRefusalReason(
        EmittableConstantKind kind, Expression defaultValue, SemanticInfo semanticInfo, string? noun = null)
    {
        if (kind != EmittableConstantKind.Other)
            return null;

        if (defaultValue is BinaryOp binary)
        {
            var operatorName = binary.Operator switch
            {
                BinaryOperator.FloorDivide =>
                    "'//' lowers to FloorDiv which is not a C# constant operator",
                BinaryOperator.Modulo =>
                    "'%' lowers to FloorMod which is not a C# constant operator",
                BinaryOperator.Power =>
                    "'**' lowers to Math.Pow which is not a C# constant operator",
                BinaryOperator.Multiply when IsStringTimesInt(binary, semanticInfo) =>
                    "'*' on str lowers to string.Repeat which is not a C# constant operator",
                BinaryOperator.LessThan or BinaryOperator.LessThanOrEqual
                    or BinaryOperator.GreaterThan or BinaryOperator.GreaterThanOrEqual
                    when IsStringOperand(binary, semanticInfo) =>
                    "ordering str operands lowers to string.CompareOrdinal which is not a C# constant operator",
                BinaryOperator.In or BinaryOperator.NotIn =>
                    "'in' lowers to a containment call which is not a C# constant operator",
                BinaryOperator.MatMul =>
                    "'@' lowers to a call which is not a C# constant operator",
                _ => null,
            };
            if (operatorName != null)
                return operatorName;
        }

        if (defaultValue is Identifier refId)
        {
            var refSym = ResolveConstSymbol(refId, semanticInfo);
            if (refSym != null)
                return DescribeConstReason(refSym, noun);
        }

        if (defaultValue is MemberAccess member)
        {
            if (ConstEligibility.MemberConstSymbol(member, semanticInfo) is { } memberSym)
                return DescribeConstReason(memberSym, noun);

            if (ConstEligibility.ResolvesToCompileTimeMember(
                    member, semanticInfo, Context.SemanticBinding, atAttributeArgument: noun == "argument") == false)
            {
                return semanticInfo.GetMemberAccessResolution(member)?.Member is VariableSymbol { IsConstant: false }
                    ? $"'{member.Member}' is a field, not a const, so it is not a compile-time constant"
                    : $"'{member.Member}' is not a compile-time constant";
            }
        }

        return null;
    }

    /// <summary>
    /// Why the const <paramref name="symbol"/> is not compile-time, in the reader's words. Reads the
    /// cause <see cref="ConstEligibility"/> recorded with the fact — no second analysis.
    /// </summary>
    private string? DescribeConstReason(VariableSymbol symbol, string? noun = null)
    {
        var name = symbol.Name;
        var cause = Context.SemanticBinding.GetConstIneligibilityCause(symbol);
        var type = Context.SemanticBinding.GetVariableType(symbol);
        if (type is UnknownType)
            type = symbol.Type;
        var spelling = Context.SemanticBinding.GetConstDeclaredSpelling(symbol) ?? type.GetDisplayName();
        var slot = noun ?? "variable";

        return cause switch
        {
            ConstIneligibilityCause.OptionalType =>
                $"'{name}' is not a compile-time constant: an Optional ('{spelling}') cannot be a "
                + $"compile-time constant; declare the {slot} '{spelling} = None()' and coalesce in the body",
            ConstIneligibilityCause.NullableType =>
                $"'{name}' is not a compile-time constant: a nullable value type ('{spelling}') "
                + "cannot be a compile-time constant in C#",
            ConstIneligibilityCause.IneligibleType =>
                $"'{name}' is not a compile-time constant: C# admits no const of type '{spelling}'",
            ConstIneligibilityCause.CallInitializer =>
                $"'{name}' is not a compile-time constant: its initializer is a call",
            ConstIneligibilityCause.CallLoweredOperator =>
                $"'{name}' is not a compile-time constant: its initializer uses an operator that "
                + "lowers to a call",
            ConstIneligibilityCause.NonConstantReference =>
                $"'{name}' is not a compile-time constant: it reads another const that is not one",
            ConstIneligibilityCause.UnfoldedInteger =>
                $"'{name}' is not a compile-time constant: its integer initializer does not fold to a value",
            _ => $"'{name}' is not a compile-time constant",
        };
    }

    private static bool IsStringOperand(BinaryOp binary, SemanticInfo semanticInfo)
    {
        var leftType = semanticInfo.GetExpressionType(AstHelper.UnwrapParenthesized(binary.Left));
        return leftType != null && TypeUtils.IsString(leftType);
    }

    private static bool IsStringTimesInt(BinaryOp binary, SemanticInfo semanticInfo)
    {
        var leftType = semanticInfo.GetExpressionType(AstHelper.UnwrapParenthesized(binary.Left));
        return leftType != null && TypeUtils.IsString(leftType);
    }

    // ── Bracket-attribute argument validation (from DecoratorValidator) ──

    /// <summary>
    /// Validates bracket-attribute arguments are compile-time constants. Extracted from
    /// <c>DecoratorValidator.ValidateDecoratorArgumentsAreConstants</c>. Source-generator
    /// bracket attributes are exempt (their arguments are runtime values).
    /// </summary>
    private void ValidateBracketAttributeArguments(IEnumerable<Decorator> decorators)
    {
        foreach (var decorator in decorators)
        {
            if (!decorator.IsBracketAttribute)
                continue;

            var symbol = Context.SymbolTable.LookupType(decorator.Name);
            if (symbol is { IsSourceGenerator: true })
                continue;

            ValidateDecoratorConstantArguments(decorator);
        }
    }

    private void ValidateDecoratorConstantArguments(Decorator decorator)
    {
        var semanticInfo = Context.SemanticInfo;

        // A method's attribute argument is checked in its type's body (plan-777361 D8), so N2's SPY0619 is judged there
        // before the constant position, as at a default: an argument that reads a name N2 refused is that refusal's alone.
        foreach (var arg in decorator.Arguments.Where(a => !ReadsOrderScopeAmbiguity(a, semanticInfo)))
        {
            var kind = ConstantDefaultClassifier.Classify(
                arg,
                constResolver: id => IsConstReferenceAdmissible(id, semanticInfo),
                operatorLowersToConstant: node =>
                    ConstEligibility.LowersToConstantExpression(node, semanticInfo),
                memberConstResolver: member => IsMemberConstAdmissible(member, semanticInfo, atAttributeArgument: true));

            if (!ConstantDefaultClassifier.IsAdmitted(kind, AdmissionTable.DecoratorArgument))
            {
                var message = DescribeDecoratorRefusal(arg, kind, semanticInfo);
                AddError(
                    message,
                    arg.LineStart,
                    arg.ColumnStart,
                    code: DiagnosticCodes.Validation.NonConstantDecoratorArgument,
                    span: arg.Span);
            }
            else if (PassesDecimal(arg, semanticInfo))
            {
                AddError(DecimalAttributeArgumentRefusal, arg.LineStart, arg.ColumnStart,
                    code: DiagnosticCodes.Validation.NonConstantDecoratorArgument, span: arg.Span);
            }
        }

        foreach (var kwArg in decorator.KeywordArguments.Where(a => !ReadsOrderScopeAmbiguity(a.Value, semanticInfo)))
        {
            var kind = ConstantDefaultClassifier.Classify(
                kwArg.Value,
                constResolver: id => IsConstReferenceAdmissible(id, semanticInfo),
                operatorLowersToConstant: node =>
                    ConstEligibility.LowersToConstantExpression(node, semanticInfo),
                memberConstResolver: member => IsMemberConstAdmissible(member, semanticInfo, atAttributeArgument: true));

            if (!ConstantDefaultClassifier.IsAdmitted(kind, AdmissionTable.DecoratorArgument))
            {
                var message = DescribeDecoratorRefusal(kwArg.Value, kind, semanticInfo);
                AddError(
                    message,
                    kwArg.Value.LineStart,
                    kwArg.Value.ColumnStart,
                    code: DiagnosticCodes.Validation.NonConstantDecoratorArgument,
                    span: kwArg.Value.Span);
            }
            else if (PassesDecimal(kwArg.Value, semanticInfo))
            {
                AddError(DecimalAttributeArgumentRefusal, kwArg.Value.LineStart, kwArg.Value.ColumnStart,
                    code: DiagnosticCodes.Validation.NonConstantDecoratorArgument, span: kwArg.Value.Span);
            }
        }
    }

    /// <summary>The SPY0425 text for an admitted constant that passes a <c>decimal</c> (<see cref="PassesDecimal"/>).</summary>
    private const string DecimalAttributeArgumentRefusal =
        "Decorator argument must be a constant of an attribute parameter type: a decimal constant is never an attribute "
        + "argument, since C# has no decimal attribute parameter. Pass an int, float or str constant";

    /// <summary>
    /// Whether an attribute argument the classifier admitted passes a <c>decimal</c> (plan-777361 D8, #2432). A C# attribute
    /// parameter is never <c>decimal</c>, so a <c>decimal</c> constant is no attribute argument (CS0182) whatever spells it: a
    /// Sharpy <c>const</c>, bare or through its type, a literal (<c>1.5m</c>), or a fold of them. The check reads the value the
    /// argument passes, not its operands: a <c>decimal</c> compared in a constant condition passes a <c>bool</c>, which C#
    /// admits. The type is the checker's where it typed the argument (a method's attribute, D8). An attribute the checker does
    /// not type yet (#2779) answers from the constant the argument names, read as <see cref="ResolveConstSymbol"/> reads it. A
    /// referenced type's <c>const decimal</c> (<c>decimal.one</c>) never reaches here: the member hook refuses it first.
    /// <para>The untyped walk is deliberately partial: it names the shapes the classifier admits that can pass a
    /// <c>decimal</c> (a literal, a <c>const</c>, a sign, an arithmetic fold, a conditional), and every other admitted shape
    /// (a comparison, an enum member, <c>type(X)</c>, <c>None</c>, a string) passes no <c>decimal</c>.</para>
    /// </summary>
    private bool PassesDecimal(Expression arg, SemanticInfo semanticInfo)
    {
        if (semanticInfo.GetExpressionType(arg) is { } typed and not UnknownType)
            return typed == SemanticType.Decimal;

        return AstHelper.UnwrapParenthesized(arg) switch
        {
            FloatLiteral literal => FloatLiteralClassifier.TypeOf(literal.Suffix) == SemanticType.Decimal,
            Identifier id => ResolveConstSymbol(id, semanticInfo) is { } constant && IsDecimalConstant(constant),
            MemberAccess member => ConstEligibility.MemberConstSymbol(member, semanticInfo) is { } constant
                && IsDecimalConstant(constant),
            UnaryOp { Operator: UnaryOperator.Minus or UnaryOperator.Plus } unary => PassesDecimal(unary.Operand, semanticInfo),
            BinaryOp { Operator: BinaryOperator.Add or BinaryOperator.Subtract or BinaryOperator.Multiply or BinaryOperator.Divide } binary =>
                PassesDecimal(binary.Left, semanticInfo) || PassesDecimal(binary.Right, semanticInfo),
            ConditionalExpression conditional =>
                PassesDecimal(conditional.ThenValue, semanticInfo) || PassesDecimal(conditional.ElseValue, semanticInfo),
            _ => false,
        };
    }

    /// <summary>Whether a <c>const</c> is of type <c>decimal</c>, by the type the analysis recorded for it.</summary>
    private bool IsDecimalConstant(VariableSymbol constant)
    {
        var type = Context.SemanticBinding.GetVariableType(constant);
        return (type is UnknownType ? constant.Type : type) == SemanticType.Decimal;
    }

    /// <summary>
    /// The refusal text for one bracket-attribute argument, naming the constancy reason the analysis
    /// recorded (a C# attribute argument is a constant expression, so the reasons are the same ones
    /// a parameter default reports).
    /// </summary>
    private string DescribeDecoratorRefusal(
        Expression arg, EmittableConstantKind kind, SemanticInfo semanticInfo)
    {
        if (arg is Identifier id)
        {
            var sym = ResolveConstSymbol(id, semanticInfo);
            return sym == null
                ? $"Variable reference '{id.Name}' is not a compile-time constant; use a literal or enum member access"
                : DescribeConstReason(sym, "argument")!;
        }

        var reason = DescribeRefusalReason(kind, arg, semanticInfo, "argument");
        return reason == null
            ? "Decorator argument must be a compile-time constant"
            : $"Decorator argument must be a compile-time constant ({reason})";
    }

    // ── Match-case constant pattern validation ──────────────────────────

    /// <summary>
    /// A <see cref="BindingPattern"/> the checker resolved to a const via
    /// <see cref="SemanticInfo.SetPatternConstantSymbol"/> is emitted as a C# constant pattern.
    /// If the const is not compile-time (<c>static readonly</c>), Roslyn refuses it with CS9135.
    /// Emit SPY0605 with a guard steer instead.
    /// </summary>
    private void ValidateConstantPattern(BindingPattern node)
    {
        var constSym = Context.SemanticInfo.GetPatternConstantSymbol(node);
        if (constSym == null)
            return; // not a constant pattern — it's a capture binding

        // The ONE fact, same as every other constant position (#1791).
        if (ConstEligibility.IsCompileTimeConstant(Context.SemanticBinding, constSym))
            return;

        var reason = DescribeConstReason(constSym);
        var because = reason == null ? "" : $" ({reason})";

        {
            AddError(
                $"Constant pattern '{node.Name.Name}' is not a compile-time constant{because}; " +
                $"compare in a guard: 'case _ if v == {node.Name.Name}:'",
                node.LineStart,
                node.ColumnStart,
                code: DiagnosticCodes.SemanticOverflow.ConstantPatternNotCompileTime,
                span: node.Span);
        }
    }

    // ── Helpers ─────────────────────────────────────────────────────────

    /// <summary>
    /// The SPY0400 refusal every mutable-collection-family default gets: unconditionally, at a host
    /// whose table never admits <see cref="EmittableConstantKind.Collection"/> /
    /// <see cref="EmittableConstantKind.Comprehension"/> (a function/lambda parameter, R-R); and, at a
    /// dataclass/struct field, only when the field's own type is nullable/Optional (#1684, R-A) —
    /// the sentinel the per-instance lowering needs would collide with a caller-supplied None there.
    /// </summary>
    private void AddMutableDefaultError(DefaultSlot slot)
    {
        AddError(
            $"Mutable default value is not allowed for {slot.Subject} in {slot.Host}. " +
            $"Use None as default and initialize in {slot.BodySteer} instead.",
            slot.LineStart,
            slot.ColumnStart, code: DiagnosticCodes.Validation.MutableDefault,
            span: slot.Span);
    }

    /// <summary><c>Ok(...)</c> / <c>Err(...)</c>.</summary>
    private static bool IsResultConstructor(Expression defaultValue) =>
        defaultValue is FunctionCall { Function: Identifier { Name: "Ok" or "Err" } };
}
