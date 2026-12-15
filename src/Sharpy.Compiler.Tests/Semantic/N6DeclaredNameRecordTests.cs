using System.Linq;
using FluentAssertions;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using Xunit;

namespace Sharpy.Compiler.Tests.Semantic;

/// <summary>
/// plan-074752 A8 (N6, #2424): the checker records, for each name of a <c>global</c> /
/// <c>nonlocal</c> statement, the outer binding it declares (<c>SemanticInfo.SetDeclaredNameSymbol</c>,
/// keyed on the <see cref="DeclaredName"/>) and the name's extent as a reference to that binding —
/// the declaration line is an occurrence the LSP's references and rename must reach. A declaration
/// that names nothing records nothing. The merge of the table is SemanticInfoMergeConformanceTests'.
/// </summary>
public class N6DeclaredNameRecordTests
{
    private readonly CompilerApi _api = new();

    [Fact]
    public void GlobalNames_RecordTheModuleBindings_AndTheirExtentsAsReferences()
    {
        const string source =
            "counter: int = 0\nstep: int = 1\n\ndef bump() -> None:\n    global counter, step\n    counter = counter + step\n\ndef main():\n    bump()\n";
        var analysis = _api.Analyze(source);
        analysis.Success.Should().BeTrue(string.Join("; ", analysis.Diagnostics.Select(d => d.Message)));

        var global = DeclarationsOf<GlobalStatement>(analysis.Ast!).Single();
        var counter = analysis.SymbolTable!.Lookup("counter");
        var step = analysis.SymbolTable!.Lookup("step");

        analysis.SemanticInfo!.GetDeclaredNameSymbol(global.Names[0]).Should().BeSameAs(counter);
        analysis.SemanticInfo!.GetDeclaredNameSymbol(global.Names[1]).Should().BeSameAs(step);
        analysis.SemanticInfo!.GetReferences(counter!).Should().Contain(r => r.Line == 5 && r.Column == 12,
            "the name in `global counter` is an occurrence of the module's `counter`");
        analysis.SemanticInfo!.GetReferences(step!).Should().Contain(r => r.Line == 5 && r.Column == 21);
    }

    [Fact]
    public void NonlocalName_RecordsTheEnclosingBinding()
    {
        const string source =
            "def outer() -> int:\n    total = 0\n    def add(n: int) -> None:\n        nonlocal total\n        total += n\n    add(2)\n    return total\n\ndef main():\n    print(outer())\n";
        var analysis = _api.Analyze(source);
        analysis.Success.Should().BeTrue(string.Join("; ", analysis.Diagnostics.Select(d => d.Message)));

        var declared = DeclarationsOf<NonlocalStatement>(analysis.Ast!).Single().Names[0];
        var bound = analysis.SemanticInfo!.GetDeclaredNameSymbol(declared);

        bound.Should().BeOfType<VariableSymbol>().Which.DeclarationLine.Should().Be(2, "outer()'s `total = 0`");
        analysis.SemanticInfo!.GetReferences(bound!).Should().Contain(r => r.Line == 4 && r.Column == 18);
    }

    [Fact]
    public void ADeclarationThatNamesNothing_RecordsNothing_WhileItsValidSiblingDoes()
    {
        // `global missing` names no module binding (SPY0623); `global counter` beside it does.
        const string source =
            "counter: int = 0\n\ndef bump() -> None:\n    global counter, missing\n    counter = 1\n\ndef main():\n    bump()\n";
        var analysis = _api.Analyze(source);

        var global = DeclarationsOf<GlobalStatement>(analysis.Ast!).Single();
        analysis.SemanticInfo!.GetDeclaredNameSymbol(global.Names[1]).Should().BeNull("SPY0623: no binding to name");
        analysis.SemanticInfo!.GetDeclaredNameSymbol(global.Names[0]).Should().NotBeNull("positive control");
    }

    private static System.Collections.Generic.IEnumerable<T> DeclarationsOf<T>(Module module) where T : Statement
        => module.Body.OfType<FunctionDef>().SelectMany(f => Walk(f.Body)).OfType<T>();

    private static System.Collections.Generic.IEnumerable<Statement> Walk(System.Collections.Immutable.ImmutableArray<Statement> body)
    {
        foreach (var statement in body)
        {
            yield return statement;
            if (statement is FunctionDef nested)
            {
                foreach (var inner in Walk(nested.Body))
                    yield return inner;
            }
        }
    }
}
