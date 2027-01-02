using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Analysis.ControlFlow;

/// <summary>
/// A local that can be read before it has a value: one declared without an initializer (<c>x: int</c>), or one that an
/// expression introduces (a walrus, an inline <c>out</c>), which may not run.
/// </summary>
/// <param name="declaration">The declaration without an initializer, or null for a name an expression introduces.</param>
/// <param name="byKeyword">Whether an expression introduces the name with a keyword (<c>out let x</c>).</param>
internal sealed class TrackedLocal(VariableDeclaration? declaration, bool byKeyword)
{
    public VariableDeclaration? Declaration { get; } = declaration;

    public bool IntroducedByKeyword { get; } = byKeyword;
}

/// <summary>
/// The locals of one body that definite assignment judges, each keyed by the BINDING the checker recorded
/// (<see cref="SemanticInfo.GetRootBinding"/>) and never by its name: an inner <c>x</c> is not the outer one.
/// </summary>
/// <remarks>
/// A store or a read the checker refused has no recorded symbol, and its error is already given. Such a store may be meant
/// for any tracked local of its spelling, so it counts for all of them; such a read asks only the locals a statement
/// declares, because a name an expression introduces may have no scope there. Neither adds a second error to the first.
/// </remarks>
internal sealed class TrackedLocals
{
    private readonly SemanticInfo _semanticInfo;
    private readonly Dictionary<VariableSymbol, TrackedLocal> _byBinding = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<(string Name, bool IsEscaped), List<TrackedLocal>> _bySpelling = new();
    private readonly HashSet<string> _names = new();
    private readonly List<TrackedLocal> _all = new();
    private readonly List<LambdaExpression> _lambdas = new();

    public TrackedLocals(ControlFlowGraph cfg, SemanticInfo semanticInfo)
    {
        _semanticInfo = semanticInfo;
        foreach (var block in cfg.Blocks)
        {
            foreach (var node in block.EvaluatedNodes)
                TrackIn(node);
        }
    }

    public IReadOnlyList<TrackedLocal> All => _all;

    /// <summary>The lambdas of the body: a name one introduces is not among <see cref="All"/>.</summary>
    public IReadOnlyList<LambdaExpression> Lambdas => _lambdas;

    /// <summary>The tracked locals a store to <paramref name="target"/> assigns: one, none, or for a refused store every one of its spelling.</summary>
    public IReadOnlyList<TrackedLocal> StoredBy(Identifier target)
        => Of(_semanticInfo.GetIdentifierSymbol(target), target.Name, target.IsNameBacktickEscaped);

    /// <inheritdoc cref="StoredBy(Identifier)"/>
    public IReadOnlyList<TrackedLocal> StoredBy(WalrusExpression walrus)
        => Of(_semanticInfo.GetWalrusSymbol(walrus), walrus.Target, walrus.IsNameBacktickEscaped);

    /// <inheritdoc cref="StoredBy(Identifier)"/>
    public IReadOnlyList<TrackedLocal> StoredBy(VariableDeclaration declaration)
        => Of(_semanticInfo.GetDeclarationSymbol(declaration), declaration.Name, declaration.IsNameBacktickEscaped);

    /// <summary>The tracked locals the callee assigns through an <c>out</c> argument, as <see cref="StoredBy(Identifier)"/>.</summary>
    public IReadOnlyList<TrackedLocal> StoredBy(ModifiedArgument argument)
    {
        if (argument.InlineName is { } name)
            return Of(_semanticInfo.GetInlineOutSymbol(argument), name, argument.IsNameBacktickEscaped);
        return argument.Argument is Identifier identifier ? StoredBy(identifier) : System.Array.Empty<TrackedLocal>();
    }

    /// <summary>The tracked local <paramref name="read"/> reads; any of several when the checker refused the read.</summary>
    public IReadOnlyList<TrackedLocal> ReadBy(Identifier read)
    {
        var locals = StoredBy(read);
        return locals.Count > 0 && _semanticInfo.GetIdentifierSymbol(read) == null
            ? locals.Where(local => local.Declaration != null).ToList()
            : locals;
    }

    private IReadOnlyList<TrackedLocal> Of(Symbol? symbol, string name, bool isEscaped)
    {
        if (!_names.Contains(name))
            return System.Array.Empty<TrackedLocal>();
        if (symbol == null)
            return _bySpelling.TryGetValue((name, isEscaped), out var spelled) ? spelled : System.Array.Empty<TrackedLocal>();
        return symbol is VariableSymbol variable && _byBinding.TryGetValue(_semanticInfo.GetRootBinding(variable), out var local)
            ? new[] { local }
            : System.Array.Empty<TrackedLocal>();
    }

    /// <summary>Tracks what <paramref name="node"/> declares in this body: a nested <c>def</c> and a lambda have their own.</summary>
    private void TrackIn(Node node)
    {
        switch (node)
        {
            case FunctionDef:
                return;
            case LambdaExpression lambda:
                _lambdas.Add(lambda);
                return;
            case VariableDeclaration { InitialValue: null, Type: not null } declaration:
                Track(_semanticInfo.GetDeclarationSymbol(declaration), declaration.Name, declaration.IsNameBacktickEscaped,
                    new TrackedLocal(declaration, byKeyword: false));
                break;
            case WalrusExpression walrus when IntroducesItsName(walrus) && _semanticInfo.GetWalrusSymbol(walrus) is { } symbol:
                Track(symbol, walrus.Target, walrus.IsNameBacktickEscaped, new TrackedLocal(null, byKeyword: walrus.Introducer != Introducer.None));
                break;
            case ModifiedArgument { InlineName: { } name } argument
                    when IntroducesItsName(argument) && _semanticInfo.GetInlineOutSymbol(argument) is { } symbol:
                Track(symbol, name, argument.IsNameBacktickEscaped, new TrackedLocal(null, byKeyword: argument.Introducer != Introducer.None));
                break;
        }

        foreach (var child in node.GetChildNodes())
            TrackIn(child);
    }

    private bool IntroducesItsName(Node store)
        => _semanticInfo.GetTargetBinding(store) is not { Kind: TargetBindingKind.Rebinds };

    private void Track(Symbol? symbol, string name, bool isEscaped, TrackedLocal local)
    {
        if (symbol is VariableSymbol variable && !_byBinding.TryAdd(_semanticInfo.GetRootBinding(variable), local))
            return;

        _names.Add(name);
        _all.Add(local);
        if (!_bySpelling.TryGetValue((name, isEscaped), out var spelled))
            _bySpelling[(name, isEscaped)] = spelled = new List<TrackedLocal>();
        spelled.Add(local);
    }
}
