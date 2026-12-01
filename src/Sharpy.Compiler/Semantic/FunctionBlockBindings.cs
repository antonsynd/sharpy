using System.Collections.Immutable;
using Sharpy.Compiler.Parser.Ast;

namespace Sharpy.Compiler.Semantic;

/// <summary>
/// The names one function-like body binds in a block-scoped position, anywhere in the body: a <c>for</c> target, an
/// <c>except ... as</c> name, a <c>with ... as</c> target, a <c>match</c> capture, and a declaration (<c>x: T = v</c>,
/// <c>x: T</c>, <c>let x = v</c>, <c>const</c>) inside any block of an <c>if</c>/<c>elif</c>/<c>else</c>,
/// <c>while</c>/<c>for</c> (their <c>else</c> included), <c>try</c>/<c>except</c>/<c>else</c>/<c>finally</c>,
/// <c>with</c>, <c>match</c> case or <c>defer</c>; and, with the kind <see cref="TopLevel"/>, a declaration, a
/// nested <c>def</c> or a local <c>type</c> alias at the body's own top level (a def or alias in a block takes the
/// block's kind). Each name maps to its FIRST such binding in source order, the
/// kind and line a diagnostic names.
/// <para>Python's rule is function-wide: a name a function binds anywhere is that function's local throughout it,
/// before the binding as after it, and its closures see that local. Sharpy's block-scoped variable is visible only in
/// its block, so a bare read of the name elsewhere in the function binds an outer variable instead. The type checker
/// asks this record of the reading function and of every enclosing function body
/// (<c>TypeChecker.TryRefuseReadPastBlockOfLaterModuleVariable</c>, P78 review F2b, #2425). Unlike the symbol table's
/// exited-block record it holds the bindings after the read too, and no later block or comprehension overwrites
/// it.</para>
/// <para>A top-level declaration is recorded for the same rule (P78 review F2b, lead ruling): one BEFORE a read makes
/// the read bind the local, so only a read before it, or a nested body's read of an enclosing body's later
/// declaration, can ask; there python reads the local (or raises UnboundLocalError) where Sharpy's read would bind
/// the module variable.</para>
/// <para>Not a binding of the body: a nested def's or class's own bindings (python binds them in the nested scope),
/// a lambda's or a comprehension's variables (expressions; python's comprehension variable does not leak either), a
/// nested class or an import (refused inside a function, SPY0708), and a plain or augmented assignment (with the
/// name visible, a store, which the store refusal owns).</para>
/// </summary>
internal sealed class FunctionBlockBindings
{
    /// <summary>The kind of a binding at the body's own top level: a declaration, a nested <c>def</c> or a local <c>type</c> alias.</summary>
    public const string TopLevel = "top-level";

    private readonly ImmutableArray<Statement> _body;
    private Dictionary<string, (string BlockKind, int Line)>? _first;

    public FunctionBlockBindings(ImmutableArray<Statement> body) => _body = body;

    /// <summary>The kind (a block kind, or <see cref="TopLevel"/>) and line of the body's first recorded binding of
    /// <paramref name="name"/>.</summary>
    public bool TryGetFirst(string name, out string blockKind, out int line)
    {
        if (_first == null)
        {
            _first = new Dictionary<string, (string, int)>(StringComparer.Ordinal);
            Collect(_body, blockKind: null);
        }

        if (_first.TryGetValue(name, out var info))
        {
            (blockKind, line) = info;
            return true;
        }

        blockKind = "";
        line = 0;
        return false;
    }

    private void Add(string name, string blockKind, int line)
    {
        if (!string.IsNullOrEmpty(name) && name != "_")
            _first!.TryAdd(name, (blockKind, line));
    }

    // blockKind is null at the body's top level, where a binding is recorded as TopLevel.
    private void Collect(ImmutableArray<Statement> statements, string? blockKind)
    {
        foreach (var statement in statements)
        {
            switch (statement)
            {
                case VariableDeclaration declaration:
                    Add(declaration.Name, blockKind ?? TopLevel, declaration.LineStart);
                    break;

                case Assignment { IsLet: true } letStatement:
                    AddTarget(letStatement.Target, blockKind ?? TopLevel);
                    break;

                // A nested def binds its name here; its body is its own scope and is not walked.
                case FunctionDef nestedDef:
                    Add(nestedDef.Name, blockKind ?? TopLevel, nestedDef.NameLineStart);
                    break;

                case DecoratedStatement { Statement: FunctionDef decoratedDef }:
                    Add(decoratedDef.Name, blockKind ?? TopLevel, decoratedDef.NameLineStart);
                    break;

                // A local `type x = ...` binds x for the whole function in python too (P78 second review, finding 3).
                case TypeAlias alias:
                    Add(alias.Name, blockKind ?? TopLevel, alias.NameLineStart > 0 ? alias.NameLineStart : alias.LineStart);
                    break;

                case IfStatement ifStatement:
                    Collect(ifStatement.ThenBody, "if");
                    foreach (var elif in ifStatement.ElifClauses)
                        Collect(elif.Body, "if");
                    Collect(ifStatement.ElseBody, "if");
                    break;

                case WhileStatement whileStatement:
                    Collect(whileStatement.Body, "while");
                    Collect(whileStatement.ElseBody, "while");
                    break;

                case ForStatement forStatement:
                    AddTarget(forStatement.Target, "for");
                    Collect(forStatement.Body, "for");
                    Collect(forStatement.ElseBody, "for");
                    break;

                case TryStatement tryStatement:
                    Collect(tryStatement.Body, "try");
                    foreach (var handler in tryStatement.Handlers)
                    {
                        if (handler.Name != null)
                            Add(handler.Name, "except", handler.NameLineStart > 0 ? handler.NameLineStart : handler.LineStart);
                        Collect(handler.Body, "except");
                    }
                    Collect(tryStatement.ElseBody, "try");
                    Collect(tryStatement.FinallyBody, "try");
                    break;

                case WithStatement withStatement:
                    foreach (var item in withStatement.Items)
                    {
                        if (item.Target != null)
                            AddTarget(item.Target, "with");
                    }
                    Collect(withStatement.Body, "with");
                    break;

                case MatchStatement matchStatement:
                    foreach (var matchCase in matchStatement.Cases)
                    {
                        AddCaptures(matchCase.Pattern);
                        Collect(matchCase.Body, "match");
                    }
                    break;

                case DeferStatement deferStatement:
                    Collect(deferStatement.Body, "defer");
                    break;
            }
        }
    }

    private void AddTarget(Expression target, string blockKind)
    {
        switch (target)
        {
            case Identifier id:
                Add(id.Name, blockKind, id.LineStart);
                break;
            case TupleLiteral tuple:
                foreach (var element in tuple.Elements)
                    AddTarget(element, blockKind);
                break;
            case ListLiteral list:
                foreach (var element in list.Elements)
                    AddTarget(element, blockKind);
                break;
            case Parenthesized parenthesized:
                AddTarget(parenthesized.Expression, blockKind);
                break;
            case StarExpression star:
                AddTarget(star.Operand, blockKind);
                break;
        }
    }

    private void AddCaptures(Node pattern)
    {
        switch (pattern)
        {
            case BindingPattern binding:
                Add(binding.Name.Name, "match", binding.Name.LineStart);
                return;
            case AsPattern asPattern:
                AddCaptures(asPattern.Inner);
                Add(asPattern.Name.Name, "match", asPattern.Name.LineStart);
                return;
        }

        foreach (var child in pattern.GetChildNodes())
        {
            if (child is Pattern or PropertyPatternField)
                AddCaptures(child);
        }
    }
}
