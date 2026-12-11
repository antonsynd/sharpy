using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using Xunit;

namespace Sharpy.Compiler.Tests.Semantic;

/// <summary>
/// plan-4f7aad D1 (N6, #2424): before any body is checked, the checker's pre-pass records on each
/// declaring body — a function, a method, a property getter or setter, a module accessor — the names
/// it declares <c>global</c> / <c>nonlocal</c> and, for <c>global</c>, the module binding of each
/// (<c>SemanticInfo.GetN6BodyDeclarations</c>). The record survives the per-file → project merge
/// (<c>SemanticInfo.MergeFrom</c>, Rule 2): every consumer reads it from the project's info.
/// </summary>
public class N6BodyDeclarationsRecordTests
{
    private const string Source = """
        counter: int = 0
        level_store: int = 5

        def bump() -> None:
            global counter
            counter += 1

        class Box:
            def tick(self) -> None:
                global counter
                counter += 10

            property get size(self) -> int:
                global counter
                return counter

            property set size(self, value: int) -> None:
                global counter
                counter = value

        property get level() -> int:
            global level_store
            return level_store

        property set level(v: int):
            global level_store, counter
            level_store = v

        def outer() -> int:
            total = 0
            def add(n: int) -> None:
                nonlocal total
                total += n
            add(2)
            return total

        def main() -> None:
            global level
            bump()
            b = Box()
            b.tick()
            b.size = b.size + 1
            level = 7
            print(counter, level, outer())
        """;

    private readonly CompilerApi _api = new();

    [Fact]
    public void EveryDeclaringBody_RecordsItsNamesAndEachGlobalsModuleBinding_AndTheRecordSurvivesAProjectMerge()
    {
        var analysis = _api.Analyze(Source);
        analysis.Success.Should().BeTrue(string.Join("; ", analysis.Diagnostics.Select(d => d.Message)));

        var project = new SemanticInfo();
        project.MergeFrom(analysis.SemanticInfo!);

        foreach (var (label, info) in new[] { ("per-file", analysis.SemanticInfo!), ("project", project) })
        {
            var module = analysis.Ast!;
            var counter = analysis.SymbolTable!.Lookup("counter");
            var levelStore = analysis.SymbolTable!.Lookup("level_store");
            var level = analysis.SymbolTable!.Lookup("level");
            counter.Should().NotBeNull();
            levelStore.Should().NotBeNull();
            level.Should().NotBeNull();

            var box = module.Body.OfType<ClassDef>().Single();
            var getter = box.Body.OfType<PropertyDef>().Single(p => p.Accessor == PropertyAccessor.Get);
            var setter = box.Body.OfType<PropertyDef>().Single(p => p.Accessor == PropertyAccessor.Set);
            var moduleGetter = module.Body.OfType<PropertyDef>().Single(p => p.Accessor == PropertyAccessor.Get);
            var moduleSetter = module.Body.OfType<PropertyDef>().Single(p => p.Accessor == PropertyAccessor.Set);
            var outer = Function(module.Body, "outer");
            var add = Function(outer.Body, "add");

            ShouldDeclare(info, Function(module.Body, "bump"), label, ("counter", N6DeclarationKind.Global, counter));
            ShouldDeclare(info, Function(box.Body, "tick"), label, ("counter", N6DeclarationKind.Global, counter));
            ShouldDeclare(info, getter, label, ("counter", N6DeclarationKind.Global, counter));
            ShouldDeclare(info, setter, label, ("counter", N6DeclarationKind.Global, counter));
            ShouldDeclare(info, moduleGetter, label, ("level_store", N6DeclarationKind.Global, levelStore));
            ShouldDeclare(info, moduleSetter, label,
                ("level_store", N6DeclarationKind.Global, levelStore), ("counter", N6DeclarationKind.Global, counter));
            ShouldDeclare(info, Function(module.Body, "main"), label, ("level", N6DeclarationKind.Global, level));
            ShouldDeclare(info, add, label, ("total", N6DeclarationKind.Nonlocal, null));

            // A body that declares nothing has no record — beside the declaring bodies above (positive control).
            info.GetN6BodyDeclarations(outer).Should().BeNull($"{label}: outer() declares nothing of its own");
        }
    }

    private static void ShouldDeclare(
        SemanticInfo info, Statement body, string label, params (string Name, N6DeclarationKind Kind, Symbol? ModuleBinding)[] expected)
    {
        var record = info.GetN6BodyDeclarations(body);
        record.Should().NotBeNull($"{label}: {Describe(body)} declares {string.Join(", ", expected.Select(e => e.Name))}");
        record!.Names.Select(n => (n.Name.Name, n.Kind)).Should().Equal(expected.Select(e => (e.Name, e.Kind)), $"{label}: {Describe(body)}");
        for (var i = 0; i < expected.Length; i++)
        {
            if (expected[i].ModuleBinding is { } binding)
                record.Names[i].ModuleBinding.Should().BeSameAs(binding, $"{label}: {Describe(body)}'s 'global {expected[i].Name}'");
            else
                record.Names[i].ModuleBinding.Should().BeNull($"{label}: {Describe(body)}'s 'nonlocal {expected[i].Name}' resolves at the body's entry");
        }

        record.Governing(expected[0].Name).Should().BeSameAs(record.Names[0]);
        record.Governing("not_declared").Should().BeNull();
    }

    private static string Describe(Statement body) => body switch
    {
        FunctionDef def => $"def {def.Name}",
        PropertyDef property => $"property {property.Accessor.ToString().ToLowerInvariant()} {property.Name}",
        _ => body.GetType().Name,
    };

    private static FunctionDef Function(IEnumerable<Statement> body, string name)
        => body.OfType<FunctionDef>().Single(f => f.Name == name);
}
