using System.Collections.Immutable;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Pretty;
using Xunit;

namespace Sharpy.Compiler.Tests.Properties.Unparser;

[Trait("Category", "Property")]
public class StructuralEqualityComparerTests
{
    private static readonly StructuralEqualityComparer Comparer = StructuralEqualityComparer.Instance;

    [Fact]
    public void SameNode_ReturnsTrue()
    {
        var node = new IntegerLiteral { Value = "42" };
        Assert.True(Comparer.Equals(node, node));
    }

    [Fact]
    public void EqualNodes_DifferentPositions_ReturnsTrue()
    {
        var a = new IntegerLiteral { Value = "42", LineStart = 1, ColumnStart = 5 };
        var b = new IntegerLiteral { Value = "42", LineStart = 3, ColumnStart = 10 };
        Assert.True(Comparer.Equals(a, b));
    }

    [Fact]
    public void DifferentValues_ReturnsFalse()
    {
        var a = new IntegerLiteral { Value = "42" };
        var b = new IntegerLiteral { Value = "43" };
        Assert.False(Comparer.Equals(a, b));
    }

    [Fact]
    public void DifferentNodeTypes_ReturnsFalse()
    {
        var a = new IntegerLiteral { Value = "1" };
        var b = new FloatLiteral { Value = "1.0" };
        Assert.False(Comparer.Equals(a, (Node)b));
    }

    [Fact]
    public void NullNodes_HandledCorrectly()
    {
        Assert.True(Comparer.Equals(null, null));
        Assert.False(Comparer.Equals(new PassStatement(), null));
        Assert.False(Comparer.Equals(null, new PassStatement()));
    }

    [Fact]
    public void BinaryOp_SameOperands_ReturnsTrue()
    {
        var a = new BinaryOp
        {
            Operator = BinaryOperator.Add,
            Left = new IntegerLiteral { Value = "1", LineStart = 1 },
            Right = new IntegerLiteral { Value = "2", LineStart = 1, ColumnStart = 5 },
            LineStart = 1
        };
        var b = new BinaryOp
        {
            Operator = BinaryOperator.Add,
            Left = new IntegerLiteral { Value = "1", LineStart = 5 },
            Right = new IntegerLiteral { Value = "2", LineStart = 7, ColumnStart = 3 },
            LineStart = 5
        };
        Assert.True(Comparer.Equals(a, b));
    }

    [Fact]
    public void BinaryOp_DifferentOperator_ReturnsFalse()
    {
        var left = new IntegerLiteral { Value = "1" };
        var right = new IntegerLiteral { Value = "2" };
        var a = new BinaryOp { Operator = BinaryOperator.Add, Left = left, Right = right };
        var b = new BinaryOp { Operator = BinaryOperator.Subtract, Left = left, Right = right };
        Assert.False(Comparer.Equals(a, b));
    }

    [Fact]
    public void Module_BodyEquality()
    {
        var body = ImmutableArray.Create<Statement>(
            new ExpressionStatement { Expression = new IntegerLiteral { Value = "1" } });
        var a = new Module { Body = body, LineStart = 1 };
        var b = new Module { Body = body, LineStart = 10 };
        Assert.True(Comparer.Equals(a, b));
    }

    [Fact]
    public void FunctionDef_ParameterEquality()
    {
        var makeFunc = (int line) => new FunctionDef
        {
            Name = "foo",
            Parameters = ImmutableArray.Create(
                new Parameter { Name = "x", Type = new TypeAnnotation { Name = "int" } }),
            ReturnType = new TypeAnnotation { Name = "str" },
            Body = ImmutableArray.Create<Statement>(new PassStatement()),
            LineStart = line
        };

        Assert.True(Comparer.Equals(makeFunc(1), makeFunc(99)));
    }

    [Fact]
    public void FunctionDef_DifferentName_ReturnsFalse()
    {
        var a = new FunctionDef { Name = "foo", Body = ImmutableArray<Statement>.Empty };
        var b = new FunctionDef { Name = "bar", Body = ImmutableArray<Statement>.Empty };
        Assert.False(Comparer.Equals(a, b));
    }

    [Fact]
    public void StringLiteral_RawFlagMatters()
    {
        var a = new StringLiteral { Value = "hello", IsRaw = false };
        var b = new StringLiteral { Value = "hello", IsRaw = true };
        Assert.False(Comparer.Equals(a, b));
    }

    [Fact]
    public void Decorator_QualifiedPartsEquality()
    {
        var body = ImmutableArray.Create<Statement>(new PassStatement());
        var dec1 = ImmutableArray.Create(new Decorator
        {
            QualifiedParts = ImmutableArray.Create("dataclass"),
            LineStart = 1
        });
        var dec2 = ImmutableArray.Create(new Decorator
        {
            QualifiedParts = ImmutableArray.Create("dataclass"),
            LineStart = 5
        });

        var a = new ClassDef { Name = "Foo", Body = body, Decorators = dec1, LineStart = 2 };
        var b = new ClassDef { Name = "Foo", Body = body, Decorators = dec2, LineStart = 6 };
        Assert.True(Comparer.Equals(a, b));
    }

    [Fact]
    public void TypeAnnotation_OptionalFlag()
    {
        var a = new VariableDeclaration
        {
            Name = "x",
            Type = new TypeAnnotation { Name = "int", IsOptional = true }
        };
        var b = new VariableDeclaration
        {
            Name = "x",
            Type = new TypeAnnotation { Name = "int", IsOptional = false }
        };
        Assert.False(Comparer.Equals(a, b));
    }

    [Fact]
    public void ComparisonChain_OperatorsAndOperands()
    {
        var a = new ComparisonChain
        {
            Operands = ImmutableArray.Create<Expression>(
                new Identifier { Name = "a" },
                new Identifier { Name = "b" },
                new Identifier { Name = "c" }),
            Operators = ImmutableArray.Create(
                ComparisonOperator.LessThan,
                ComparisonOperator.LessThan)
        };
        var b = new ComparisonChain
        {
            Operands = ImmutableArray.Create<Expression>(
                new Identifier { Name = "a", LineStart = 5 },
                new Identifier { Name = "b", LineStart = 5 },
                new Identifier { Name = "c", LineStart = 5 }),
            Operators = ImmutableArray.Create(
                ComparisonOperator.LessThan,
                ComparisonOperator.LessThan),
            LineStart = 5
        };
        Assert.True(Comparer.Equals(a, b));
    }

    private static FStringLiteral FString(FStringPart part) =>
        new() { Parts = ImmutableArray.Create(part) };

    [Fact]
    public void FString_DiffersInConversion_ReturnsFalse()
    {
        // f'{x}' must not be structurally equal to f'{x!r}' (#987).
        var plain = FString(new FStringPart { Expression = new Identifier { Name = "x" } });
        var repr = FString(new FStringPart { Expression = new Identifier { Name = "x" }, Conversion = 'r' });
        Assert.False(Comparer.Equals(plain, repr));
    }

    [Fact]
    public void FString_DiffersInSelfDoc_ReturnsFalse()
    {
        // f'{x}' must not be structurally equal to f'{x=}' (#986).
        var plain = FString(new FStringPart { Expression = new Identifier { Name = "x" } });
        var selfDoc = FString(new FStringPart
        {
            Expression = new Identifier { Name = "x" },
            IsSelfDocumenting = true,
            SourceText = "x="
        });
        Assert.False(Comparer.Equals(plain, selfDoc));
    }

    [Fact]
    public void FString_SameConversionAndSelfDoc_ReturnsTrue()
    {
        var a = FString(new FStringPart
        {
            Expression = new Identifier { Name = "x", LineStart = 1 },
            Conversion = 's',
            IsSelfDocumenting = true,
            SourceText = "x="
        });
        var b = FString(new FStringPart
        {
            Expression = new Identifier { Name = "x", LineStart = 9 },
            Conversion = 's',
            IsSelfDocumenting = true,
            SourceText = "x="
        });
        Assert.True(Comparer.Equals(a, b));
    }

    // A statement-scoped @suppress wraps its target in a DecoratedStatement (#1024); before #1152
    // the comparer had no arm for it and fell to `_ => false`, reporting two structurally identical
    // decorated statements as unequal.
    private static DecoratedStatement DecoratedImport(string suppressCode, int line = 0) => new()
    {
        Decorators = ImmutableArray.Create(new Decorator
        {
            QualifiedParts = ImmutableArray.Create("suppress"),
            Arguments = ImmutableArray.Create<Expression>(new StringLiteral { Value = suppressCode }),
            LineStart = line
        }),
        Statement = new ImportStatement
        {
            Names = ImmutableArray.Create(new ImportAlias { Name = "os" }),
            LineStart = line
        },
        LineStart = line
    };

    [Fact]
    public void DecoratedStatement_IdenticalDecoratedImports_ReturnsTrue()
    {
        var a = DecoratedImport("SPY0452", line: 1);
        var b = DecoratedImport("SPY0452", line: 9);
        Assert.True(Comparer.Equals(a, b));
    }

    [Fact]
    public void DecoratedStatement_DifferentDecoratorArguments_ReturnsFalse()
    {
        var a = DecoratedImport("SPY0452");
        var b = DecoratedImport("SPY0460");
        Assert.False(Comparer.Equals(a, b));
    }

    [Fact]
    public void DecoratedStatement_VsUndecoratedImport_ReturnsFalse()
    {
        var decorated = DecoratedImport("SPY0452");
        var plain = new ImportStatement
        {
            Names = ImmutableArray.Create(new ImportAlias { Name = "os" })
        };
        Assert.False(Comparer.Equals(decorated, plain));
    }

    // #1974: Introducer is syntax that changes meaning (fresh binding vs write-through), so it is part
    // of structural equality on all three nodes that carry it. Each flip has an equal-flag
    // positive control, so a comparer that ignored the flag would fail the flip, not the control.

    private static Assignment LetAssignment(bool isLet, int line = 1) => new()
    {
        Target = new Identifier { Name = "x", LineStart = line },
        Value = new IntegerLiteral { Value = "1", LineStart = line },
        Introducer = isLet ? Introducer.Let : Introducer.None,
        LineStart = line
    };

    [Fact]
    public void Assignment_IsLetFlipped_ReturnsFalse()
    {
        Assert.True(Comparer.Equals(LetAssignment(isLet: true, line: 1), LetAssignment(isLet: true, line: 7)));
        Assert.False(Comparer.Equals(LetAssignment(isLet: true), LetAssignment(isLet: false)));
    }

    private static VariableDeclaration LetDeclaration(bool isLet, int line = 1) => new()
    {
        Name = "x",
        Type = new TypeAnnotation { Name = "int" },
        InitialValue = new IntegerLiteral { Value = "1", LineStart = line },
        Introducer = isLet ? Introducer.Let : Introducer.None,
        LineStart = line
    };

    [Fact]
    public void VariableDeclaration_IsLetFlipped_ReturnsFalse()
    {
        Assert.True(Comparer.Equals(LetDeclaration(isLet: true, line: 1), LetDeclaration(isLet: true, line: 7)));
        Assert.False(Comparer.Equals(LetDeclaration(isLet: true), LetDeclaration(isLet: false)));
    }

    private static ModifiedArgument OutArgument(bool isLet, int line = 1) => new()
    {
        Modifier = ParameterModifier.Out,
        Argument = new Identifier { Name = "v", LineStart = line },
        InlineName = "v",
        InlineType = new TypeAnnotation { Name = "int" },
        Introducer = isLet ? Introducer.Let : Introducer.None,
        LineStart = line
    };

    [Fact]
    public void ModifiedArgument_IsLetFlipped_ReturnsFalse()
    {
        Assert.True(Comparer.Equals(OutArgument(isLet: true, line: 1), OutArgument(isLet: true, line: 7)));
        Assert.False(Comparer.Equals(OutArgument(isLet: true), OutArgument(isLet: false)));
    }

    private static WalrusExpression Walrus(Introducer introducer, int line = 1) => new()
    {
        Target = "x",
        Value = new IntegerLiteral { Value = "1", LineStart = line },
        Introducer = introducer,
        LineStart = line
    };

    [Theory]
    [InlineData(Introducer.None, Introducer.Let)]
    [InlineData(Introducer.None, Introducer.Var)]
    [InlineData(Introducer.Let, Introducer.Var)]
    public void WalrusExpression_OfAnotherIntroducer_IsNotEqual(Introducer one, Introducer other)
    {
        Assert.True(Comparer.Equals(Walrus(one, line: 1), Walrus(one, line: 7)));
        Assert.False(Comparer.Equals(Walrus(one), Walrus(other)));
    }
}
