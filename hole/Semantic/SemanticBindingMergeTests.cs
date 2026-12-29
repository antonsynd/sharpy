using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using FluentAssertions;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using Xunit;

namespace Sharpy.Compiler.Tests.Semantic;

/// <summary>
/// <see cref="SemanticBinding.MergeFrom"/>, table by table: an entry that only the other binding holds is copied into the
/// table of the same name, and for a key both hold the first value stays. The import tables are written to the project's
/// own binding, so no program meets a lost copy of one of them: only this fact does.
/// </summary>
public class SemanticBindingMergeTests
{
    [Theory]
    [InlineData("_clrBaseOverrides")]
    [InlineData("_requiresInstanceImpl")]
    [InlineData("_forwardingConstructors")]
    [InlineData("_selfInterfaceBridges")]
    [InlineData("_synthesizedInterfaces")]
    [InlineData("_compileTimeConstants")]
    [InlineData("_variableTypes")]
    [InlineData("_resolvedModulePaths")]
    [InlineData("_resolvedModuleFilePaths")]
    [InlineData("_reExportedSymbols")]
    [InlineData("_importChains")]
    [InlineData("_moduleHasSweep")]
    public void MergeFrom_CopiesWhatIsMissing_AndKeepsTheFirstValue(string table)
    {
        var field = typeof(SemanticBinding).GetField(table, BindingFlags.NonPublic | BindingFlags.Instance)!;
        var types = field.FieldType.GetGenericArguments();
        var (both, added) = (Key(types[0], "both"), Key(types[0], "added"));
        var (first, second) = TwoValues(types[1]);
        var (project, perFile) = (new SemanticBinding(), new SemanticBinding());
        ((IDictionary)field.GetValue(project)!)[both] = first;
        ((IDictionary)field.GetValue(perFile)!)[both] = second;
        ((IDictionary)field.GetValue(perFile)!)[added] = second;

        project.MergeFrom(perFile);

        var merged = (IDictionary)field.GetValue(project)!;
        merged.Count.Should().Be(2);
        merged[both].Should().Be(first);
        merged[added].Should().Be(second);
    }

    private static object Key(Type type, string name) =>
        type == typeof(string) ? name
        : type == typeof(VariableSymbol) || type == typeof(Symbol) ? new VariableSymbol { Name = name, Kind = SymbolKind.Variable }
        : new FromImportStatement { Module = name };

    private static (object First, object Second) TwoValues(Type type)
    {
        if (type == typeof(bool))
            return (true, false);
        if (type == typeof(string))
            return ("first", "second");
        if (type == typeof(SemanticType))
            return (SemanticType.Int, SemanticType.Str);
        if (type.IsInterface)
            return (Array.CreateInstance(type.GetGenericArguments()[0], 0), Array.CreateInstance(type.GetGenericArguments()[0], 1));
        if (type.GetConstructor(Type.EmptyTypes) is not null)
            return (Activator.CreateInstance(type)!, Activator.CreateInstance(type)!);
        return (Activator.CreateInstance(type, true, ConstIneligibilityCause.None, "first")!,
            Activator.CreateInstance(type, false, ConstIneligibilityCause.None, "second")!);
    }
}
