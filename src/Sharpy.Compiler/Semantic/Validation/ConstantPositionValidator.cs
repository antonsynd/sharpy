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
        using var orderProbe34 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:35");
        orderProbe34.At(36);
        _logger = context.Logger;
        orderProbe34.At(37);
        _logger.LogDebug("Starting constant-position validation");
        orderProbe34.At(38);
        _orderScopeAmbiguityPositions = null;

        orderProbe34.At(40);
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
        using var orderProbe50 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:51");
        orderProbe50.At(52);
        if (_orderScopeAmbiguityPositions != null)
            return _orderScopeAmbiguityPositions;

        orderProbe50.At(55);
        var positions = new HashSet<(int Line, int Column)>();
        orderProbe50.At(56);
        foreach (var error in Context.Diagnostics.GetErrors())
        {
            if (error.Code == DiagnosticCodes.SemanticOverflow.OrderScopeAmbiguousRead
                && error.Line is { } line && error.Column is { } column)
                positions.Add((line, column));
        }

        orderProbe50.At(63);
        return _orderScopeAmbiguityPositions = positions;
    }

    // ── Parameter defaults ──────────────────────────────────────────────

    public override void VisitFunctionDef(FunctionDef node)
    {
        using var orderProbe68 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:69");
        orderProbe68.At(70);
        ValidateFunctionDefaults(node);
        orderProbe68.At(71);
        ValidateBracketAttributeArguments(node.Decorators);
        orderProbe68.At(72);
        base.VisitFunctionDef(node);
    }

    public override void VisitLambdaExpression(LambdaExpression node)
    {
        using var orderProbe75 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:76");
        orderProbe75.At(77);
        ValidateLambdaDefaults(node);
        orderProbe75.At(78);
        base.VisitLambdaExpression(node);
    }

    public override void VisitClassDef(ClassDef node)
    {
        using var orderProbe81 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:82");
        orderProbe81.At(83);
        _enclosingTypes.Push(Context.DeclaredTypes?.SymbolFor(node, node.Name, Context.SymbolTable));
        orderProbe81.At(84);
        ValidateDataclassFieldDefaults(node);
        orderProbe81.At(85);
        ValidateBracketAttributeArguments(node.Decorators);
        orderProbe81.At(86);
        base.VisitClassDef(node);
        orderProbe81.At(87);
        _enclosingTypes.Pop();
    }

    public override void VisitStructDef(StructDef node)
    {
        using var orderProbe90 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:91");
        orderProbe90.At(92);
        _enclosingTypes.Push(Context.DeclaredTypes?.SymbolFor(node, node.Name, Context.SymbolTable));
        orderProbe90.At(93);
        ValidateStructFieldDefaults(node);
        orderProbe90.At(94);
        ValidateBracketAttributeArguments(node.Decorators);
        orderProbe90.At(95);
        base.VisitStructDef(node);
        orderProbe90.At(96);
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
        using var orderProbe107 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:108");
        orderProbe107.At(109);
        _enclosingTypes.Push(Context.DeclaredTypes?.SymbolFor(node, node.Name, Context.SymbolTable));
        orderProbe107.At(110);
        ValidateBracketAttributeArguments(node.Decorators);
        orderProbe107.At(111);
        base.VisitInterfaceDef(node);
        orderProbe107.At(112);
        _enclosingTypes.Pop();
    }

    public override void VisitUnionDef(UnionDef node)
    {
        using var orderProbe115 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:116");
        orderProbe115.At(117);
        _enclosingTypes.Push(Context.DeclaredTypes?.SymbolFor(node, node.Name, Context.SymbolTable));
        orderProbe115.At(118);
        base.VisitUnionDef(node);
        orderProbe115.At(119);
        _enclosingTypes.Pop();
    }

    public override void VisitEnumDef(EnumDef node)
    {
        using var orderProbe122 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:123");
        orderProbe122.At(124);
        ValidateBracketAttributeArguments(node.Decorators);
        orderProbe122.At(125);
        ValidateEnumMemberValues(node);
        orderProbe122.At(126);
        base.VisitEnumDef(node);
    }

    public override void VisitPropertyDef(PropertyDef node)
    {
        using var orderProbe129 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:130");
        orderProbe129.At(131);
        ValidateBracketAttributeArguments(node.Decorators);
        orderProbe129.At(132);
        base.VisitPropertyDef(node);
    }

    public override void VisitEventDef(EventDef node)
    {
        using var orderProbe135 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:136");
        orderProbe135.At(137);
        ValidateBracketAttributeArguments(node.Decorators);
        orderProbe135.At(138);
        base.VisitEventDef(node);
    }

    public override void VisitVariableDeclaration(VariableDeclaration node)
    {
        using var orderProbe141 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:142");
        orderProbe141.At(143);
        ValidateBracketAttributeArguments(node.Decorators);
        orderProbe141.At(144);
        base.VisitVariableDeclaration(node);
    }

    // ── Match-case constant patterns ────────────────────────────────────

    public override void VisitBindingPattern(BindingPattern node)
    {
        using var orderProbe149 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:150");
        orderProbe149.At(151);
        ValidateConstantPattern(node);
        orderProbe149.At(152);
        base.VisitBindingPattern(node);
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
        using var orderProbe265 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:266");
        orderProbe265.At(267);
        if (DataclassSynthesis.ReadOptions(classDef) == null)
            return;
        orderProbe265.At(269);
        if (classDef.Body.OfType<FunctionDef>().Any(f => f.Name == DunderNames.Init))
            return;

        orderProbe265.At(272);
        foreach (var field in classDef.Body.OfType<VariableDeclaration>())
        {
            using var orderProbe272 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:273");
            orderProbe272.At(274);
            if (field.InitialValue == null || field.Type == null || !MemberClassification.IsInstanceField(field))
                continue;

            orderProbe272.At(277);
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
        using var orderProbe288 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:289");
        orderProbe288.At(290);
        if (structDef.Body.OfType<FunctionDef>().Any(f => f.Name == DunderNames.Init))
            return;

        orderProbe288.At(293);
        foreach (var field in structDef.Body.OfType<VariableDeclaration>())
        {
            using var orderProbe293 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:294");
            orderProbe293.At(295);
            if (field.InitialValue == null || field.Type == null || !MemberClassification.IsInstanceField(field))
                continue;

            orderProbe293.At(298);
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
        using var orderProbe310 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:311");
        orderProbe310.At(312);
        var symbol = Context.DeclaredTypes?.SymbolFor(enumDef, enumDef.Name, Context.SymbolTable);
        orderProbe310.At(313);
        if (symbol?.IsStringEnum ?? NameResolver.IsStringEnum(enumDef))
            return;

        orderProbe310.At(316);
        foreach (var member in enumDef.Members)
        {
            using var orderProbe316 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:317");
            orderProbe316.At(318);
            if (member.Value == null
                || Context.SemanticInfo.GetExpressionType(member.Value) is not { } valueType
                || (valueType is not UnknownType && !Registry.PrimitiveCatalog.IsSharpyInteger(valueType))
                || ReadsErrorRecovery(member.Value, Context.SemanticInfo)
                || AppliesRefusedOperator(member.Value, Context.SemanticInfo))
                continue;

            orderProbe316.At(325);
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
            using var orderProbe345 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:346");
            orderProbe345.At(347);
            if (param.DefaultValue == null)
                continue;

            orderProbe345.At(350);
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
            using var orderProbe363 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:364");
            orderProbe363.At(365);
            if (param.DefaultValue == null || param.IsLateBound)
                continue;

            orderProbe363.At(368);
            ValidateDefaultValue(ParameterSlot(param, "lambda"), AdmissionTable.LambdaParameterDefault);
        }
    }

    private void ValidateLateBoundDefault(Parameter param, FunctionDef functionDef)
    {
        using var orderProbe372 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:373");
        orderProbe372.At(374);
        var referencedNames = CollectIdentifierNames(param.DefaultValue!);

        orderProbe372.At(376);
        if (referencedNames.Contains(param.Name))
        {
            using var orderProbe376 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:377");
            orderProbe376.At(378);
            AddError(
                $"Late-bound default for parameter '{param.Name}' in function '{functionDef.Name}' cannot reference itself.",
                param.LineStart,
                param.ColumnStart,
                code: DiagnosticCodes.Validation.LateBoundSelfReference,
                span: param.Span);
            orderProbe376.At(384);
            return;
        }

        orderProbe372.At(387);
        bool foundSelf = false;
        orderProbe372.At(388);
        foreach (var other in functionDef.Parameters)
        {
            using var orderProbe388 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:389");
            orderProbe388.At(390);
            if (!foundSelf)
            {
                using var orderProbe390 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:391");
                orderProbe390.At(392);
                if (other.Name == param.Name)
                    foundSelf = true;
                orderProbe390.At(394);
                continue;
            }
            orderProbe388.At(396);
            if (referencedNames.Contains(other.Name))
            {
                using var orderProbe396 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:397");
                orderProbe396.At(398);
                AddError(
                    $"Late-bound default for parameter '{param.Name}' in function '{functionDef.Name}' cannot reference later parameter '{other.Name}'.",
                    param.LineStart,
                    param.ColumnStart,
                    code: DiagnosticCodes.Validation.LateBoundForwardReference,
                    span: param.Span);
                orderProbe396.At(404);
                return;
            }
        }
    }

    private static HashSet<string> CollectIdentifierNames(Expression expr)
    {
        using var orderProbe409 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:410");
        orderProbe409.At(411);
        var names = new HashSet<string>(StringComparer.Ordinal);
        orderProbe409.At(412);
        CollectIdentifierNamesInto(expr, names);
        orderProbe409.At(413);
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
        using var orderProbe474 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:475");
        orderProbe474.At(476);
        var defaultValue = slot.DefaultValue;
        orderProbe474.At(477);
        var semanticInfo = Context.SemanticInfo;

        // A default that reads an INSTANCE member of the enclosing type by bare name was already
        // refused by the checker with the one SPY0200 whose steer names the position (P21h D8, R-JJ):
        // C# does not resolve an instance member there at all (CS0236 / CS1736 on a name it cannot
        // bind), so a constant-position verdict on top of it is a second report of one defect. So is
        // a member at or after the reader under an outer binding: N2's SPY0619, judged before the
        // constant position (plan-777361 D3). A @static member the checker binds DOES resolve and is
        // not skipped — SPY0401 is its one verdict.
        orderProbe474.At(486);
        if (ReadsRefusedInstanceMember(defaultValue, semanticInfo))
            return;
        // N2 at module level (plan-777361 D6, R-LJ) has no enclosing-type member to find. A load-time read of a builtin its
        // module declares at or after the reader is refused with SPY0619 at the read, in a module function's default as in
        // any other initializer. That read is judged before the constant position, as D3's is.
        orderProbe474.At(491);
        if (ReadsOrderScopeAmbiguity(defaultValue, semanticInfo))
            return;
        orderProbe474.At(493);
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
        orderProbe474.At(506);
        var isMutableCollectionFamily =
            kind is EmittableConstantKind.Collection or EmittableConstantKind.Comprehension;

        orderProbe474.At(509);
        if (!ConstantDefaultClassifier.IsAdmitted(kind, table))
        {
            using var orderProbe509 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:510");
            orderProbe509.At(511);
            if (isMutableCollectionFamily)
            {
                using var orderProbe511 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:512");
                orderProbe511.At(513);
                AddMutableDefaultError(slot);
                orderProbe511.At(514);
                return;
            }

            orderProbe509.At(517);
            var reason = DescribeRefusalReason(kind, defaultValue, semanticInfo, slot.Noun);
            orderProbe509.At(518);
            var refusal = $"{slot.Lead} {slot.Subject} in {slot.Host} must be a compile-time constant expression";
            orderProbe509.At(519);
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

            orderProbe509.At(530);
            AddError(
                steer,
                slot.LineStart,
                slot.ColumnStart, code: DiagnosticCodes.Validation.NonConstDefault,
                span: slot.Span);
            orderProbe509.At(535);
            return;
        }

        // Admitted by PerInstanceFieldDefault: a nullable-typed field keeps the refusal (#1684, R-A)
        // — the `arg ?? <default>` sentinel this lowering needs would collide with a caller who
        // legitimately passes None for that field.
        orderProbe474.At(541);
        if (isMutableCollectionFamily)
        {
            using var orderProbe541 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:542");
            orderProbe541.At(543);
            var slotType = Context.TypeResolver.ResolveTypeAnnotation(slot.Type, AnnotationPosition.Value);
            orderProbe541.At(544);
            if (slotType is NullableType or OptionalType)
            {
                AddMutableDefaultError(slot);
            }

            orderProbe541.At(549);
            return;
        }

        // Check None assignment to non-nullable types
        orderProbe474.At(553);
        if (defaultValue is NoneLiteral)
        {
            using var orderProbe553 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:554");
            orderProbe553.At(555);
            var slotType = Context.TypeResolver.ResolveTypeAnnotation(slot.Type, AnnotationPosition.Value);

            orderProbe553.At(557);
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
        orderProbe474.At(569);
        if (defaultValue is FunctionCall { Function: NoneLiteral } noneCall
            && noneCall.Arguments.Length == 0 && noneCall.KeywordArguments.Length == 0)
        {
            using var orderProbe570 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:571");
            orderProbe570.At(572);
            var slotType = Context.TypeResolver.ResolveTypeAnnotation(slot.Type, AnnotationPosition.Value);

            orderProbe570.At(574);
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
        using var orderProbe595 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:596");
        orderProbe595.At(597);
        if (_enclosingTypes.Count == 0 || _enclosingTypes.Peek() is not { } enclosing)
            return false;

        // The error-recovery mark is the refusal's own record. A refused callee may still carry the symbol the call's
        // resolution bound afterwards (`abs(-3)` over a later `@static abs` under the builtin, plan-777361 D3's SPY0619),
        // so the mark decides, never the symbol. A nested type is the one member whose bare read carries a mark that is
        // no refusal: a type-name qualifier (`T` of `T.v`) is left Unknown on purpose, for the member access to resolve
        // (TypeChecker.CheckIdentifier, #1676). Its read is never refused by kind, and its N2 refusal is
        // ReadsOrderScopeAmbiguity's, so the constant position judges every nested-type read the checker bound.
        orderProbe595.At(606);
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
        using var orderProbe640 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:641");
        orderProbe640.At(642);
        var sym = ResolveConstSymbol(id, semanticInfo);
        orderProbe640.At(643);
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
        using var orderProbe658 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:659");
        orderProbe658.At(660);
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
        orderProbe658.At(671);
        if (semanticInfo.GetIdentifierSymbol(id) != null || semanticInfo.GetClassBodySiblingRead(id) != null)
            return null;

        orderProbe658.At(674);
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
        using var orderProbe688 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:689");
        orderProbe688.At(690);
        if (kind != EmittableConstantKind.Other)
            return null;

        orderProbe688.At(693);
        if (defaultValue is BinaryOp binary)
        {
            using var orderProbe693 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:694");
            orderProbe693.At(695);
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
            orderProbe693.At(715);
            if (operatorName != null)
                return operatorName;
        }

        orderProbe688.At(719);
        if (defaultValue is Identifier refId)
        {
            using var orderProbe719 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:720");
            orderProbe719.At(721);
            var refSym = ResolveConstSymbol(refId, semanticInfo);
            orderProbe719.At(722);
            if (refSym != null)
                return DescribeConstReason(refSym, noun);
        }

        orderProbe688.At(726);
        if (defaultValue is MemberAccess member)
        {
            using var orderProbe726 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:727");
            orderProbe726.At(728);
            if (ConstEligibility.MemberConstSymbol(member, semanticInfo) is { } memberSym)
                return DescribeConstReason(memberSym, noun);

            orderProbe726.At(731);
            if (ConstEligibility.ResolvesToCompileTimeMember(
                    member, semanticInfo, Context.SemanticBinding, atAttributeArgument: noun == "argument") == false)
            {
                return semanticInfo.GetMemberAccessResolution(member)?.Member is VariableSymbol { IsConstant: false }
                    ? $"'{member.Member}' is a field, not a const, so it is not a compile-time constant"
                    : $"'{member.Member}' is not a compile-time constant";
            }
        }

        orderProbe688.At(740);
        return null;
    }

    /// <summary>
    /// Why the const <paramref name="symbol"/> is not compile-time, in the reader's words. Reads the
    /// cause <see cref="ConstEligibility"/> recorded with the fact — no second analysis.
    /// </summary>
    private string? DescribeConstReason(VariableSymbol symbol, string? noun = null)
    {
        using var orderProbe747 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:748");
        orderProbe747.At(749);
        var name = symbol.Name;
        orderProbe747.At(750);
        var cause = Context.SemanticBinding.GetConstIneligibilityCause(symbol);
        orderProbe747.At(751);
        var type = Context.SemanticBinding.GetVariableType(symbol);
        orderProbe747.At(752);
        if (type is UnknownType)
            type = symbol.Type;
        orderProbe747.At(754);
        var spelling = Context.SemanticBinding.GetConstDeclaredSpelling(symbol) ?? type.GetDisplayName();
        orderProbe747.At(755);
        var slot = noun ?? "variable";

        orderProbe747.At(757);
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
        using var orderProbe780 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:781");
        orderProbe780.At(782);
        var leftType = semanticInfo.GetExpressionType(AstHelper.UnwrapParenthesized(binary.Left));
        orderProbe780.At(783);
        return leftType != null && TypeUtils.IsString(leftType);
    }

    private static bool IsStringTimesInt(BinaryOp binary, SemanticInfo semanticInfo)
    {
        using var orderProbe786 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:787");
        orderProbe786.At(788);
        var leftType = semanticInfo.GetExpressionType(AstHelper.UnwrapParenthesized(binary.Left));
        orderProbe786.At(789);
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
            using var orderProbe801 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:802");
            orderProbe801.At(803);
            if (!decorator.IsBracketAttribute)
                continue;

            orderProbe801.At(806);
            var symbol = Context.SymbolTable.LookupType(decorator.Name);
            orderProbe801.At(807);
            if (symbol is { IsSourceGenerator: true })
                continue;

            orderProbe801.At(810);
            ValidateDecoratorConstantArguments(decorator);
        }
    }

    private void ValidateDecoratorConstantArguments(Decorator decorator)
    {
        using var orderProbe814 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:815");
        orderProbe814.At(816);
        var semanticInfo = Context.SemanticInfo;

        // A method's attribute argument is checked in its type's body (plan-777361 D8), so N2's SPY0619 is judged there
        // before the constant position, as at a default: an argument that reads a name N2 refused is that refusal's alone.
        orderProbe814.At(820);
        foreach (var arg in decorator.Arguments.Where(a => !ReadsOrderScopeAmbiguity(a, semanticInfo)))
        {
            using var orderProbe820 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:821");
            orderProbe820.At(822);
            var kind = ConstantDefaultClassifier.Classify(
                arg,
                constResolver: id => IsConstReferenceAdmissible(id, semanticInfo),
                operatorLowersToConstant: node =>
                    ConstEligibility.LowersToConstantExpression(node, semanticInfo),
                memberConstResolver: member => IsMemberConstAdmissible(member, semanticInfo, atAttributeArgument: true));

            orderProbe820.At(829);
            if (!ConstantDefaultClassifier.IsAdmitted(kind, AdmissionTable.DecoratorArgument))
            {
                using var orderProbe829 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:830");
                orderProbe829.At(831);
                var message = DescribeDecoratorRefusal(arg, kind, semanticInfo);
                orderProbe829.At(832);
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

        orderProbe814.At(846);
        foreach (var kwArg in decorator.KeywordArguments.Where(a => !ReadsOrderScopeAmbiguity(a.Value, semanticInfo)))
        {
            using var orderProbe846 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:847");
            orderProbe846.At(848);
            var kind = ConstantDefaultClassifier.Classify(
                kwArg.Value,
                constResolver: id => IsConstReferenceAdmissible(id, semanticInfo),
                operatorLowersToConstant: node =>
                    ConstEligibility.LowersToConstantExpression(node, semanticInfo),
                memberConstResolver: member => IsMemberConstAdmissible(member, semanticInfo, atAttributeArgument: true));

            orderProbe846.At(855);
            if (!ConstantDefaultClassifier.IsAdmitted(kind, AdmissionTable.DecoratorArgument))
            {
                using var orderProbe855 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:856");
                orderProbe855.At(857);
                var message = DescribeDecoratorRefusal(kwArg.Value, kind, semanticInfo);
                orderProbe855.At(858);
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
        using var orderProbe890 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:891");
        orderProbe890.At(892);
        if (semanticInfo.GetExpressionType(arg) is { } typed and not UnknownType)
            return typed == SemanticType.Decimal;

        orderProbe890.At(895);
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
        using var orderProbe911 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:912");
        orderProbe911.At(913);
        var type = Context.SemanticBinding.GetVariableType(constant);
        orderProbe911.At(914);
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
        using var orderProbe923 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:924");
        orderProbe923.At(925);
        if (arg is Identifier id)
        {
            using var orderProbe925 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:926");
            orderProbe925.At(927);
            var sym = ResolveConstSymbol(id, semanticInfo);
            orderProbe925.At(928);
            return sym == null
                ? $"Variable reference '{id.Name}' is not a compile-time constant; use a literal or enum member access"
                : DescribeConstReason(sym, "argument")!;
        }

        orderProbe923.At(933);
        var reason = DescribeRefusalReason(kind, arg, semanticInfo, "argument");
        orderProbe923.At(934);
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
        using var orderProbe947 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConstantPositionValidator.cs:948");
        orderProbe947.At(949);
        var constSym = Context.SemanticInfo.GetPatternConstantSymbol(node);
        orderProbe947.At(950);
        if (constSym == null)
            return; // not a constant pattern — it's a capture binding

        // The ONE fact, same as every other constant position (#1791).
        if (ConstEligibility.IsCompileTimeConstant(Context.SemanticBinding, constSym))
            return;

        orderProbe947.At(957);
        var reason = DescribeConstReason(constSym);
        orderProbe947.At(958);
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
