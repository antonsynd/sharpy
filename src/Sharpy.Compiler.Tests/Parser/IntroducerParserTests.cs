using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Pretty;
using Sharpy.Compiler.Tests.Infrastructure;
using Xunit;
using LexerNs = Sharpy.Compiler.Lexer;
using ParserNs = Sharpy.Compiler.Parser;

namespace Sharpy.Compiler.Tests.Parser;

/// <summary>
/// <c>var</c> beside <c>let</c> (<see cref="LetStatementParserTests"/>) and the keyword walrus: the same nodes as without the
/// keyword, which their <see cref="Introducer"/> carries, and the refusals that differ between the two keywords.
/// </summary>
public class IntroducerParserTests
{
    private static (Module Module, List<(string Code, int Line, int Column, string Message)> Errors) Parse(string source)
    {
        var parser = new ParserNs.Parser(new LexerNs.Lexer(source).TokenizeAll());
        var module = parser.ParseModule();
        return (module, parser.Diagnostics.GetErrors().Select(e => (e.Code!, e.Line ?? 0, e.Column ?? 0, e.Message)).ToList());
    }

    private static Module ParseClean(string source)
    {
        var (module, errors) = Parse(source);
        errors.Should().BeEmpty(source);
        return module;
    }

    /// <summary>A program and the same program with each keyword erased.</summary>
    public static TheoryData<string> Accepted => new()
    {
        "var x = 1\n",
        "var x: int = 1\n",
        "var x: int\n",
        "var x, (y, *z) = f()\n",
        "class C:\n    var x: int = 1\n",
        "class C:\n    @static\n    var x: int = 1\n",
        "struct S:\n    var x: int\n",
        "f(out var x)\n",
        "f(out var x: int)\n",
        "print((var x := 1))\n",
        "print((let x := 1))\n",
        "if (let x := f()) > 1:\n    pass\n",
        "print((let x := (var y := 1)))\n",
    };

    [Theory]
    [MemberData(nameof(Accepted))]
    public void Introducer_ChangesNothingButItself(string source)
    {
        var keywords = new[] { "let", "var" };
        var module = ParseClean(source);
        var introducers = AstDescendants.SelfAndDescendants(module).Select(IntroducerOfNode).Where(i => i != Introducer.None).ToList();
        introducers.Should().HaveCount(source.Split(' ', '(', '\n').Count(word => keywords.Contains(word)));
        if (!source.Contains("let"))
            introducers.Should().OnlyContain(i => i == Introducer.Var);

        var without = ParseClean(source.Replace("out var x)", "out x: auto)").Replace("var ", "").Replace("let ", ""));
        var erased = AstDescendants.SelfAndDescendants(without).Select(n => n.GetType());
        var kept = AstDescendants.SelfAndDescendants(module).Select(n => n.GetType());
        kept.Should().Equal(erased, source);

        StructuralEqualityComparer.Instance.Equals(module, without).Should().BeFalse("the keyword is part of the program");
        StructuralEqualityComparer.Instance.Equals(module, ParseClean(source)).Should().BeTrue();
    }

    private static Introducer IntroducerOfNode(Node node) => node switch
    {
        Assignment assignment => assignment.Introducer,
        VariableDeclaration declaration => declaration.Introducer,
        ModifiedArgument argument => argument.Introducer,
        WalrusExpression walrus => walrus.Introducer,
        _ => Introducer.None,
    };

    [Theory]
    [InlineData("var x\n", "SPY0104", 1, 6, "'var' requires an initializer")]
    [InlineData("var x += 1\n", "SPY0100", 1, 7, "'var' takes '=' only")]
    [InlineData("var x.y = 1\n", "SPY0107", 1, 5, "'var' target must be a name or a tuple of names")]
    [InlineData("let x: int\n", "SPY0104", 1, 11, "'let' requires an initializer")]
    [InlineData("f(ref var x)\n", "SPY0100", 1, 7, "'ref var' is not valid")]
    [InlineData("f(out var 5)\n", "SPY0104", 1, 11, "'out var' requires a name")]
    [InlineData("var = 5\n", "SPY0101", 1, 1, "`var` in backticks")]
    [InlineData("f(let x := 1)\n", "SPY0100", 1, 3, "write '(let x := ...)'")]
    [InlineData("(let x := 1, 2)\n", "SPY0100", 1, 2, "write '(let x := ...)'")]
    [InlineData("y = [var x := 1]\n", "SPY0100", 1, 6, "write '(var x := ...)'")]
    [InlineData("if var x := 1:\n    pass\n", "SPY0100", 1, 4, "write '(var x := ...)'")]
    public void Introducer_IsRefusedWhereItDeclaresNothing(string source, string code, int line, int column, string message)
    {
        var errors = Parse(source).Errors;
        errors.Should().NotBeEmpty();
        (errors[0].Code, errors[0].Line, errors[0].Column).Should().Be((code, line, column), errors[0].Message);
        errors[0].Message.Should().Contain(message);
    }

    [Fact]
    public void VarAfterABrokenStatement_IsASyncPoint()
        => Parse("def main():\n    if True:\n    var y\n").Errors.Select(e => (e.Code, e.Line, e.Column))
            .Should().Equal(("SPY0104", 3, 5), ("SPY0104", 3, 10));

    /// <summary>The word still names a member, and in backticks anything.</summary>
    [Fact]
    public void Var_IsANameAfterADotAndInBackticks()
    {
        var module = ParseClean("def `var`(x: int) -> int:\n    return m.var(x)\n");
        module.Body.Single().Should().BeOfType<FunctionDef>().Which.Name.Should().Be("var");
        AstDescendants.SelfAndDescendants(module).OfType<MemberAccess>().Single().Member.Should().Be("var");
    }
}
