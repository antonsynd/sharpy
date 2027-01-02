using FluentAssertions;
using Sharpy.Compiler.Parser;
using Xunit;
using SharpyLexer = Sharpy.Compiler.Lexer.Lexer;
using SharpyParser = Sharpy.Compiler.Parser.Parser;

namespace Sharpy.Compiler.Tests.Parser;

/// <summary>The dump names the keyword that introduces a binding, and says nothing where there is none (#1974).</summary>
public class AstDumperTests
{
    [Theory]
    [InlineData("KWx = 1\n")]
    [InlineData("KWx: int = 1\n")]
    [InlineData("f(out KWx: int)\n")]
    [InlineData("print((KWx := 1))\n")]
    public void Introducer_IsDumped(string form)
    {
        Dump(form.Replace("KW", "let ")).Should().Contain("Introducer: Let");
        Dump(form.Replace("KW", "var ")).Should().Contain("Introducer: Var");
        Dump(form.Replace("KW", "")).Should().NotContain("Introducer");
    }

    private static string Dump(string source)
        => new AstDumper().Dump(new SharpyParser(new SharpyLexer(source).TokenizeAll()).ParseModule());
}
