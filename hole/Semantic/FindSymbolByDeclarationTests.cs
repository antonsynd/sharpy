using FluentAssertions;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using Xunit;

namespace Sharpy.Compiler.Tests.Semantic;

/// <summary>
/// <see cref="SemanticInfo.FindSymbolByDeclaration"/> compares the name, the line and the column. Two symbols that agree in
/// all but one of the three are told apart whichever of them is met first, so each is asked for.
/// </summary>
public class FindSymbolByDeclarationTests
{
    [Theory]
    [InlineData("Inner", 2, 5, "Inner", 7, 5)]
    [InlineData("Inner", 2, 5, "Inner", 2, 9)]
    [InlineData("Inner", 2, 5, "Other", 2, 5)]
    public void ASymbolIsFoundByNameLineAndColumn(string name, int line, int column, string otherName, int otherLine, int otherColumn)
    {
        var info = new SemanticInfo();
        var one = Declared(info, name, line, column);
        var other = Declared(info, otherName, otherLine, otherColumn);

        info.FindSymbolByDeclaration(name, line, column).Should().BeSameAs(one);
        info.FindSymbolByDeclaration(otherName, otherLine, otherColumn).Should().BeSameAs(other);
        info.FindSymbolByDeclaration(name, line + 1, column).Should().BeNull();
    }

    /// <summary>The name has no span, so it is no reference: the symbol is found because the identifier is bound to it.</summary>
    private static TypeSymbol Declared(SemanticInfo info, string name, int line, int column)
    {
        var symbol = new TypeSymbol { Name = name, TypeKind = TypeKind.Class, DeclarationLine = line, DeclarationColumn = column };
        info.SetIdentifierSymbol(new Identifier { Name = name }, symbol);
        return symbol;
    }
}
