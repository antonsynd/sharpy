using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Emits hint-severity transition diagnostics that inform Python and C# developers
/// about behavioral differences in Sharpy. Each hint targets a specific axis where
/// Sharpy's semantics diverge from one of its source languages — see
/// <c>docs/deviations.yaml</c> for the full catalog.
///
/// Currently emitted:
/// <list type="bullet">
///   <item>SPY0470 — <c>len()</c> on a string literal containing non-BMP characters
///         (UTF-16 code-unit count vs. Python's code-point count).</item>
///   <item>SPY0471 — assignment of a struct-typed value to a variable
///         (value-copy semantics vs. Python's reference semantics).</item>
///   <item>SPY0472 — typed variadic parameter (<c>*args: T</c>) — Sharpy's
///         <c>*args</c> is homogeneous (<c>params T[]</c>), unlike Python's
///         heterogeneous tuple.</item>
///   <item>SPY0473 — <c>@classmethod</c> decorator usage — not supported in Sharpy;
///         use <c>@static</c> with explicit type parameters or a factory method.</item>
///   <item>SPY0476 — negative tuple index literal (<c>t[-1]</c>) — Sharpy tuples
///         do not support negative indexing; use the positive index instead.</item>
///   <item>SPY0477 — <c>@static</c> on a class/struct/interface method that already
///         lacks a <c>self</c> parameter (decorator is unnecessary; Sharpy auto-detects
///         static methods). Note: <c>@staticmethod</c> is a hard error via
///         DecoratorValidator, so it is not flagged here.</item>
/// </list>
///
/// Hints share suppression with warnings but are NOT promoted to errors under
/// <c>TreatWarningsAsErrors</c>.
/// </summary>
internal sealed class TransitionWarningValidator : ValidatingAstWalker
{
    public override string Name => "TransitionWarning";

    // After NamingConventionValidator (55), before DecoratorValidator (60).
    public override int Order => 56;

    /// <summary>
    /// Tracks nesting inside class/struct/interface bodies. Used to scope
    /// the @static / @staticmethod hint to type members only — at module
    /// level, those decorators have different meaning and DecoratorValidator
    /// already governs validity.
    /// </summary>
    private int _typeDepth;

    public override void Validate(Module module, SemanticContext context)
    {
        using var orderProbe51 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("TransitionWarningValidator.cs:52");
        orderProbe51.At(53);
        _typeDepth = 0;
        orderProbe51.At(54);
        base.Validate(module, context);
    }

    public override void VisitClassDef(ClassDef node)
    {
        _typeDepth++;
        try
        { base.VisitClassDef(node); }
        finally { _typeDepth--; }
    }

    public override void VisitStructDef(StructDef node)
    {
        _typeDepth++;
        try
        { base.VisitStructDef(node); }
        finally { _typeDepth--; }
    }

    public override void VisitInterfaceDef(InterfaceDef node)
    {
        _typeDepth++;
        try
        { base.VisitInterfaceDef(node); }
        finally { _typeDepth--; }
    }

    public override void VisitFunctionCall(FunctionCall node)
    {
        using var orderProbe81 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("TransitionWarningValidator.cs:82");
        orderProbe81.At(83);
        CheckUtf16StringLength(node);
        orderProbe81.At(84);
        base.VisitFunctionCall(node);
    }

    public override void VisitAssignment(Assignment node)
    {
        using var orderProbe87 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("TransitionWarningValidator.cs:88");
        orderProbe87.At(89);
        CheckStructValueSemantics(node);
        orderProbe87.At(90);
        base.VisitAssignment(node);
    }

    /// <summary>
    /// The function body currently being walked, which is the scope the alias query searches.
    /// Null at module level; saved and restored so a nested def does not leak its body outward.
    /// </summary>
    private IReadOnlyList<Statement>? _enclosingBody;

    public override void VisitFunctionDef(FunctionDef node)
    {
        using var orderProbe99 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("TransitionWarningValidator.cs:100");
        orderProbe99.At(101);
        CheckUnnecessaryStaticDecorator(node);
        orderProbe99.At(102);
        CheckHomogeneousVariadic(node);
        orderProbe99.At(103);
        CheckNoClassmethod(node);

        orderProbe99.At(105);
        var enclosing = _enclosingBody;
        orderProbe99.At(106);
        _enclosingBody = node.Body;
        orderProbe99.At(107);
        base.VisitFunctionDef(node);
        orderProbe99.At(108);
        _enclosingBody = enclosing;
    }

    public override void VisitIndexAccess(IndexAccess node)
    {
        using var orderProbe111 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("TransitionWarningValidator.cs:112");
        orderProbe111.At(113);
        CheckNegativeTupleIndex(node);
        orderProbe111.At(114);
        base.VisitIndexAccess(node);
    }

    // ──────────────────────────────────────────────────────────────────────
    // SPY0470 — len() on a string literal with non-BMP characters
    // ──────────────────────────────────────────────────────────────────────

    private void CheckUtf16StringLength(FunctionCall node)
    {
        using var orderProbe121 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("TransitionWarningValidator.cs:122");
        // Only positional len(<string-literal>) calls qualify. Keyword args or
        // argument counts != 1 fall through to type-checker validation.
        orderProbe121.At(125);
        if (node.Arguments.Length != 1 || node.KeywordArguments.Length != 0)
            return;

        orderProbe121.At(128);
        if (node.Arguments[0] is not StringLiteral strLit)
            return;

        orderProbe121.At(131);
        if (!IsBuiltinLenCall(node))
            return;

        orderProbe121.At(134);
        if (!ContainsNonBmpChar(strLit.Value))
            return;

        orderProbe121.At(137);
        var utf16Length = strLit.Value.Length;
        orderProbe121.At(138);
        var codePointCount = CountCodePoints(strLit.Value);

        orderProbe121.At(140);
        AddHint(
            $"len() on this string returns the UTF-16 code-unit count ({utf16Length}), "
                + $"not the Python-style code-point count ({codePointCount}). "
                + "The literal contains non-BMP characters (surrogate pairs in UTF-16) "
                + "such as supplementary-plane symbols or emoji. "
                + "If you need the code-point count, iterate via runes or use a helper "
                + "such as 'sum(1 for _ in s)' over a code-point enumeration.",
            node.LineStart, node.ColumnStart,
            code: DiagnosticCodes.Validation.Utf16StringLengthHint,
            span: node.Span);
    }

    /// <summary>
    /// Returns true if the call's resolved target is one of the builtin <c>len</c>
    /// overloads. Returns false when the user has shadowed <c>len</c> with their
    /// own symbol or when the call could not be resolved.
    /// </summary>
    private bool IsBuiltinLenCall(FunctionCall call)
    {
        using var orderProbe157 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("TransitionWarningValidator.cs:158");
        orderProbe157.At(159);
        if (AstHelper.UnwrapParenthesized(call.Function) is not Identifier id || id.Name != "len")
            return false;

        orderProbe157.At(162);
        var target = Context.SemanticInfo.GetCallTarget(call);
        orderProbe157.At(163);
        if (target != null)
        {
            using var orderProbe163 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("TransitionWarningValidator.cs:164");
            orderProbe163.At(165);
            var overloads = Context.Builtins.GetFunctionOverloads("len");
            orderProbe163.At(166);
            return overloads != null && overloads.Contains(target);
        }

        // Builtin functions handled by BuiltinReturnTypeInference don't get a
        // call target recorded. Fall back to identifier resolution to detect shadowing.
        orderProbe157.At(171);
        var resolved = Context.SemanticInfo.GetIdentifierSymbol(id);
        orderProbe157.At(172);
        var builtinOverloads = Context.Builtins.GetFunctionOverloads("len");
        orderProbe157.At(173);
        if (builtinOverloads == null || builtinOverloads.Count == 0)
            return false;

        orderProbe157.At(176);
        if (resolved is VariableSymbol)
            return false;

        orderProbe157.At(179);
        if (resolved is FunctionSymbol fs)
            return builtinOverloads.Contains(fs);

        orderProbe157.At(182);
        return true;
    }

    private static bool ContainsNonBmpChar(string value)
    {
        using var orderProbe185 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("TransitionWarningValidator.cs:186");
        orderProbe185.At(187);
        for (int i = 0; i < value.Length; i++)
        {
            if (char.IsHighSurrogate(value[i]))
                return true;
        }
        orderProbe185.At(192);
        return false;
    }

    private static int CountCodePoints(string value)
    {
        using var orderProbe195 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("TransitionWarningValidator.cs:196");
        orderProbe195.At(197);
        int count = 0;
        orderProbe195.At(198);
        for (int i = 0; i < value.Length;)
        {
            // A well-formed surrogate pair encodes a single non-BMP code point.
            if (i + 1 < value.Length
                && char.IsHighSurrogate(value[i])
                && char.IsLowSurrogate(value[i + 1]))
            {
                count++;
                i += 2;
            }
            else
            {
                count++;
                i++;
            }
        }
        orderProbe195.At(214);
        return count;
    }

    // ──────────────────────────────────────────────────────────────────────
    // SPY0471 — Struct value-semantics on assignment
    // ──────────────────────────────────────────────────────────────────────

    private void CheckStructValueSemantics(Assignment node)
    {
        using var orderProbe221 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("TransitionWarningValidator.cs:222");
        // Only plain `x = expr` assignments — compound operators (+=, etc.)
        // mutate in place rather than rebinding, so the value-copy framing
        // doesn't apply.
        orderProbe221.At(226);
        if (node.Operator != AssignmentOperator.Assign)
            return;

        // Only flag identifier targets ("assigned to another variable"),
        // not member or indexed targets.
        orderProbe221.At(231);
        if (node.Target is not Identifier)
            return;

        orderProbe221.At(234);
        var rhsType = Context.SemanticInfo.GetExpressionType(node.Value);
        orderProbe221.At(235);
        if (rhsType is not UserDefinedType udt)
            return;

        orderProbe221.At(238);
        if (udt.Symbol?.TypeKind != TypeKind.Struct)
            return;

        orderProbe221.At(241);
        AddHint(
            $"Assigning a value of struct type '{udt.Name}' creates a copy: "
                + "the new variable holds an independent value (struct value-semantics). "
                + "Mutations to one binding will not be visible through the other. "
                + "This differs from Python, where all object bindings are references.",
            node.LineStart, node.ColumnStart,
            code: DiagnosticCodes.Validation.StructValueSemanticsHint,
            span: node.Span);
    }

    // ──────────────────────────────────────────────────────────────────────
    // SPY0477 — Unnecessary @static on a method without self
    // ──────────────────────────────────────────────────────────────────────

    private void CheckUnnecessaryStaticDecorator(FunctionDef node)
    {
        using var orderProbe255 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("TransitionWarningValidator.cs:256");
        orderProbe255.At(257);
        if (node.Decorators.Length == 0)
            return;

        // Only emit for class/struct/interface members. At module level the
        // decorator has a different role (e.g., on a module-level field), and
        // DecoratorValidator already governs validity there.
        orderProbe255.At(263);
        if (_typeDepth == 0)
            return;

        // The hint applies precisely when the method is already static-shaped:
        // either it has no parameters, or its first parameter is not the
        // implicit `self` (untyped first parameter named "self").
        orderProbe255.At(269);
        if (HasSelfParameter(node))
            return;

        // Only match @static — @staticmethod is already rejected as a hard error
        // by DecoratorValidator (Order 60), so emitting an advisory hint here would
        // contradict the error diagnostic.
        orderProbe255.At(275);
        Decorator? staticDecorator = null;
        orderProbe255.At(276);
        foreach (var dec in node.Decorators)
        {
            if (dec.Name == DecoratorNames.Static)
            {
                using var orderProbe278 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("TransitionWarningValidator.cs:279");
                orderProbe278.At(280);
                staticDecorator = dec;
                orderProbe278.At(281);
                break;
            }
        }

        orderProbe255.At(285);
        if (staticDecorator is null)
            return;

        orderProbe255.At(288);
        AddHint(
            $"@static is unnecessary on '{node.Name}': the method already lacks a "
                + "'self' parameter, and Sharpy automatically treats methods without a "
                + "'self' first parameter as static. "
                + "You can drop the decorator without changing behavior. "
                + "(Python's @staticmethod and C#'s 'static' keyword are explicit; "
                + "Sharpy infers the same fact from the parameter list.)",
            staticDecorator.LineStart, staticDecorator.ColumnStart,
            code: DiagnosticCodes.Validation.UnnecessaryStaticDecoratorHint,
            span: staticDecorator.Span);
    }

    /// <summary>
    /// Returns true when the function definition begins with the implicit
    /// instance receiver: a first parameter named <c>self</c> with no type
    /// annotation. A typed <c>self: T</c> first parameter is treated as a
    /// regular parameter, in which case the method is considered static-shaped.
    /// </summary>
    private static bool HasSelfParameter(FunctionDef node)
    {
        using var orderProbe306 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("TransitionWarningValidator.cs:307");
        orderProbe306.At(308);
        if (node.Parameters.Length == 0)
            return false;

        orderProbe306.At(311);
        var first = node.Parameters[0];
        orderProbe306.At(312);
        return first.Name == "self" && first.Type == null;
    }

    // ──────────────────────────────────────────────────────────────────────
    // SPY0472 — Homogeneous variadic (*args) hint
    // ──────────────────────────────────────────────────────────────────────

    private void CheckHomogeneousVariadic(FunctionDef node)
    {
        foreach (var param in node.Parameters)
        {
            if (param.IsVariadic && param.Type != null)
            {
                AddHint(
                    $"Sharpy variadic parameters (*args) are homogeneous — all arguments must match "
                        + $"the declared type '{TypeAnnotationKey.Of(param.Type)}', unlike Python's "
                        + "heterogeneous *args. The parameter is lowered to C# 'params T[]'.",
                    param.LineStart, param.ColumnStart,
                    code: DiagnosticCodes.Validation.HomogeneousVariadicHint,
                    span: param.Span);
            }
        }
    }

    // ──────────────────────────────────────────────────────────────────────
    // SPY0473 — @classmethod not supported hint
    // ──────────────────────────────────────────────────────────────────────

    private void CheckNoClassmethod(FunctionDef node)
    {
        foreach (var dec in node.Decorators)
        {
            if (dec.Name == DecoratorNames.ClassMethod)
            {
                using var orderProbe344 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("TransitionWarningValidator.cs:345");
                orderProbe344.At(346);
                AddHint(
                    "@classmethod is not supported in Sharpy — use @static with explicit type "
                        + "parameters, or a factory method pattern instead. Sharpy auto-detects "
                        + "static methods from the absence of a 'self' parameter.",
                    dec.LineStart, dec.ColumnStart,
                    code: DiagnosticCodes.Validation.NoClassmethodHint,
                    span: dec.Span);
                orderProbe344.At(353);
                break;
            }
        }
    }

    // ──────────────────────────────────────────────────────────────────────
    // SPY0476 — Negative tuple index hint
    // ──────────────────────────────────────────────────────────────────────

    private void CheckNegativeTupleIndex(IndexAccess node)
    {
        using var orderProbe362 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("TransitionWarningValidator.cs:363");
        orderProbe362.At(364);
        var targetType = Context.SemanticInfo.GetExpressionType(node.Object);
        orderProbe362.At(365);
        if (targetType is not TupleType)
            return;

        // Negative integer literal: parser emits UnaryOp(Minus, IntegerLiteral).
        orderProbe362.At(369);
        if (node.Index is not UnaryOp { Operator: UnaryOperator.Minus } unary)
            return;
        orderProbe362.At(371);
        if (unary.Operand is not IntegerLiteral)
            return;

        orderProbe362.At(374);
        AddHint(
            "Negative tuple indices are not supported in Sharpy — use the positive index instead "
                + "(e.g., t[2] instead of t[-1] for a 3-element tuple). Unlike Python, tuple "
                + "element access is statically typed and resolved at compile time.",
            node.LineStart, node.ColumnStart,
            code: DiagnosticCodes.Validation.NegativeTupleIndexHint,
            span: node.Span);
    }
}
