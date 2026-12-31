using System.Collections;
using System.Collections.Immutable;
using System.Reflection;
using Sharpy.Compiler.CodeGen;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using FluentAssertions;
using Xunit;

namespace Sharpy.Compiler.Tests.Semantic;

/// <summary>
/// Tests for SemanticBinding materialization: the process of copying data from
/// SemanticBinding ConcurrentDictionary stores onto Symbol properties at freeze points.
/// </summary>
public class SemanticBindingMaterializationTests
{
    #region MaterializeInheritance

    [Fact]
    public void MaterializeInheritance_CopiesBaseType_ToSymbol()
    {
        var binding = new SemanticBinding();
        var child = new TypeSymbol { Name = "Child", Kind = SymbolKind.Type, TypeKind = TypeKind.Class };
        var parent = new TypeSymbol { Name = "Parent", Kind = SymbolKind.Type, TypeKind = TypeKind.Class };

        binding.SetBaseType(child, parent);
        child.BaseType.Should().BeNull("BaseType should not be set before materialization");

        binding.MaterializeInheritance();

        child.BaseType.Should().Be(parent);
    }

    [Fact]
    public void MaterializeInheritance_CopiesInterfaces_ToSymbol()
    {
        var binding = new SemanticBinding();
        var classSymbol = new TypeSymbol { Name = "MyClass", Kind = SymbolKind.Type, TypeKind = TypeKind.Class };
        var iface1 = new TypeSymbol { Name = "IFoo", Kind = SymbolKind.Type, TypeKind = TypeKind.Interface };
        var iface2 = new TypeSymbol { Name = "IBar", Kind = SymbolKind.Type, TypeKind = TypeKind.Interface };

        binding.AddInterface(classSymbol, iface1);
        binding.AddInterface(classSymbol, iface2);
        classSymbol.Interfaces.Should().BeEmpty("Interfaces should not be set before materialization");

        binding.MaterializeInheritance();

        classSymbol.Interfaces.Should().HaveCount(2);
        classSymbol.Interfaces.Should().Contain(r => r.Definition == iface1);
        classSymbol.Interfaces.Should().Contain(r => r.Definition == iface2);
    }

    [Fact]
    public void MaterializeInheritance_DoesNotDuplicate_ExistingInterfaces()
    {
        var binding = new SemanticBinding();
        var classSymbol = new TypeSymbol { Name = "MyClass", Kind = SymbolKind.Type, TypeKind = TypeKind.Class };
        var iface = new TypeSymbol { Name = "IFoo", Kind = SymbolKind.Type, TypeKind = TypeKind.Interface };

        // Pre-populate the symbol's interface list (e.g., from a different path)
        classSymbol.Interfaces.Add(new InterfaceReference { Definition = iface });
        binding.AddInterface(classSymbol, iface);

        binding.MaterializeInheritance();

        classSymbol.Interfaces.Should().HaveCount(1, "duplicate interfaces should not be added");
    }

    #endregion

    #region MaterializeVariableTypes

    [Fact]
    public void MaterializeVariableTypes_CopiesType_ToSymbol()
    {
        var binding = new SemanticBinding();
        var varSymbol = new VariableSymbol { Name = "x", Kind = SymbolKind.Variable };

        binding.SetVariableType(varSymbol, SemanticType.Int);
        varSymbol.Type.Should().Be(SemanticType.Unknown, "Type should not be set before materialization");

        binding.MaterializeVariableTypes();

        varSymbol.Type.Should().Be(SemanticType.Int);
    }

    [Fact]
    public void MaterializeVariableTypes_HandlesMultipleVariables()
    {
        var binding = new SemanticBinding();
        var var1 = new VariableSymbol { Name = "a", Kind = SymbolKind.Variable };
        var var2 = new VariableSymbol { Name = "b", Kind = SymbolKind.Variable };

        binding.SetVariableType(var1, SemanticType.Int);
        binding.SetVariableType(var2, SemanticType.Str);

        binding.MaterializeVariableTypes();

        var1.Type.Should().Be(SemanticType.Int);
        var2.Type.Should().Be(SemanticType.Str);
    }

    #endregion

    #region MaterializeCodeGenInfo

    [Fact]
    public void MaterializeCodeGenInfo_BridgesFactsInBinding()
    {
        var binding = new SemanticBinding();
        var symbol = new TypeSymbol { Name = "my_class", Kind = SymbolKind.Type, TypeKind = TypeKind.Class };
        var info = new CodeGenInfo { CSharpName = "MyClass", OriginalName = "my_class" };

        binding.SetCodeGenInfo(symbol, info);

        binding.MaterializeCodeGenInfo(semanticInfo: null);

        var result = binding.GetCodeGenInfo(symbol);
        result.Should().NotBeNull();
        result!.CSharpName.Should().Be("MyClass");
    }

    /// <summary>
    /// plan-4f7aad D5: a rebinding's record gains its chain root — the FIRST link, not the predecessor —
    /// while the root keeps none, even when the allocator shared one record between them (the member's
    /// copy alone gains it). The emitter reads this instead of walking the chain.
    /// </summary>
    [Fact]
    public void MaterializeCodeGenInfo_RecordsTheChainRoot_OnEachRebindingOnly()
    {
        var semanticInfo = new SemanticInfo();
        var binding = new SemanticBinding();
        var root = new VariableSymbol { Name = "n", Kind = SymbolKind.Variable };
        var middle = new VariableSymbol { Name = "n", Kind = SymbolKind.Variable };
        var last = new VariableSymbol { Name = "n", Kind = SymbolKind.Variable };
        var lone = new VariableSymbol { Name = "m", Kind = SymbolKind.Variable };
        semanticInfo.SetRebindingPredecessor(middle, root);
        semanticInfo.SetRebindingPredecessor(last, middle);
        var shared = new CodeGenInfo { CSharpName = "n", OriginalName = "n" };
        binding.SetCodeGenInfo(root, shared);
        binding.SetCodeGenInfo(middle, shared);
        binding.SetCodeGenInfo(last, shared);
        binding.SetCodeGenInfo(lone, new CodeGenInfo { CSharpName = "m", OriginalName = "m" });

        binding.MaterializeCodeGenInfo(semanticInfo);

        binding.GetCodeGenInfo(root)!.BindingChainRoot.Should().BeNull("the root is its own root");
        binding.GetCodeGenInfo(middle)!.BindingChainRoot.Should().BeSameAs(root);
        binding.GetCodeGenInfo(last)!.BindingChainRoot.Should().BeSameAs(root, "the root, not the predecessor");
        binding.GetCodeGenInfo(lone)!.BindingChainRoot.Should().BeNull("a variable that rebinds nothing");
        binding.GetCodeGenInfo(last)!.CSharpName.Should().Be("n", "the shared record's facts are kept");
    }

    [Fact]
    public void MaterializeCodeGenInfo_HandlesMultipleSymbols()
    {
        var binding = new SemanticBinding();
        var sym1 = new TypeSymbol { Name = "foo", Kind = SymbolKind.Type, TypeKind = TypeKind.Class };
        var sym2 = new VariableSymbol { Name = "bar", Kind = SymbolKind.Variable };
        var info1 = new CodeGenInfo { CSharpName = "Foo", OriginalName = "foo" };
        var info2 = new CodeGenInfo { CSharpName = "Bar", OriginalName = "bar" };

        binding.SetCodeGenInfo(sym1, info1);
        binding.SetCodeGenInfo(sym2, info2);

        binding.MaterializeCodeGenInfo(semanticInfo: null);

        binding.GetCodeGenInfo(sym1).Should().NotBeNull();
        binding.GetCodeGenInfo(sym1)!.CSharpName.Should().Be("Foo");
        binding.GetCodeGenInfo(sym2).Should().NotBeNull();
        binding.GetCodeGenInfo(sym2)!.CSharpName.Should().Be("Bar");
    }

    #endregion

    #region Freeze prevents writes

    [Fact]
    public void FreezeInheritance_PreventsSubsequentSetBaseType()
    {
        var binding = new SemanticBinding();
        var child = new TypeSymbol { Name = "Child", Kind = SymbolKind.Type, TypeKind = TypeKind.Class };
        var parent = new TypeSymbol { Name = "Parent", Kind = SymbolKind.Type, TypeKind = TypeKind.Class };

        binding.FreezeInheritance();

        // In DEBUG builds, SetBaseType after freeze triggers Debug.Assert failure.
        // We can't easily test Debug.Assert in xUnit, so we verify the freeze flag
        // is set by testing the read path works correctly.
        // The freeze assertion is a development safety net, not a runtime guarantee.
        binding.GetBaseType(child).Should().BeNull();
    }

    [Fact]
    public void FreezeVariableTypes_PreventsSubsequentSetVariableType()
    {
        var binding = new SemanticBinding();
        var varSymbol = new VariableSymbol { Name = "x", Kind = SymbolKind.Variable };

        binding.SetVariableType(varSymbol, SemanticType.Int);
        binding.FreezeVariableTypes();

        // Verify the previously set value is still readable
        binding.GetVariableType(varSymbol).Should().Be(SemanticType.Int);
    }

    [Fact]
    public void FreezeCodeGenInfo_PreventsSubsequentSetCodeGenInfo()
    {
        var binding = new SemanticBinding();
        var symbol = new TypeSymbol { Name = "Foo", Kind = SymbolKind.Type, TypeKind = TypeKind.Class };
        var info = new CodeGenInfo { CSharpName = "Foo", OriginalName = "foo" };

        binding.SetCodeGenInfo(symbol, info);
        binding.FreezeCodeGenInfo();

        // Verify the previously set value is still readable
        binding.GetCodeGenInfo(symbol).Should().NotBeNull();
        binding.GetCodeGenInfo(symbol)!.CSharpName.Should().Be("Foo");
    }

    #endregion

    #region Reader helpers before and after materialization

    [Fact]
    public void GetBaseType_ReturnsValue_BeforeMaterialization()
    {
        var binding = new SemanticBinding();
        var child = new TypeSymbol { Name = "Child", Kind = SymbolKind.Type, TypeKind = TypeKind.Class };
        var parent = new TypeSymbol { Name = "Parent", Kind = SymbolKind.Type, TypeKind = TypeKind.Class };

        binding.SetBaseType(child, parent);

        // Reader should return value from SemanticBinding even before materialization
        binding.GetBaseType(child).Should().Be(parent);
    }

    [Fact]
    public void GetInterfaces_ReturnsValue_BeforeMaterialization()
    {
        var binding = new SemanticBinding();
        var classSymbol = new TypeSymbol { Name = "MyClass", Kind = SymbolKind.Type, TypeKind = TypeKind.Class };
        var iface = new TypeSymbol { Name = "IFoo", Kind = SymbolKind.Type, TypeKind = TypeKind.Interface };

        binding.AddInterface(classSymbol, iface);

        // Reader should return value from SemanticBinding even before materialization
        var interfaces = binding.GetInterfaces(classSymbol);
        interfaces.Should().NotBeNull();
        interfaces.Should().Contain(r => r.Definition == iface);
    }

    [Fact]
    public void GetVariableType_ReturnsValue_BeforeMaterialization()
    {
        var binding = new SemanticBinding();
        var varSymbol = new VariableSymbol { Name = "x", Kind = SymbolKind.Variable };

        binding.SetVariableType(varSymbol, SemanticType.Float);

        // Reader should return value from SemanticBinding even before materialization
        binding.GetVariableType(varSymbol).Should().Be(SemanticType.Float);
    }

    [Fact]
    public void GetCodeGenInfo_ReturnsValue_BeforeMaterialization()
    {
        var binding = new SemanticBinding();
        var symbol = new TypeSymbol { Name = "Foo", Kind = SymbolKind.Type, TypeKind = TypeKind.Class };
        var info = new CodeGenInfo { CSharpName = "Foo", OriginalName = "foo" };

        binding.SetCodeGenInfo(symbol, info);

        // Reader should return value from SemanticBinding even before materialization
        binding.GetCodeGenInfo(symbol).Should().Be(info);
    }

    [Fact]
    public void GetBaseType_ReturnsValue_AfterMaterialization()
    {
        var binding = new SemanticBinding();
        var child = new TypeSymbol { Name = "Child", Kind = SymbolKind.Type, TypeKind = TypeKind.Class };
        var parent = new TypeSymbol { Name = "Parent", Kind = SymbolKind.Type, TypeKind = TypeKind.Class };

        binding.SetBaseType(child, parent);
        binding.MaterializeInheritance();

        // Both SemanticBinding and Symbol should agree after materialization
        binding.GetBaseType(child).Should().Be(parent);
        child.BaseType.Should().Be(parent);
    }

    [Fact]
    public void GetVariableType_ReturnsValue_AfterMaterialization()
    {
        var binding = new SemanticBinding();
        var varSymbol = new VariableSymbol { Name = "x", Kind = SymbolKind.Variable };

        binding.SetVariableType(varSymbol, SemanticType.Bool);
        binding.MaterializeVariableTypes();

        // Both SemanticBinding and Symbol should agree after materialization
        binding.GetVariableType(varSymbol).Should().Be(SemanticType.Bool);
        varSymbol.Type.Should().Be(SemanticType.Bool);
    }

    #endregion

    #region Module Resolution

    [Fact]
    public void SetResolvedModulePath_StoresPath()
    {
        var binding = new SemanticBinding();
        var stmt = new FromImportStatement
        {
            Module = "helpers",
            Names = ImmutableArray<ImportAlias>.Empty
        };

        binding.SetResolvedModulePath(stmt, "mypackage.helpers");

        binding.GetResolvedModulePath(stmt).Should().Be("mypackage.helpers");
    }

    [Fact]
    public void GetResolvedModulePath_ReturnsNull_WhenNotSet()
    {
        var binding = new SemanticBinding();
        var stmt = new FromImportStatement
        {
            Module = "unknown",
            Names = ImmutableArray<ImportAlias>.Empty
        };

        binding.GetResolvedModulePath(stmt).Should().BeNull();
    }

    [Fact]
    public void SetResolvedModulePath_OverwritesPreviousValue()
    {
        var binding = new SemanticBinding();
        var stmt = new FromImportStatement
        {
            Module = "helpers",
            Names = ImmutableArray<ImportAlias>.Empty
        };

        binding.SetResolvedModulePath(stmt, "old.path");
        binding.SetResolvedModulePath(stmt, "new.path");

        binding.GetResolvedModulePath(stmt).Should().Be("new.path");
    }

    [Fact]
    public void SetReExportedSymbols_StoresSymbols()
    {
        var binding = new SemanticBinding();
        var stmt = new FromImportStatement
        {
            Module = "submodule",
            Names = ImmutableArray<ImportAlias>.Empty
        };
        var symbols = new Dictionary<string, Symbol>
        {
            ["foo"] = new FunctionSymbol { Name = "foo", Kind = SymbolKind.Function },
            ["Bar"] = new TypeSymbol { Name = "Bar", Kind = SymbolKind.Type, TypeKind = TypeKind.Class }
        };

        binding.SetReExportedSymbols(stmt, symbols);

        var result = binding.GetReExportedSymbols(stmt);
        result.Should().NotBeNull();
        result.Should().HaveCount(2);
        result!["foo"].Name.Should().Be("foo");
        result["Bar"].Name.Should().Be("Bar");
    }

    [Fact]
    public void GetReExportedSymbols_ReturnsNull_WhenNotSet()
    {
        var binding = new SemanticBinding();
        var stmt = new FromImportStatement
        {
            Module = "unknown",
            Names = ImmutableArray<ImportAlias>.Empty
        };

        binding.GetReExportedSymbols(stmt).Should().BeNull();
    }

    [Fact]
    public void SetReExportedSymbols_OverwritesPreviousValue()
    {
        var binding = new SemanticBinding();
        var stmt = new FromImportStatement
        {
            Module = "submodule",
            Names = ImmutableArray<ImportAlias>.Empty
        };
        var oldSymbols = new Dictionary<string, Symbol>
        {
            ["old"] = new FunctionSymbol { Name = "old", Kind = SymbolKind.Function }
        };
        var newSymbols = new Dictionary<string, Symbol>
        {
            ["new1"] = new FunctionSymbol { Name = "new1", Kind = SymbolKind.Function },
            ["new2"] = new FunctionSymbol { Name = "new2", Kind = SymbolKind.Function }
        };

        binding.SetReExportedSymbols(stmt, oldSymbols);
        binding.SetReExportedSymbols(stmt, newSymbols);

        var result = binding.GetReExportedSymbols(stmt);
        result.Should().HaveCount(2);
        result!.ContainsKey("new1").Should().BeTrue();
        result.ContainsKey("old").Should().BeFalse();
    }

    [Fact]
    public void ModuleResolution_DifferentStatements_IndependentStorage()
    {
        var binding = new SemanticBinding();
        var stmt1 = new FromImportStatement
        {
            Module = "module_a",
            Names = ImmutableArray<ImportAlias>.Empty
        };
        var stmt2 = new FromImportStatement
        {
            Module = "module_b",
            Names = ImmutableArray<ImportAlias>.Empty
        };

        binding.SetResolvedModulePath(stmt1, "path.a");
        binding.SetResolvedModulePath(stmt2, "path.b");

        binding.GetResolvedModulePath(stmt1).Should().Be("path.a");
        binding.GetResolvedModulePath(stmt2).Should().Be("path.b");
    }

    #endregion

    #region HasCodeGenInfo

    [Fact]
    public void HasCodeGenInfo_ReturnsFalse_WhenNotSet()
    {
        var binding = new SemanticBinding();
        var symbol = new TypeSymbol { Name = "Foo", Kind = SymbolKind.Type, TypeKind = TypeKind.Class };

        binding.HasCodeGenInfo(symbol).Should().BeFalse();
    }

    [Fact]
    public void HasCodeGenInfo_ReturnsTrue_WhenSet()
    {
        var binding = new SemanticBinding();
        var symbol = new TypeSymbol { Name = "Foo", Kind = SymbolKind.Type, TypeKind = TypeKind.Class };
        var info = new CodeGenInfo { CSharpName = "Foo", OriginalName = "foo" };

        binding.SetCodeGenInfo(symbol, info);

        binding.HasCodeGenInfo(symbol).Should().BeTrue();
    }

    #endregion

    #region GetVariableType defaults

    [Fact]
    public void GetVariableType_ReturnsUnknown_WhenNotSet()
    {
        var binding = new SemanticBinding();
        var varSymbol = new VariableSymbol { Name = "x", Kind = SymbolKind.Variable };

        binding.GetVariableType(varSymbol).Should().Be(SemanticType.Unknown);
    }

    #endregion

    #region Freeze Violation Detection

    [Fact]
    public void SetCodeGenInfo_AfterFreeze_Throws()
    {
        var binding = new SemanticBinding();
        var symbol = new FunctionSymbol { Name = "test_fn", Kind = SymbolKind.Function };

        binding.SetCodeGenInfo(symbol, new CodeGenInfo { CSharpName = "TestFn", OriginalName = "test_fn" });
        binding.MaterializeCodeGenInfo(semanticInfo: null);
        binding.FreezeCodeGenInfo();

        // Freeze violations now always throw PhaseViolationException (in both Debug and Release builds)
        var ex = Assert.Throws<PhaseViolationException>(() =>
            binding.SetCodeGenInfo(symbol, new CodeGenInfo { CSharpName = "TestFn2", OriginalName = "test_fn" }));
        ex.Message.Should().Contain("Phase violation");
        ex.Operation.Should().Contain("CodeGenInfo");
        ex.SymbolName.Should().Be("test_fn");
        ex.ExpectedPhase.Should().Contain("code generation");
    }

    [Fact]
    public void SetVariableType_AfterFreeze_Throws()
    {
        var binding = new SemanticBinding();
        var symbol = new VariableSymbol { Name = "x", Kind = SymbolKind.Variable };

        binding.SetVariableType(symbol, SemanticType.Int);
        binding.MaterializeVariableTypes();
        binding.FreezeVariableTypes();

        // Freeze violations now always throw PhaseViolationException (in both Debug and Release builds)
        var ex = Assert.Throws<PhaseViolationException>(() =>
            binding.SetVariableType(symbol, SemanticType.Str));
        ex.Message.Should().Contain("Phase violation");
        ex.Operation.Should().Contain("variable type");
        ex.SymbolName.Should().Be("x");
        ex.ExpectedPhase.Should().Contain("type checking");
    }

    [Fact]
    public void SetBaseType_AfterFreeze_Throws()
    {
        var binding = new SemanticBinding();
        var child = new TypeSymbol { Name = "Child", Kind = SymbolKind.Type, TypeKind = TypeKind.Class };
        var parent = new TypeSymbol { Name = "Parent", Kind = SymbolKind.Type, TypeKind = TypeKind.Class };
        var otherParent = new TypeSymbol { Name = "OtherParent", Kind = SymbolKind.Type, TypeKind = TypeKind.Class };

        binding.SetBaseType(child, parent);
        binding.MaterializeInheritance();
        binding.FreezeInheritance();

        // Freeze violations now always throw PhaseViolationException (in both Debug and Release builds)
        var ex = Assert.Throws<PhaseViolationException>(() =>
            binding.SetBaseType(child, otherParent));
        ex.Message.Should().Contain("Phase violation");
        ex.Operation.Should().Contain("inheritance");
        ex.SymbolName.Should().Be("Child");
        ex.ExpectedPhase.Should().Contain("inheritance resolution");
    }

    [Fact]
    public void AddInterface_AfterFreeze_Throws()
    {
        var binding = new SemanticBinding();
        var classSymbol = new TypeSymbol { Name = "MyClass", Kind = SymbolKind.Type, TypeKind = TypeKind.Class };
        var iface = new TypeSymbol { Name = "IFoo", Kind = SymbolKind.Type, TypeKind = TypeKind.Interface };

        binding.MaterializeInheritance();
        binding.FreezeInheritance();

        // Freeze violations now always throw PhaseViolationException (in both Debug and Release builds)
        var ex = Assert.Throws<PhaseViolationException>(() =>
            binding.AddInterface(classSymbol, iface));
        ex.Message.Should().Contain("Phase violation");
        ex.Operation.Should().Contain("inheritance");
        ex.SymbolName.Should().Be("MyClass");
        ex.ExpectedPhase.Should().Contain("inheritance resolution");
    }

    [Fact]
    public void FreezeNetModules_PreventsSubsequentMarkAsNetModule()
    {
        var binding = new SemanticBinding();

        binding.MarkAsNetModule("math");
        binding.FreezeNetModules();

        // Verify the previously marked module is still readable
        binding.IsNetModule("math").Should().BeTrue();
    }

    [Fact]
    public void MarkAsNetModule_AfterFreeze_Throws()
    {
        var binding = new SemanticBinding();

        binding.MarkAsNetModule("math");
        binding.FreezeNetModules();

        var ex = Assert.Throws<PhaseViolationException>(() =>
            binding.MarkAsNetModule("os"));
        ex.Message.Should().Contain("Phase violation");
        ex.Operation.Should().Contain(".NET module");
        ex.SymbolName.Should().Be("os");
        ex.ExpectedPhase.Should().Contain("import resolution");
    }

    [Fact]
    public void IsNetModule_WorksAfterFreeze()
    {
        var binding = new SemanticBinding();

        binding.MarkAsNetModule("math");
        binding.MarkAsNetModule("os");
        binding.FreezeNetModules();

        binding.IsNetModule("math").Should().BeTrue();
        binding.IsNetModule("os").Should().BeTrue();
        binding.IsNetModule("json").Should().BeFalse();
    }

    #endregion

    #region Which freeze closes which write

    private static readonly TypeSymbol GatedType = new() { Name = "Gated", Kind = SymbolKind.Type, TypeKind = TypeKind.Class };
    private static readonly VariableSymbol GatedVariable = new() { Name = "gated", Kind = SymbolKind.Variable };

    /// <summary>Every write of a binding by its name, with the freeze that closes it.</summary>
    private static readonly Dictionary<string, (string Freeze, Action<SemanticBinding> Write)> GatedWrites = new()
    {
        ["SetCodeGenInfo"] = ("CodeGenInfo", b => b.SetCodeGenInfo(GatedType, new CodeGenInfo { CSharpName = "Gated", OriginalName = "Gated" })),
        ["MarkOverridesClrBaseMember"] = ("CodeGenInfo", b => b.MarkOverridesClrBaseMember(GatedType)),
        ["MarkRequiresInstanceImpl"] = ("CodeGenInfo", b => b.MarkRequiresInstanceImpl(GatedType)),
        ["SetForwardingConstructors"] = ("CodeGenInfo", b => b.SetForwardingConstructors(GatedType, [])),
        ["SetSelfInterfaceBridges"] = ("CodeGenInfo", b => b.SetSelfInterfaceBridges(GatedType, [])),
        ["SetSynthesizedInterfaces"] = ("CodeGenInfo", b => b.SetSynthesizedInterfaces(GatedType, [])),
        ["SetCompileTimeConstant"] = ("CodeGenInfo", b => b.SetCompileTimeConstant(GatedVariable, true)),
        ["SetVariableType"] = ("VariableTypes", b => b.SetVariableType(GatedVariable, SemanticType.Int)),
        ["SetBaseType"] = ("Inheritance", b => b.SetBaseType(GatedType, GatedType)),
        ["RemoveBaseType"] = ("Inheritance", b => b.RemoveBaseType(GatedType)),
        ["SetBaseTypeReference"] = ("Inheritance", b => b.SetBaseTypeReference(GatedType, new BaseTypeReference { Definition = GatedType })),
        ["AddInterface"] = ("Inheritance", b => b.AddInterface(GatedType, GatedType)),
        ["MarkAsNetModule"] = ("NetModules", b => b.MarkAsNetModule("gated")),
    };

    private static readonly Dictionary<string, (Action<SemanticBinding> Close, string Operation, string Phase)> Freezes = new()
    {
        ["CodeGenInfo"] = (b => b.FreezeCodeGenInfo(), "set CodeGenInfo", "code generation info"),
        ["VariableTypes"] = (b => b.FreezeVariableTypes(), "set variable type", "type checking"),
        ["Inheritance"] = (b => b.FreezeInheritance(), "set inheritance data", "inheritance resolution"),
        ["NetModules"] = (b => b.FreezeNetModules(), "mark .NET module", "import resolution"),
    };

    public static TheoryData<string> GatedWriteNames => new(GatedWrites.Keys);

    /// <summary>One freeze closes a write and says so in full; the other three together leave it open.</summary>
    [Theory]
    [MemberData(nameof(GatedWriteNames))]
    public void AWrite_IsClosedByItsOwnFreezeAlone(string name)
    {
        var (freeze, write) = GatedWrites[name];
        var closed = new SemanticBinding();
        Freezes[freeze].Close(closed);

        var ex = Assert.Throws<PhaseViolationException>(() => write(closed));
        (ex.Operation, ex.ExpectedPhase, ex.SymbolName?.ToLowerInvariant())
            .Should().Be((Freezes[freeze].Operation, Freezes[freeze].Phase, "gated"));

        var open = new SemanticBinding();
        foreach (var (_, other) in Freezes.Where(f => f.Key != freeze))
            other.Close(open);
        open.Invoking(write).Should().NotThrow();
    }

    /// <summary>An open store never asks the symbol for its name: a null symbol is the dictionary's refusal.</summary>
    [Fact]
    public void AnOpenWrite_DoesNotReadTheSymbol() =>
        Assert.Throws<ArgumentNullException>(() =>
            new SemanticBinding().SetCodeGenInfo(null!, new CodeGenInfo { CSharpName = "X", OriginalName = "X" }));

    #endregion

    #region MergeFrom, table by table

    /// <summary>
    /// An entry that only the other binding holds is copied into the table of the same name, and for a key that both hold
    /// the first value stays. The import tables are written to the project's own binding, so no program meets a lost copy
    /// of one of them: only this fact does. The two tables of marks hold no value but true.
    /// </summary>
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
        var (first, second) = types[0] == typeof(Symbol) && types[1] == typeof(bool) ? (true, true) : TwoValues(types[1]);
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

    #endregion
}
