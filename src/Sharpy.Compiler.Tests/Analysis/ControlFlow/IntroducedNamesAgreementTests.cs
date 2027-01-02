using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Sharpy.Compiler.Analysis.ControlFlow;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Tests.Infrastructure;
using Sharpy.Compiler.Tests.Integration;
using Sharpy.Compiler.Tests.Semantic;
using Sharpy.TestInfrastructure.Integration;
using Xunit;
using Xunit.Abstractions;

namespace Sharpy.Compiler.Tests.Analysis.ControlFlow;

/// <summary>
/// <see cref="IntroducedNames"/> says by syntax which binding of its spelling a use of a name means, before the checker
/// resolves a symbol, so that a narrowing is one binding's. The checker is the oracle: over every program of the
/// keyword-binding matrix and of the fixture corpus that compiles alone, two uses of one spelling have the same
/// introduction exactly when the checker gave them the same binding. The names that no syntax introduces (a parameter of the
/// function, a bare store) are one class for each spelling: they may merge two bindings, never divide one.
/// </summary>
public class IntroducedNamesAgreementTests
{
    private readonly ITestOutputHelper _output;

    public IntroducedNamesAgreementTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void TwoUses_HaveOneIntroduction_ExactlyWhenTheyAreOneBinding()
    {
        var wrong = new ConcurrentBag<string>();
        int programs = 0, introduced = 0, others = 0;
        Parallel.ForEach(Programs(), program =>
        {
            var analysis = LocalBindingTestHarness.Analyze(program.Source);
            if (analysis.ErrorCodes.Count > 0)
                return;
            Interlocked.Increment(ref programs);
            foreach (var function in AstDescendants.SelfAndDescendants(analysis.Module).OfType<FunctionDef>())
            {
                var names = new IntroducedNames(function.Body);
                var uses = OwnNodes(function).Select(node => Use(node, analysis.Info, names)).OfType<NameUse>().ToList();
                Interlocked.Add(ref introduced, uses.Count(use => use.Introduction != null));
                Interlocked.Add(ref others, uses.Count(use => use.Introduction == null));
                foreach (var spelling in uses.GroupBy(use => use.Name))
                {
                    foreach (var binding in spelling.GroupBy(use => use.Binding, ReferenceEqualityComparer.Instance))
                    {
                        if (binding.Select(use => use.Introduction).Distinct(ReferenceEqualityComparer.Instance).Count() > 1)
                            wrong.Add($"{program.Id}: one binding, two introductions: {Where(binding)}");
                    }
                    // The checker gives a walrus whose escape is not the variable's a binding of its own, for one C# local.
                    if (spelling.Select(use => use.IsEscaped).Distinct().Count() > 1)
                        continue;
                    foreach (var introduction in spelling.Where(use => use.Introduction != null).GroupBy(use => use.Introduction, ReferenceEqualityComparer.Instance))
                    {
                        if (introduction.Select(use => use.Binding).Distinct(ReferenceEqualityComparer.Instance).Count() > 1)
                            wrong.Add($"{program.Id}: two bindings, one introduction: {Where(introduction)}");
                    }
                }
            }
        });

        _output.WriteLine($"programs={programs} introduced={introduced} others={others} wrong={wrong.Count}");
        foreach (var line in wrong.Order(StringComparer.Ordinal))
            _output.WriteLine(line);
        wrong.Should().BeEmpty();
        introduced.Should().BePositive();
        others.Should().BePositive();
    }

    private static IEnumerable<(string Id, string Source)> Programs()
        => KeywordBindingCells.All().Where(c => c.Files == null && c.Features == null && !c.Warm && c.Refusals.Count == 0).Select(c => (c.Id, c.Source))
            .Concat(FixtureDiscoveryHelper.DiscoverFixturesFrom(FixtureRoots.CompilerTests)
                .Where(f => f is { IsMultiFile: false, Features.Count: 0, ExpectedFile: not null })
                .Select(f => (f.TestName, File.ReadAllText(f.SpyFilePath))));

    private sealed record NameUse(Node Node, string Name, bool IsEscaped, Symbol Binding, object? Introduction);

    private static NameUse? Use(Node node, SemanticInfo info, IntroducedNames names)
    {
        var (name, isEscaped, symbol) = node switch
        {
            Identifier identifier => (identifier.Name, identifier.IsNameBacktickEscaped, info.GetIdentifierSymbol(identifier)),
            WalrusExpression walrus => (walrus.Target, walrus.IsNameBacktickEscaped, info.GetWalrusSymbol(walrus)),
            ModifiedArgument { InlineName: { } inline } argument => (inline, argument.IsNameBacktickEscaped, info.GetInlineOutSymbol(argument)),
            _ => default((string, bool, Symbol?)),
        };
        return symbol == null ? null : new(node, name, isEscaped, symbol is VariableSymbol variable ? info.GetRootBinding(variable) : symbol,
            names.Of(node is ModifiedArgument { Argument: var stored } ? stored : node));
    }

    private static string Where(IEnumerable<NameUse> uses)
        => string.Join(", ", uses.Select(use => $"'{use.Name}' at {use.Node.LineStart}:{use.Node.ColumnStart}"));

    /// <summary>The nodes of the function's body, without those of a function or a type declared in it.</summary>
    private static IEnumerable<Node> OwnNodes(FunctionDef function)
    {
        var pending = new Stack<Node>(function.Body);
        while (pending.TryPop(out var node))
        {
            yield return node;
            if (node is FunctionDef or ClassDef or StructDef or InterfaceDef)
                continue;
            foreach (var child in node.GetChildNodes())
                pending.Push(child);
        }
    }
}
