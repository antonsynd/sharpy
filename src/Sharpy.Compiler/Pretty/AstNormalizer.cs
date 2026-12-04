using System.Collections.Immutable;
using Sharpy.Compiler.Parser.Ast;

namespace Sharpy.Compiler.Pretty;

public sealed class AstNormalizer : AstVisitor<Node>
{
    public static readonly AstNormalizer Instance = new();

    /// <summary>
    /// Prefix of the exception <see cref="DefaultVisit"/> throws for a node type with no arm here.
    /// Before it existed, the generic visitor's default returned <c>default!</c> — a silent
    /// <see langword="null"/> in place of the node — so a missing arm surfaced far away (an NRE in
    /// the unparser, or two nulls comparing equal in a round-trip property). The arm-coverage guard
    /// (UnparserExhaustivenessTests.AllConcreteNodeTypesHaveAstNormalizerArms) matches this
    /// prefix; reference it, never restate it.
    /// </summary>
    public const string NoArmSentinel = "AstNormalizer: no arm for node type";

    /// <summary>
    /// Every concrete node type has its own arm; reaching the default is a missing arm, and it is
    /// reported loudly instead of returning <see langword="null"/>.
    /// </summary>
    public override Node DefaultVisit(Node node) =>
        throw new InvalidOperationException($"{NoArmSentinel} {node?.GetType().Name ?? "<null>"}");

    public Module NormalizeModule(Module module) =>
        (Module)Visit(module);

    private static T Zero<T>(T node) where T : Node
    {
        Node zeroed = node with
        {
            LineStart = 0,
            ColumnStart = 0,
            LineEnd = 0,
            ColumnEnd = 0,
            Span = null,
            LeadingTrivia = null,
            TrailingTrivia = null
        };
        // A statement's header end is a position too (P22b Decision 5).
        if (zeroed is Statement statement)
            zeroed = statement with { HeaderLineEnd = 0, HeaderEndOffset = 0 };
        return (T)zeroed;
    }

    public override Node VisitModule(Module node) =>
        Zero(node) with { Body = VisitStatements(node.Body) };

    #region Expressions - Literals

    public override Node VisitIntegerLiteral(IntegerLiteral node) => Zero(node);
    public override Node VisitFloatLiteral(FloatLiteral node) => Zero(node);
    public override Node VisitStringLiteral(StringLiteral node) => Zero(node);
    public override Node VisitBytesLiteral(BytesLiteralExpression node) => Zero(node);

    public override Node VisitFStringLiteral(FStringLiteral node)
    {
        var parts = node.Parts.Select(p => p.Expression != null
            ? p with { Expression = (Expression)Visit(p.Expression) }
            : p).ToImmutableArray();
        return Zero(node) with { Parts = parts };
    }

    public override Node VisitTStringLiteral(TStringLiteral node)
    {
        var parts = node.Parts.Select(p => p.Expression != null
            ? p with { Expression = (Expression)Visit(p.Expression) }
            : p).ToImmutableArray();
        return Zero(node) with { Parts = parts };
    }

    public override Node VisitBooleanLiteral(BooleanLiteral node) => Zero(node);
    public override Node VisitNoneLiteral(NoneLiteral node) => Zero(node);
    public override Node VisitEllipsisLiteral(EllipsisLiteral node) => Zero(node);

    #endregion

    #region Expressions - Collections

    public override Node VisitListLiteral(ListLiteral node) =>
        Zero(node) with { Elements = VisitExpressions(node.Elements) };

    public override Node VisitDictLiteral(DictLiteral node) =>
        Zero(node) with
        {
            Entries = node.Entries.Select(e => new DictEntry
            {
                Key = e.Key != null ? (Expression)Visit(e.Key) : null,
                Value = (Expression)Visit(e.Value)
            }).ToImmutableArray()
        };

    public override Node VisitSetLiteral(SetLiteral node) =>
        Zero(node) with { Elements = VisitExpressions(node.Elements) };

    public override Node VisitTupleLiteral(TupleLiteral node) =>
        Zero(node) with { Elements = VisitExpressions(node.Elements) };

    #endregion

    #region Expressions - Comprehensions

    public override Node VisitGeneratorExpression(GeneratorExpression node) =>
        Zero(node) with { Element = (Expression)Visit(node.Element), Clauses = VisitClauses(node.Clauses) };

    public override Node VisitListComprehension(ListComprehension node) =>
        Zero(node) with { Element = (Expression)Visit(node.Element), Clauses = VisitClauses(node.Clauses) };

    public override Node VisitSetComprehension(SetComprehension node) =>
        Zero(node) with { Element = (Expression)Visit(node.Element), Clauses = VisitClauses(node.Clauses) };

    public override Node VisitDictComprehension(DictComprehension node) =>
        Zero(node) with { Key = (Expression)Visit(node.Key), Value = (Expression)Visit(node.Value), Clauses = VisitClauses(node.Clauses) };

    public override Node VisitDictSpreadComprehension(DictSpreadComprehension node) =>
        Zero(node) with { Spread = (Expression)Visit(node.Spread), Clauses = VisitClauses(node.Clauses) };

    public override Node VisitForClause(ForClause node) =>
        Zero(node) with { Target = (Expression)Visit(node.Target), Iterator = (Expression)Visit(node.Iterator) };

    public override Node VisitIfClause(IfClause node) =>
        Zero(node) with { Condition = (Expression)Visit(node.Condition) };

    #endregion

    #region Expressions - Primaries

    public override Node VisitIdentifier(Identifier node) => Zero(node);

    // The member-name position is source geometry like any other (#1503), so it is zeroed too:
    // `obj.field` and `obj . field` must normalize to the same node, or equivalence comparisons
    // would report a difference that is only whitespace.
    public override Node VisitMemberAccess(MemberAccess node) =>
        Zero(node) with
        {
            Object = (Expression)Visit(node.Object),
            MemberNameLineStart = 0,
            MemberNameColumnStart = 0,
            MemberNameColumnEnd = 0
        };

    public override Node VisitIndexAccess(IndexAccess node) =>
        Zero(node) with { Object = (Expression)Visit(node.Object), Index = (Expression)Visit(node.Index) };

    public override Node VisitMultiAxisAccess(MultiAxisAccess node) =>
        Zero(node) with
        {
            Object = (Expression)Visit(node.Object),
            Dimensions = node.Dimensions.Select(d => (SubscriptDimension)Visit(d)).ToImmutableArray()
        };

    public override Node VisitSubscriptDimension(SubscriptDimension node) =>
        Zero(node) with
        {
            Index = node.Index != null ? (Expression)Visit(node.Index) : null,
            Start = node.Start != null ? (Expression)Visit(node.Start) : null,
            Stop = node.Stop != null ? (Expression)Visit(node.Stop) : null,
            Step = node.Step != null ? (Expression)Visit(node.Step) : null
        };

    public override Node VisitSliceAccess(SliceAccess node) =>
        Zero(node) with
        {
            Object = (Expression)Visit(node.Object),
            Start = node.Start != null ? (Expression)Visit(node.Start) : null,
            Stop = node.Stop != null ? (Expression)Visit(node.Stop) : null,
            Step = node.Step != null ? (Expression)Visit(node.Step) : null
        };

    public override Node VisitFunctionCall(FunctionCall node) =>
        Zero(node) with
        {
            Function = (Expression)Visit(node.Function),
            Arguments = VisitExpressions(node.Arguments),
            KeywordArguments = NormalizeKeywordArgs(node.KeywordArguments)
        };

    #endregion

    #region Expressions - Operators

    public override Node VisitUnaryOp(UnaryOp node) =>
        Zero(node) with { Operand = (Expression)Visit(node.Operand) };

    public override Node VisitBinaryOp(BinaryOp node) =>
        Zero(node) with { Left = (Expression)Visit(node.Left), Right = (Expression)Visit(node.Right), OperatorLine = 0, OperatorColumn = 0 };

    public override Node VisitComparisonChain(ComparisonChain node) =>
        Zero(node) with
        {
            Operands = VisitExpressions(node.Operands),
            OperatorPositions = node.OperatorPositions.Select(_ => (0, 0)).ToImmutableArray(),
            HeadCheckType = NormalizeType(node.HeadCheckType)
        };

    #endregion

    #region Expressions - Advanced

    public override Node VisitConditionalExpression(ConditionalExpression node) =>
        Zero(node) with { Test = (Expression)Visit(node.Test), ThenValue = (Expression)Visit(node.ThenValue), ElseValue = (Expression)Visit(node.ElseValue) };

    public override Node VisitLambdaExpression(LambdaExpression node) =>
        Zero(node) with
        {
            Parameters = NormalizeParameters(node.Parameters),
            Body = (Expression)Visit(node.Body),
            ReturnType = NormalizeType(node.ReturnType)
        };

    public override Node VisitTypeCoercion(TypeCoercion node) =>
        Zero(node) with { Value = (Expression)Visit(node.Value), TargetType = NormalizeType(node.TargetType)! };

    public override Node VisitTypeCheck(TypeCheck node) =>
        Zero(node) with { Value = (Expression)Visit(node.Value), CheckType = NormalizeType(node.CheckType)! };

    public override Node VisitParenthesized(Parenthesized node) =>
        Visit(node.Expression);

    public override Node VisitSuperExpression(SuperExpression node) => Zero(node);

    public override Node VisitWalrusExpression(WalrusExpression node) =>
        Zero(node) with { Value = (Expression)Visit(node.Value) };

    public override Node VisitTryExpression(TryExpression node) =>
        Zero(node) with { Operand = (Expression)Visit(node.Operand), ExceptionTypes = NormalizeTypes(node.ExceptionTypes) };

    public override Node VisitMaybeExpression(MaybeExpression node) =>
        Zero(node) with { Operand = (Expression)Visit(node.Operand) };

    public override Node VisitQuestionMarkExpression(QuestionMarkExpression node) =>
        Zero(node) with { Operand = (Expression)Visit(node.Operand) };

    public override Node VisitStarExpression(StarExpression node) =>
        Zero(node) with { Operand = (Expression)Visit(node.Operand) };

    public override Node VisitSpreadElement(SpreadElement node) =>
        Zero(node) with { Value = (Expression)Visit(node.Value) };

    public override Node VisitModifiedArgument(ModifiedArgument node) =>
        Zero(node) with { Argument = (Expression)Visit(node.Argument), InlineType = NormalizeType(node.InlineType) };

    public override Node VisitAwaitExpression(AwaitExpression node) =>
        Zero(node) with { Operand = (Expression)Visit(node.Operand) };

    public override Node VisitMatchExpression(MatchExpression node) =>
        Zero(node) with
        {
            Scrutinee = (Expression)Visit(node.Scrutinee),
            Arms = node.Arms.Select(a => new MatchArm
            {
                Pattern = (Pattern)Visit(a.Pattern),
                Guard = a.Guard != null ? (Expression)Visit(a.Guard) : null,
                Result = (Expression)Visit(a.Result),
                IsRaise = a.IsRaise
            }).ToImmutableArray()
        };

    #endregion

    #region Statements - Simple

    public override Node VisitDecoratedStatement(DecoratedStatement node) =>
        Zero(node) with
        {
            Decorators = NormalizeDecorators(node.Decorators),
            Statement = (Statement)Visit(node.Statement)
        };

    public override Node VisitExpressionStatement(ExpressionStatement node) =>
        Zero(node) with { Expression = (Expression)Visit(node.Expression) };

    public override Node VisitAssignment(Assignment node) =>
        Zero(node) with { Target = (Expression)Visit(node.Target), Value = (Expression)Visit(node.Value) };

    public override Node VisitVariableDeclaration(VariableDeclaration node) =>
        Zero(node) with
        {
            Type = NormalizeType(node.Type),
            InitialValue = node.InitialValue != null ? (Expression)Visit(node.InitialValue) : null,
            Decorators = NormalizeDecorators(node.Decorators),
            NameLineStart = 0,
            NameColumnStart = 0,
            NameColumnEnd = 0
        };

    public override Node VisitAssertStatement(AssertStatement node) =>
        Zero(node) with { Test = (Expression)Visit(node.Test), Message = node.Message != null ? (Expression)Visit(node.Message) : null };

    public override Node VisitPassStatement(PassStatement node) => Zero(node);
    public override Node VisitGlobalStatement(GlobalStatement node) =>
        Zero(node) with { Names = NormalizeDeclaredNames(node.Names) };
    public override Node VisitNonlocalStatement(NonlocalStatement node) =>
        Zero(node) with { Names = NormalizeDeclaredNames(node.Names) };
    public override Node VisitBreakStatement(BreakStatement node) => Zero(node);
    public override Node VisitContinueStatement(ContinueStatement node) => Zero(node);

    public override Node VisitReturnStatement(ReturnStatement node) =>
        Zero(node) with { Value = node.Value != null ? (Expression)Visit(node.Value) : null };

    public override Node VisitYieldStatement(YieldStatement node) =>
        Zero(node) with { Value = (Expression)Visit(node.Value) };

    public override Node VisitRaiseStatement(RaiseStatement node) =>
        Zero(node) with
        {
            Exception = node.Exception != null ? (Expression)Visit(node.Exception) : null,
            Cause = node.Cause != null ? (Expression)Visit(node.Cause) : null
        };

    #endregion

    #region Statements - Compound

    public override Node VisitIfStatement(IfStatement node) =>
        Zero(node) with
        {
            ElseHeaderLine = 0,
            Test = (Expression)Visit(node.Test),
            ThenBody = VisitStatements(node.ThenBody),
            ElifClauses = node.ElifClauses.Select(e => new ElifClause
            {
                Test = (Expression)Visit(e.Test),
                Body = VisitStatements(e.Body)
            }).ToImmutableArray(),
            ElseBody = VisitStatements(node.ElseBody)
        };

    public override Node VisitWhileStatement(WhileStatement node) =>
        Zero(node) with { ElseHeaderLine = 0, Test = (Expression)Visit(node.Test), Body = VisitStatements(node.Body), ElseBody = VisitStatements(node.ElseBody) };

    public override Node VisitForStatement(ForStatement node) =>
        Zero(node) with
        {
            ElseHeaderLine = 0,
            Target = (Expression)Visit(node.Target),
            Iterator = (Expression)Visit(node.Iterator),
            Body = VisitStatements(node.Body),
            ElseBody = VisitStatements(node.ElseBody)
        };

    public override Node VisitTryStatement(TryStatement node) =>
        Zero(node) with
        {
            ElseHeaderLine = 0,
            FinallyHeaderLine = 0,
            Body = VisitStatements(node.Body),
            Handlers = node.Handlers.Select(h => new ExceptHandler
            {
                ExceptionType = NormalizeType(h.ExceptionType),
                Name = h.Name,
                IsNameBacktickEscaped = h.IsNameBacktickEscaped,
                IsExceptStar = h.IsExceptStar,
                Filter = h.Filter != null ? (Expression)Visit(h.Filter) : null,
                Body = VisitStatements(h.Body)
            }).ToImmutableArray(),
            ElseBody = VisitStatements(node.ElseBody),
            FinallyBody = VisitStatements(node.FinallyBody)
        };

    public override Node VisitWithStatement(WithStatement node) =>
        Zero(node) with
        {
            Items = node.Items.Select(item => new WithItem
            {
                ContextExpression = (Expression)Visit(item.ContextExpression),
                Target = item.Target != null ? (Expression)Visit(item.Target) : null
            }).ToImmutableArray(),
            Body = VisitStatements(node.Body)
        };

    public override Node VisitDeferStatement(DeferStatement node) =>
        Zero(node) with { Body = VisitStatements(node.Body) };

    #endregion

    #region Statements - Definitions

    public override Node VisitFunctionDef(FunctionDef node) =>
        Zero(node) with
        {
            NameLineStart = 0,
            NameColumnStart = 0,
            NameColumnEnd = 0,
            TypeParameters = NormalizeTypeParameters(node.TypeParameters),
            Parameters = NormalizeParameters(node.Parameters),
            ReturnType = NormalizeType(node.ReturnType),
            Body = VisitStatements(node.Body),
            Decorators = NormalizeDecorators(node.Decorators)
        };

    public override Node VisitClassDef(ClassDef node) =>
        Zero(node) with
        {
            NameLineStart = 0,
            NameColumnStart = 0,
            NameColumnEnd = 0,
            TypeParameters = NormalizeTypeParameters(node.TypeParameters),
            BaseClasses = NormalizeTypes(node.BaseClasses),
            Body = VisitStatements(node.Body),
            Decorators = NormalizeDecorators(node.Decorators)
        };

    public override Node VisitStructDef(StructDef node) =>
        Zero(node) with
        {
            NameLineStart = 0,
            NameColumnStart = 0,
            NameColumnEnd = 0,
            TypeParameters = NormalizeTypeParameters(node.TypeParameters),
            BaseClasses = NormalizeTypes(node.BaseClasses),
            Body = VisitStatements(node.Body),
            Decorators = NormalizeDecorators(node.Decorators)
        };

    public override Node VisitInterfaceDef(InterfaceDef node) =>
        Zero(node) with
        {
            NameLineStart = 0,
            NameColumnStart = 0,
            NameColumnEnd = 0,
            TypeParameters = NormalizeTypeParameters(node.TypeParameters),
            BaseInterfaces = NormalizeTypes(node.BaseInterfaces),
            Body = VisitStatements(node.Body),
            Decorators = NormalizeDecorators(node.Decorators)
        };

    public override Node VisitEnumDef(EnumDef node) =>
        Zero(node) with
        {
            NameLineStart = 0,
            NameColumnStart = 0,
            NameColumnEnd = 0,
            Decorators = NormalizeDecorators(node.Decorators),
            Members = node.Members.Select(m => new EnumMember
            {
                Name = m.Name,
                IsNameBacktickEscaped = m.IsNameBacktickEscaped,
                Value = m.Value != null ? (Expression)Visit(m.Value) : null
            }).ToImmutableArray()
        };

    public override Node VisitTypeAlias(TypeAlias node) =>
        Zero(node) with
        {
            NameLineStart = 0,
            NameColumnStart = 0,
            NameColumnEnd = 0,
            TypeParameters = NormalizeTypeParameters(node.TypeParameters),
            Type = NormalizeType(node.Type),
            FunctionType = node.FunctionType != null ? NormalizeFuncType(node.FunctionType) : null
        };

    public override Node VisitPropertyDef(PropertyDef node) =>
        Zero(node) with
        {
            NameLineStart = 0,
            NameColumnStart = 0,
            NameColumnEnd = 0,
            Type = NormalizeType(node.Type),
            ReturnType = NormalizeType(node.ReturnType),
            DefaultValue = node.DefaultValue != null ? (Expression)Visit(node.DefaultValue) : null,
            Parameters = NormalizeParameters(node.Parameters),
            Body = VisitStatements(node.Body),
            Observers = NormalizeObservers(node.Observers),
            Decorators = NormalizeDecorators(node.Decorators)
        };

    private ImmutableArray<PropertyObserver> NormalizeObservers(ImmutableArray<PropertyObserver> observers) =>
        observers.Select(o => o with
        {
            LineStart = 0,
            ColumnStart = 0,
            LineEnd = 0,
            ColumnEnd = 0,
            ParamNameLine = 0,
            ParamNameColumn = 0,
            HeaderLineEnd = 0,
            HeaderEndOffset = 0,
            Span = null,
            Body = VisitStatements(o.Body)
        }).ToImmutableArray();

    #endregion

    #region Statements - Imports

    public override Node VisitImportStatement(ImportStatement node) =>
        Zero(node) with { Names = NormalizeImportAliases(node.Names) };

    public override Node VisitFromImportStatement(FromImportStatement node) =>
        Zero(node) with { Names = NormalizeImportAliases(node.Names) };

    #endregion

    #region Statements - Future

    public override Node VisitMatchStatement(MatchStatement node) =>
        Zero(node) with
        {
            Scrutinee = (Expression)Visit(node.Scrutinee),
            Cases = node.Cases.Select(c =>
            {
                var pattern = c.Pattern;
                var guard = c.Guard;
                if (pattern is GuardPattern gp && guard == null)
                {
                    pattern = gp.Inner;
                    guard = gp.Guard;
                }
                return new MatchCase
                {
                    Pattern = (Pattern)Visit(pattern),
                    Guard = guard != null ? (Expression)Visit(guard) : null,
                    Body = VisitStatements(c.Body)
                };
            }).ToImmutableArray()
        };

    public override Node VisitUnionDef(UnionDef node) =>
        Zero(node) with
        {
            NameLineStart = 0,
            NameColumnStart = 0,
            NameColumnEnd = 0,
            TypeParameters = NormalizeTypeParameters(node.TypeParameters),
            Decorators = NormalizeDecorators(node.Decorators),
            // Rebuilt field by field (positions zeroed); the escape flags are structural syntax
            // facts, like Identifier.IsNameBacktickEscaped, and ride along (#2157).
            Cases = node.Cases.Select(c => new UnionCaseDef
            {
                Name = c.Name,
                IsNameBacktickEscaped = c.IsNameBacktickEscaped,
                Fields = c.Fields.Select(f => new UnionCaseField
                {
                    Name = f.Name,
                    IsNameBacktickEscaped = f.IsNameBacktickEscaped,
                    Type = NormalizeType(f.Type)!
                }).ToImmutableArray()
            }).ToImmutableArray(),
            // The union's methods are statements like any class body's.
            Body = VisitStatements(node.Body)
        };

    public override Node VisitDelegateDef(DelegateDef node) =>
        Zero(node) with
        {
            NameLineStart = 0,
            NameColumnStart = 0,
            NameColumnEnd = 0,
            TypeParameters = NormalizeTypeParameters(node.TypeParameters),
            Parameters = NormalizeParameters(node.Parameters),
            ReturnType = NormalizeType(node.ReturnType)
        };

    public override Node VisitEventDef(EventDef node) =>
        Zero(node) with
        {
            NameLineStart = 0,
            NameColumnStart = 0,
            NameColumnEnd = 0,
            Type = NormalizeType(node.Type),
            Parameters = NormalizeParameters(node.Parameters),
            Body = VisitStatements(node.Body),
            Decorators = NormalizeDecorators(node.Decorators)
        };

    #endregion

    #region Patterns

    public override Node VisitWildcardPattern(WildcardPattern node) => Zero(node);

    public override Node VisitBindingPattern(BindingPattern node) =>
        Zero(node) with { Name = (Identifier)Visit(node.Name), Type = NormalizeType(node.Type) };

    public override Node VisitLiteralPattern(LiteralPattern node) =>
        Zero(node) with { Literal = (Expression)Visit(node.Literal) };

    public override Node VisitTypePattern(TypePattern node) =>
        Zero(node) with { Type = NormalizeType(node.Type)! };

    public override Node VisitTuplePattern(TuplePattern node) =>
        Zero(node) with { Elements = VisitPatterns(node.Elements) };

    public override Node VisitListPattern(ListPattern node) =>
        Zero(node) with { Elements = VisitPatterns(node.Elements) };

    public override Node VisitStarPattern(StarPattern node) =>
        Zero(node) with { Capture = node.Capture != null ? (Pattern)Visit(node.Capture) : null };

    public override Node VisitOrPattern(OrPattern node) =>
        Zero(node) with { Alternatives = VisitPatterns(node.Alternatives) };

    public override Node VisitAndPattern(AndPattern node) =>
        Zero(node) with { Left = (Pattern)Visit(node.Left), Right = (Pattern)Visit(node.Right) };

    public override Node VisitGuardPattern(GuardPattern node) =>
        Zero(node) with { Inner = (Pattern)Visit(node.Inner), Guard = (Expression)Visit(node.Guard) };

    public override Node VisitAsPattern(AsPattern node) =>
        Zero(node) with { Inner = (Pattern)Visit(node.Inner), Name = (Identifier)Visit(node.Name) };

    public override Node VisitMemberAccessPattern(MemberAccessPattern node) => Zero(node);

    public override Node VisitRelationalPattern(RelationalPattern node) =>
        Zero(node) with { Value = (Expression)Visit(node.Value) };

    public override Node VisitPropertyPatternField(PropertyPatternField node) =>
        Zero(node) with { Pattern = (Pattern)Visit(node.Pattern) };

    public override Node VisitPropertyPattern(PropertyPattern node) =>
        Zero(node) with { Type = NormalizeType(node.Type), Fields = node.Fields.Select(f => (PropertyPatternField)Visit(f)).ToImmutableArray() };

    public override Node VisitPositionalPattern(PositionalPattern node) =>
        Zero(node) with { Type = NormalizeType(node.Type), Elements = VisitPatterns(node.Elements) };

    #endregion

    #region Helpers

    private ImmutableArray<Statement> VisitStatements(ImmutableArray<Statement> stmts) =>
        stmts.Select(s => (Statement)Visit(s)).ToImmutableArray();

    private ImmutableArray<Expression> VisitExpressions(ImmutableArray<Expression> exprs) =>
        exprs.Select(e => (Expression)Visit(e)).ToImmutableArray();

    private ImmutableArray<Pattern> VisitPatterns(ImmutableArray<Pattern> patterns) =>
        patterns.Select(p => (Pattern)Visit(p)).ToImmutableArray();

    private ImmutableArray<ComprehensionClause> VisitClauses(ImmutableArray<ComprehensionClause> clauses) =>
        clauses.Select(c => (ComprehensionClause)Visit(c)).ToImmutableArray();

    public override Node VisitTypeAnnotation(TypeAnnotation node) => NormalizeType(node)!;

    private static TypeAnnotation? NormalizeType(TypeAnnotation? type)
    {
        if (type == null)
            return null;
        return type with
        {
            LineStart = 0,
            ColumnStart = 0,
            LineEnd = 0,
            ColumnEnd = 0,
            Span = null,
            TypeArguments = type.TypeArguments.Select(t => NormalizeType(t)!).ToImmutableArray(),
            ErrorType = NormalizeType(type.ErrorType)
        };
    }

    private static ImmutableArray<TypeAnnotation> NormalizeTypes(ImmutableArray<TypeAnnotation> types) =>
        types.Select(t => NormalizeType(t)!).ToImmutableArray();

    private static FunctionType NormalizeFuncType(FunctionType ft) =>
        ft with
        {
            LineStart = 0,
            ColumnStart = 0,
            LineEnd = 0,
            ColumnEnd = 0,
            Span = null,
            ParameterTypes = ft.ParameterTypes.Select(t => NormalizeType(t)!).ToImmutableArray(),
            ReturnType = NormalizeType(ft.ReturnType)!
        };

    private ImmutableArray<Parameter> NormalizeParameters(ImmutableArray<Parameter> parameters) =>
        parameters.Select(p => p with
        {
            LineStart = 0,
            ColumnStart = 0,
            LineEnd = 0,
            ColumnEnd = 0,
            Span = null,
            Type = NormalizeType(p.Type),
            DefaultValue = p.DefaultValue != null ? (Expression)Visit(p.DefaultValue) : null
        }).ToImmutableArray();

    private static ImmutableArray<TypeParameterDef> NormalizeTypeParameters(ImmutableArray<TypeParameterDef> tps) =>
        tps.Select(tp => tp with
        {
            LineStart = 0,
            ColumnStart = 0,
            LineEnd = 0,
            ColumnEnd = 0,
            Span = null,
            DefaultType = NormalizeType(tp.DefaultType),
            Constraints = tp.Constraints.Select(NormalizeConstraint).ToImmutableArray()
        }).ToImmutableArray();

    private static ConstraintClause NormalizeConstraint(ConstraintClause c) =>
        c is TypeConstraint tc ? tc with { Type = NormalizeType(tc.Type)! } : c;

    private ImmutableArray<Decorator> NormalizeDecorators(ImmutableArray<Decorator> decorators) =>
        decorators.Select(d => d with
        {
            LineStart = 0,
            ColumnStart = 0,
            LineEnd = 0,
            ColumnEnd = 0,
            Span = null,
            Arguments = VisitExpressions(d.Arguments),
            KeywordArguments = NormalizeKeywordArgs(d.KeywordArguments)
        }).ToImmutableArray();

    private ImmutableArray<KeywordArgument> NormalizeKeywordArgs(ImmutableArray<KeywordArgument> kwargs) =>
        kwargs.Select(k => k with
        {
            LineStart = 0,
            ColumnStart = 0,
            LineEnd = 0,
            ColumnEnd = 0,
            Value = (Expression)Visit(k.Value)
        }).ToImmutableArray();

    private static ImmutableArray<ImportAlias> NormalizeImportAliases(ImmutableArray<ImportAlias> aliases) =>
        aliases.Select(a => a with { LineStart = 0, ColumnStart = 0, LineEnd = 0, ColumnEnd = 0, Span = null }).ToImmutableArray();

    private static ImmutableArray<DeclaredName> NormalizeDeclaredNames(ImmutableArray<DeclaredName> names) =>
        names.Select(n => n with { LineStart = 0, ColumnStart = 0, LineEnd = 0, ColumnEnd = 0, Span = null }).ToImmutableArray();

    #endregion
}
