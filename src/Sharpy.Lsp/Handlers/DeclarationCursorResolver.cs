using Microsoft.Extensions.Logging;
using Sharpy.Compiler;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Services;

namespace Sharpy.Lsp.Handlers;

/// <summary>
/// Resolves the symbol under a cursor that sits on a declaration node (parameter, def, class, as-name,
/// etc.) rather than on an Identifier reference. Lifted from <c>RenameHandler</c> so that
/// <c>ReferencesHandler</c> and <c>DocumentHighlightHandler</c> share the same resolution (#1539).
/// </summary>
/// <remarks>
/// <c>DefinitionHandler.cs:56-62</c>, <c>ImplementationHandler.cs:83-87</c>, and
/// <c>CallHierarchyPrepareHandler.cs:60-66</c> carry the same two-arm <c>Identifier</c>/<c>FunctionCall</c>
/// switch — future consumers, out of #1539's stated scope.
/// </remarks>
internal static class DeclarationCursorResolver
{
    /// <summary>
    /// The bindings of the one variable <paramref name="symbol"/> is a binding of: the root of its
    /// rebinding chain and every binding whose chain has that root; for a symbol that is no
    /// variable, the symbol alone. References/highlight/rename all operate on the whole set (#1602).
    /// </summary>
    /// <remarks>
    /// The chain is a tree, not a line: every store under <c>global x</c> / <c>nonlocal x</c>
    /// rebinds the binding the declaration names (the checker's declaration record), so two stores
    /// in one function are two successors of one binding, and stores in two declaring functions are
    /// more. <see cref="ISemanticQuery.GetBindingChain"/> walks one successor per link, so the set is
    /// completed here from the recorded bindings of the module's binder nodes, in the walk's order, each
    /// kept when it is in the root's rebinding tree (<see cref="SemanticInfo.GetRebindingTree"/>: by the
    /// identity of its chain root, #2424 c16, plan-4f7aad T11) — never by spelling, which would take a
    /// nearer binding of the name in an intermediate function for the declared one. A tree the chain
    /// already holds whole has nothing to add, and the module is not walked.
    /// </remarks>
    public static IReadOnlyList<Symbol> BindingSet(Symbol symbol, SemanticResult analysis)
    {
        var query = analysis.SemanticQuery!;
        var chain = query.GetBindingChain(symbol);
        if (chain.Count == 0)
            return new System.Collections.Generic.List<Symbol> { symbol };

        var root = chain[0];
        var members = new System.Collections.Generic.List<Symbol>(chain);
        if (chain.Count == 1 || analysis.Ast == null)
            return members;

        var tree = analysis.SemanticInfo!.GetRebindingTree(root);
        var seen = new HashSet<VariableSymbol>(chain, ReferenceEqualityComparer.Instance);
        if (seen.IsSupersetOf(tree))
            return members;

        foreach (var bound in BoundVariables(analysis))
        {
            // The name is a cost filter only (a rebinding is the same variable, so it carries the
            // root's name); the chain root's identity decides membership.
            if (!string.Equals(bound.Name, root.Name, StringComparison.Ordinal) || !seen.Add(bound))
                continue;

            if (tree.Contains(bound))
                members.Add(bound);
        }

        return members;
    }

    /// <summary>
    /// The variable every binder node of the analyzed module is recorded to bind or read: an
    /// identifier (a store target, a read), a walrus, an inline <c>out</c> argument, an annotated
    /// declaration, an except handler's <c>as</c> name.
    /// </summary>
    private static IEnumerable<VariableSymbol> BoundVariables(SemanticResult analysis)
    {
        var query = analysis.SemanticQuery!;
        var pending = new Stack<Node>();
        pending.Push(analysis.Ast!);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            var bound = node switch
            {
                Identifier id => query.GetIdentifierSymbol(id),
                WalrusExpression walrus => query.GetWalrusSymbol(walrus),
                ModifiedArgument argument => analysis.SemanticInfo?.GetInlineOutSymbol(argument),
                VariableDeclaration declaration => query.GetDeclarationSymbol(declaration),
                _ => null,
            };
            if (bound is VariableSymbol variable)
                yield return variable;

            if (node is TryStatement tryStatement)
            {
                foreach (var handler in tryStatement.Handlers)
                {
                    if (query.GetExceptHandlerSymbol(handler) is { } handlerSymbol)
                        yield return handlerSymbol;
                }
            }

            foreach (var child in node.GetChildNodes())
                pending.Push(child);
        }
    }

    /// <summary>
    /// Returns the symbol the cursor sits on, considering both reference nodes (Identifier,
    /// FunctionCall) and declaration nodes (VariableDeclaration, FunctionDef, ClassDef, etc.).
    /// </summary>
    public static Symbol? Resolve(Node node, ISemanticQuery query, int line, int col, ILogger? logger)
    {
        if (node is Identifier id)
            return query.GetIdentifierSymbol(id);

        if (node is FunctionCall call)
            return query.GetCallTarget(call);

        if (node is VariableDeclaration varDecl
            && IsOnNameExtent(line, col, varDecl.NameLineStart, varDecl.NameColumnStart,
                varDecl.NameColumnEnd))
        {
            var bound = query.GetDeclarationSymbol(varDecl);
            if (bound != null)
                return bound;

            logger?.LogDebug(
                "DeclarationCursorResolver: no node-keyed symbol for variable declaration '{Name}' at {Line}:{Column}; "
                + "falling back to the declaration scan.",
                varDecl.Name, varDecl.NameLineStart, varDecl.NameColumnStart);

            return query.FindSymbolByDeclaration(varDecl.Name, varDecl.LineStart, varDecl.ColumnStart);
        }

        if (node is FunctionDef funcDef)
        {
            if (IsOnNameExtent(line, col, funcDef.NameLineStart, funcDef.NameColumnStart,
                    funcDef.NameColumnEnd))
            {
                var bound = query.GetFunctionDeclarationSymbol(funcDef);
                if (bound != null)
                    return bound;

                logger?.LogDebug(
                    "DeclarationCursorResolver: no node-keyed symbol for function definition '{Name}' at {Line}:{Column}; "
                    + "falling back to the declaration scan.",
                    funcDef.Name, funcDef.NameLineStart, funcDef.NameColumnStart);

                return query.FindSymbolByDeclaration(funcDef.Name, funcDef.LineStart, funcDef.ColumnStart);
            }

            var parameterSymbol = ResolveParameterSymbol(funcDef.Parameters, query, line, col, logger);
            if (parameterSymbol != null)
                return parameterSymbol;
        }

        if (node is LambdaExpression lambda)
        {
            var lambdaParameterSymbol = ResolveParameterSymbol(lambda.Parameters, query, line, col, logger);
            if (lambdaParameterSymbol != null)
                return lambdaParameterSymbol;
        }

        if (node is GlobalStatement or NonlocalStatement)
            return ResolveDeclaredNameSymbol((Statement)node, query, line, col);

        if (node is TryStatement tryStmt)
            return ResolveExceptHandlerSymbol(tryStmt, query, line, col, logger);

        if (node is WithStatement withStmt)
            return ResolveWithItemSymbol(withStmt, query, line, col, logger);

        if (node is TypeAlias typeAlias
            && IsOnNameExtent(line, col, typeAlias.NameLineStart, typeAlias.NameColumnStart,
                typeAlias.NameColumnEnd))
        {
            return query.FindSymbolByDeclaration(typeAlias.Name, typeAlias.LineStart, typeAlias.ColumnStart);
        }

        if (node is PropertyDef propDef
            && IsOnNameExtent(line, col, propDef.NameLineStart, propDef.NameColumnStart,
                propDef.NameColumnEnd))
        {
            return query.FindSymbolByDeclaration(propDef.Name, propDef.LineStart, propDef.ColumnStart);
        }

        // ClassDef-family: FindSymbolByDeclaration uses STATEMENT START (LineStart, ColumnStart),
        // not name start — the symbol table records the declaration at the statement position.
        (string name, int nameLine, int nameCol)? decl = node switch
        {
            ClassDef c when IsOnNameExtent(line, col, c.NameLineStart, c.NameColumnStart, c.NameColumnEnd)
                => (c.Name, c.LineStart, c.ColumnStart),
            StructDef s when IsOnNameExtent(line, col, s.NameLineStart, s.NameColumnStart, s.NameColumnEnd)
                => (s.Name, s.LineStart, s.ColumnStart),
            InterfaceDef i when IsOnNameExtent(line, col, i.NameLineStart, i.NameColumnStart, i.NameColumnEnd)
                => (i.Name, i.LineStart, i.ColumnStart),
            EnumDef e when IsOnNameExtent(line, col, e.NameLineStart, e.NameColumnStart, e.NameColumnEnd)
                => (e.Name, e.LineStart, e.ColumnStart),
            _ => null
        };

        if (decl is var (name, nameLine, nameCol))
            return query.FindSymbolByDeclaration(name, nameLine, nameCol);

        return null;
    }

    /// <summary>
    /// Whether the cursor sits inside a RECORDED name extent — <paramref name="nameColEnd"/> is the
    /// parser's exclusive end, taken from the name token, so escaped spellings are already covered
    /// and no backtick compensation applies here (#1454). A node with no recorded extent reports
    /// 0/0, which no 1-based cursor can be inside.
    /// </summary>
    internal static bool IsOnNameExtent(
        int cursorLine, int cursorCol, int nameLineStart, int nameColStart, int nameColEnd)
    {
        return cursorLine == nameLineStart
            && cursorCol >= nameColStart
            && cursorCol < nameColEnd;
    }

    /// <summary>
    /// The name of a <c>global</c> / <c>nonlocal</c> statement under the cursor, or null when the
    /// cursor is on the keyword or a comma, or the node is neither statement. Its names are not
    /// child nodes, so the innermost-node search lands on the statement itself (N6, plan-074752 A8).
    /// </summary>
    public static DeclaredName? DeclaredNameAt(Node node, int line, int col)
    {
        var names = node is GlobalStatement global ? global.Names
            : node is NonlocalStatement nonlocal ? nonlocal.Names
            : System.Collections.Immutable.ImmutableArray<DeclaredName>.Empty;

        foreach (var declared in names)
        {
            if (IsOnNameExtent(line, col, declared.LineStart, declared.ColumnStart, declared.ColumnEnd))
                return declared;
        }

        return null;
    }

    /// <summary>
    /// The outer binding a declared name under the cursor names (the checker's node-keyed record,
    /// <see cref="ISemanticQuery.GetDeclaredNameSymbol"/>), shared by every navigation handler and
    /// hover. Null off a name, or for a declaration that names nothing (SPY0623).
    /// </summary>
    public static Symbol? ResolveDeclaredNameSymbol(Node node, ISemanticQuery query, int line, int col)
        => DeclaredNameAt(node, line, col) is { } declared ? query.GetDeclaredNameSymbol(declared) : null;

    /// <summary>
    /// The outer binding an occurrence under <c>global x</c> / <c>nonlocal x</c> names, for
    /// go-to-definition (N6, plan-074752 A8). A declared store's target binds a chain member of the
    /// outer binding in the function (the checker's flow-typing record), and a later read binds that
    /// member: the store answers from its own record, the read from the record of the store that
    /// bound its member, found at the member's name position. A store target is an identifier or a
    /// walrus (whose target is no child node, so the cursor and the position search both land on the
    /// walrus itself). Null for every other occurrence.
    /// </summary>
    public static Symbol? DeclaredStoreOuterBinding(
        Node node, Module ast, ISemanticQuery query, Sharpy.Compiler.CompilerApi api)
    {
        if (query.GetDeclaredStoreBinding(node) is { } written)
            return written;

        if (node is Identifier id
            && query.GetIdentifierSymbol(id) is VariableSymbol { EffectiveNameLine: int line, EffectiveNameColumn: int col } bound
            && api.FindNodeAtPosition(ast, line, col) is { } store
            && !ReferenceEquals(store, id)
            && ReferenceEquals(StoreTargetBinding(store, query), bound))
        {
            return query.GetDeclaredStoreBinding(store);
        }

        return null;
    }

    /// <summary>The variable a store target binds: an identifier's symbol, a walrus's own record.</summary>
    private static Symbol? StoreTargetBinding(Node store, ISemanticQuery query) => store switch
    {
        Identifier target => query.GetIdentifierSymbol(target),
        WalrusExpression walrus => query.GetWalrusSymbol(walrus),
        _ => null,
    };

    private static Symbol? ResolveParameterSymbol(
        System.Collections.Immutable.ImmutableArray<Parameter> parameters,
        ISemanticQuery query,
        int line,
        int col,
        ILogger? logger)
    {
        foreach (var param in parameters)
        {
            if (!IsOnNameExtent(line, col, param.NameLineStart, param.NameColumnStart, param.NameColumnEnd))
                continue;

            var bound = query.GetParameterSymbol(param);
            if (bound != null)
                return bound;

            logger?.LogDebug(
                "DeclarationCursorResolver: no node-keyed symbol for parameter '{Name}' at {Line}:{Column}.",
                param.Name, param.NameLineStart, param.NameColumnStart);

            return null;
        }

        return null;
    }

    private static Symbol? ResolveExceptHandlerSymbol(
        TryStatement t, ISemanticQuery query, int line, int col, ILogger? logger)
    {
        foreach (var handler in t.Handlers)
        {
            if (handler.Name == null
                || !IsOnNameExtent(line, col, handler.NameLineStart, handler.NameColumnStart,
                    handler.NameColumnEnd))
            {
                continue;
            }

            var bound = query.GetExceptHandlerSymbol(handler);
            if (bound != null)
                return bound;

            logger?.LogDebug(
                "DeclarationCursorResolver: no node-keyed symbol for except-as name '{Name}' at {Line}:{Column}; "
                + "falling back to the declaration scan.",
                handler.Name, handler.NameLineStart, handler.NameColumnStart);

            return query.FindSymbolByDeclaration(handler.Name, handler.LineStart, handler.ColumnStart);
        }

        return null;
    }

    private static Symbol? ResolveWithItemSymbol(
        WithStatement w, ISemanticQuery query, int line, int col, ILogger? logger)
    {
        foreach (var item in w.Items)
        {
            // Identifier-only: non-identifier targets bind no name (#1697).
            if (item.Target is not Identifier dId
                || !IsOnNameExtent(line, col, dId.LineStart, dId.ColumnStart,
                    dId.ColumnEnd))
            {
                continue;
            }

            var bound = query.GetWithItemSymbol(item);
            if (bound != null)
                return bound;

            logger?.LogDebug(
                "DeclarationCursorResolver: no node-keyed symbol for with-as name '{Name}' at {Line}:{Column}; "
                + "falling back to the declaration scan.",
                dId.Name, dId.LineStart, dId.ColumnStart);

            return query.FindSymbolByDeclaration(dId.Name, item.LineStart, item.ColumnStart);
        }

        return null;
    }
}
