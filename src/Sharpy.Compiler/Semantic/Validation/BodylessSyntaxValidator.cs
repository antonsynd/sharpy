using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Emits SPY0464 deprecation warnings for body-less method declarations.
///
/// Body-less form (no colon, no body):
///   @abstract
///   def foo(self) -> int
///
/// This form is deprecated. Users should use the explicit ellipsis form instead:
///   @abstract
///   def foo(self) -> int: ...
///
/// Detection: The parser synthesizes an EllipsisLiteral with a null Span for body-less
/// methods. Explicit "..." syntax produces an EllipsisLiteral with a non-null Span.
/// </summary>
internal class BodylessSyntaxValidator : ValidatingAstWalker
{
    public override string Name => "BodylessSyntaxValidator";
    public override int Order => 62; // After DecoratorValidator (60), before SignatureValidator (150)

    private bool _insideTypeDefinition;

    public override void Validate(Module module, SemanticContext context)
    {
        using var orderProbe28 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("BodylessSyntaxValidator.cs:29");
        orderProbe28.At(30);
        _insideTypeDefinition = false;
        orderProbe28.At(31);
        base.Validate(module, context);
    }

    public override void VisitClassDef(ClassDef node)
    {
        using var orderProbe34 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("BodylessSyntaxValidator.cs:35");
        orderProbe34.At(36);
        var previous = _insideTypeDefinition;
        orderProbe34.At(37);
        _insideTypeDefinition = true;
        orderProbe34.At(38);
        base.VisitClassDef(node);
        orderProbe34.At(39);
        _insideTypeDefinition = previous;
    }

    public override void VisitInterfaceDef(InterfaceDef node)
    {
        using var orderProbe42 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("BodylessSyntaxValidator.cs:43");
        orderProbe42.At(44);
        var previous = _insideTypeDefinition;
        orderProbe42.At(45);
        _insideTypeDefinition = true;
        orderProbe42.At(46);
        base.VisitInterfaceDef(node);
        orderProbe42.At(47);
        _insideTypeDefinition = previous;
    }

    public override void VisitFunctionDef(FunctionDef node)
    {
        using var orderProbe50 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("BodylessSyntaxValidator.cs:51");
        orderProbe50.At(52);
        if (_insideTypeDefinition && IsSynthesizedEllipsisBody(node))
        {
            AddWarning(
                $"Body-less method declaration '{node.Name}' is deprecated. Use 'def {node.Name}(...): ...' instead.",
                line: node.LineStart,
                column: node.ColumnStart,
                code: DiagnosticCodes.Validation.DeprecatedBodylessSyntax,
                span: node.Span);
        }

        orderProbe50.At(62);
        base.VisitFunctionDef(node);
    }

    /// <summary>
    /// Detects if a FunctionDef has a synthesized ellipsis body (created by the parser
    /// for body-less declarations). Synthesized ellipses have a null Span, while
    /// explicit "..." written by the user have a non-null Span.
    ///
    /// <para>Stub detection itself goes through the shared authority (#1214), which returns the
    /// node precisely so this Span test survives — an explicit <c>(...)</c> is user-written syntax
    /// and must not be reported as deprecated body-less syntax.</para>
    /// </summary>
    private static bool IsSynthesizedEllipsisBody(FunctionDef node)
    {
        using var orderProbe74 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("BodylessSyntaxValidator.cs:75");
        orderProbe74.At(76);
        if (node.Body.Length != 1)
            return false;

        orderProbe74.At(79);
        return AstHelper.TryGetEllipsisStub(node.Body[0], out var ellipsis)
               && ellipsis.Span is null;
    }
}
