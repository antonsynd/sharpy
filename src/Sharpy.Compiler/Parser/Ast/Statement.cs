using System.Collections.Immutable;
using System.Diagnostics;

namespace Sharpy.Compiler.Parser.Ast;

/// <summary>
/// Base class for all statement nodes
/// </summary>
public abstract record Statement : Node
{
    /// <summary>
    /// The line on which the statement's HEADER ends: for a compound statement (<c>if</c>, <c>def</c>,
    /// <c>class</c>, <c>match</c>, …) the line of its own header colon — recorded at the one
    /// <c>ExpectHeaderColon</c> hook, so a dict, slice, lambda or annotation colon inside the header
    /// never ends it (<c>def f(x: int) -&gt; None:</c> ends at the last colon); for a simple statement
    /// <see cref="Node.LineEnd"/>. 0 when the statement was not built through the parser's statement
    /// frame. A position, zeroed by the AST normalizer; read by the formatter's trivia anchors (P22b).
    /// </summary>
    public int HeaderLineEnd { get; init; }

    /// <summary>
    /// Exclusive character offset where the header ends (just past the header colon, or
    /// <c>Span.End</c> for a simple statement); 0 when not tracked. Pairs with
    /// <see cref="HeaderLineEnd"/>.
    /// </summary>
    public int HeaderEndOffset { get; init; }
}

#region Simple Statements

/// <summary>
/// Expression statement (expression used as statement)
/// </summary>
public record ExpressionStatement : Statement
{
    public Expression Expression { get; init; } = null!;

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Expression != null, "ExpressionStatement.Expression cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Expression;
    }
}

/// <summary>
/// A statement carrying one or more compile-time-only decorators that do not attach to a
/// dedicated declaration — currently only <c>@suppress</c> on an arbitrary statement (#1024).
/// The decorators are advisory (scoped diagnostic suppression) and emit nothing; every phase
/// delegates to the inner <see cref="Statement"/>. Additive, immutable-AST-friendly.
/// </summary>
public record DecoratedStatement : Statement
{
    public ImmutableArray<Decorator> Decorators { get; init; } = ImmutableArray<Decorator>.Empty;
    public Statement Statement { get; init; } = null!;

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Statement != null, "DecoratedStatement.Statement cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Statement;
    }
}

/// <summary>
/// Assignment statement (x = value, x += value, etc.)
/// </summary>
public record Assignment : Statement
{
    public Expression Target { get; init; } = null!;
    public Expression Value { get; init; } = null!;
    public AssignmentOperator Operator { get; init; } = AssignmentOperator.Assign;

    /// <summary>
    /// The keyword the statement was spelled with — <c>let x = e</c>, <c>var a, b = e</c>,
    /// <c>let first, *rest = e</c> — by which every name under <see cref="Target"/>
    /// introduces a fresh block-scoped binding (#1974). Set only by the parser. The unannotated
    /// form is deliberately an <see cref="Assignment"/>, not a <see cref="VariableDeclaration"/>:
    /// it then reaches the same declaring code-generation arm as a keywordless <c>x = e</c> that
    /// introduces a name, so the two emit identical C#. With a keyword, <see cref="Node.LineStart"/> /
    /// <see cref="Node.ColumnStart"/> are its token's; the target keeps its own position.
    /// </summary>
    public Introducer Introducer { get; init; }

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Target != null, "Assignment.Target cannot be null");
        Debug.Assert(Value != null, "Assignment.Value cannot be null");
        Debug.Assert(Introducer == Introducer.None || Operator == AssignmentOperator.Assign,
            "Assignment: a let or var statement takes '=' only (the parser refuses an augmented operator)");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Target;
        yield return Value;
    }
}

public enum AssignmentOperator
{
    Assign,        // =
    PlusAssign,    // +=
    MinusAssign,   // -=
    StarAssign,    // *=
    SlashAssign,   // /=
    DoubleSlashAssign,  // //=
    PercentAssign, // %=
    PowerAssign,   // **=
    AndAssign,     // &=
    OrAssign,      // |=
    XorAssign,     // ^=
    LeftShiftAssign,  // <<=
    RightShiftAssign,  // >>=
    NullCoalesceAssign, // ??=
    MatMulAssign       // @= (in-place matrix multiplication)
}

/// <summary>
/// Variable declaration with optional type annotation (x: int = 5 or x = 5 with inference)
/// </summary>
public record VariableDeclaration : Statement
{
    public string Name { get; init; } = "";
    public int NameLineStart { get; init; }
    public int NameColumnStart { get; init; }

    /// <summary>
    /// Exclusive end column of the name token, recorded as <c>nameToken.Column + nameToken.Length</c>.
    /// Escape-aware by construction (#1281: <c>Token.Length</c> is the SOURCE length, so a backticked
    /// name's extent already spans its backticks) — consumers must never rebuild it from
    /// <c>Name.Length</c> plus a backtick constant (#1454). There is no <c>NameLineEnd</c>:
    /// identifiers cannot span lines in this lexer, backticked names included.
    /// </summary>
    public int NameColumnEnd { get; init; }
    public bool IsNameBacktickEscaped { get; init; }
    public TypeAnnotation? Type { get; init; }
    public Expression? InitialValue { get; init; }
    public bool IsConst { get; init; }

    /// <summary>
    /// The keyword the declaration was spelled with, <c>let x: T = e</c> or <c>var x: T</c> (#1974). Set only by the
    /// parser. With one it always has a <see cref="Type"/>, and a <c>let</c> an <see cref="InitialValue"/> too — the
    /// unannotated <c>let x = e</c> is an <see cref="Assignment"/> with an <see cref="Assignment.Introducer"/>, so a
    /// typeless declaration is unconstructible. With a keyword, <see cref="Node.LineStart"/> /
    /// <see cref="Node.ColumnStart"/> are its token's (as <c>const</c> does) and
    /// <see cref="NameLineStart"/> / <see cref="NameColumnStart"/> the name's.
    /// </summary>
    public Introducer Introducer { get; init; }

    public ImmutableArray<Decorator> Decorators { get; init; } = ImmutableArray<Decorator>.Empty;

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(!string.IsNullOrEmpty(Name), "VariableDeclaration.Name cannot be null or empty");
        Debug.Assert(Introducer == Introducer.None || (!IsConst && Type != null),
            "VariableDeclaration: a let or var declaration is never const and always has a type");
        Debug.Assert(Introducer != Introducer.Let || InitialValue != null,
            "VariableDeclaration: a let declaration always has an initializer");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        // Note: Type is a TypeAnnotation — a Node since #1235, but deliberately not exposed to traversal (see TypeAnnotation's doc)
        if (InitialValue != null)
            yield return InitialValue;
    }
}

/// <summary>
/// Assert statement (assert condition, message)
/// </summary>
public record AssertStatement : Statement
{
    public Expression Test { get; init; } = null!;
    public Expression? Message { get; init; }

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Test != null, "AssertStatement.Test cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Test;
        if (Message != null)
            yield return Message;
    }
}

/// <summary>
/// Pass statement (no-op placeholder)
/// </summary>
public record PassStatement : Statement;

/// <summary>
/// <c>global a, b</c> (N6, #2424): the named bindings of this function are the module's. A
/// declaration only: it emits nothing. Its names are not child nodes (no visitor reads them as
/// expressions); each carries its own span for diagnostics and the LSP.
/// </summary>
public record GlobalStatement : Statement
{
    public ImmutableArray<DeclaredName> Names { get; init; } = ImmutableArray<DeclaredName>.Empty;

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(!Names.IsDefaultOrEmpty, "GlobalStatement.Names cannot be empty");
    }
}

/// <summary>
/// <c>nonlocal a, b</c> (N6, #2424): the named bindings of this function are the nearest enclosing
/// function's. A declaration only: it emits nothing. Its names are not child nodes; each carries
/// its own span.
/// </summary>
public record NonlocalStatement : Statement
{
    public ImmutableArray<DeclaredName> Names { get; init; } = ImmutableArray<DeclaredName>.Empty;

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(!Names.IsDefaultOrEmpty, "NonlocalStatement.Names cannot be empty");
    }
}

/// <summary>
/// One name of a <see cref="GlobalStatement"/> or <see cref="NonlocalStatement"/>, with the extent
/// of its token (a backtick-escaped name's extent includes its backticks).
/// </summary>
public record DeclaredName
{
    public string Name { get; init; } = "";
    public bool IsNameBacktickEscaped { get; init; }

    // Source location
    public int LineStart { get; init; }
    public int ColumnStart { get; init; }
    public int LineEnd { get; init; }
    public int ColumnEnd { get; init; }

    /// <summary>
    /// Character offset-based span. May be null if not tracked.
    /// </summary>
    public Text.TextSpan? Span { get; init; }
}

/// <summary>
/// Break statement
/// </summary>
public record BreakStatement : Statement;

/// <summary>
/// Continue statement
/// </summary>
public record ContinueStatement : Statement;

/// <summary>
/// Return statement
/// </summary>
public record ReturnStatement : Statement
{
    public Expression? Value { get; init; }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        if (Value != null)
            yield return Value;
    }
}

/// <summary>
/// Yield statement (yield value or yield from iterable)
/// </summary>
public record YieldStatement : Statement
{
    /// <summary>The expression to yield. Required (bare yield not supported).</summary>
    public Expression Value { get; init; } = null!;

    /// <summary>True for "yield from iterable" (delegation).</summary>
    public bool IsFrom { get; init; }

    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Value != null, "YieldStatement.Value cannot be null");
    }

    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Value;
    }
}

/// <summary>
/// Raise statement (raise exception or raise)
/// </summary>
public record RaiseStatement : Statement
{
    public Expression? Exception { get; init; }
    public Expression? Cause { get; init; }  // raise ... from cause

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        if (Exception != null)
            yield return Exception;
        if (Cause != null)
            yield return Cause;
    }
}

#endregion

#region Compound Statements

/// <summary>
/// If statement with optional elif and else branches
/// </summary>
public record IfStatement : Statement
{
    public Expression Test { get; init; } = null!;
    public ImmutableArray<Statement> ThenBody { get; init; } = ImmutableArray<Statement>.Empty;
    public ImmutableArray<ElifClause> ElifClauses { get; init; } = ImmutableArray<ElifClause>.Empty;
    public ImmutableArray<Statement> ElseBody { get; init; } = ImmutableArray<Statement>.Empty;

    /// <summary>Line of the <c>else:</c> header (recorded at its colon); 0 when there is no else.</summary>
    public int ElseHeaderLine { get; init; }

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Test != null, "IfStatement.Test cannot be null");
        Debug.Assert(ThenBody != null, "IfStatement.ThenBody cannot be null");
        Debug.Assert(ElifClauses != null, "IfStatement.ElifClauses cannot be null");
        Debug.Assert(ElseBody != null, "IfStatement.ElseBody cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Test;
        foreach (var stmt in ThenBody)
            yield return stmt;
        foreach (var elif in ElifClauses)
        {
            yield return elif.Test;
            foreach (var stmt in elif.Body)
                yield return stmt;
        }
        foreach (var stmt in ElseBody)
            yield return stmt;
    }
}

public record ElifClause
{
    public Expression Test { get; init; } = null!;
    public ImmutableArray<Statement> Body { get; init; } = ImmutableArray<Statement>.Empty;

    // Source location
    public int LineStart { get; init; }
    public int ColumnStart { get; init; }
    public int LineEnd { get; init; }
    public int ColumnEnd { get; init; }

    /// <summary>Line of the clause's header colon (see <see cref="Statement.HeaderLineEnd"/>).</summary>
    public int HeaderLineEnd { get; init; }

    /// <summary>Exclusive offset just past the clause's header colon; 0 when not tracked.</summary>
    public int HeaderEndOffset { get; init; }

    /// <summary>
    /// Character offset-based span. May be null if not tracked.
    /// </summary>
    public Text.TextSpan? Span { get; init; }
}

/// <summary>
/// While loop with optional else clause (runs if loop completes without break)
/// </summary>
public record WhileStatement : Statement
{
    public Expression Test { get; init; } = null!;
    public ImmutableArray<Statement> Body { get; init; } = ImmutableArray<Statement>.Empty;
    public ImmutableArray<Statement> ElseBody { get; init; } = ImmutableArray<Statement>.Empty;

    /// <summary>Line of the <c>else:</c> header (recorded at its colon); 0 when there is no else.</summary>
    public int ElseHeaderLine { get; init; }

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Test != null, "WhileStatement.Test cannot be null");
        Debug.Assert(Body != null, "WhileStatement.Body cannot be null");
        Debug.Assert(ElseBody != null, "WhileStatement.ElseBody cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Test;
        foreach (var stmt in Body)
            yield return stmt;
        foreach (var stmt in ElseBody)
            yield return stmt;
    }
}

/// <summary>
/// For loop (for item in iterable:) with optional else clause (runs if loop completes without break)
/// </summary>
public record ForStatement : Statement
{
    public Expression Target { get; init; } = null!;  // Loop variable(s)
    public Expression Iterator { get; init; } = null!;
    public ImmutableArray<Statement> Body { get; init; } = ImmutableArray<Statement>.Empty;
    public ImmutableArray<Statement> ElseBody { get; init; } = ImmutableArray<Statement>.Empty;
    public bool IsAsync { get; init; }

    /// <summary>Line of the <c>else:</c> header (recorded at its colon); 0 when there is no else.</summary>
    public int ElseHeaderLine { get; init; }

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Target != null, "ForStatement.Target cannot be null");
        Debug.Assert(Iterator != null, "ForStatement.Iterator cannot be null");
        Debug.Assert(Body != null, "ForStatement.Body cannot be null");
        Debug.Assert(ElseBody != null, "ForStatement.ElseBody cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Target;
        yield return Iterator;
        foreach (var stmt in Body)
            yield return stmt;
        foreach (var stmt in ElseBody)
            yield return stmt;
    }
}

/// <summary>
/// Try-except-else-finally statement
/// </summary>
public record TryStatement : Statement
{
    public ImmutableArray<Statement> Body { get; init; } = ImmutableArray<Statement>.Empty;
    public ImmutableArray<ExceptHandler> Handlers { get; init; } = ImmutableArray<ExceptHandler>.Empty;
    public ImmutableArray<Statement> ElseBody { get; init; } = ImmutableArray<Statement>.Empty;
    public ImmutableArray<Statement> FinallyBody { get; init; } = ImmutableArray<Statement>.Empty;

    /// <summary>Line of the <c>else:</c> header (recorded at its colon); 0 when there is no else.</summary>
    public int ElseHeaderLine { get; init; }

    /// <summary>Line of the <c>finally:</c> header (recorded at its colon); 0 when there is no finally.</summary>
    public int FinallyHeaderLine { get; init; }

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Body != null, "TryStatement.Body cannot be null");
        Debug.Assert(Handlers != null, "TryStatement.Handlers cannot be null");
        Debug.Assert(ElseBody != null, "TryStatement.ElseBody cannot be null");
        Debug.Assert(FinallyBody != null, "TryStatement.FinallyBody cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        foreach (var stmt in Body)
            yield return stmt;
        // Note: handler.ExceptionType is a TypeAnnotation — a Node since #1235, but deliberately not exposed to traversal (see TypeAnnotation's doc)
        foreach (var handler in Handlers)
        {
            if (handler.Filter != null)
                yield return handler.Filter;
            foreach (var stmt in handler.Body)
                yield return stmt;
        }
        foreach (var stmt in ElseBody)
            yield return stmt;
        foreach (var stmt in FinallyBody)
            yield return stmt;
    }
}

public record ExceptHandler
{
    public TypeAnnotation? ExceptionType { get; init; }
    public string? Name { get; init; }
    public bool IsNameBacktickEscaped { get; init; }
    public ImmutableArray<Statement> Body { get; init; } = ImmutableArray<Statement>.Empty;

    public bool IsExceptStar { get; init; }

    public Expression? Filter { get; init; }

    public int NameLineStart { get; init; }
    public int NameColumnStart { get; init; }

    /// <summary>
    /// Exclusive end column of the name token, recorded as <c>nameToken.Column + nameToken.Length</c>.
    /// Escape-aware by construction (#1281: <c>Token.Length</c> is the SOURCE length, so a backticked
    /// name's extent already spans its backticks) — consumers must never rebuild it from
    /// <c>Name.Length</c> plus a backtick constant (#1454). There is no <c>NameLineEnd</c>:
    /// identifiers cannot span lines in this lexer, backticked names included.
    /// </summary>
    public int NameColumnEnd { get; init; }

    // Source location
    public int LineStart { get; init; }
    public int ColumnStart { get; init; }
    public int LineEnd { get; init; }
    public int ColumnEnd { get; init; }

    /// <summary>Line of the clause's header colon (see <see cref="Statement.HeaderLineEnd"/>).</summary>
    public int HeaderLineEnd { get; init; }

    /// <summary>Exclusive offset just past the clause's header colon; 0 when not tracked.</summary>
    public int HeaderEndOffset { get; init; }

    /// <summary>
    /// Character offset-based span. May be null if not tracked.
    /// </summary>
    public Text.TextSpan? Span { get; init; }
}

/// <summary>
/// With statement (with expr as name:) maps to C# using statement
/// </summary>
public record WithStatement : Statement
{
    public ImmutableArray<WithItem> Items { get; init; } = ImmutableArray<WithItem>.Empty;
    public ImmutableArray<Statement> Body { get; init; } = ImmutableArray<Statement>.Empty;
    public bool IsAsync { get; init; }

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Items != null && Items.Length > 0, "WithStatement.Items must have at least one item");
        Debug.Assert(Body != null, "WithStatement.Body cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        foreach (var item in Items)
        {
            yield return item.ContextExpression;
            if (item.Target != null)
                yield return item.Target;
        }
        foreach (var stmt in Body)
            yield return stmt;
    }
}

/// <summary>
/// Defer statement (<c>defer &lt;simple-statement&gt;</c> or a <c>defer:</c> block).
/// Registers <see cref="Body"/> to run on every exit path of the nearest lexically
/// enclosing block (fall-through, <c>return</c>, <c>break</c>, <c>continue</c>, and
/// exception unwinding), in reverse declaration order (LIFO) relative to other defers
/// in the same block. Lowers to nested <c>try/finally</c> in code generation.
/// Gated behind the experimental <c>defer</c> feature (#1023).
/// </summary>
public record DeferStatement : Statement
{
    /// <summary>
    /// The deferred statements. For the inline form (<c>defer f.close()</c>) this holds a
    /// single statement; for the block form (<c>defer:</c>) it holds the indented suite.
    /// </summary>
    public ImmutableArray<Statement> Body { get; init; } = ImmutableArray<Statement>.Empty;

    /// <summary>True when written as a <c>defer:</c> block; false for the inline form.</summary>
    public bool IsBlock { get; init; }

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Body != null && Body.Length > 0, "DeferStatement.Body must have at least one statement");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        foreach (var stmt in Body)
            yield return stmt;
    }
}

public record WithItem
{
    public Expression ContextExpression { get; init; } = null!;

    /// <summary>
    /// The <c>as</c> target — an <see cref="Identifier"/> for <c>with cm() as x:</c>,
    /// a <see cref="MemberAccess"/> for <c>with cm() as p.x:</c>,
    /// an <see cref="IndexAccess"/> for <c>with cm() as xs[0]:</c>, or null when
    /// no <c>as</c> clause is present. Replaces the former <c>Name: string?</c>.
    /// </summary>
    public Expression? Target { get; init; }

    // Source location
    public int LineStart { get; init; }
    public int ColumnStart { get; init; }
    public int LineEnd { get; init; }
    public int ColumnEnd { get; init; }

    /// <summary>
    /// Character offset-based span. May be null if not tracked.
    /// </summary>
    public Text.TextSpan? Span { get; init; }
}

#endregion

#region Definitions

/// <summary>
/// Function definition
/// </summary>
public record FunctionDef : Statement
{
    public string Name { get; init; } = "";
    public int NameLineStart { get; init; }
    public int NameColumnStart { get; init; }

    /// <summary>
    /// Exclusive end column of the name token, recorded as <c>nameToken.Column + nameToken.Length</c>.
    /// Escape-aware by construction (#1281: <c>Token.Length</c> is the SOURCE length, so a backticked
    /// name's extent already spans its backticks) — consumers must never rebuild it from
    /// <c>Name.Length</c> plus a backtick constant (#1454). There is no <c>NameLineEnd</c>:
    /// identifiers cannot span lines in this lexer, backticked names included.
    /// </summary>
    public int NameColumnEnd { get; init; }
    public bool IsNameBacktickEscaped { get; init; }
    public ImmutableArray<TypeParameterDef> TypeParameters { get; init; } = ImmutableArray<TypeParameterDef>.Empty;
    public ImmutableArray<Parameter> Parameters { get; init; } = ImmutableArray<Parameter>.Empty;
    public TypeAnnotation? ReturnType { get; init; }
    public ImmutableArray<Statement> Body { get; init; } = ImmutableArray<Statement>.Empty;
    public ImmutableArray<Decorator> Decorators { get; init; } = ImmutableArray<Decorator>.Empty;
    public string? DocString { get; init; }
    public bool IsAsync { get; init; }

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(!string.IsNullOrEmpty(Name), "FunctionDef.Name cannot be null or empty");
        Debug.Assert(TypeParameters != null, "FunctionDef.TypeParameters cannot be null");
        Debug.Assert(Parameters != null, "FunctionDef.Parameters cannot be null");
        Debug.Assert(Body != null, "FunctionDef.Body cannot be null");
        Debug.Assert(Decorators != null, "FunctionDef.Decorators cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        // Note: ReturnType and param.Type are TypeAnnotations — Nodes since #1235, but deliberately not exposed to traversal (see TypeAnnotation's doc)
        foreach (var param in Parameters)
        {
            if (param.DefaultValue != null)
                yield return param.DefaultValue;
        }
        foreach (var stmt in Body)
            yield return stmt;
    }
}

/// <summary>
/// Class definition
/// </summary>
public record ClassDef : Statement
{
    public string Name { get; init; } = "";
    public int NameLineStart { get; init; }
    public int NameColumnStart { get; init; }

    /// <summary>
    /// Exclusive end column of the name token, recorded as <c>nameToken.Column + nameToken.Length</c>.
    /// Escape-aware by construction (#1281: <c>Token.Length</c> is the SOURCE length, so a backticked
    /// name's extent already spans its backticks) — consumers must never rebuild it from
    /// <c>Name.Length</c> plus a backtick constant (#1454). There is no <c>NameLineEnd</c>:
    /// identifiers cannot span lines in this lexer, backticked names included.
    /// </summary>
    public int NameColumnEnd { get; init; }
    public bool IsNameBacktickEscaped { get; init; }
    public ImmutableArray<TypeParameterDef> TypeParameters { get; init; } = ImmutableArray<TypeParameterDef>.Empty;
    public ImmutableArray<TypeAnnotation> BaseClasses { get; init; } = ImmutableArray<TypeAnnotation>.Empty;
    public ImmutableArray<Statement> Body { get; init; } = ImmutableArray<Statement>.Empty;
    public ImmutableArray<Decorator> Decorators { get; init; } = ImmutableArray<Decorator>.Empty;
    public string? DocString { get; init; }

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(!string.IsNullOrEmpty(Name), "ClassDef.Name cannot be null or empty");
        Debug.Assert(TypeParameters != null, "ClassDef.TypeParameters cannot be null");
        Debug.Assert(BaseClasses != null, "ClassDef.BaseClasses cannot be null");
        Debug.Assert(Body != null, "ClassDef.Body cannot be null");
        Debug.Assert(Decorators != null, "ClassDef.Decorators cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        // Note: BaseClasses are TypeAnnotations — Nodes since #1235, but deliberately not exposed to traversal (see TypeAnnotation's doc)
        foreach (var stmt in Body)
            yield return stmt;
    }
}

/// <summary>
/// Struct definition (value type)
/// </summary>
public record StructDef : Statement
{
    public string Name { get; init; } = "";
    public int NameLineStart { get; init; }
    public int NameColumnStart { get; init; }

    /// <summary>
    /// Exclusive end column of the name token, recorded as <c>nameToken.Column + nameToken.Length</c>.
    /// Escape-aware by construction (#1281: <c>Token.Length</c> is the SOURCE length, so a backticked
    /// name's extent already spans its backticks) — consumers must never rebuild it from
    /// <c>Name.Length</c> plus a backtick constant (#1454). There is no <c>NameLineEnd</c>:
    /// identifiers cannot span lines in this lexer, backticked names included.
    /// </summary>
    public int NameColumnEnd { get; init; }
    public bool IsNameBacktickEscaped { get; init; }
    public ImmutableArray<TypeParameterDef> TypeParameters { get; init; } = ImmutableArray<TypeParameterDef>.Empty;
    public ImmutableArray<TypeAnnotation> BaseClasses { get; init; } = ImmutableArray<TypeAnnotation>.Empty;  // Interfaces only
    public ImmutableArray<Statement> Body { get; init; } = ImmutableArray<Statement>.Empty;
    public ImmutableArray<Decorator> Decorators { get; init; } = ImmutableArray<Decorator>.Empty;
    public string? DocString { get; init; }

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(!string.IsNullOrEmpty(Name), "StructDef.Name cannot be null or empty");
        Debug.Assert(TypeParameters != null, "StructDef.TypeParameters cannot be null");
        Debug.Assert(BaseClasses != null, "StructDef.BaseClasses cannot be null");
        Debug.Assert(Body != null, "StructDef.Body cannot be null");
        Debug.Assert(Decorators != null, "StructDef.Decorators cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        // Note: BaseClasses are TypeAnnotations — Nodes since #1235, but deliberately not exposed to traversal (see TypeAnnotation's doc)
        foreach (var stmt in Body)
            yield return stmt;
    }
}

/// <summary>
/// Interface definition
/// </summary>
public record InterfaceDef : Statement
{
    public string Name { get; init; } = "";
    public int NameLineStart { get; init; }
    public int NameColumnStart { get; init; }

    /// <summary>
    /// Exclusive end column of the name token, recorded as <c>nameToken.Column + nameToken.Length</c>.
    /// Escape-aware by construction (#1281: <c>Token.Length</c> is the SOURCE length, so a backticked
    /// name's extent already spans its backticks) — consumers must never rebuild it from
    /// <c>Name.Length</c> plus a backtick constant (#1454). There is no <c>NameLineEnd</c>:
    /// identifiers cannot span lines in this lexer, backticked names included.
    /// </summary>
    public int NameColumnEnd { get; init; }
    public bool IsNameBacktickEscaped { get; init; }
    public ImmutableArray<TypeParameterDef> TypeParameters { get; init; } = ImmutableArray<TypeParameterDef>.Empty;
    public ImmutableArray<TypeAnnotation> BaseInterfaces { get; init; } = ImmutableArray<TypeAnnotation>.Empty;
    public ImmutableArray<Statement> Body { get; init; } = ImmutableArray<Statement>.Empty;
    public ImmutableArray<Decorator> Decorators { get; init; } = ImmutableArray<Decorator>.Empty;
    public string? DocString { get; init; }

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(!string.IsNullOrEmpty(Name), "InterfaceDef.Name cannot be null or empty");
        Debug.Assert(TypeParameters != null, "InterfaceDef.TypeParameters cannot be null");
        Debug.Assert(BaseInterfaces != null, "InterfaceDef.BaseInterfaces cannot be null");
        Debug.Assert(Body != null, "InterfaceDef.Body cannot be null");
        Debug.Assert(Decorators != null, "InterfaceDef.Decorators cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        // Note: BaseInterfaces are TypeAnnotations — Nodes since #1235, but deliberately not exposed to traversal (see TypeAnnotation's doc)
        foreach (var stmt in Body)
            yield return stmt;
    }
}

/// <summary>
/// Enum definition (simple enums only in v0.5)
/// </summary>
public record EnumDef : Statement
{
    public string Name { get; init; } = "";
    public int NameLineStart { get; init; }
    public int NameColumnStart { get; init; }

    /// <summary>
    /// Exclusive end column of the name token, recorded as <c>nameToken.Column + nameToken.Length</c>.
    /// Escape-aware by construction (#1281: <c>Token.Length</c> is the SOURCE length, so a backticked
    /// name's extent already spans its backticks) — consumers must never rebuild it from
    /// <c>Name.Length</c> plus a backtick constant (#1454). There is no <c>NameLineEnd</c>:
    /// identifiers cannot span lines in this lexer, backticked names included.
    /// </summary>
    public int NameColumnEnd { get; init; }
    public bool IsNameBacktickEscaped { get; init; }
    public ImmutableArray<EnumMember> Members { get; init; } = ImmutableArray<EnumMember>.Empty;
    public string? DocString { get; init; }
    public ImmutableArray<Decorator> Decorators { get; init; } = ImmutableArray<Decorator>.Empty;

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(!string.IsNullOrEmpty(Name), "EnumDef.Name cannot be null or empty");
        Debug.Assert(Members != null, "EnumDef.Members cannot be null");
        Debug.Assert(Decorators != null, "EnumDef.Decorators cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        foreach (var member in Members)
        {
            if (member.Value != null)
                yield return member.Value;
        }
    }
}

public record EnumMember
{
    public string Name { get; init; } = "";
    public bool IsNameBacktickEscaped { get; init; }
    public int NameColumnStart { get; init; }

    /// <summary>
    /// Exclusive end column of the name token, recorded as <c>nameToken.Column + nameToken.Length</c>.
    /// Escape-aware by construction (#1281: <c>Token.Length</c> is the SOURCE length, so a backticked
    /// name's extent already spans its backticks) — consumers must never rebuild it from
    /// <c>Name.Length</c> plus a backtick constant (#1454). There is no <c>NameLineEnd</c>:
    /// identifiers cannot span lines in this lexer, backticked names included.
    /// </summary>
    public int NameColumnEnd { get; init; }

    public Expression? Value { get; init; }  // Optional explicit value

    // Source location
    public int LineStart { get; init; }
    public int ColumnStart { get; init; }
    public int LineEnd { get; init; }
    public int ColumnEnd { get; init; }

    /// <summary>
    /// Character offset-based span. May be null if not tracked.
    /// </summary>
    public Text.TextSpan? Span { get; init; }
}

/// <summary>
/// Type alias declaration (type UserId = int, type Callback = (int, str) -> bool)
/// Exactly one of Type or FunctionType must be set.
/// </summary>
public record TypeAlias : Statement
{
    public string Name { get; init; } = "";
    public int NameLineStart { get; init; }
    public int NameColumnStart { get; init; }

    /// <summary>
    /// Exclusive end column of the name token, recorded as <c>nameToken.Column + nameToken.Length</c>.
    /// Escape-aware by construction (#1281: <c>Token.Length</c> is the SOURCE length, so a backticked
    /// name's extent already spans its backticks) — consumers must never rebuild it from
    /// <c>Name.Length</c> plus a backtick constant (#1454). There is no <c>NameLineEnd</c>:
    /// identifiers cannot span lines in this lexer, backticked names included.
    /// </summary>
    public int NameColumnEnd { get; init; }
    public bool IsNameBacktickEscaped { get; init; }
    public ImmutableArray<TypeParameterDef> TypeParameters { get; init; } = ImmutableArray<TypeParameterDef>.Empty;
    public TypeAnnotation? Type { get; init; }
    public FunctionType? FunctionType { get; init; }

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(!string.IsNullOrEmpty(Name), "TypeAlias.Name cannot be null or empty");
        // Exactly one of Type or FunctionType should be set
        Debug.Assert(Type != null || FunctionType != null,
            "TypeAlias must have either Type or FunctionType set");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        // FunctionType is not a Node; Type is a TypeAnnotation — a Node since #1235, but
        // deliberately not exposed to traversal (see TypeAnnotation's doc)
        yield break;
    }
}

/// <summary>
/// Variance annotation for type parameters in delegate and interface declarations.
/// </summary>
public enum TypeParameterVariance
{
    /// <summary>No variance annotation (invariant).</summary>
    None,
    /// <summary>Covariant (out) — the type parameter appears only in output positions.</summary>
    Covariant,
    /// <summary>Contravariant (in) — the type parameter appears only in input positions.</summary>
    Contravariant
}

/// <summary>
/// Represents a single type parameter with its constraints (e.g., "T: IComparable")
/// </summary>
public record TypeParameterDef
{
    public string Name { get; init; } = "";

    /// <summary>
    /// True when the name was written backtick-escaped (<c>class Box[`class`]</c>), so it denotes the
    /// user's spelling rather than the keyword or builtin it shares a name with (#1327).
    /// </summary>
    public bool IsNameBacktickEscaped { get; init; }

    public ImmutableArray<ConstraintClause> Constraints { get; init; } = ImmutableArray<ConstraintClause>.Empty;
    public TypeParameterVariance Variance { get; init; } = TypeParameterVariance.None;
    public TypeAnnotation? DefaultType { get; init; }

    // Source location
    public int LineStart { get; init; }
    public int ColumnStart { get; init; }
    public int LineEnd { get; init; }
    public int ColumnEnd { get; init; }

    /// <summary>
    /// Character offset-based span. May be null if not tracked.
    /// </summary>
    public Text.TextSpan? Span { get; init; }
}

/// <summary>
/// Base type for constraint clauses
/// </summary>
public abstract record ConstraintClause;

/// <summary>
/// Interface/type constraint: T: IComparable
/// </summary>
public record TypeConstraint : ConstraintClause
{
    public TypeAnnotation Type { get; init; } = null!;
}

/// <summary>
/// Reference type constraint: T: class
/// </summary>
public record ClassConstraint : ConstraintClause;

/// <summary>
/// Value type constraint: T: struct
/// </summary>
public record StructConstraint : ConstraintClause;

/// <summary>
/// Constructor constraint: T: new()
/// </summary>
public record NewConstraint : ConstraintClause;

/// <summary>
/// Notnull constraint: T: notnull
/// </summary>
public record NotnullConstraint : ConstraintClause;

/// <summary>
/// Decorator applied to function/class/struct
/// </summary>
public record Decorator
{
    /// <summary>
    /// Full decorator name, computed from QualifiedParts (e.g., "system.serializable" or "static").
    /// </summary>
    public string Name => QualifiedParts.Length > 0
        ? string.Join(".", QualifiedParts)
        : "";

    /// <summary>
    /// Positional arguments to the decorator (e.g., @[obsolete("msg")] has one string arg).
    /// Empty when the decorator has no parenthesized argument list.
    /// </summary>
    public ImmutableArray<Expression> Arguments { get; init; } = ImmutableArray<Expression>.Empty;

    /// <summary>
    /// Keyword arguments to the decorator (e.g., @[dll_import("lib", entry_point="Func")]).
    /// Empty when the decorator has no keyword arguments.
    /// </summary>
    public ImmutableArray<KeywordArgument> KeywordArguments { get; init; } = ImmutableArray<KeywordArgument>.Empty;

    /// <summary>
    /// Segments of the decorator name. Always populated.
    /// Single segment for simple names (e.g., ["static"]), multiple for dotted names (e.g., ["system", "serializable"]).
    /// </summary>
    public ImmutableArray<string> QualifiedParts { get; init; } = ImmutableArray<string>.Empty;

    /// <summary>
    /// Parallel to QualifiedParts. True for parts that were backtick-escaped (verbatim, no mangling).
    /// Empty when no parts are backtick-escaped (common case for regular decorators).
    /// </summary>
    public ImmutableArray<bool> BacktickEscapedParts { get; init; } = ImmutableArray<bool>.Empty;

    /// <summary>
    /// True when the decorator was written with @[...] bracket syntax (a C# attribute).
    /// False for standard @name decorators (Sharpy language keywords).
    /// </summary>
    public bool IsBracketAttribute { get; init; }

    // Source location
    public int LineStart { get; init; }
    public int ColumnStart { get; init; }
    public int LineEnd { get; init; }
    public int ColumnEnd { get; init; }

    /// <summary>
    /// Character offset-based span. May be null if not tracked.
    /// </summary>
    public Text.TextSpan? Span { get; init; }
}

/// <summary>
/// Function/method parameter
/// </summary>
/// <summary>
/// Specifies how a parameter must be passed at call sites.
/// </summary>
public enum ParameterKind
{
    /// <summary>Normal parameter — can be passed positionally or by keyword.</summary>
    Normal,
    /// <summary>Positional-only parameter — must be passed positionally (before /).</summary>
    PositionalOnly,
    /// <summary>Keyword-only parameter — must be passed by keyword (after * or *args).</summary>
    KeywordOnly
}

/// <summary>
/// Parameter passing modifier — maps to C# ref/out/in keywords.
/// </summary>
public enum ParameterModifier
{
    None,
    Ref,
    Out,
    In
}

public record Parameter
{
    public string Name { get; init; } = "";
    public bool IsNameBacktickEscaped { get; init; }
    public TypeAnnotation? Type { get; init; }
    public Expression? DefaultValue { get; init; }
    /// <summary>
    /// When true, the default is late-bound: evaluated at call time, not definition time (PEP 671).
    /// Syntax: <c>def f(x => expr)</c> instead of <c>def f(x = expr)</c>.
    /// </summary>
    public bool IsLateBound { get; init; }
    /// <summary>
    /// True if this parameter is variadic (*args). Maps to C# params T[].
    /// </summary>
    public bool IsVariadic { get; init; }
    /// <summary>
    /// Whether this parameter is normal, positional-only, or keyword-only.
    /// Set by the parser based on / and * markers in the parameter list.
    /// </summary>
    public ParameterKind Kind { get; init; } = ParameterKind.Normal;
    public ParameterModifier Modifier { get; init; } = ParameterModifier.None;

    // Source location
    public int LineStart { get; init; }
    public int ColumnStart { get; init; }
    public int LineEnd { get; init; }
    public int ColumnEnd { get; init; }

    /// <summary>
    /// Line of the parameter's NAME token. Differs from <see cref="LineStart"/> only in
    /// principle (a parameter cannot span lines before its name), but recorded for symmetry
    /// with the other name-bearing records.
    /// </summary>
    public int NameLineStart { get; init; }

    /// <summary>
    /// Column of the parameter's NAME token. For a variadic parameter this is the column of
    /// <c>args</c>, while <see cref="ColumnStart"/> stays on the <c>*</c> (#1359).
    /// </summary>
    public int NameColumnStart { get; init; }

    /// <summary>
    /// Exclusive end column of the parameter's NAME token, recorded as
    /// <c>nameToken.Column + nameToken.Length</c>. Escape-aware by construction (#1281:
    /// <c>Token.Length</c> is the SOURCE length, so a backticked name's extent already spans
    /// its backticks) — consumers must never re-derive it from <c>Name.Length</c> (#1454).
    /// There is no <c>NameLineEnd</c>: identifiers cannot span lines in this lexer, backticked
    /// names included.
    /// </summary>
    public int NameColumnEnd { get; init; }

    /// <summary>
    /// Character offset-based span. May be null if not tracked.
    /// </summary>
    public Text.TextSpan? Span { get; init; }
}

#endregion

#region Property Definitions

/// <summary>
/// Property accessor type
/// </summary>
public enum PropertyAccessor { None, Get, Set, Init }

/// <summary>
/// Which store-time property observer a <see cref="PropertyObserver"/> clause is.
/// </summary>
public enum ObserverKind
{
    /// <summary>Runs before the backing store is written; its parameter is the incoming value.</summary>
    BeforeSet,

    /// <summary>Runs after the backing store is written; its parameter is the previous value.</summary>
    AfterSet,
}

/// <summary>
/// A property observer clause (<c>before_set(new_value):</c> or <c>after_set(old_value):</c>)
/// attached to an auto-property. The parameter name is user-chosen and explicit (no magic
/// <c>oldvalue</c> contextual keyword); <see cref="ObserverKind"/> selects whether the body
/// runs before or after the backing store is written, and <see cref="ParamName"/> binds the
/// incoming value (<c>before_set</c>) or the previous value (<c>after_set</c>) inside
/// <see cref="Body"/>. Gated behind the experimental <c>property_observers</c> feature (#416).
/// </summary>
public record PropertyObserver(ObserverKind Kind, string ParamName, ImmutableArray<Statement> Body)
{
    /// <summary>Source position of the observer clause keyword.</summary>
    public int LineStart { get; init; }
    public int ColumnStart { get; init; }
    public int LineEnd { get; init; }
    public int ColumnEnd { get; init; }

    /// <summary>Line of the observer clause's header colon (see <see cref="Statement.HeaderLineEnd"/>).</summary>
    public int HeaderLineEnd { get; init; }

    /// <summary>Exclusive offset just past the observer clause's header colon; 0 when not tracked.</summary>
    public int HeaderEndOffset { get; init; }

    /// <summary>Source position of the parameter identifier (used for LSP text edits/highlights).</summary>
    public int ParamNameLine { get; init; }
    public int ParamNameColumn { get; init; }

    /// <summary>
    /// True when the parameter was written backtick-escaped (<c>after_set(`class`):</c>); a syntax
    /// fact read by the unparser and the structural comparer (#2157).
    /// </summary>
    public bool IsParamNameBacktickEscaped { get; init; }

    /// <summary>Character offset-based span. May be null if not tracked.</summary>
    public Text.TextSpan? Span { get; init; }
}

/// <summary>
/// Property definition (property name: type = default or property get name(self) -> type: body)
/// </summary>
public record PropertyDef : Statement
{
    public string Name { get; init; } = "";
    public int NameLineStart { get; init; }
    public int NameColumnStart { get; init; }

    /// <summary>
    /// Exclusive end column of the name token, recorded as <c>nameToken.Column + nameToken.Length</c>.
    /// Escape-aware by construction (#1281: <c>Token.Length</c> is the SOURCE length, so a backticked
    /// name's extent already spans its backticks) — consumers must never rebuild it from
    /// <c>Name.Length</c> plus a backtick constant (#1454). There is no <c>NameLineEnd</c>:
    /// identifiers cannot span lines in this lexer, backticked names included.
    /// </summary>
    public int NameColumnEnd { get; init; }
    public bool IsNameBacktickEscaped { get; init; }
    public PropertyAccessor Accessor { get; init; } = PropertyAccessor.None;
    public TypeAnnotation? Type { get; init; }
    public Expression? DefaultValue { get; init; }
    public bool IsFunctionStyle { get; init; }
    public ImmutableArray<Parameter> Parameters { get; init; } = ImmutableArray<Parameter>.Empty;
    public TypeAnnotation? ReturnType { get; init; }
    public ImmutableArray<Statement> Body { get; init; } = ImmutableArray<Statement>.Empty;
    public ImmutableArray<Decorator> Decorators { get; init; } = ImmutableArray<Decorator>.Empty;
    public string? ExplicitInterface { get; init; }

    /// <summary>
    /// True when the explicit-interface qualifier was written backtick-escaped
    /// (<c>property `IFoo`.x: int</c>); a syntax fact read by the unparser and the structural
    /// comparer (#2157). Resolution reads <see cref="ExplicitInterface"/> unchanged.
    /// </summary>
    public bool IsExplicitInterfaceBacktickEscaped { get; init; }

    /// <summary>
    /// Store-time observer clauses (<c>before_set</c>/<c>after_set</c>) on an auto-property.
    /// Empty for function-style properties and auto-properties without observers. Gated behind
    /// the experimental <c>property_observers</c> feature (#416).
    /// </summary>
    public ImmutableArray<PropertyObserver> Observers { get; init; } = ImmutableArray<PropertyObserver>.Empty;

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(!string.IsNullOrEmpty(Name), "PropertyDef.Name cannot be null or empty");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        if (DefaultValue != null)
            yield return DefaultValue;
        foreach (var param in Parameters)
        {
            if (param.DefaultValue != null)
                yield return param.DefaultValue;
        }
        foreach (var stmt in Body)
            yield return stmt;
        foreach (var observer in Observers)
        {
            foreach (var stmt in observer.Body)
                yield return stmt;
        }
    }
}

#endregion

#region Import Statements

/// <summary>
/// Import statement (import module, import module as alias)
/// </summary>
public record ImportStatement : Statement
{
    public ImmutableArray<ImportAlias> Names { get; init; } = ImmutableArray<ImportAlias>.Empty;

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Names != null, "ImportStatement.Names cannot be null");
    }
}

public record ImportAlias
{
    public string Name { get; init; } = "";  // module.submodule
    public string? AsName { get; init; }  // Optional alias

    /// <summary>
    /// The dotted segments of <see cref="Name"/> as written (<c>import a.`b`</c> → <c>["a", "b"]</c>;
    /// a from-import item is one segment). A #713 single backtick-escaped dotted token
    /// (<c>import `System.Collections.Generic`</c>) is ONE segment. <see cref="Name"/> stays the
    /// joined spelling every Semantic/LSP consumer reads. Empty when the node was not built by
    /// the parser; consumers then fall back to <see cref="Name"/>.
    /// </summary>
    public ImmutableArray<string> NameParts { get; init; } = ImmutableArray<string>.Empty;

    /// <summary>
    /// Parallel to <see cref="NameParts"/>: true for each segment written backtick-escaped (#2157).
    /// </summary>
    public ImmutableArray<bool> BacktickEscapedParts { get; init; } = ImmutableArray<bool>.Empty;

    /// <summary>True when <see cref="AsName"/> was written backtick-escaped (<c>import m as `x`</c>, #2157).</summary>
    public bool IsAsNameBacktickEscaped { get; init; }

    // Source location
    public int LineStart { get; init; }
    public int ColumnStart { get; init; }
    public int LineEnd { get; init; }
    public int ColumnEnd { get; init; }

    /// <summary>
    /// Character offset-based span. May be null if not tracked.
    /// </summary>
    public Text.TextSpan? Span { get; init; }
}

/// <summary>
/// From-import statement (from module import name1, name2)
/// </summary>
public record FromImportStatement : Statement
{
    public string Module { get; init; } = "";

    /// <summary>
    /// The dotted segments of <see cref="Module"/> after any leading relative-import dots, as
    /// written (<c>from ..a.`b` import x</c> → <c>["a", "b"]</c>; <c>from . import x</c> → empty).
    /// A #713 single backtick-escaped dotted token is ONE segment. <see cref="Module"/> stays the
    /// joined spelling (leading dots included) every Semantic/LSP consumer reads.
    /// </summary>
    public ImmutableArray<string> ModuleParts { get; init; } = ImmutableArray<string>.Empty;

    /// <summary>
    /// Parallel to <see cref="ModuleParts"/>: true for each segment written backtick-escaped (#2157).
    /// </summary>
    public ImmutableArray<bool> BacktickEscapedParts { get; init; } = ImmutableArray<bool>.Empty;

    public int ModuleColumnStart { get; init; }
    public int ModuleColumnEnd { get; init; }
    public ImmutableArray<ImportAlias> Names { get; init; } = ImmutableArray<ImportAlias>.Empty;
    public bool ImportAll { get; init; }  // from module import *

    /// <summary>
    /// The written spelling (#2188, ruling R-DS): the names were written in parentheses
    /// (<c>from m import (a, b,)</c>, PEP 328). A syntax fact on a syntax node, read only by the
    /// unparser so the formatter keeps the written form; no Semantic/CodeGen consumer.
    /// </summary>
    public bool IsParenthesized { get; init; }

    /// <summary>
    /// The resolved module path relative to the project root, set during semantic analysis.
    /// For example, ".helpers" in package "mypackage" resolves to "mypackage.helpers".
    /// This is used during code generation to generate correct namespace references.
    /// </summary>
    public string? ResolvedModulePath { get; set; }

    /// <summary>
    /// Symbols that are re-exported from this from-import statement, set during semantic analysis.
    /// Maps the local name (possibly aliased) to the symbol information.
    /// This is used during code generation to generate delegating members in the module class.
    /// </summary>
    public Dictionary<string, Semantic.Symbol>? ReExportedSymbols { get; set; }

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(!string.IsNullOrEmpty(Module), "FromImportStatement.Module cannot be null or empty");
        Debug.Assert(Names != null, "FromImportStatement.Names cannot be null");
    }
}

#endregion
