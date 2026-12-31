using System.Collections.Immutable;
using Sharpy.Compiler.Parser.Ast;

namespace Sharpy.Compiler.Shared;

/// <summary>
/// Recursively traverses compound statements (if/while/for/try/with/match)
/// while skipping nested definition scopes (FunctionDef, ClassDef, StructDef,
/// InterfaceDef, EnumDef).
/// </summary>
internal static class StatementWalker
{
    /// <summary>
    /// Returns true if any statement satisfies the predicate (with early exit).
    /// </summary>
    public static bool Any(
        ImmutableArray<Statement> statements,
        Func<Statement, bool> predicate)
        => FirstOrDefault(statements, s => predicate(s) ? s : null) != null;

    /// <summary>
    /// Returns the first non-null result from the selector (with early exit).
    /// </summary>
    public static T? FirstOrDefault<T>(
        ImmutableArray<Statement> statements,
        Func<Statement, T?> selector) where T : class
    {
        foreach (var stmt in statements)
        {
            var result = selector(stmt);
            if (result != null)
                return result;

            var found = TryRecurseSelect(stmt, selector);
            if (found != null)
                return found;
        }

        return null;
    }

    private static T? TryRecurseSelect<T>(
        Statement stmt,
        Func<Statement, T?> selector) where T : class
    {
        // Skip nested definition scopes
        if (stmt is FunctionDef or ClassDef or StructDef or InterfaceDef or EnumDef)
            return null;

        if (stmt is IfStatement ifStmt)
            return FirstOrDefault(ifStmt.ThenBody, selector)
                ?? FirstInEach(ifStmt.ElifClauses, static elif => elif.Body, selector)
                ?? FirstOrDefault(ifStmt.ElseBody, selector);
        if (stmt is WhileStatement whileStmt)
            return FirstOrDefault(whileStmt.Body, selector) ?? FirstOrDefault(whileStmt.ElseBody, selector);
        if (stmt is ForStatement forStmt)
            return FirstOrDefault(forStmt.Body, selector) ?? FirstOrDefault(forStmt.ElseBody, selector);
        if (stmt is TryStatement tryStmt)
            return FirstOrDefault(tryStmt.Body, selector)
                ?? FirstInEach(tryStmt.Handlers, static handler => handler.Body, selector)
                ?? FirstOrDefault(tryStmt.ElseBody, selector)
                ?? (tryStmt.FinallyBody != null ? FirstOrDefault(tryStmt.FinallyBody, selector) : null);
        if (stmt is WithStatement withStmt)
            return FirstOrDefault(withStmt.Body, selector);
        if (stmt is MatchStatement matchStmt)
            return FirstInEach(matchStmt.Cases, static matchCase => matchCase.Body, selector);
        if (stmt is DeferStatement deferStmt)
            return FirstOrDefault(deferStmt.Body, selector);
        if (stmt is DecoratedStatement decorated)
            return TryRecurseSelect(decorated.Statement, selector);

        return null;
    }

    private static T? FirstInEach<TItem, T>(
        ImmutableArray<TItem> items,
        Func<TItem, ImmutableArray<Statement>> body,
        Func<Statement, T?> selector) where T : class
    {
        foreach (var item in items)
        {
            var found = FirstOrDefault(body(item), selector);
            if (found != null)
                return found;
        }

        return null;
    }
}
