using Sharpy.Compiler.Shared;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Enforces dunder method invocation rules:
/// - Dunder methods cannot be called directly from non-dunder code (SPY0427)
/// - Inside a dunder, dunder calls must be on self or super() (SPY0428)
/// - Dunder method references cannot be captured (SPY0429)
///
/// See docs/language_specification/dunder_invocation_rules.md for the full spec.
/// </summary>
internal class DunderInvocationValidator : ValidatingAstWalker
{
    public override string Name => "DunderInvocationValidator";
    public override int Order => 460; // After AccessValidator (450), before ProtocolValidator (500)

    private bool _inDunderMethod;

    public override void Validate(Module module, SemanticContext context)
    {
        using var orderProbe22 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DunderInvocationValidator.cs:23");
        orderProbe22.At(24);
        _inDunderMethod = false;
        orderProbe22.At(25);
        base.Validate(module, context);
    }

    public override void VisitFunctionDef(FunctionDef node)
    {
        using var orderProbe28 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DunderInvocationValidator.cs:29");
        orderProbe28.At(30);
        var wasDunder = _inDunderMethod;
        orderProbe28.At(31);
        _inDunderMethod = DunderDetector.IsDunderMethod(node.Name);

        orderProbe28.At(33);
        base.VisitFunctionDef(node);

        orderProbe28.At(35);
        _inDunderMethod = wasDunder;
    }

    public override void VisitFunctionCall(FunctionCall node)
    {
        // Matched against the canonical (paren-stripped) callee: `(self.__len__)()` is an immediate
        // call, so the parentheses must not turn it into a capture (#1170). Skipping the base
        // traversal below means the wrapper is never visited, so VisitMemberAccess — which reports
        // the capture — never sees an immediate call target either way.
        if (AstHelper.UnwrapParenthesized(node.Function) is MemberAccess memberAccess
            && DunderDetector.IsDunderMethod(memberAccess.Member)
            && !DunderDetector.IsDunderProperty(memberAccess.Member))
        {
            using var orderProbe46 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DunderInvocationValidator.cs:47");
            // This is a dunder method call (e.g., self.__eq__(other))
            orderProbe46.At(49);
            var dunderName = memberAccess.Member;

            orderProbe46.At(51);
            if (!_inDunderMethod)
            {
                // SPY0427: Calling a dunder from outside a dunder method
                AddError(
                    $"Cannot invoke dunder method '{dunderName}' directly. Use the corresponding operator or built-in function.",
                    memberAccess.LineStart, memberAccess.ColumnStart,
                    code: DiagnosticCodes.Validation.DunderDirectInvocation,
                    span: memberAccess.Span);
            }
            else if (!IsSelfOrSuper(memberAccess.Object))
            {
                // SPY0428: Dunder call on wrong receiver
                AddError(
                    $"Dunder method '{dunderName}' can only be called on 'self' or 'super()' within another dunder method.",
                    memberAccess.LineStart, memberAccess.ColumnStart,
                    code: DiagnosticCodes.Validation.DunderWrongReceiver,
                    span: memberAccess.Span);
            }

            // Recurse into the receiver object (but not the MemberAccess itself — we handled it)
            orderProbe46.At(71);
            Visit(memberAccess.Object);

            // Always validate arguments
            orderProbe46.At(74);
            foreach (var arg in node.Arguments)
                Visit(arg);
            orderProbe46.At(76);
            foreach (var kwArg in node.KeywordArguments)
                Visit(kwArg.Value);
        }
        else
        {
            // Not a dunder call — let the base traversal handle all children normally
            base.VisitFunctionCall(node);
        }
    }

    public override void VisitMemberAccess(MemberAccess node)
    {
        using var orderProbe86 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DunderInvocationValidator.cs:87");
        // Dunder properties (e.g., __name__, __doc__) are attributes, not methods
        orderProbe86.At(89);
        if (!DunderDetector.IsDunderProperty(node.Member)
            && DunderDetector.IsDunderMethod(node.Member))
        {
            // A dunder MemberAccess that is NOT a direct call target is a capture.
            // (Dunder MemberAccess nodes that ARE call targets are handled in VisitFunctionCall
            // and never reach here because we skip the base traversal for those.)
            AddError(
                $"Cannot capture dunder method reference '{node.Member}'. Dunder methods must be called immediately.",
                node.LineStart, node.ColumnStart,
                code: DiagnosticCodes.Validation.DunderCapture,
                span: node.Span);
        }

        orderProbe86.At(102);
        base.VisitMemberAccess(node);
    }

    private static bool IsSelfOrSuper(Expression expr)
    {
        return expr is Identifier { Name: PythonNames.Self } || expr is SuperExpression;
    }
}
