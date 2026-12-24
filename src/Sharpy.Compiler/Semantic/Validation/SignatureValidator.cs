using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Semantic.Registry;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Validates method signatures for dunder methods (operators and protocols).
/// Uses OperatorRegistry and ProtocolRegistry for dunder classification.
///
/// This validator runs early in the pipeline (Order 150) to catch signature
/// errors before type checking attempts to use the methods.
/// </summary>
internal class SignatureValidator : SemanticValidatorBase
{
    public override string Name => "SignatureValidator";
    public override int Order => 150; // Before type checking (300)

    private ICompilerLogger _logger = NullLogger.Instance;
    private SemanticContext _context = null!;

    public override void Validate(Module module, SemanticContext context)
    {
        using var orderProbe24 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SignatureValidator.cs:25");
        orderProbe24.At(26);
        _context = context;
        orderProbe24.At(27);
        _logger = context.Logger;
        orderProbe24.At(28);
        _logger.LogDebug("Starting signature validation");

        orderProbe24.At(30);
        foreach (var stmt in module.Body)
        {
            ValidateTypeDeclaration(stmt);
        }
    }

    /// <summary>
    /// One type declaration, then every type declared in its body — a nested class, struct or
    /// interface is held to the same signature rules as a top-level one (#1461: the walk used to stop
    /// at module level, so a nested interface declaring <c>__len__</c> or <c>_m</c> ran while its
    /// top-level twin was refused; #2033).
    /// </summary>
    private void ValidateTypeDeclaration(Statement stmt)
    {
        switch (stmt)
        {
            case ClassDef classDef:
                ValidateClassSignatures(classDef);
                ValidateNestedTypeDeclarations(classDef.Body);
                break;
            case StructDef structDef:
                ValidateStructSignatures(structDef);
                ValidateNestedTypeDeclarations(structDef.Body);
                break;
            case InterfaceDef interfaceDef:
                ValidateInterfaceMembers(interfaceDef);
                ValidateNestedTypeDeclarations(interfaceDef.Body);
                break;
            default:
                // walker-default-contract: any kind not listed above is deliberately ignored by
                // this walker (rostered in DispatchSiteInventoryTests). An enum, union or delegate
                // body declares no method this validator checks, and none can nest a type.
                break;
        }
    }

    private void ValidateNestedTypeDeclarations(IEnumerable<Statement> body)
    {
        foreach (var member in body)
            ValidateTypeDeclaration(member);
    }

    private void ValidateClassSignatures(ClassDef classDef)
    {
        using var orderProbe72 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SignatureValidator.cs:73");
        orderProbe72.At(74);
        var typeSymbol = _context.LookupDeclaredType(classDef, classDef.Name);
        orderProbe72.At(75);
        if (typeSymbol == null)
        {
            using var orderProbe75 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SignatureValidator.cs:76");
            orderProbe75.At(77);
            _logger.LogDebug($"Type symbol not found for class: {classDef.Name}");
            orderProbe75.At(78);
            return;
        }

        orderProbe72.At(81);
        foreach (var member in classDef.Body)
        {
            if (member is FunctionDef funcDef)
            {
                ValidateMethodSignature(funcDef, typeSymbol);
            }
        }
    }

    private void ValidateStructSignatures(StructDef structDef)
    {
        using var orderProbe90 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SignatureValidator.cs:91");
        orderProbe90.At(92);
        var typeSymbol = _context.LookupDeclaredType(structDef, structDef.Name);
        orderProbe90.At(93);
        if (typeSymbol == null)
        {
            using var orderProbe93 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SignatureValidator.cs:94");
            orderProbe93.At(95);
            _logger.LogDebug($"Type symbol not found for struct: {structDef.Name}");
            orderProbe93.At(96);
            return;
        }

        orderProbe90.At(99);
        foreach (var member in structDef.Body)
        {
            if (member is FunctionDef funcDef)
            {
                ValidateMethodSignature(funcDef, typeSymbol);
            }
        }
    }

    private void ValidateInterfaceMembers(InterfaceDef interfaceDef)
    {
        using var orderProbe108 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SignatureValidator.cs:109");
        // A property's get/set and an event's add/remove are separate declarations of ONE member:
        // its name is refused once, at the first.
        orderProbe108.At(112);
        var refusedNames = new HashSet<string>(StringComparer.Ordinal);
        orderProbe108.At(113);
        foreach (var member in interfaceDef.Body)
        {
            using var orderProbe113 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SignatureValidator.cs:114");
            orderProbe113.At(115);
            ValidateInterfaceMemberName(interfaceDef, member, refusedNames);

            orderProbe113.At(117);
            if (member is not FunctionDef funcDef)
                continue;

            orderProbe113.At(120);
            if (DunderDetector.IsDunderMethod(funcDef.Name))
            {
                AddError(_context,
                    $"Dunder method '{funcDef.Name}' cannot be declared in a user-defined interface. " +
                    "Only standard library interfaces may declare dunder methods.",
                    funcDef.LineStart, funcDef.ColumnStart,
                    code: DiagnosticCodes.Validation.DunderInUserInterface,
                    span: funcDef.Span);
            }

            orderProbe113.At(130);
            ValidateSelfPositions(funcDef);
        }
    }

    /// <summary>
    /// An interface member named <c>_m</c>/<c>__m</c> is refused at the declaration (SPY0707, #2033,
    /// R-CA): interface members are public in .NET, so the underscore convention's protected/private
    /// cannot hold — the implementer's <c>_m</c> was <c>protected</c> (CS0737) and a class's
    /// <c>__m</c> <c>private virtual</c> (CS0621), behind SPY0908. A backtick-escaped name is a
    /// literal with no convention and is allowed. The predicate is the access rule itself
    /// (<see cref="AccessLevelConventions.FromName"/>), so the refusal and the classification cannot
    /// disagree about which names carry a convention: a dunder is public and is SPY0413's business.
    /// </summary>
    private void ValidateInterfaceMemberName(InterfaceDef interfaceDef, Statement member, HashSet<string> refusedNames)
    {
        using var orderProbe143 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SignatureValidator.cs:144");
        (string Name, bool Escaped, string Kind, int Line, int Column, Text.TextSpan? Span)? named = member switch
        {
            FunctionDef f => (f.Name, f.IsNameBacktickEscaped, "method", f.NameLineStart, f.NameColumnStart, f.Span),
            PropertyDef p => (p.Name, p.IsNameBacktickEscaped, "property", p.NameLineStart, p.NameColumnStart, p.Span),
            EventDef e => (e.Name, e.IsNameBacktickEscaped, "event", e.NameLineStart, e.NameColumnStart, e.Span),
            // walker-default-contract: every other interface-body statement has no member name.
            _ => null,
        };
        orderProbe143.At(153);
        if (named is not { } m
            || AccessLevelConventions.FromName(m.Name, m.Escaped) == AccessLevel.Public
            || !refusedNames.Add(m.Name))
            return;

        orderProbe143.At(158);
        var level = AccessLevelConventions.FromName(m.Name, isBacktickEscaped: false) == AccessLevel.Private
            ? "private"
            : "protected";
        orderProbe143.At(161);
        AddError(_context,
            $"Interface {m.Kind} '{m.Name}' in '{interfaceDef.Name}' is named like a {level} member, but " +
            "interface members are public in .NET. Drop the underscore, or backtick-escape the name " +
            $"(`{m.Name}`) to keep the spelling as a public member.",
            m.Line, m.Column,
            code: DiagnosticCodes.ValidationOverflow.InterfaceMemberUnderscoreName,
            span: m.Span);
    }

    /// <summary>
    /// Refuses <c>Self</c> in a VARIANT position of an interface member — nested inside a generic
    /// type argument, a tuple element, or an optional/nullable wrapper (#1342 shape 2). A top-level
    /// <c>Self</c> return or parameter is fine (it is bridged), but there is no sound bridge for
    /// <c>list[Self]</c>: C# generics are invariant, so <c>List&lt;Box&gt;</c> is not
    /// <c>List&lt;IGroupable&gt;</c>. Class-local <c>list[Self]</c> is untouched — only interface
    /// members draw this, because only they need the bridge.
    /// </summary>
    private void ValidateSelfPositions(FunctionDef funcDef)
    {
        using var orderProbe178 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SignatureValidator.cs:179");
        void Refuse(TypeAnnotation annotation, string what)
        {
            AddError(_context,
                $"'Self' cannot appear in a variant position ({what}) of an interface member. " +
                "C# generics are invariant, so no sound explicit-interface bridge exists " +
                "(list[Self] would require List<IInterface> to be List<Impl>). " +
                "Use a top-level 'Self' return or parameter, or name a concrete type.",
                annotation.LineStart, annotation.ColumnStart,
                code: DiagnosticCodes.Validation.SelfInVariantInterfacePosition,
                span: annotation.Span);
        }

        orderProbe178.At(192);
        if (HasVariantSelf(funcDef.ReturnType))
            Refuse(funcDef.ReturnType!, "return type");

        orderProbe178.At(195);
        foreach (var param in funcDef.Parameters)
        {
            if (HasVariantSelf(param.Type))
                Refuse(param.Type!, $"parameter '{param.Name}'");
        }
    }

    /// <summary>
    /// Whether <c>Self</c> appears in a variant position of <paramref name="annotation"/>: nested in
    /// a generic argument or tuple element, or the whole annotation is a <c>Self</c> wrapped as
    /// optional/nullable. A bare top-level <c>Self</c> is not variant.
    /// </summary>
    private static bool HasVariantSelf(TypeAnnotation? annotation)
    {
        using var orderProbe207 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SignatureValidator.cs:208");
        orderProbe207.At(209);
        if (annotation == null)
            return false;

        orderProbe207.At(212);
        if (annotation.Name == "Self")
            return annotation.IsOptional || annotation.IsCSharpNullable;

        orderProbe207.At(215);
        foreach (var arg in annotation.TypeArguments)
        {
            if (AnnotationMentionsSelf(arg))
                return true;
        }
        orderProbe207.At(220);
        return false;
    }

    /// <summary>Whether a <c>Self</c> appears anywhere in <paramref name="annotation"/>.</summary>
    private static bool AnnotationMentionsSelf(TypeAnnotation? annotation)
    {
        using var orderProbe224 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SignatureValidator.cs:225");
        orderProbe224.At(226);
        if (annotation == null)
            return false;
        orderProbe224.At(228);
        if (annotation.Name == "Self")
            return true;
        orderProbe224.At(230);
        foreach (var arg in annotation.TypeArguments)
        {
            if (AnnotationMentionsSelf(arg))
                return true;
        }
        orderProbe224.At(235);
        return false;
    }

    private void ValidateMethodSignature(FunctionDef funcDef, TypeSymbol owningType)
    {
        using var orderProbe238 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SignatureValidator.cs:239");
        orderProbe238.At(240);
        var methodName = funcDef.Name;

        orderProbe238.At(242);
        ValidateMemberTypeParametersAreEmittable(funcDef, owningType);

        // Check operator dunders
        orderProbe238.At(245);
        if (OperatorRegistry.IsOperatorDunder(methodName))
        {
            ValidateOperatorSignature(funcDef, owningType);
        }
        // Check protocol dunders
        else if (ProtocolRegistry.IsProtocolDunder(methodName))
        {
            ValidateProtocolSignature(funcDef, owningType);
        }
        // Reject unknown dunders
        else if (DunderDetector.IsDunderMethod(methodName))
        {
            AddError(_context,
                $"Unknown dunder method '{methodName}' on '{owningType.Name}'. " +
                "Only recognized operator and protocol dunder methods are supported.",
                funcDef.LineStart, funcDef.ColumnStart,
                code: DiagnosticCodes.Validation.UnknownDunderMethod,
                span: funcDef.Span);
        }
    }

    /// <summary>
    /// Refuses a member's OWN type parameter list on a member whose C# form cannot carry one
    /// (#1836): <c>__init__</c> lowers to a constructor and every operator dunder lowers to an
    /// <c>operator</c>/conversion declaration, and C# §15.11/§15.10 make neither generic.
    ///
    /// <para>The contract is "a member's own type parameters are EMITTED on the member". Every
    /// other member kind honours it — module function, instance method, static method,
    /// <c>__call__</c>. These two kinds accepted the declaration and emitted the parameter list
    /// nowhere, so <c>def __init__[V](self, v: V)</c> reached Roslyn as CS0246 ("the type or
    /// namespace name 'V' could not be found") behind SPY0908 and <c>def __add__[V]</c> did the
    /// same. Under the SPY0908 policy an ICE is not an acceptable answer; a refusal by name is.
    /// The cell matrix is member kind × type-parameter source, in
    /// <c>MemberTypeParameterEmissionMatrixTests</c>.</para>
    ///
    /// <para>CLASS-level type parameters are unaffected: <c>class C[T]</c> with
    /// <c>def __init__(self, v: T)</c> and <c>def __add__(self, o: C[T])</c> are emitted on the
    /// type and resolve normally. That is also the cure the refusal steers to.</para>
    /// </summary>
    private void ValidateMemberTypeParametersAreEmittable(FunctionDef funcDef, TypeSymbol owningType)
    {
        using var orderProbe284 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SignatureValidator.cs:285");
        orderProbe284.At(286);
        if (funcDef.TypeParameters.Length == 0)
            return;

        orderProbe284.At(289);
        var memberKind = funcDef.Name == DunderNames.Init
            ? "a constructor"
            : OperatorRegistry.IsOperatorDunder(funcDef.Name)
                ? "an operator"
                : null;
        orderProbe284.At(294);
        if (memberKind == null)
            return;

        orderProbe284.At(297);
        var names = string.Join(", ", funcDef.TypeParameters.Select(tp => tp.Name));
        orderProbe284.At(298);
        AddError(_context,
            $"'{funcDef.Name}' on '{owningType.Name}' cannot declare its own type parameters "
            + $"[{names}]: it is emitted as {memberKind}, and neither a C# constructor nor a C# "
            + $"operator may be generic. Move [{names}] to the type: "
            + $"'class {owningType.Name}[{names}]'.",
            funcDef.LineStart, funcDef.ColumnStart,
            code: DiagnosticCodes.ValidationOverflow.MemberTypeParametersNotEmittable,
            span: funcDef.Span);
    }

    #region Operator Signature Validation

    private void ValidateOperatorSignature(FunctionDef funcDef, TypeSymbol owningType)
    {
        using var orderProbe310 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SignatureValidator.cs:311");
        orderProbe310.At(312);
        var methodName = funcDef.Name;

        // Conversion operators are validated by ConversionOperatorValidator
        orderProbe310.At(315);
        if (OperatorRegistry.IsConversionOperator(methodName))
            return;

        orderProbe310.At(318);
        var paramCount = funcDef.Parameters.Length;
        orderProbe310.At(319);
        var expectedParamCount = OperatorRegistry.GetExpectedParamCount(methodName);

        orderProbe310.At(321);
        if (expectedParamCount.HasValue && paramCount != expectedParamCount.Value)
        {
            using var orderProbe321 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SignatureValidator.cs:322");
            orderProbe321.At(323);
            var label = OperatorRegistry.IsUnaryOperator(methodName) ? "Unary" : "Binary";
            orderProbe321.At(324);
            var paramDesc = expectedParamCount.Value == 1 ? "(self)" : "(self, other)";
            orderProbe321.At(325);
            AddError(_context,
                $"{label} operator method '{methodName}' on '{owningType.Name}' must have exactly {expectedParamCount.Value} parameter{(expectedParamCount.Value == 1 ? "" : "s")} {paramDesc}, got {paramCount}",
                funcDef.LineStart, funcDef.ColumnStart, code: DiagnosticCodes.Semantic.InvalidOperatorSignature,
                span: funcDef.Span);
        }

        // Validate return type if we have the annotation
        orderProbe310.At(332);
        if (funcDef.ReturnType != null)
        {
            ValidateOperatorReturnType(funcDef, methodName, owningType.Name);
        }
    }

    private void ValidateOperatorReturnType(FunctionDef funcDef, string methodName, string owningTypeName)
    {
        using var orderProbe338 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SignatureValidator.cs:339");
        orderProbe338.At(340);
        var returnType = funcDef.ReturnType;
        orderProbe338.At(341);
        if (returnType == null)
            return;

        // For comparison operators, return type must be bool
        orderProbe338.At(345);
        if (OperatorRegistry.IsComparisonOperator(methodName))
        {
            if (!IsTypeAnnotationBool(returnType))
            {
                AddError(_context,
                    $"Comparison operator method '{methodName}' on '{owningTypeName}' must return 'bool', got '{TypeAnnotationHelper.GetName(returnType)}'",
                    funcDef.LineStart, funcDef.ColumnStart, code: DiagnosticCodes.Semantic.InvalidOperatorSignature,
                    span: funcDef.Span);
            }
        }
        // For other operators, return type must be non-void
        else if (IsTypeAnnotationVoid(returnType))
        {
            AddError(_context,
                $"Operator method '{methodName}' on '{owningTypeName}' must return a non-void type",
                funcDef.LineStart, funcDef.ColumnStart, code: DiagnosticCodes.Semantic.InvalidOperatorSignature,
                span: funcDef.Span);
        }
    }

    #endregion

    #region Protocol Signature Validation

    private void ValidateProtocolSignature(FunctionDef funcDef, TypeSymbol owningType)
    {
        using var orderProbe369 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SignatureValidator.cs:370");
        orderProbe369.At(371);
        var methodName = funcDef.Name;
        orderProbe369.At(372);
        var protocol = ProtocolRegistry.GetProtocol(methodName);

        orderProbe369.At(374);
        if (protocol == null)
            return;

        orderProbe369.At(377);
        ValidateProtocolParameterCount(funcDef, protocol, owningType);
        orderProbe369.At(378);
        ValidateProtocolReturnType(funcDef, protocol, owningType);
        orderProbe369.At(379);
        ValidateProtocolSelfParameter(funcDef, protocol, owningType);
        orderProbe369.At(380);
        ValidateExitParameterTypes(funcDef, protocol, owningType);
        orderProbe369.At(381);
        ValidateFormatParameterType(funcDef, protocol, owningType);
    }

    /// <summary>
    /// <c>__format__(self, spec: str) -> str</c> (#2009): the spec parameter becomes the
    /// <c>format</c> argument of <c>IFormattable.ToString</c>, a string, so an annotation other than
    /// <c>str</c> is refused here rather than as a C# type error in the emitted body. The count and
    /// the return type are the generic protocol checks'.
    /// <para>
    /// The check reads the RESOLVED parameter type, the one the emitted body is typed with — not the
    /// annotation's text, which refused <c>type Spec = str; def __format__(self, spec: Spec)</c> for a
    /// parameter that is a <c>string</c>. An annotation that failed to resolve was already reported.
    /// </para>
    /// </summary>
    private void ValidateFormatParameterType(FunctionDef funcDef, ProtocolInfo protocol, TypeSymbol owningType)
    {
        using var orderProbe395 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SignatureValidator.cs:396");
        orderProbe395.At(397);
        if (protocol.DunderName != DunderNames.Format || funcDef.Parameters.Length != 2)
            return;

        orderProbe395.At(400);
        var specParam = funcDef.Parameters[1];
        orderProbe395.At(401);
        if (specParam.Type is not { } annotation)
            return;

        orderProbe395.At(404);
        var resolved = _context.SemanticInfo.GetTypeAnnotation(annotation)
            ?? _context.TypeResolver.ResolveTypeAnnotation(annotation, AnnotationPosition.Value);
        orderProbe395.At(406);
        if (resolved is not UnknownType && !resolved.Equals(SemanticType.Str))
        {
            AddError(_context,
                $"Parameter '{specParam.Name}' of '{DunderNames.Format}' on '{owningType.Name}' must be 'str', got '{TypeAnnotationHelper.GetName(annotation)}'.",
                specParam.LineStart, specParam.ColumnStart,
                code: DiagnosticCodes.Semantic.ProtocolMissingMethod,
                span: specParam.Span ?? funcDef.Span);
        }
    }

    /// <summary>
    /// Validates parameter types for the 4-arg form of __exit__/__aexit__.
    /// Expected: (self, exc_type: type?, exc_val: Exception?, exc_tb: object?)
    /// The exc_type parameter accepts 'type?' or 'object?' (since the .NET equivalent is Type?).
    /// Only validates when annotations are present — untyped parameters are allowed.
    /// </summary>
    private void ValidateExitParameterTypes(FunctionDef funcDef, ProtocolInfo protocol, TypeSymbol owningType)
    {
        using var orderProbe422 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SignatureValidator.cs:423");
        // Only apply to __exit__ and __aexit__ in their 4-arg form
        orderProbe422.At(425);
        if (protocol.DunderName != DunderNames.Exit && protocol.DunderName != DunderNames.Aexit)
            return;
        orderProbe422.At(427);
        if (funcDef.Parameters.Length != 4)
            return;

        // Parameter 1 is 'self' — validated elsewhere
        orderProbe422.At(431);
        var excTypeParam = funcDef.Parameters[1];
        orderProbe422.At(432);
        var excValParam = funcDef.Parameters[2];
        orderProbe422.At(433);
        var excTbParam = funcDef.Parameters[3];

        // exc_type: type? or object?
        orderProbe422.At(436);
        if (excTypeParam.Type != null && !IsValidExcTypeAnnotation(excTypeParam.Type))
        {
            AddError(_context,
                $"Parameter '{excTypeParam.Name}' of '{protocol.DunderName}' on '{owningType.Name}' must be 'type?' or 'object?', got '{TypeAnnotationHelper.GetName(excTypeParam.Type)}'.",
                excTypeParam.LineStart, excTypeParam.ColumnStart,
                code: DiagnosticCodes.Semantic.ProtocolMissingMethod,
                span: excTypeParam.Span ?? funcDef.Span);
        }

        // exc_val: Exception?
        orderProbe422.At(446);
        if (excValParam.Type != null && !IsValidExcValAnnotation(excValParam.Type))
        {
            AddError(_context,
                $"Parameter '{excValParam.Name}' of '{protocol.DunderName}' on '{owningType.Name}' must be 'Exception?', got '{TypeAnnotationHelper.GetName(excValParam.Type)}'.",
                excValParam.LineStart, excValParam.ColumnStart,
                code: DiagnosticCodes.Semantic.ProtocolMissingMethod,
                span: excValParam.Span ?? funcDef.Span);
        }

        // exc_tb: object?
        orderProbe422.At(456);
        if (excTbParam.Type != null && !IsValidExcTbAnnotation(excTbParam.Type))
        {
            AddError(_context,
                $"Parameter '{excTbParam.Name}' of '{protocol.DunderName}' on '{owningType.Name}' must be 'object?', got '{TypeAnnotationHelper.GetName(excTbParam.Type)}'.",
                excTbParam.LineStart, excTbParam.ColumnStart,
                code: DiagnosticCodes.Semantic.ProtocolMissingMethod,
                span: excTbParam.Span ?? funcDef.Span);
        }
    }

    private static bool IsValidExcTypeAnnotation(TypeAnnotation annotation)
    {
        using var orderProbe466 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SignatureValidator.cs:467");
        // Accept 'type?' or 'object?' (both must be nullable)
        orderProbe466.At(469);
        if (!annotation.IsOptional)
            return false;
        orderProbe466.At(471);
        if (annotation.TypeArguments.Length != 0)
            return false;
        orderProbe466.At(473);
        return annotation.Name == BuiltinNames.Type || annotation.Name == BuiltinNames.Object;
    }

    private static bool IsValidExcValAnnotation(TypeAnnotation annotation)
    {
        using var orderProbe476 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SignatureValidator.cs:477");
        // Accept 'Exception?'
        orderProbe476.At(479);
        if (!annotation.IsOptional)
            return false;
        orderProbe476.At(481);
        if (annotation.TypeArguments.Length != 0)
            return false;
        orderProbe476.At(483);
        return annotation.Name == "Exception";
    }

    private static bool IsValidExcTbAnnotation(TypeAnnotation annotation)
    {
        using var orderProbe486 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SignatureValidator.cs:487");
        // Accept 'object?'
        orderProbe486.At(489);
        if (!annotation.IsOptional)
            return false;
        orderProbe486.At(491);
        if (annotation.TypeArguments.Length != 0)
            return false;
        orderProbe486.At(493);
        return annotation.Name == BuiltinNames.Object;
    }

    private void ValidateProtocolParameterCount(FunctionDef funcDef, ProtocolInfo protocol, TypeSymbol owningType)
    {
        using var orderProbe496 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SignatureValidator.cs:497");
        orderProbe496.At(498);
        var actualCount = funcDef.Parameters.Length;
        orderProbe496.At(499);
        var expectedCount = protocol.ExpectedParamCount;
        orderProbe496.At(500);
        var alternateCount = protocol.AlternateParamCount;

        // -1 means any count (e.g., __init__ can have any number of params)
        orderProbe496.At(503);
        if (expectedCount == -1)
            return;

        // Accept either the expected count or the alternate count (e.g., __exit__ accepts 1 or 4)
        orderProbe496.At(507);
        if (actualCount == expectedCount || (alternateCount.HasValue && actualCount == alternateCount.Value))
            return;

        // Provide context-specific parameter descriptions
        orderProbe496.At(511);
        var paramDescription = DescribeExpectedParameters(expectedCount, protocol.DunderName);
        orderProbe496.At(512);
        var alternateDescription = alternateCount.HasValue
            ? $" or {alternateCount.Value} parameter{(alternateCount.Value == 1 ? "" : "s")} {DescribeExpectedParameters(alternateCount.Value, protocol.DunderName)}"
            : "";

        orderProbe496.At(516);
        var interfaceHint = protocol.SharpyCoreInterface != null
            ? $" See interface '{protocol.SharpyCoreInterface}' for expected signature."
            : "";

        orderProbe496.At(520);
        AddError(_context,
            $"Protocol method '{protocol.DunderName}' on '{owningType.Name}' must have exactly " +
            $"{expectedCount} parameter{(expectedCount == 1 ? "" : "s")} {paramDescription}{alternateDescription}, got {actualCount}.{interfaceHint}",
            funcDef.LineStart, funcDef.ColumnStart, code: DiagnosticCodes.Semantic.ProtocolMissingMethod,
            span: funcDef.Span);
    }

    /// <summary>
    /// The parameter list a protocol dunder's count message names — the dunder's OWN signature. The
    /// binary-operator spelling <c>(self, other)</c> was the two-parameter default, so the one
    /// two-parameter row without an arm, <c>__format__</c> (#2009), was told it needed an
    /// <c>other</c>; there is no default for a count that has named rows, only the neutral
    /// "(N parameters)" for a count no row uses.
    /// </summary>
    private static string DescribeExpectedParameters(int count, string dunderName)
    {
        return (count, dunderName) switch
        {
            (1, _) => "(self)",
            (2, DunderNames.Contains) => "(self, item)",
            (2, DunderNames.GetItem) => "(self, index)",
            (2, DunderNames.Format) => "(self, format_spec: str)",
            (3, DunderNames.SetItem) => "(self, index, value)",
            (4, DunderNames.Exit) or (4, DunderNames.Aexit) => "(self, exc_type, exc_val, exc_tb)",
            _ => $"({count} parameters)"
        };
    }

    private void ValidateProtocolReturnType(FunctionDef funcDef, ProtocolInfo protocol, TypeSymbol owningType)
    {
        using var orderProbe548 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SignatureValidator.cs:549");
        // Skip if no return type expectation
        orderProbe548.At(551);
        if (protocol.ExpectedReturnType == null)
            return;

        // Skip if no return type annotation
        orderProbe548.At(555);
        if (funcDef.ReturnType == null)
            return;

        // Select expected return type based on which param-count form was used.
        // For protocols with an alternate signature (e.g., __exit__), the 4-arg
        // form may have a different expected return type (e.g., bool to suppress).
        orderProbe548.At(561);
        var actualParamCount = funcDef.Parameters.Length;
        orderProbe548.At(562);
        var expectedReturnType = protocol.ExpectedReturnType;
        orderProbe548.At(563);
        if (protocol.AlternateParamCount.HasValue
            && actualParamCount == protocol.AlternateParamCount.Value
            && protocol.AlternateReturnType != null)
        {
            expectedReturnType = protocol.AlternateReturnType;
        }

        orderProbe548.At(570);
        var actualReturnType = TypeAnnotationHelper.GetName(funcDef.ReturnType);

        // Normalize: "None" and "void" are equivalent
        orderProbe548.At(573);
        var expectedNormalized = expectedReturnType == BuiltinNames.None ? "void" : expectedReturnType;
        orderProbe548.At(574);
        var actualNormalized = actualReturnType == BuiltinNames.None ? "void" : actualReturnType;

        orderProbe548.At(576);
        if (!string.Equals(actualNormalized, expectedNormalized, StringComparison.OrdinalIgnoreCase))
        {
            using var orderProbe576 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SignatureValidator.cs:577");
            orderProbe576.At(578);
            var interfaceHint = protocol.SharpyCoreInterface != null
                ? $" See interface '{protocol.SharpyCoreInterface}' for expected signature."
                : "";

            orderProbe576.At(582);
            AddError(_context,
                $"Protocol method '{protocol.DunderName}' on '{owningType.Name}' must return " +
                $"'{expectedReturnType}', got '{actualReturnType}'.{interfaceHint}",
                funcDef.LineStart, funcDef.ColumnStart, code: DiagnosticCodes.Semantic.ProtocolMissingMethod,
                span: funcDef.Span);
        }
    }

    private void ValidateProtocolSelfParameter(FunctionDef funcDef, ProtocolInfo protocol, TypeSymbol owningType)
    {
        using var orderProbe590 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SignatureValidator.cs:591");
        // Check if there are any parameters
        orderProbe590.At(593);
        if (funcDef.Parameters.Length == 0)
        {
            using var orderProbe593 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SignatureValidator.cs:594");
            // For variable-param protocols (like __init__) with 0 params, error about 'self'
            orderProbe593.At(596);
            if (protocol.ExpectedParamCount == -1)
            {
                AddError(_context,
                    $"Protocol method '{protocol.DunderName}' on '{owningType.Name}' must have 'self' as first parameter",
                    funcDef.LineStart, funcDef.ColumnStart, code: DiagnosticCodes.Semantic.ProtocolMissingMethod,
                    span: funcDef.Span);
            }
            orderProbe593.At(603);
            return;
        }

        // Validate that the first parameter is named 'self'
        orderProbe590.At(607);
        if (funcDef.Parameters[0].Name != PythonNames.Self)
        {
            AddError(_context,
                $"First parameter of protocol method '{protocol.DunderName}' on '{owningType.Name}' must be " +
                $"'self', got '{funcDef.Parameters[0].Name}'",
                funcDef.LineStart, funcDef.ColumnStart, code: DiagnosticCodes.Semantic.ProtocolMissingMethod,
                span: funcDef.Span);
        }
    }

    #endregion

    #region Helper Methods

    private static bool IsTypeAnnotationBool(TypeAnnotation typeAnnotation)
    {
        return typeAnnotation.Name == BuiltinNames.Bool && typeAnnotation.TypeArguments.Length == 0 && !typeAnnotation.IsOptional;
    }

    private static bool IsTypeAnnotationVoid(TypeAnnotation typeAnnotation)
    {
        return typeAnnotation.Name == BuiltinNames.None && typeAnnotation.TypeArguments.Length == 0;
    }

    #endregion
}
