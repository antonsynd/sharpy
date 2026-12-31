using System.Runtime.CompilerServices;
using FluentAssertions;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Model;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Project;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Services;
using Xunit;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>
/// The always-on cases of the facts channel: nothing that a compilation can store is without a rule, and every store
/// and every field of a symbol, a type and a lowered node changes the text when it changes.
/// </summary>
public partial class EmittedCodeIdentityTests
{
    /// <summary>Slots declared as <c>object</c>: locks, and values that are classified while recording.</summary>
    private static readonly string[] OpenSlots =
        ["SemanticInfo._n6BodyDeclarations", "IrConstant.Value", "DependencyGraphBuilder._buildLock", "ModuleLoader._importChainLock"];

    [Fact]
    public void EveryStoreOfTheModel_CanBeWritten() =>
        SemanticFactShapes.TotalityProblems(SemanticFactShapes.Roots, OpenSlots).Should().BeEmpty();

    /// <summary>The control of the walk above: it reaches what it is for.</summary>
    [Fact]
    public void TheWalkOverTheModel_ReachesTheStores()
    {
        SemanticFactShapes.TotalityProblems([typeof(ProjectModel)], []).Should().Contain(p => p.StartsWith("SemanticInfo._n6BodyDeclarations"))
            .And.Contain(p => p.StartsWith("IrConstant.Value"));
        StoresOf(typeof(SemanticInfo)).Should().Contain(["_expressionTypes", "_symbolReferences", "_narrowedExpressionTypes"]);
        StoresOf(typeof(SemanticBinding)).Should().Contain(["_codeGenInfo", "_variableTypes"]);
    }

    /// <summary>Every request that a handler of the language server answers is asked, or a row says why not.</summary>
    [Fact]
    public void EveryRequestOfTheLanguageServer_IsAskedOrHasAReason()
    {
        var known = Questions.Keys.Concat(FollowUps.Keys).Concat(Unasked.Keys).ToList();
        known.Should().OnlyHaveUniqueItems();
        Handlers().Select(h => h.Request).Distinct().Should().BeEquivalentTo(known);
    }

    private sealed class Unreadable
    {
#pragma warning disable CS0649 // never assigned: the walk reads the declaration
        public Func<int>? Question;
        public object? Anything;
        public IntPtr Raw;
#pragma warning restore CS0649
    }

    [Fact]
    public void AStoreWithoutARule_IsRed_AndSoIsARowThatNothingUses()
    {
        // A type outside the compiler has no rule either, whatever it holds.
        SemanticFactShapes.TotalityProblems([typeof(Unreadable)], []).Should().Contain(p => p.Contains("no rule writes a") && p.Contains(nameof(Unreadable)));
        SemanticFactShapes.TotalityProblems([typeof(Func<int>)], []).Should().Contain(p => p.Contains("no rule writes a System.Func"));
        SemanticFactShapes.TotalityProblems(SemanticFactShapes.Roots, [.. OpenSlots, "Gone.Field"])
            .Should().ContainSingle().Which.Should().StartWith("Gone.Field: left out by a row that nothing reachable uses");

        var info = new SemanticInfo();
        var open = SemanticFactShapes.SlotsOf(typeof(SemanticInfo)).Single(s => s.Name == "_n6BodyDeclarations");
        ((System.Collections.IDictionary)open.Read(info)!).Add(new Unreadable(), Blank(SemanticFactShapes.ElementsOf(open.Type)!.Value.Value!));
        var record = () => SemanticFacts.OfObject(info, t => t);
        record.Should().Throw<InvalidOperationException>().WithMessage("*no rule writes a*Unreadable*");
    }

    private static List<string> StoresOf(Type type) => SemanticFactShapes.SlotsOf(type)
        .Where(s => s.Omitted is null && SemanticFactShapes.ShapeOf(s.Type) is SemanticFactShapes.Shape.Map or SemanticFactShapes.Shape.Sequence)
        .Select(s => s.Name).ToList();

    /// <summary>One entry in any store of the two holders shows, whatever the store is keyed by.</summary>
    [Theory]
    [InlineData(typeof(SemanticInfo))]
    [InlineData(typeof(SemanticBinding))]
    public void OneMoreEntryInAnyStore_ChangesTheText(Type holder)
    {
        var unseen = new List<string>();
        var stores = SemanticFactShapes.SlotsOf(holder).Where(s => s.Read(Activator.CreateInstance(holder)!) is System.Collections.IDictionary).ToList();
        stores.Select(s => s.Name).Should().Contain(holder == typeof(SemanticInfo) ? ["_expressionTypes", "_narrowedExpressionTypes"] : ["_codeGenInfo", "_variableTypes"]);
        foreach (var store in stores)
        {
            var instance = Activator.CreateInstance(holder)!;
            var before = SemanticFacts.OfObject(instance, t => t).Text;
            var dictionary = (System.Collections.IDictionary)store.Read(instance)!;
            var (key, value) = SemanticFactShapes.ElementsOf(dictionary.GetType())!.Value;
            dictionary.Add(Blank(key)!, Blank(value!));
            var after = SemanticFacts.OfObject(instance, t => t).Text;
            if (before == after || !after.Contains($"# {store.Owner}.{store.Name} (1)", StringComparison.Ordinal))
                unseen.Add(store.Name);
        }

        unseen.Should().BeEmpty();
    }

    /// <summary>An instance without values: the renderer has to write one, not to like it.</summary>
    private static object? Blank(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type == typeof(string))
            return "blank";
        if (type == typeof(object))
            return Blank(typeof(FunctionDef));
        if (type.IsInterface && type.IsGenericType)
            return Array.CreateInstance(type.GetGenericArguments()[0], 0) is var array && type.IsInstanceOfType(array)
                ? array : Activator.CreateInstance(typeof(HashSet<>).MakeGenericType(type.GetGenericArguments()));
        if (type.IsAbstract || type.IsInterface)
            type = type.Assembly.GetTypes().First(t => !t.IsAbstract && !t.IsGenericType && type.IsAssignableFrom(t));
        return type.GetConstructor(Type.EmptyTypes) is not null ? Activator.CreateInstance(type) : RuntimeHelpers.GetUninitializedObject(type);
    }

    private static readonly string FactProgram = """
        class Shape:
            sides: int

            def __init__(self, sides: int):
                self.sides = sides

            def grow(self, by: int = 1) -> int:
                return self.sides + by

        def main():
            shapes: list[Shape] = [Shape(3), Shape(4)]
            print([s.grow() for s in shapes])
        """;

    /// <summary>
    /// Every field that a symbol, a type or a lowered node of a compiled program holds is written: a changed value
    /// changes the text. The values are changed where they lie, through the same fields the renderer reads.
    /// </summary>
    [Fact]
    public void AChangedFieldOfASymbolOrALoweredNode_ChangesTheText()
    {
        using var workspace = new Workspace();
        var path = Path.Combine(workspace.Sources, "facts.spy");
        Directory.CreateDirectory(workspace.Sources);
        File.WriteAllText(path, FactProgram);
        var compiler = new ProjectCompiler(NullLogger.Instance, workspace.NewRegistry([CoreReference]), ProjectCompilerOptions.Default);
        var config = SyntheticProject.BuildConfig(FactProgram, path, new CompilerOptions { References = [CoreReference] }, NullLogger.Instance);
        var model = compiler.Compile(config, CancellationToken.None, emitAssembly: false).ProjectModel!;
        model.IrCompilation.Should().NotBeNull();

        string Text() => SemanticFacts.Of(model, [], t => t).Text;
        var before = Text();
        Text().Should().Be(before);

        var shape = (TypeSymbol)model.GlobalSymbols!.GetModuleScope("facts")!.Lookup("Shape")!;
        object[] holders =
        [
            shape, shape.Fields[0], shape.Methods.First(m => m.Name == "grow"),
            model.IrCompilation!.Modules[0].Body[0],
        ];
        var tried = new List<string>();
        foreach (var holder in holders)
        {
            foreach (var slot in SemanticFactShapes.SlotsOf(holder.GetType()).Where(s => s is { Omitted: null, Field: not null }))
            {
                var old = slot.Field!.GetValue(holder);
                object? other = slot.Type switch
                {
                    var t when t == typeof(string) => old + "x",
                    var t when t == typeof(bool) => !(bool)old!,
                    var t when t == typeof(int) || t == typeof(int?) => (old as int? ?? 0) + 7,
                    var t when t == typeof(bool?) => old is null ? false : null,
                    var t when t.IsEnum => Enum.GetValues(t).Cast<object>().First(v => !v.Equals(old)),
                    _ => null,
                };
                if (other is null && old is null)
                    continue;
                slot.Field.SetValue(holder, other);
                Text().Should().NotBe(before, $"{holder.GetType().Name}.{slot.Name} changed");
                slot.Field.SetValue(holder, old);
                tried.Add($"{holder.GetType().Name}.{slot.Name}");
            }
        }

        tried.Should().Contain(["TypeSymbol.DefiningModule", "VariableSymbol.Type", "FunctionSymbol.IsStatic", "IrOpaqueStatement.Ast"]);
        Text().Should().Be(before);
    }

    /// <summary>
    /// The generators of a lowered project are written once, from what the project says of each function. A table with
    /// the same content is not written again; one that says more, less or something else is.
    /// </summary>
    [Fact]
    public void ATableIsLeftOut_OnlyWhereAQuestionGivesTheSame()
    {
        using var workspace = new Workspace();
        var outcome = CompileSource("generators", "generators.spy", "def numbers() -> int:\n    yield 1\n\ndef main():\n    for n in numbers():\n        print(n)\n",
            Configuration.Default, [CoreReference], workspace);
        outcome.Detail!.Text.Should().Contain("# IrCompilation.IsGenerator (1)\nFunctionDef@1:1 = True\n")
            .And.Contain("# IrCompilation.GeneratorQualifiedName (1)\nFunctionDef@1:1 = \"numbers\"\n");

        var (one, two) = (new FunctionDef(), new FunctionDef());
        var yes = new Dictionary<object, object>(ReferenceEqualityComparer.Instance) { [one] = true };
        SemanticFacts.IsAnswered(new HashSet<FunctionDef>(ReferenceEqualityComparer.Instance) { one }, yes).Should().BeTrue();
        SemanticFacts.IsAnswered(new HashSet<FunctionDef>(ReferenceEqualityComparer.Instance) { two }, yes).Should().BeFalse();
        SemanticFacts.IsAnswered(new HashSet<FunctionDef>(ReferenceEqualityComparer.Instance) { one, two }, yes).Should().BeFalse();
        SemanticFacts.IsAnswered(new HashSet<FunctionDef>(), yes).Should().BeFalse();
        var named = new Dictionary<object, object>(ReferenceEqualityComparer.Instance) { [one] = "one" };
        SemanticFacts.IsAnswered(new Dictionary<FunctionDef, string>(ReferenceEqualityComparer.Instance) { [one] = "one" }, named).Should().BeTrue();
        SemanticFacts.IsAnswered(new Dictionary<FunctionDef, string>(ReferenceEqualityComparer.Instance) { [one] = "other" }, named).Should().BeFalse();
    }

    /// <summary>
    /// An import under another name makes several symbols that read alike, and a store that goes by a symbol's hash holds
    /// them in another order in every process. The import that made each tells them apart, whichever store comes first.
    /// </summary>
    [Theory]
    [InlineData("imported")]
    [InlineData("members of the imported")]
    [InlineData("members of another key")]
    public void SymbolsThatReadAlike_AreNamedByTheProgram_NotByTheirHash(string what)
    {
        string Once()
        {
            var copies = Enumerable.Range(0, 6).Select(_ => new VariableSymbol { Name = "Again", DeclaringFilePath = "lib.spy", DeclarationLine = 1, DeclarationColumn = 1 }).ToList();
            var hosts = copies.Select((c, i) => new TypeSymbol { Name = what == "members of another key" ? $"Host{i}" : "Host", DeclaringFilePath = "lib.spy", DeclarationLine = 1, Fields = [c] }).ToList();
            var binding = new SemanticBinding();
            foreach (var copy in copies)
                binding.SetCodeGenInfo(copy, new CodeGenInfo { CSharpName = "Again", OriginalName = "Again" });
            if (what == "members of another key")
                hosts.ForEach(h => binding.SetCodeGenInfo(h, new CodeGenInfo { CSharpName = h.Name, OriginalName = h.Name }));
            else
                binding.SetReExportedSymbols(new FromImportStatement { Module = "lib", LineStart = 1 }, copies.Select((c, i) => (Name: $"name{i}", Symbol: what == "imported" ? c : (Symbol)hosts[i])).ToDictionary(s => s.Name, s => s.Symbol));
            copies.Zip([SemanticType.Int, SemanticType.Str, SemanticType.Bool]).ToList().ForEach(c => c.First.Type = c.Second);
            return SemanticFacts.OfObject(binding, t => t).Text;
        }

        Enumerable.Range(0, 20).Select(_ => Once()).Distinct().Should().ContainSingle();
    }

    [Fact]
    public void ACompilationThatFails_StillHasItsFacts()
    {
        using var workspace = new Workspace();
        var outcome = CompileSource("failing", "failing.spy", FactProgram + "\n    y: int = \"no\"\n", Configuration.Default, [CoreReference], workspace);
        outcome.Units.Should().BeEmpty();
        outcome.Detail!.Reported.Should().Contain(d => d.IsError);
        outcome.Detail.Text.Should().Contain("# SemanticInfo._expressionTypes (").And.Contain("symbol Type Shape@").And.Contain("== log").And.Contain("reported Error");
    }

    /// <summary>How much of the table was merged goes by hash, with and without an error limit that cuts the conflict's report.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void ATableWhoseMergeStoppedAtAConflict_IsLeftOut(int maxErrors)
    {
        using var workspace = new Workspace();
        Directory.CreateDirectory(workspace.Sources);
        File.WriteAllText(Path.Combine(workspace.Sources, "lib.spy"), "class K:\n    pass\n\nclass Box[T]:\n    pass\n\nclass B:\n    pass\n\nclass C(Box[K]):\n    pass\n");
        File.WriteAllText(Path.Combine(workspace.Sources, ProbeEntryFile), "from lib import B, C\n\ndef main():\n    x: object = B() if True else C()\n");
        var outcome = CompileDirectory(workspace.Sources, ProbeEntryFile, Configuration.Default with { MaxErrors = maxErrors, WarningsAsErrors = maxErrors > 0 }, [CoreReference], workspace);
        outcome.Detail!.Text.Should().Contain("# SemanticInfo._typeAnnotations (merged as far as a conflict)");
    }

    /// <summary>Compare names the store, the key and both values.</summary>
    [Fact]
    public void ADifferenceInOneFact_IsNamedByStoreAndKey()
    {
        using var workspace = new Workspace();
        EmitRecord Record(string name, string facts)
        {
            var record = Synthetic(workspace, name, name);
            var writer = new RecordWriter(Path.Combine(workspace.Sources, name));
            foreach (var (id, input) in record.Inputs)
            {
                var text = $"{SampleUnit}=== facts {HashOf(facts)}\n";
                writer.Add(id, new Result(input with { Hash = HashOf(text), Facts = HashOf(facts) }, text, RequiredSeen) { Detail = new Detail(facts, new Dictionary<string, string>(), []) });
            }

            return writer.Complete(FullScope) with { Assembly = name, Sources = record.Sources.Count == 0 ? [] : new(EmitRecord.SourceControls.ToDictionary(s => s, _ => name)) };
        }

        var one = Record("one", "== SemanticInfo\n# SemanticInfo._expressionTypes (1)\nName@1:1 = int\n== log\ninfo x\n");
        var two = Record("two", "== SemanticInfo\n# SemanticInfo._expressionTypes (1)\nName@1:1 = str\n== log\ninfo x\n");
        var comparison = Compare(one, two, sameCompiler: false);
        comparison.Problems.Should().BeEmpty();
        comparison.Differing.Should().HaveSameCount(AllGroups);
        comparison.FullReport().Should().Contain("[store SemanticInfo._expressionTypes]").And.Contain("-Name@1:1 = int\n+Name@1:1 = str\n")
            .And.Contain("channel store SemanticInfo._expressionTypes: " + AllGroups.Length);

        File.Delete(EmitRecord.FactsPathOf(two.Directory, two.Inputs.First().Value.Facts!));
        two.Problems("two", requireFull: true).Should().ContainSingle().Which.Should().Contain("facts");
    }
}
