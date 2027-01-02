using System.Collections.Generic;
using System.IO;
using System.Linq;
using FluentAssertions;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Project;
using Sharpy.Compiler.Shared;
using Sharpy.Compiler.Tests.Helpers;
using Sharpy.Compiler.Tests.Infrastructure;
using Sharpy.TestInfrastructure;
using Xunit;

namespace Sharpy.Compiler.Tests.Conformance;

/// <summary>One program per form that stores to an existing binding, and one per form that does not, for <see cref="DeclarationKeywords"/>.</summary>
public class DeclarationKeywordsTests
{
    private const string Callees = "def give(n: out int) -> None:\n    n = 3\n\ndef grow(n: ref int) -> None:\n    n = n + 1\n\n"
        + "class Cm:\n    def __enter__(self) -> int:\n        return 1\n\n    def __exit__(self) -> None:\n        pass\n\n"
        + "class Box:\n    v: int = 0\n\n";

    /// <summary>The body of a function that declares <c>x = 1</c> first; the keyword is that declaration's.</summary>
    public static TheoryData<string, string, DeclarationKeyword> Followers => new()
    {
        { "assignment", "x = 2", DeclarationKeyword.Var },
        { "parenthesized", "(x) = 2", DeclarationKeyword.Var },
        { "tuple-element", "x, y = 2, 3", DeclarationKeyword.Var },
        { "nested-tuple-element", "y, (z, x) = 1, (2, 3)", DeclarationKeyword.Var },
        { "augmented", "x += 2", DeclarationKeyword.Var },
        { "walrus", "print(x := 2)", DeclarationKeyword.Var },
        { "inline-out", "give(out x: auto)", DeclarationKeyword.Var },
        { "out-argument", "give(out x)", DeclarationKeyword.Var },
        { "ref-argument", "grow(ref x)", DeclarationKeyword.Var },
        { "nonlocal", "def inner() -> None:\n    nonlocal x\n    x = 2\ninner()", DeclarationKeyword.Var },
        { "nonlocal-augmented", "def inner() -> None:\n    nonlocal x\n    x += 2\ninner()", DeclarationKeyword.Var },
        { "nonlocal-walrus", "def inner() -> None:\n    nonlocal x\n    print(x := 2)\ninner()", DeclarationKeyword.Var },
        { "nonlocal-inline-out", "def inner() -> None:\n    nonlocal x\n    give(out x)\ninner()", DeclarationKeyword.Var },
        { "in-a-block", "if x == 1:\n    x = 2", DeclarationKeyword.Var },

        { "read", "print(x)", DeclarationKeyword.Let },
        { "let", "let x = 2", DeclarationKeyword.Let },
        { "var", "var x = 2\nx = 3", DeclarationKeyword.Let },
        { "annotated", "if x == 1:\n    x: int = 2\n    x = 3", DeclarationKeyword.Let },
        { "for-target", "for x in [1]:\n    print(x)", DeclarationKeyword.Let },
        { "with-target", "with Cm() as x:\n    print(x)", DeclarationKeyword.Let },
        { "comprehension", "print([x for x in [1]])", DeclarationKeyword.Let },
        { "nested-def-local", "def inner(x: int) -> None:\n    x = 2\ninner(1)", DeclarationKeyword.Let },
        { "member-of-a-value", "b = Box()\nb.v = x", DeclarationKeyword.Let },
    };

    [Theory]
    [MemberData(nameof(Followers))]
    public void Name_TakesVar_WhenAStoreOfThisFormFollows(string form, string follower, DeclarationKeyword expected)
        => KeywordsIn(Callees + "def main() -> None:\n    x = 1\n    " + follower.Replace("\n", "\n    ") + "\n")
            .First().Should().Be(expected, form);

    /// <summary>A target that is no name reads its receiver, and a store in it reaches a module's variable.</summary>
    [Theory]
    [InlineData("assignment", "lib.x = 2")]
    [InlineData("augmented", "lib.x += 2")]
    [InlineData("tuple-element", "lib.x, y = 2, 3")]
    [InlineData("for-target", "for lib.x in [1]:\n        pass")]
    [InlineData("comprehension-target", "print([0 for lib.x in [7]])")]
    [InlineData("with-target", "with Cm() as lib.x:\n        pass")]
    [InlineData("out-argument", "give(out lib.x)")]
    [InlineData("ref-argument", "grow(ref lib.x)")]
    [InlineData("global-import", "global x\n    x = 2")]
    public void ModuleVariable_TakesVar_WhenAnotherFileStoresToIt(string form, string store)
    {
        var main = (form == "global-import" ? "from lib import x\n\n" : "import lib\n\n") + Callees + "def main() -> None:\n    " + store + "\n";
        KeywordOfModuleVariable("x: int = 1\n", main).Should().Be(DeclarationKeyword.Var, form);
        KeywordOfModuleVariable("x: int = 1\n", "import lib\n\ndef main() -> None:\n    print(lib.x)\n")
            .Should().Be(DeclarationKeyword.Let, "a read is no store");
    }

    [Theory]
    [InlineData("uninitialized", "x: int\n    x = 1", DeclarationKeyword.Var)]
    [InlineData("annotated", "x: int = 1", DeclarationKeyword.Let)]
    [InlineData("tuple", "x, y = 1, 2", DeclarationKeyword.Let)]
    [InlineData("tuple-one-stored", "x, y = 1, 2\n    y = 3", DeclarationKeyword.Var)]
    [InlineData("star", "x, *y = [1, 2]", DeclarationKeyword.Let)]
    [InlineData("star-stored", "x, *y = [1, 2]\n    y = [3]", DeclarationKeyword.Var)]
    public void Declaration_TakesTheKeywordOfItsNames(string form, string statements, DeclarationKeyword expected)
        => KeywordsIn("def main() -> None:\n    " + statements + "\n").First().Should().Be(expected, form);

    [Theory]
    [InlineData("name", "y = 0\n    x, y = 1, 2")]
    [InlineData("member", "b = Box()\n    x, b.v = 1, 2")]
    [InlineData("element", "xs = [0]\n    x, xs[0] = 1, 2")]
    public void TupleThatDeclaresAndStores_TakesNoKeyword(string other, string statements)
        => KeywordsIn(Callees + "def main() -> None:\n    " + statements + "\n").Last().Should().Be(DeclarationKeyword.MixedTuple, other);

    [Theory]
    [InlineData("const x: int = 1")]
    [InlineData("let x = 1")]
    [InlineData("var x: int = 1")]
    [InlineData("print(1)")]
    public void StatementWithAKeyword_OrWithoutADeclaration_TakesNone(string statement)
        => KeywordsIn("def main() -> None:\n    " + statement + "\n").Should().BeEmpty();

    /// <summary>The keyword of each keywordless declaration of <c>main</c>, in order.</summary>
    private static List<DeclarationKeyword> KeywordsIn(string source)
    {
        var result = LetEmissionInvarianceTests.Instrument.Compile(source, "a.spy", FeatureFlags.None);
        result.Success.Should().BeTrue(LetEmissionInvarianceTests.Instrument.Errors(result));
        var keywords = new DeclarationKeywords(new[] { result.Ast! }, result.SemanticInfo!);
        return result.Ast!.Body.OfType<FunctionDef>().Single(f => f.Name == "main").Body
            .Select(keywords.Of).OfType<DeclarationKeyword>().ToList();
    }

    private static DeclarationKeyword? KeywordOfModuleVariable(string lib, string main)
    {
        using var helper = new ProjectCompilationHelper();
        helper.WithRootNamespace("DeclarationKeywords").WithOutputType("exe").WithEntryPoint("main.spy")
            .AddSourceFile("lib.spy", lib).AddSourceFile("main.spy", main);
        helper.CreateProjectFile();
        var analysis = new CompilerApi(null, new[] { SharpyCoreReference.Location })
            .AnalyzeProject(ProjectFileParser.Load(Path.Combine(helper.ProjectDirectory, "DeclarationKeywords.spyproj")));
        analysis.Diagnostics.GetAll().Where(d => d.IsError).Select(d => $"{d.Code}: {d.Message}").Should().BeEmpty();

        Module Ast(string file) => analysis.GetFileResult(helper.SourceFiles.Single(p => Path.GetFileName(p) == file))!.Ast!;
        var libAst = Ast("lib.spy");
        return new DeclarationKeywords(new[] { libAst, Ast("main.spy") }, analysis.ProjectModel.SemanticInfo!).Of(libAst.Body.Single());
    }
}
