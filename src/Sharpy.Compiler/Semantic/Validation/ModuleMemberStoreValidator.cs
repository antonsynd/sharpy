using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;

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

    public override void Visit(Node node)
    {
        var isOperand = node is ModifiedArgument;
        var targets = node is ModifiedArgument { Modifier: ParameterModifier.Ref } reference
            ? [reference.Argument]
            : InitializerCycleValidator.StoreTargetsOf(node);
        foreach (var target in targets.SelectMany(InitializerCycleValidator.StoreTargetLeaves))
        {
            // A constant passed by `out` or `ref` is the checker's SPY0389.
            if (target is MemberAccess member
                && Context.SemanticInfo.GetModuleMemberResolution(member)?.Member is VariableSymbol stored
                && !(isOperand && stored.IsConstant))
            {
                Refuse(target, stored);
            }
        }

        base.Visit(node);
    }

    private void Refuse(Expression target, VariableSymbol stored)
    {
        if (stored.IsConstant)
            AddError($"Cannot reassign constant variable '{stored.Name}'", target, code: DiagnosticCodes.Semantic.InvalidAssignmentTarget);
        else if (stored.IsLet)
            AddError(TypeChecker.LetAssignedOnceMessage(stored.Name), target, code: DiagnosticCodes.Semantic.InvalidAssignmentTarget);
    }
}
