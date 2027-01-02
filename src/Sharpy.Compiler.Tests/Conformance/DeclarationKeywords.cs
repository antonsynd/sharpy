using System.Collections.Generic;
using System.Linq;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Tests.Infrastructure;

namespace Sharpy.Compiler.Tests.Conformance;

/// <summary>What a keywordless declaration becomes when every binding is written with a keyword.</summary>
public enum DeclarationKeyword
{
    /// <summary>Nothing stores to what the statement declares: <c>let</c>.</summary>
    Let,

    /// <summary>A later store writes it, or it has no value yet: <c>var</c>.</summary>
    Var,

    /// <summary>
    /// A tuple that declares one name and writes an existing binding, a member or an element: no one keyword says both, so
    /// the statement has to be split by hand.
    /// </summary>
    MixedTuple,
}

/// <summary>
/// Chooses <c>let</c> or <c>var</c> for every statement of a program that declares a variable, from what the checker
/// recorded and never from a name. Built over all files of a program at once: a module's variable can be stored from another.
/// </summary>
internal sealed class DeclarationKeywords
{
    private readonly SemanticInfo _info;
    private readonly HashSet<Symbol> _stored = new(ReferenceEqualityComparer.Instance);

    // A walrus or an inline `out` of the other spelling makes a variable of its own, and a `let` refuses it all the same
    // (R5: `x` in backticks and x are one name to that question), so these are kept by spelling.
    private readonly HashSet<(string Name, bool IsEscaped)> _introduced = new();

    public DeclarationKeywords(IEnumerable<Module> program, SemanticInfo info)
    {
        _info = info;
        foreach (var node in program.SelectMany(AstDescendants.SelfAndDescendants))
            CollectStore(node);
    }

    /// <summary>The keyword <paramref name="statement"/> takes, or null when it declares no variable or has one already.</summary>
    public DeclarationKeyword? Of(Statement statement)
    {
        switch (statement)
        {
            case VariableDeclaration { IsConst: false, Introducer: Introducer.None, Type: not null } declaration:
                return declaration.InitialValue == null || IsStored(_info.GetDeclarationSymbol(declaration))
                    ? DeclarationKeyword.Var
                    : DeclarationKeyword.Let;

            case Assignment { Operator: AssignmentOperator.Assign, Introducer: Introducer.None } assignment:
                var targets = Leaves(assignment.Target).ToList();
                var declared = targets.OfType<Identifier>().Where(Declares).ToList();
                if (declared.Count == 0)
                    return null;
                if (declared.Count < targets.Count)
                    return DeclarationKeyword.MixedTuple;
                return declared.Any(name => IsStored(_info.GetIdentifierSymbol(name)))
                    ? DeclarationKeyword.Var
                    : DeclarationKeyword.Let;

            default:
                return null;
        }
    }

    private bool Declares(Identifier target) => _info.GetTargetBinding(target)?.Kind == TargetBindingKind.Declares;

    private bool IsStored(Symbol? declared)
        => declared != null && (_stored.Contains(RootOf(declared))
            || (declared is VariableSymbol variable && _introduced.Contains((variable.Name, !variable.IsNameBacktickEscaped))));

    /// <summary>Records the binding <paramref name="node"/> writes, when it is a store to an existing one.</summary>
    private void CollectStore(Node node)
    {
        switch (node)
        {
            case Assignment { Introducer: Introducer.None } assignment:
                CollectTarget(assignment.Target);
                break;

            case ForStatement loop:
                CollectTarget(loop.Target);
                break;

            case ForClause clause:
                CollectTarget(clause.Target);
                break;

            case WithStatement with:
                foreach (var target in with.Items.Select(item => item.Target).OfType<Expression>())
                    CollectTarget(target);
                break;

            case WalrusExpression walrus when Rebinds(walrus):
                Store(_info.GetDeclaredStoreBinding(walrus) ?? _info.GetWalrusSymbol(walrus));
                break;

            case WalrusExpression { Introducer: Introducer.None } walrus:
                _introduced.Add((walrus.Target, walrus.IsNameBacktickEscaped));
                break;

            case ModifiedArgument { InlineName: { } name } inline:
                if (Rebinds(inline))
                    Store(_info.GetDeclaredStoreBinding(inline) ?? _info.GetInlineOutSymbol(inline));
                else if (inline.Introducer == Introducer.None)
                    _introduced.Add((name, inline.IsNameBacktickEscaped));
                break;

            case ModifiedArgument { Modifier: ParameterModifier.Out or ParameterModifier.Ref } argument:
                CollectTarget(argument.Argument);
                break;
        }
    }

    private void CollectTarget(Expression target)
    {
        foreach (var leaf in Leaves(target))
        {
            switch (leaf)
            {
                case Identifier name when !Declares(name):
                    Store(_info.GetDeclaredStoreBinding(name) ?? _info.GetIdentifierSymbol(name));
                    break;
                case MemberAccess access:
                    Store(_info.GetModuleMemberResolution(access)?.Member);
                    break;
            }
        }
    }

    private bool Rebinds(Node store) => _info.GetTargetBinding(store)?.Kind == TargetBindingKind.Rebinds;

    private void Store(Symbol? written)
    {
        if (written != null)
            _stored.Add(RootOf(written));
    }

    private Symbol RootOf(Symbol symbol) => symbol is VariableSymbol variable ? _info.GetRootBinding(variable) : symbol;

    /// <summary>The single targets of a store: the names, members and elements a tuple or list target holds at any depth.</summary>
    private static IEnumerable<Expression> Leaves(Expression target) => target switch
    {
        TupleLiteral tuple => tuple.Elements.SelectMany(Leaves),
        StarExpression star => Leaves(star.Operand),
        Parenthesized parenthesized => Leaves(parenthesized.Expression),
        _ => new[] { target },
    };
}
