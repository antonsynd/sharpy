using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Refuses a store that reaches another module's <c>const</c> or <c>let</c> through its module (<c>lib.K = 2</c>):
/// SPY0225, as the store to the imported name is. Every position the grammar stores through asks here: an
/// assignment of any operator, a <c>for</c>, comprehension and <c>with</c> target, and an <c>out</c> or <c>ref</c>
/// argument, each at any tuple, list or star depth.
/// </summary>
internal sealed class ModuleMemberStoreValidator : ValidatingAstWalker
{
    public override string Name => "ModuleMemberStoreValidator";
    public override int Order => 413;

    public override void VisitAssignment(Assignment node)
    {
        CheckTarget(node.Target);
        base.VisitAssignment(node);
    }

    public override void VisitForStatement(ForStatement node)
    {
        CheckTarget(node.Target);
        base.VisitForStatement(node);
    }

    public override void VisitForClause(ForClause node)
    {
        CheckTarget(node.Target);
        base.VisitForClause(node);
    }

    public override void VisitWithStatement(WithStatement node)
    {
        foreach (var item in node.Items)
        {
            if (item.Target != null)
                CheckTarget(item.Target);
        }

        base.VisitWithStatement(node);
    }

    public override void VisitModifiedArgument(ModifiedArgument node)
    {
        // A constant passed by `out` or `ref` is the checker's SPY0389.
        if (node.Modifier is ParameterModifier.Out or ParameterModifier.Ref
            && StoredModuleVariable(node.Argument) is { IsConstant: false } stored)
        {
            Refuse(node.Argument, stored);
        }

        base.VisitModifiedArgument(node);
    }

    private void CheckTarget(Expression target)
    {
        switch (AstHelper.UnwrapParenthesized(target))
        {
            case TupleLiteral tuple:
                foreach (var element in tuple.Elements)
                    CheckTarget(element);
                break;
            case ListLiteral list:
                foreach (var element in list.Elements)
                    CheckTarget(element);
                break;
            case StarExpression star:
                CheckTarget(star.Operand);
                break;
            case var single when StoredModuleVariable(single) is { } stored:
                Refuse(single, stored);
                break;
            default:
                break;
        }
    }

    private VariableSymbol? StoredModuleVariable(Expression target)
        => AstHelper.UnwrapParenthesized(target) is MemberAccess member
            ? Context.SemanticInfo.GetModuleMemberResolution(member)?.Member as VariableSymbol
            : null;

    private void Refuse(Expression target, VariableSymbol stored)
    {
        if (stored.IsConstant)
            AddError($"Cannot reassign constant variable '{stored.Name}'", target, code: DiagnosticCodes.Semantic.InvalidAssignmentTarget);
        else if (stored.IsLet)
            AddError(TypeChecker.LetAssignedOnceMessage(stored.Name), target, code: DiagnosticCodes.Semantic.InvalidAssignmentTarget);
    }
}
