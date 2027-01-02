using System.Collections.Immutable;
using System.Diagnostics;
using Sharpy.Compiler.Text;

namespace Sharpy.Compiler.Parser.Ast;

/// <summary>
/// Base class for all expression nodes
/// </summary>
public abstract record Expression : Node;

#region Literals

/// <summary>
/// Integer literal (42, 1_000_000, 42L, etc.)
/// </summary>
public record IntegerLiteral : Expression
{
    public string Value { get; init; } = "";
    public string? Suffix { get; init; }  // L, U, UL, etc.
}

/// <summary>
/// Float literal (3.14, 3.14f, 3.14m, etc.)
/// </summary>
public record FloatLiteral : Expression
{
    public string Value { get; init; } = "";
    public string? Suffix { get; init; }  // f, F, d, D, m, M
}

/// <summary>
/// String literal ("hello", 'world', r"C:\path", """multi-line""")
/// </summary>
public record StringLiteral : Expression
{
    public string Value { get; init; } = "";
    public bool IsRaw { get; init; }
}

/// <summary>
/// Byte string literal (b"hello", b'\xff')
/// </summary>
public record BytesLiteralExpression : Expression
{
    public string Value { get; init; } = "";
}

/// <summary>
/// F-string literal (f"Hello {name}")
/// </summary>
public record FStringLiteral : Expression
{
    public ImmutableArray<FStringPart> Parts { get; init; } = ImmutableArray<FStringPart>.Empty;

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Parts != null, "FStringLiteral.Parts cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        foreach (var part in Parts)
        {
            foreach (var child in part.ChildExpressions())
                yield return child;
        }
    }
}

public record FStringPart
{
    public string? Text { get; init; }
    public Expression? Expression { get; init; }

    /// <summary>
    /// The replacement field's format specification, as a sequence of literal text parts and
    /// nested replacement fields (PEP 701: <c>{x:{w}}</c> — <c>w</c> is an expression the AST owns).
    /// <c>null</c> when the field had no <c>:</c> spec at all; an empty array (or a single empty
    /// Text part) is the empty spec <c>{x:}</c>. Nested holes recurse to any depth.
    /// </summary>
    public ImmutableArray<FStringPart>? Spec { get; init; }

    public char? Conversion { get; init; }    // Conversion flag: 'r' (repr), 's' (str), 'a' (ascii)
    public string? SourceText { get; init; }  // Verbatim '=' self-documenting prefix (e.g. "x + 1=" for {x + 1=})
    public bool IsSelfDocumenting { get; init; }  // True when the replacement field used the '=' specifier

    /// <summary>
    /// The hole's expression source text, captured by the lexer: from just after <c>{</c> to the
    /// top-level terminator (<c>}</c>, <c>=</c>, <c>!</c>, <c>:</c>), leading whitespace kept and
    /// trailing whitespace stripped — PEP 750's <c>Interpolation.expression</c> (<c>t"{ x }"</c> →
    /// <c>" x"</c>, #1991). Set by the parser on every replacement field; <c>null</c> only on text
    /// parts and on ASTs built without source.
    /// </summary>
    public string? ExpressionText { get; init; }

    /// <summary>
    /// The hole's raw source, captured by the lexer (#2024): from just after <c>{</c> to the
    /// conversion <c>!</c>, the spec <c>:</c> or the closing <c>}</c>, untrimmed — for the <c>=</c> form
    /// it runs through the <c>=</c> and its trailing whitespace. The unparser writes it verbatim, so
    /// formatting never re-spells a hole (<c>{ {x, 2} }</c> must not collapse to the <c>{{</c> escape,
    /// and <see cref="ExpressionText"/> must survive). <c>null</c> on text parts and on ASTs built
    /// without source.
    /// </summary>
    public string? RawText { get; init; }

    /// <summary>
    /// Yields every expression this part contributes to the tree — its own hole expression and,
    /// recursively, the expressions inside nested spec replacement fields — so the checker and LSP
    /// see references made only inside a spec (<c>{x:{w}}</c> uses <c>w</c>).
    /// </summary>
    public IEnumerable<Node> ChildExpressions()
    {
        if (Expression != null)
            yield return Expression;
        if (Spec is { } spec)
        {
            foreach (var specPart in spec)
            {
                foreach (var child in specPart.ChildExpressions())
                    yield return child;
            }
        }
    }
}

/// <summary>
/// Template string literal (t"..." / t'...' / t"""..."""), PEP 750.
/// Same structure as FStringLiteral but produces a Template object, not a string.
/// </summary>
public record TStringLiteral : Expression
{
    public ImmutableArray<FStringPart> Parts { get; init; } = ImmutableArray<FStringPart>.Empty;

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Parts != null, "TStringLiteral.Parts cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        foreach (var part in Parts)
        {
            foreach (var child in part.ChildExpressions())
                yield return child;
        }
    }
}

/// <summary>
/// Boolean literal (True or False)
/// </summary>
public record BooleanLiteral : Expression
{
    public bool Value { get; init; }
}

/// <summary>
/// None literal
/// </summary>
public record NoneLiteral : Expression;

/// <summary>
/// Ellipsis literal (...)
/// </summary>
public record EllipsisLiteral : Expression;

#endregion

#region Collections

/// <summary>
/// List literal [1, 2, 3]
/// </summary>
public record ListLiteral : Expression
{
    public ImmutableArray<Expression> Elements { get; init; } = ImmutableArray<Expression>.Empty;

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Elements != null, "ListLiteral.Elements cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes() => Elements;
}

/// <summary>
/// Dictionary literal {"a": 1, "b": 2}
/// </summary>
public record DictLiteral : Expression
{
    public ImmutableArray<DictEntry> Entries { get; init; } = ImmutableArray<DictEntry>.Empty;

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Entries != null, "DictLiteral.Entries cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        foreach (var entry in Entries)
        {
            if (entry.Key != null)
                yield return entry.Key;
            yield return entry.Value;
        }
    }
}

public record DictEntry
{
    /// <summary>
    /// null when this entry is a dict spread (**expr), in which case Value is the spread target
    /// </summary>
    public Expression? Key { get; init; }
    public Expression Value { get; init; } = null!;
}

/// <summary>
/// Set literal {1, 2, 3}
/// </summary>
public record SetLiteral : Expression
{
    public ImmutableArray<Expression> Elements { get; init; } = ImmutableArray<Expression>.Empty;

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Elements != null, "SetLiteral.Elements cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes() => Elements;
}

/// <summary>
/// Tuple literal (1, 2, 3) or (1,) or named tuple (x=1.0, y=2.0)
/// </summary>
public record TupleLiteral : Expression
{
    public ImmutableArray<Expression> Elements { get; init; } = ImmutableArray<Expression>.Empty;

    /// <summary>
    /// Element names for named tuple literals. Empty for unnamed tuples.
    /// When present, must have the same count as Elements.
    /// </summary>
    public ImmutableArray<string?> ElementNames { get; init; } = ImmutableArray<string?>.Empty;

    /// <summary>
    /// Parallel to <see cref="ElementNames"/>: true for each element name written backtick-escaped
    /// (<c>(`x`=1, y=2)</c>). A syntax fact for the unparser and the structural comparer only
    /// (#2157); empty when no name is escaped or the node was not built by the parser.
    /// </summary>
    public ImmutableArray<bool> ElementNamesBacktickEscaped { get; init; } = ImmutableArray<bool>.Empty;

    /// <summary>
    /// True when this node was canonicalized from a list-display store target (<c>[a, b] = t</c>).
    /// Used only by the unparser to print brackets back; the semantic and codegen layers
    /// treat it identically to a parenthesized tuple target.
    /// </summary>
    public bool IsListDisplay { get; init; }

    /// <summary>
    /// True when the source tuple carried a trailing comma (<c>(*a,)</c>, <c>(1, 2,)</c>).
    /// This is an AST fact set at parse time, not a semantic annotation (Rule 3): the store-target
    /// canonicalizer reads it to tell the legal sole-starred group <c>(*a,)</c> from the bare
    /// <c>(*a)</c> Python refuses (both parse to the same one-element tuple), and the unparser reads
    /// it to round-trip the comma back (#1845).
    /// </summary>
    public bool HasTrailingComma { get; init; }

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Elements != null, "TupleLiteral.Elements cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes() => Elements;
}

#endregion

#region Comprehensions

/// <summary>
/// List comprehension [expr for x in iterable if condition]
/// </summary>
public record ListComprehension : Expression
{
    public Expression Element { get; init; } = null!;
    public ImmutableArray<ComprehensionClause> Clauses { get; init; } = ImmutableArray<ComprehensionClause>.Empty;

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Element != null, "ListComprehension.Element cannot be null");
        Debug.Assert(Clauses != null, "ListComprehension.Clauses cannot be null");
        Debug.Assert(Clauses.Length > 0, "ListComprehension.Clauses must have at least one clause");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Element;
        foreach (var clause in Clauses)
            yield return clause;
    }
}

/// <summary>
/// Generator expression (expr for x in iterable if condition).
/// Parenthesized form is legal anywhere; bare form is legal only as the sole call argument.
/// Typed as Iterator[T] and lowered to a deferred LINQ chain wrapped in Builtins.Iter.
/// </summary>
public record GeneratorExpression : Expression
{
    public Expression Element { get; init; } = null!;
    public ImmutableArray<ComprehensionClause> Clauses { get; init; } = ImmutableArray<ComprehensionClause>.Empty;

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Element != null, "GeneratorExpression.Element cannot be null");
        Debug.Assert(Clauses != null, "GeneratorExpression.Clauses cannot be null");
        Debug.Assert(Clauses.Length > 0, "GeneratorExpression.Clauses must have at least one clause");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Element;
        foreach (var clause in Clauses)
            yield return clause;
    }
}

/// <summary>
/// Set comprehension {expr for x in iterable if condition}
/// </summary>
public record SetComprehension : Expression
{
    public Expression Element { get; init; } = null!;
    public ImmutableArray<ComprehensionClause> Clauses { get; init; } = ImmutableArray<ComprehensionClause>.Empty;

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Element != null, "SetComprehension.Element cannot be null");
        Debug.Assert(Clauses != null, "SetComprehension.Clauses cannot be null");
        Debug.Assert(Clauses.Length > 0, "SetComprehension.Clauses must have at least one clause");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Element;
        foreach (var clause in Clauses)
            yield return clause;
    }
}

/// <summary>
/// Dictionary comprehension {key: value for x in iterable if condition}
/// </summary>
public record DictComprehension : Expression
{
    public Expression Key { get; init; } = null!;
    public Expression Value { get; init; } = null!;
    public ImmutableArray<ComprehensionClause> Clauses { get; init; } = ImmutableArray<ComprehensionClause>.Empty;

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Key != null, "DictComprehension.Key cannot be null");
        Debug.Assert(Value != null, "DictComprehension.Value cannot be null");
        Debug.Assert(Clauses != null, "DictComprehension.Clauses cannot be null");
        Debug.Assert(Clauses.Length > 0, "DictComprehension.Clauses must have at least one clause");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Key;
        yield return Value;
        foreach (var clause in Clauses)
            yield return clause;
    }
}

/// <summary>
/// Dict spread comprehension {**d for d in dicts}
/// </summary>
public record DictSpreadComprehension : Expression
{
    public Expression Spread { get; init; } = null!;
    public ImmutableArray<ComprehensionClause> Clauses { get; init; } = ImmutableArray<ComprehensionClause>.Empty;

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Spread != null, "DictSpreadComprehension.Spread cannot be null");
        Debug.Assert(Clauses != null, "DictSpreadComprehension.Clauses cannot be null");
        Debug.Assert(Clauses.Length > 0, "DictSpreadComprehension.Clauses must have at least one clause");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Spread;
        foreach (var clause in Clauses)
            yield return clause;
    }
}

/// <summary>
/// Base class for comprehension clauses (for/if)
/// </summary>
public abstract record ComprehensionClause : Node;

/// <summary>
/// For clause in comprehension (for x in iterable)
/// </summary>
public record ForClause : ComprehensionClause
{
    public Expression Target { get; init; } = null!;  // Loop variable (single identifier only for now)
    public Expression Iterator { get; init; } = null!;

    /// <summary>
    /// Whether this is an <c>async for</c> clause (asynchronous comprehension).
    /// </summary>
    public bool IsAsync { get; init; }

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Target != null, "ForClause.Target cannot be null");
        Debug.Assert(Iterator != null, "ForClause.Iterator cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Target;
        yield return Iterator;
    }
}

/// <summary>
/// If clause in comprehension (if condition)
/// </summary>
public record IfClause : ComprehensionClause
{
    public Expression Condition { get; init; } = null!;

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Condition != null, "IfClause.Condition cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Condition;
    }
}

#endregion

#region Primary Expressions

/// <summary>
/// Identifier/name reference
/// </summary>
public record Identifier : Expression
{
    public string Name { get; init; } = "";
    public bool IsNameBacktickEscaped { get; init; }

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(!string.IsNullOrEmpty(Name), "Identifier.Name cannot be null or empty");
    }
}

/// <summary>
/// Member access (obj.member or obj?.member)
/// </summary>
public record MemberAccess : Expression
{
    public Expression Object { get; init; } = null!;
    public string Member { get; init; } = "";
    public bool IsNullConditional { get; init; }  // obj?.member
    public bool IsMemberBacktickEscaped { get; init; }

    /// <summary>
    /// True on the OUTERMOST node of a chain the parser expanded from one backtick token that
    /// contains dots (the #713 form <c>`System.IO.Path`</c>): this node and its <see cref="Object"/>
    /// chain down to the root <see cref="Identifier"/> were written as that single token. A syntax
    /// fact for the unparser (which writes the chain back as the one token rather than
    /// <c>`System`.`IO`.`Path`</c>) and the structural comparer only (#2157); binding reads the
    /// per-segment escape flags, which are unchanged.
    /// </summary>
    public bool IsSingleEscapedTokenChain { get; init; }

    /// <summary>
    /// Position and exclusive end column of the MEMBER name, recorded from the member token
    /// (#1503). Independent of <see cref="Node.ColumnEnd"/> and of the receiver's end: whitespace is
    /// legal on either side of the dot, so <c>Object.ColumnEnd + 1</c> is not where the member
    /// starts in <c>obj . field</c>, and a chain may cross lines. Consumers read these rather than
    /// deriving a member position from dot adjacency (#1454's rule applied to member names).
    /// Escape-aware by construction (#1281: <c>Token.Length</c> is the SOURCE length, so a
    /// backticked member's extent already spans its backticks). No <c>MemberNameLineEnd</c>:
    /// identifiers cannot span lines in this lexer.
    /// </summary>
    /// <remarks>
    /// The #713 dotted escape — a single backticked token such as <c>`System.IO.Path`</c> split
    /// into segments — has no per-member token to read, so its segment extents are computed from
    /// the one token's position at the construction site in <c>Parser.Primaries.cs</c>. That is
    /// still a measurement rather than a re-derivation: the offsets inside a single token are fixed
    /// by the token's own text, which no whitespace can pad.
    /// </remarks>
    public int MemberNameLineStart { get; init; }
    public int MemberNameColumnStart { get; init; }
    public int MemberNameColumnEnd { get; init; }

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Object != null, "MemberAccess.Object cannot be null");
        Debug.Assert(Member != null, "MemberAccess.Member cannot be null");
        Debug.Assert(Member.Length > 0 || MemberNameLineStart > 0,
            "MemberAccess.Member is empty without recovery coordinates");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Object;
    }
}

/// <summary>
/// Index access (obj[index])
/// </summary>
public record IndexAccess : Expression
{
    public Expression Object { get; init; } = null!;
    public Expression Index { get; init; } = null!;

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Object != null, "IndexAccess.Object cannot be null");
        Debug.Assert(Index != null, "IndexAccess.Index cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Object;
        yield return Index;
    }
}

/// <summary>
/// Slice access (obj[start:stop:step])
/// </summary>
public record SliceAccess : Expression
{
    public Expression Object { get; init; } = null!;
    public Expression? Start { get; init; }
    public Expression? Stop { get; init; }
    public Expression? Step { get; init; }

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Object != null, "SliceAccess.Object cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Object;
        if (Start != null)
            yield return Start;
        if (Stop != null)
            yield return Stop;
        if (Step != null)
            yield return Step;
    }
}

/// <summary>
/// A single dimension in a multi-axis subscript — either an index expression
/// or a slice (start:stop:step).
/// </summary>
public record SubscriptDimension : Node
{
    public bool IsSlice { get; init; }
    public Expression? Index { get; init; }
    public Expression? Start { get; init; }
    public Expression? Stop { get; init; }
    public Expression? Step { get; init; }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        if (Index != null)
            yield return Index;
        if (Start != null)
            yield return Start;
        if (Stop != null)
            yield return Stop;
        if (Step != null)
            yield return Step;
    }
}

/// <summary>
/// Multi-axis subscript (obj[dim0, dim1, ...]) where dimensions can be
/// indices or slices. Used for NdArray multi-axis indexing and slicing.
/// </summary>
public record MultiAxisAccess : Expression
{
    public Expression Object { get; init; } = null!;
    public ImmutableArray<SubscriptDimension> Dimensions { get; init; }

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Object != null, "MultiAxisAccess.Object cannot be null");
        Debug.Assert(Dimensions.Length >= 2, "MultiAxisAccess must have at least 2 dimensions");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Object;
        foreach (var dim in Dimensions)
            yield return dim;
    }
}

/// <summary>
/// Function call (func(arg1, arg2, key=value))
/// </summary>
public record FunctionCall : Expression
{
    public Expression Function { get; init; } = null!;
    public ImmutableArray<Expression> Arguments { get; init; } = ImmutableArray<Expression>.Empty;
    public ImmutableArray<KeywordArgument> KeywordArguments { get; init; } = ImmutableArray<KeywordArgument>.Empty;

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Function != null, "FunctionCall.Function cannot be null");
        Debug.Assert(Arguments != null, "FunctionCall.Arguments cannot be null");
        Debug.Assert(KeywordArguments != null, "FunctionCall.KeywordArguments cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Function;
        foreach (var arg in Arguments)
            yield return arg;
        foreach (var kwArg in KeywordArguments)
            yield return kwArg.Value;
    }
}

public record KeywordArgument
{
    public string Name { get; init; } = "";

    /// <summary>
    /// True when the keyword name was written backtick-escaped (<c>f(`class`=7)</c>). A syntax
    /// fact read by the unparser and the structural comparer so formatting keeps the escape (#2157);
    /// binding still reads <see cref="Name"/>.
    /// </summary>
    public bool IsNameBacktickEscaped { get; init; }

    public Expression Value { get; init; } = null!;

    // Source location
    public int LineStart { get; init; }
    public int ColumnStart { get; init; }
    public int LineEnd { get; init; }
    public int ColumnEnd { get; init; }

    // Span covering the keyword name through the value (set by the parser).
    public TextSpan? Span { get; init; }
}

#endregion

#region Operators

/// <summary>
/// Unary operation (+x, -x, not x, ~x)
/// </summary>
public record UnaryOp : Expression
{
    public UnaryOperator Operator { get; init; }
    public Expression Operand { get; init; } = null!;

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Operand != null, "UnaryOp.Operand cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Operand;
    }
}

public enum UnaryOperator
{
    Plus,      // +x
    Minus,     // -x
    Not,       // not x
    BitwiseNot // ~x
}

/// <summary>
/// Postfix ? operator for early-return on Result/Optional (expr?)
/// </summary>
public record QuestionMarkExpression : Expression
{
    public Expression Operand { get; init; } = null!;

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Operand != null, "QuestionMarkExpression.Operand cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Operand;
    }
}

/// <summary>
/// Binary operation (a + b, a * b, a and b, etc.)
/// </summary>
public record BinaryOp : Expression
{
    public BinaryOperator Operator { get; init; }
    public Expression Left { get; init; } = null!;
    public Expression Right { get; init; } = null!;

    /// <summary>
    /// Line of the operator token (1-based). 0 means not set (backward compatibility).
    /// </summary>
    public int OperatorLine { get; init; }

    /// <summary>
    /// Column of the operator token (1-based). 0 means not set (backward compatibility).
    /// </summary>
    public int OperatorColumn { get; init; }

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Left != null, "BinaryOp.Left cannot be null");
        Debug.Assert(Right != null, "BinaryOp.Right cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Left;
        yield return Right;
    }
}

public enum BinaryOperator
{
    // Arithmetic
    Add,
    Subtract,
    Multiply,
    Divide,
    FloorDivide,
    Modulo,
    Power,
    MatMul,

    // Comparison
    Equal,
    NotEqual,
    LessThan,
    LessThanOrEqual,
    GreaterThan,
    GreaterThanOrEqual,

    // Logical
    And,
    Or,

    // Bitwise
    BitwiseAnd,
    BitwiseOr,
    BitwiseXor,
    LeftShift,
    RightShift,

    // Membership and Identity
    In,
    NotIn,
    Is,
    IsNot,

    // Null coalescing
    NullCoalesce,

    // Pipe forward
    PipeForward
}

/// <summary>
/// Comparison chain (a < b < c)
/// </summary>
public record ComparisonChain : Expression
{
    public ImmutableArray<Expression> Operands { get; init; } = ImmutableArray<Expression>.Empty;
    public ImmutableArray<ComparisonOperator> Operators { get; init; } = ImmutableArray<ComparisonOperator>.Empty;

    /// <summary>
    /// Positions of each operator token, parallel to Operators.
    /// Empty means not set (backward compatibility).
    /// </summary>
    public ImmutableArray<(int Line, int Column)> OperatorPositions { get; init; } = ImmutableArray<(int Line, int Column)>.Empty;

    /// <summary>
    /// The type spelling of the chain's first link when that link was written like a type test
    /// (P93 D4): for <c>c is Color.RED is d</c> or <c>c is Color.RED == d</c> the parser reads
    /// <c>is Color.RED</c> as a <see cref="TypeCheck"/> head with a dotted-name
    /// <see cref="TypeCheck.IdentityOperand"/>, then — because a comparison operator follows — builds
    /// the chain over <c>[c, Color.RED, d]</c> with <see cref="ComparisonOperator.Is"/> first and keeps
    /// the head's <see cref="TypeCheck.CheckType"/> here. Null for every other chain, including one
    /// headed by a type test with no dotted-name reading (that head stays a <see cref="TypeCheck"/>
    /// operand).
    /// <para>A syntax fact, spelled by the same tokens as <c>Operands[1]</c>: the unparser prints the
    /// operands alone. The type checker gives link 0 <c>CheckTypeCheck</c>'s rule when this is set: an
    /// enum member is an identity link; anything else (a nested or qualified type such as
    /// <c>Outer.Inner</c>) is SPY0349. Like every <see cref="TypeAnnotation"/> it is not a child node.</para>
    /// </summary>
    public TypeAnnotation? HeadCheckType { get; init; }

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Operands != null, "ComparisonChain.Operands cannot be null");
        Debug.Assert(Operators != null, "ComparisonChain.Operators cannot be null");
        Debug.Assert(Operands.Length >= 2, "ComparisonChain.Operands must have at least 2 elements");
        Debug.Assert(Operators.Length == Operands.Length - 1,
            "ComparisonChain.Operators.Length must equal Operands.Length - 1");
        Debug.Assert(OperatorPositions.IsEmpty || OperatorPositions.Length == Operators.Length,
            "ComparisonChain.OperatorPositions.Length must equal Operators.Length when non-empty");
        Debug.Assert(HeadCheckType == null || (Operators.Length > 0 && Operators[0] == ComparisonOperator.Is),
            "ComparisonChain.HeadCheckType is set only on a chain whose first operator is Is");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes() => Operands;
}

public enum ComparisonOperator
{
    Equal,
    NotEqual,
    LessThan,
    LessThanOrEqual,
    GreaterThan,
    GreaterThanOrEqual,
    In,
    NotIn,
    Is,
    IsNot
}

#endregion

#region Advanced Expressions

/// <summary>
/// Conditional/ternary expression (value if test else other)
/// </summary>
public record ConditionalExpression : Expression
{
    public Expression Test { get; init; } = null!;
    public Expression ThenValue { get; init; } = null!;
    public Expression ElseValue { get; init; } = null!;

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Test != null, "ConditionalExpression.Test cannot be null");
        Debug.Assert(ThenValue != null, "ConditionalExpression.ThenValue cannot be null");
        Debug.Assert(ElseValue != null, "ConditionalExpression.ElseValue cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Test;
        yield return ThenValue;
        yield return ElseValue;
    }
}

/// <summary>
/// Lambda expression: traditional (lambda x, y: x + y) or arrow ((x: int) -> x + 1)
/// </summary>
public record LambdaExpression : Expression
{
    public ImmutableArray<Parameter> Parameters { get; init; } = ImmutableArray<Parameter>.Empty;
    public Expression Body { get; init; } = null!;
    public TypeAnnotation? ReturnType { get; init; }
    public bool IsArrowSyntax { get; init; }

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Parameters != null, "LambdaExpression.Parameters cannot be null");
        Debug.Assert(Body != null, "LambdaExpression.Body cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        // Note: param.Type is a TypeAnnotation — a Node since #1235, but deliberately not exposed to traversal (see TypeAnnotation's doc)
        foreach (var param in Parameters)
        {
            if (param.DefaultValue != null)
                yield return param.DefaultValue;
        }
        yield return Body;
    }
}

/// <summary>
/// Call-site argument with ref/out/in modifier: swap(ref x, ref y), parse("42", out result)
/// When InlineName is set, represents an inline out declaration: parse("42", out value: int)
/// </summary>
public record ModifiedArgument : Expression
{
    public ParameterModifier Modifier { get; init; }
    public Expression Argument { get; init; } = null!;

    /// <summary>
    /// When set, this argument is an inline out variable declaration (e.g., out value: int).
    /// The Argument property is set to a synthetic Identifier with this name for downstream compatibility.
    /// </summary>
    public string? InlineName { get; init; }

    /// <summary>
    /// True when <see cref="InlineName"/> was spelled backtick-escaped (<c>out `int`: int</c>).
    /// Carried on the node rather than read back off <see cref="Argument"/> because
    /// <see cref="InlineName"/> is what every downstream binding site uses, and the flag has to
    /// travel with it (#1326).
    /// </summary>
    public bool IsNameBacktickEscaped { get; init; }

    /// <summary>
    /// The type annotation for an inline out declaration (e.g., int in out value: int).
    /// Non-null when InlineName is set, except for <c>out let value</c> (<see cref="Introducer"/>),
    /// whose type flows from the callee's parameter.
    /// </summary>
    public TypeAnnotation? InlineType { get; init; }

    /// <summary>
    /// The keyword of the inline declaration <c>out let x</c> / <c>out var x: T</c> (#1974, R-BM): with one the
    /// name is always a fresh binding, never a write-through to an existing one. Set only by the
    /// parser, which refuses a keyword after <c>ref</c> / <c>in</c>.
    /// </summary>
    public Introducer Introducer { get; init; }

    /// <summary>
    /// 1-based line of the <see cref="Introducer"/>'s token, or 0 without one. Position-only
    /// (like <see cref="Node.LineStart"/>, which is the modifier token's): the whitespace between
    /// <c>out</c>, the keyword and the name is arbitrary, so a consumer that highlights the keyword
    /// cannot derive it from the other positions.
    /// </summary>
    public int IntroducerLine { get; init; }

    /// <summary>1-based column of the <see cref="Introducer"/>'s token, or 0 without one.</summary>
    public int IntroducerColumn { get; init; }

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Argument != null, "ModifiedArgument.Argument cannot be null");
        Debug.Assert(Modifier != ParameterModifier.None, "ModifiedArgument.Modifier must not be None");

        if (InlineName != null)
        {
            Debug.Assert(Modifier == ParameterModifier.Out,
                "ModifiedArgument: inline declarations are only valid with Out modifier");
            Debug.Assert(InlineType != null || Introducer != Introducer.None,
                "ModifiedArgument: InlineType must be set when InlineName is set (except after a keyword, 'out let x')");
        }

        Debug.Assert(Introducer == Introducer.None || (Modifier == ParameterModifier.Out && InlineName != null),
            "ModifiedArgument: a keyword is only valid in the inline declaration 'out let x'");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Argument;
    }
}

/// <summary>
/// How a cast reports failure. This is the single discriminator the semantic and codegen
/// phases read; it is set at parse time from the operator (<c>as!</c>/<c>as?</c>).
/// </summary>
public enum CastFailureMode
{
    /// <summary>Cast throws <c>InvalidCastException</c> on failure (<c>value as! T</c>).</summary>
    Throw,

    /// <summary>Cast evaluates to <c>None</c>/<c>T?</c> on failure (<c>value as? T</c>).</summary>
    Null,
}

/// <summary>
/// Type coercion (<c>value as! T</c> or <c>value as? T</c>).
/// Throws <c>InvalidCastException</c> on failure when <see cref="Mode"/> is
/// <see cref="CastFailureMode.Throw"/>, or evaluates to <c>None</c>/<c>T?</c> when it is
/// <see cref="CastFailureMode.Null"/>. The <c>as!</c>/<c>as?</c> spellings graduated from the
/// experimental <c>failable_cast</c> feature (#1029, #1096) and are now unconditional.
/// </summary>
public record TypeCoercion : Expression
{
    public Expression Value { get; init; } = null!;
    public TypeAnnotation TargetType { get; init; } = null!;

    /// <summary>
    /// The failure mode this cast reports. Set at parse time from the <c>as!</c>/<c>as?</c> operator.
    /// </summary>
    public CastFailureMode Mode { get; init; } = CastFailureMode.Throw;

    /// <summary>Line of the cast operator keyword (<c>as!</c>/<c>as?</c>). Used by LSP token coloring.</summary>
    public int OperatorLine { get; init; }

    /// <summary>Column of the cast operator keyword (<c>as!</c>/<c>as?</c>). Used by LSP token coloring.</summary>
    public int OperatorColumn { get; init; }

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Value != null, "TypeCoercion.Value cannot be null");
        Debug.Assert(TargetType != null, "TypeCoercion.TargetType cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        // Note: TargetType is a TypeAnnotation — a Node since #1235, but deliberately not exposed to traversal (see TypeAnnotation's doc)
        yield return Value;
    }
}

/// <summary>
/// Type check (value is Type)
/// </summary>
public record TypeCheck : Expression
{
    public Expression Value { get; init; } = null!;
    public TypeAnnotation CheckType { get; init; } = null!;

    /// <summary>
    /// The expression reading of <see cref="CheckType"/>, when it has one (#2669): for a plain dotted
    /// name with no type arguments and no suffix (<c>x is Color.RED</c>, <c>x is mod.Color.RED</c>)
    /// the parser also builds the member-access chain the same tokens spell, because "an uppercase
    /// name after <c>is</c>" cannot tell an enum member from a nested or qualified type. Null for
    /// every other spelling. A head with this reading that a comparison operator follows
    /// (<c>x is Color.RED == y</c>) does not survive as a <see cref="TypeCheck"/>: the parser makes
    /// it the chain's first <c>is</c> link and keeps <see cref="CheckType"/> as
    /// <see cref="ComparisonChain.HeadCheckType"/> (P93 D4).
    /// <para>A syntax fact, derived from the same tokens as <see cref="CheckType"/>: the unparser and
    /// the structural comparer read <see cref="CheckType"/> alone. It is deliberately NOT a child node
    /// (<see cref="GetChildNodes"/>): the type checker decides which reading holds, checks this
    /// expression only when the name is an enum member, and refuses the node (SPY0349) otherwise — a
    /// generic walker must never meet an expression nothing type-checked.</para>
    /// </summary>
    public Expression? IdentityOperand { get; init; }

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Value != null, "TypeCheck.Value cannot be null");
        Debug.Assert(CheckType != null, "TypeCheck.CheckType cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        // Note: CheckType is a TypeAnnotation — a Node since #1235, but deliberately not exposed to traversal (see TypeAnnotation's doc)
        yield return Value;
    }
}

/// <summary>
/// Parenthesized expression ((expression))
/// </summary>
public record Parenthesized : Expression
{
    public Expression Expression { get; init; } = null!;

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Expression != null, "Parenthesized.Expression cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Expression;
    }
}

/// <summary>
/// Super expression (super())
/// Provides access to the parent class. Can only be used in specific contexts:
/// - __init__ methods to call super().__init__(...)
/// - Dunder methods to call super().__any_dunder__(...)
/// - @override methods to call super().method(...)
/// </summary>
public record SuperExpression : Expression;

/// <summary>
/// Walrus/assignment expression (name := value)
/// Assigns value to name and returns the value.
/// With an <see cref="Introducer"/>, <c>(let name := value)</c>, it always introduces the name.
/// </summary>
public record WalrusExpression : Expression
{
    public string Target { get; init; } = "";

    /// <summary>
    /// True when the target was spelled backtick-escaped (<c>`len` := 5</c>). The lexer strips the
    /// backticks, so the spelling alone cannot tell the two forms apart, and every seam that decides
    /// whether this binding is the builtin's or the user's own needs the flag (#1326).
    /// </summary>
    public bool IsNameBacktickEscaped { get; init; }

    public Expression Value { get; init; } = null!;

    /// <summary>
    /// The keyword that introduces <see cref="Target"/>. Set only by the parser, and only where the walrus stands in its
    /// own parentheses. <see cref="Node.LineStart"/> / <see cref="Node.ColumnStart"/> are the name's with or without one.
    /// </summary>
    public Introducer Introducer { get; init; }

    /// <summary>1-based line of the <see cref="Introducer"/>'s token, or 0 without one.</summary>
    public int IntroducerLine { get; init; }

    /// <summary>1-based column of the <see cref="Introducer"/>'s token, or 0 without one.</summary>
    public int IntroducerColumn { get; init; }

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(!string.IsNullOrEmpty(Target), "WalrusExpression.Target cannot be null or empty");
        Debug.Assert(Value != null, "WalrusExpression.Value cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Value;
    }
}

/// <summary>
/// Try expression (try expr or try[ExceptionType] expr or try[A | B | C] expr)
/// Wraps an expression in Result[T, E] where E is the (common) exception type.
/// If the expression raises an exception matching one of the listed types, the
/// result holds its Err case; other exceptions propagate normally.
/// An empty <see cref="ExceptionTypes"/> array represents the untyped form `try expr`,
/// a single element represents `try[E] expr`, and multiple elements represent
/// `try[A | B | C] expr` union exception types.
/// </summary>
public record TryExpression : Expression
{
    public Expression Operand { get; init; } = null!;
    public ImmutableArray<TypeAnnotation> ExceptionTypes { get; init; } = ImmutableArray<TypeAnnotation>.Empty;

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Operand != null, "TryExpression.Operand cannot be null");
        Debug.Assert(!ExceptionTypes.IsDefault, "TryExpression.ExceptionTypes must be initialized (use ImmutableArray.Empty for none)");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        // Note: ExceptionTypes are TypeAnnotations — Nodes since #1235, but deliberately not exposed to traversal (see TypeAnnotation's doc)
        yield return Operand;
    }
}

/// <summary>
/// Maybe expression (maybe expr)
/// Wraps a nullable expression in Optional[T].
/// If the expression is None, the result holds the empty Optional case.
/// </summary>
public record MaybeExpression : Expression
{
    public Expression Operand { get; init; } = null!;

    /// <inheritdoc/>
    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Operand != null, "MaybeExpression.Operand cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Operand;
    }
}

#endregion

#region Unpacking

/// <summary>
/// Star expression (*rest) used in unpacking targets: first, *rest = items
/// </summary>
public record StarExpression : Expression
{
    public Expression Operand { get; init; } = null!;

    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Operand != null, "StarExpression.Operand cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Operand;
    }
}

#endregion

#region Spread

/// <summary>
/// Spread element (*expr) used in collection literals: [*a, 1, *b], {*a, *b}
/// </summary>
public record SpreadElement : Expression
{
    public Expression Value { get; init; } = null!;

    public override void ValidateInvariants()
    {
        base.ValidateInvariants();
        Debug.Assert(Value != null, "SpreadElement.Value cannot be null");
    }

    /// <inheritdoc/>
    public override IEnumerable<Node> GetChildNodes()
    {
        yield return Value;
    }
}

#endregion
