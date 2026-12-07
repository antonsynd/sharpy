using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Semantic.Registry;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Logging;
using Xunit;
using FluentAssertions;

namespace Sharpy.Compiler.Tests.Semantic;

public class CodeGenInfoComputerTests
{
    private (Module module, SymbolTable symbolTable, SemanticBinding semanticBinding) ParseAndResolve(string source)
    {
        var lexer = new global::Sharpy.Compiler.Lexer.Lexer(source, NullLogger.Instance);
        var tokens = lexer.TokenizeAll();
        var parser = new global::Sharpy.Compiler.Parser.Parser(tokens, NullLogger.Instance);
        var module = parser.ParseModule();

        var builtinRegistry = new BuiltinRegistry();
        var symbolTable = new SymbolTable(builtinRegistry);
        var semanticInfo = new SemanticInfo();
        var semanticBinding = new SemanticBinding();

        var nameResolver = new NameResolver(symbolTable, NullLogger.Instance, semanticBinding);
        nameResolver.ResolveDeclarations(module);
        nameResolver.ResolveInheritance();
        semanticBinding.MaterializeInheritance();

        // Run type checker to fully populate symbols
        var typeResolver = new TypeResolver(symbolTable, semanticInfo, NullLogger.Instance);
        var typeChecker = new TypeChecker(symbolTable, semanticInfo, typeResolver, NullLogger.Instance)
        {
            SemanticBinding = semanticBinding
        };
        typeChecker.CheckModule(module, isEntryPoint: false);
        semanticBinding.MaterializeVariableTypes();

        return (module, symbolTable, semanticBinding);
    }

    [Fact]
    public void ComputeForModule_ModuleLevelVariable_SetsPascalCaseName()
    {
        var source = @"
my_variable: int = 42
";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding);

        computer.ComputeForModule(module);
        semanticBinding.MaterializeCodeGenInfo(semanticInfo: null);

        var symbol = symbolTable.Lookup("my_variable") as VariableSymbol;
        symbol.Should().NotBeNull();
        var cgi = semanticBinding.GetCodeGenInfo(symbol!);
        cgi.Should().NotBeNull();
        cgi!.CSharpName.Should().Be("MyVariable");
        cgi.OriginalName.Should().Be("my_variable");
        cgi.IsModuleLevel.Should().BeTrue();
        cgi.IsConstant.Should().BeFalse();
    }

    [Fact]
    public void ComputeForModule_ModuleLevelVariable_WithUppercaseName_PreservesScreamingSnakeCase()
    {
        // ALL_CAPS names are treated as constants and preserve their SCREAMING_SNAKE_CASE
        // form (Python identity, .NET convention like Math.PI). See #702.
        var source = @"
MAX_VALUE: int = 100
";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding);

        computer.ComputeForModule(module);
        semanticBinding.MaterializeCodeGenInfo(semanticInfo: null);

        var symbol = symbolTable.Lookup("MAX_VALUE") as VariableSymbol;
        symbol.Should().NotBeNull();
        var cgi = semanticBinding.GetCodeGenInfo(symbol!);
        cgi.Should().NotBeNull();
        cgi!.CSharpName.Should().Be("MAX_VALUE");
        cgi.IsModuleLevel.Should().BeTrue();
        cgi.IsConstant.Should().BeFalse();
    }

    [Fact]
    public void ComputeForModule_ConstDeclaration_SetsConstantFlags()
    {
        // Using const keyword (if supported)
        var source = @"
const MY_CONST: int = 100
";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding);

        computer.ComputeForModule(module);
        semanticBinding.MaterializeCodeGenInfo(semanticInfo: null);

        var symbol = symbolTable.Lookup("MY_CONST") as VariableSymbol;
        symbol.Should().NotBeNull();
        var cgi = semanticBinding.GetCodeGenInfo(symbol!);
        cgi.Should().NotBeNull();
        cgi!.CSharpName.Should().Be("MY_CONST");
        cgi.IsModuleLevel.Should().BeTrue();
        cgi.IsConstant.Should().BeTrue();
    }

    [Fact]
    public void ComputeForModule_ClassDefinition_SetsPascalCaseName()
    {
        var source = @"
class my_class:
    pass
";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding);

        computer.ComputeForModule(module);
        semanticBinding.MaterializeCodeGenInfo(semanticInfo: null);

        var symbol = symbolTable.Lookup("my_class") as TypeSymbol;
        symbol.Should().NotBeNull();
        var cgi = semanticBinding.GetCodeGenInfo(symbol!);
        cgi.Should().NotBeNull();
        cgi!.CSharpName.Should().Be("MyClass");
    }

    [Fact]
    public void ComputeForModule_ClassWithPascalCaseName_PreservesName()
    {
        var source = @"
class MyClass:
    pass
";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding);

        computer.ComputeForModule(module);
        semanticBinding.MaterializeCodeGenInfo(semanticInfo: null);

        var symbol = symbolTable.Lookup("MyClass") as TypeSymbol;
        symbol.Should().NotBeNull();
        var cgi = semanticBinding.GetCodeGenInfo(symbol!);
        cgi.Should().NotBeNull();
        cgi!.CSharpName.Should().Be("MyClass");
    }

    [Fact]
    public void ComputeForModule_FunctionDefinition_SetsPascalCaseName()
    {
        var source = @"
def my_function() -> None:
    pass
";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding);

        computer.ComputeForModule(module);
        semanticBinding.MaterializeCodeGenInfo(semanticInfo: null);

        var symbol = symbolTable.Lookup("my_function") as FunctionSymbol;
        symbol.Should().NotBeNull();
        var cgi = semanticBinding.GetCodeGenInfo(symbol!);
        cgi.Should().NotBeNull();
        cgi!.CSharpName.Should().Be("MyFunction");
    }

    [Fact]
    public void ComputeForModule_Interface_PreservesExactName()
    {
        var source = @"
interface IMyInterface:
    def do_something(self) -> None: ...
";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding);

        computer.ComputeForModule(module);
        semanticBinding.MaterializeCodeGenInfo(semanticInfo: null);

        var symbol = symbolTable.Lookup("IMyInterface") as TypeSymbol;
        symbol.Should().NotBeNull();
        var cgi = semanticBinding.GetCodeGenInfo(symbol!);
        cgi.Should().NotBeNull();
        cgi!.CSharpName.Should().Be("IMyInterface");
    }

    [Fact]
    public void ComputeForModule_Struct_SetsPascalCaseName()
    {
        var source = @"
struct my_struct:
    x: int
";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding);

        computer.ComputeForModule(module);
        semanticBinding.MaterializeCodeGenInfo(semanticInfo: null);

        var symbol = symbolTable.Lookup("my_struct") as TypeSymbol;
        symbol.Should().NotBeNull();
        var cgi = semanticBinding.GetCodeGenInfo(symbol!);
        cgi.Should().NotBeNull();
        cgi!.CSharpName.Should().Be("MyStruct");
    }

    [Fact]
    public void ComputeForModule_Enum_SetsPascalCaseName()
    {
        var source = @"
enum color:
    RED
    GREEN
    BLUE
";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding);

        computer.ComputeForModule(module);
        semanticBinding.MaterializeCodeGenInfo(semanticInfo: null);

        var symbol = symbolTable.Lookup("color") as TypeSymbol;
        symbol.Should().NotBeNull();
        var cgi = semanticBinding.GetCodeGenInfo(symbol!);
        cgi.Should().NotBeNull();
        cgi!.CSharpName.Should().Be("Color");
    }

    [Fact]
    public void ComputeForModule_ClassField_SetsPascalCaseName()
    {
        var source = @"
class MyClass:
    my_field: int
";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding);

        computer.ComputeForModule(module);
        semanticBinding.MaterializeCodeGenInfo(semanticInfo: null);

        var typeSymbol = symbolTable.Lookup("MyClass") as TypeSymbol;
        typeSymbol.Should().NotBeNull();

        var fieldSymbol = typeSymbol!.Fields.FirstOrDefault(f => f.Name == "my_field");
        fieldSymbol.Should().NotBeNull();
        var cgi = semanticBinding.GetCodeGenInfo(fieldSymbol!);
        cgi.Should().NotBeNull();
        cgi!.CSharpName.Should().Be("MyField");
    }

    // ── RequiresPerInstanceDefault (#1684, R-A) ──────────────────────────────────────────────
    //
    // The ONE symbol-keyed fact P3.5's constructor lowering reads to decide between the
    // per-instance sentinel path and the unchanged GenerateParameterDefault path, without
    // re-deriving ConstantDefaultClassifier's verdict (CLAUDE.md Rule 2a). True iff the field has a
    // default AND ConstantPositionValidator's AdmissionTable.PerInstanceFieldDefault would admit it
    // as the mutable-collection family (list/dict/set literal, list()/dict()/set() call, or a
    // list/dict/set comprehension) for a NON-nullable field.

    [Fact]
    public void ComputeForModule_DataclassField_MutableListLiteralDefault_RequiresPerInstanceDefault()
    {
        var source = @"
@dataclass
class Bag:
    xs: list[int] = [1]
";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding);

        computer.ComputeForModule(module);
        semanticBinding.MaterializeCodeGenInfo(semanticInfo: null);

        var typeSymbol = symbolTable.Lookup("Bag") as TypeSymbol;
        typeSymbol.Should().NotBeNull();
        var fieldSymbol = typeSymbol!.Fields.FirstOrDefault(f => f.Name == "xs");
        fieldSymbol.Should().NotBeNull();
        var cgi = semanticBinding.GetCodeGenInfo(fieldSymbol!);
        cgi.Should().NotBeNull();
        cgi!.RequiresPerInstanceDefault.Should().BeTrue(
            "a list literal default is the mutable-collection family admitted by "
            + "AdmissionTable.PerInstanceFieldDefault");
    }

    [Fact]
    public void ComputeForModule_DataclassField_ListComprehensionDefault_RequiresPerInstanceDefault()
    {
        var source = @"
@dataclass
class Bag:
    xs: list[int] = [i for i in range(3)]
";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding);

        computer.ComputeForModule(module);
        semanticBinding.MaterializeCodeGenInfo(semanticInfo: null);

        var typeSymbol = symbolTable.Lookup("Bag") as TypeSymbol;
        typeSymbol.Should().NotBeNull();
        var fieldSymbol = typeSymbol!.Fields.FirstOrDefault(f => f.Name == "xs");
        fieldSymbol.Should().NotBeNull();
        var cgi = semanticBinding.GetCodeGenInfo(fieldSymbol!);
        cgi.Should().NotBeNull();
        cgi!.RequiresPerInstanceDefault.Should().BeTrue(
            "a list comprehension default is the mutable-collection family admitted by "
            + "AdmissionTable.PerInstanceFieldDefault, same as a literal (d06/c10)");
    }

    [Fact]
    public void ComputeForModule_DataclassField_PlainIntDefault_DoesNotRequirePerInstanceDefault()
    {
        var source = @"
@dataclass
class Bag:
    n: int = 5
";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding);

        computer.ComputeForModule(module);
        semanticBinding.MaterializeCodeGenInfo(semanticInfo: null);

        var typeSymbol = symbolTable.Lookup("Bag") as TypeSymbol;
        typeSymbol.Should().NotBeNull();
        var fieldSymbol = typeSymbol!.Fields.FirstOrDefault(f => f.Name == "n");
        fieldSymbol.Should().NotBeNull();
        var cgi = semanticBinding.GetCodeGenInfo(fieldSymbol!);
        cgi.Should().NotBeNull();
        cgi!.RequiresPerInstanceDefault.Should().BeFalse(
            "a literal int default is a compile-time constant — GenerateParameterDefault's "
            + "unchanged path, not the per-instance sentinel");
    }

    [Fact]
    public void ComputeForModule_DataclassField_NullableMutableDefault_DoesNotRequirePerInstanceDefault()
    {
        // R-A's nullable-field exception: ConstantPositionValidator refuses this with SPY0400
        // (the `arg ?? <default>` sentinel would collide with a caller-supplied None), so
        // compilation never reaches code generation for it — the fact must read false rather
        // than a value CodeGen must never act on.
        var source = @"
@dataclass
class Bag:
    xs: list[int] | None = [1]
";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding);

        computer.ComputeForModule(module);
        semanticBinding.MaterializeCodeGenInfo(semanticInfo: null);

        var typeSymbol = symbolTable.Lookup("Bag") as TypeSymbol;
        typeSymbol.Should().NotBeNull();
        var fieldSymbol = typeSymbol!.Fields.FirstOrDefault(f => f.Name == "xs");
        fieldSymbol.Should().NotBeNull();
        var cgi = semanticBinding.GetCodeGenInfo(fieldSymbol!);
        cgi.Should().NotBeNull();
        cgi!.RequiresPerInstanceDefault.Should().BeFalse(
            "a nullable-typed field keeps the SPY0400 refusal (R-A) instead of the per-instance "
            + "sentinel lowering");
    }

    [Fact]
    public void ComputeForModule_ClassMethod_SetsPascalCaseName()
    {
        var source = @"
class MyClass:
    def my_method(self) -> None:
        pass
";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding);

        computer.ComputeForModule(module);
        semanticBinding.MaterializeCodeGenInfo(semanticInfo: null);

        var typeSymbol = symbolTable.Lookup("MyClass") as TypeSymbol;
        typeSymbol.Should().NotBeNull();

        var methodSymbol = typeSymbol!.Methods.FirstOrDefault(m => m.Name == "my_method");
        methodSymbol.Should().NotBeNull();
        var cgi = semanticBinding.GetCodeGenInfo(methodSymbol!);
        cgi.Should().NotBeNull();
        cgi!.CSharpName.Should().Be("MyMethod");
    }

    [Fact]
    public void ComputeForModule_ModuleLevelVariable_WithFunctionCall_NoExecutionOrderIssues()
    {
        // A variable initialized with a function call that's defined earlier
        // does NOT have execution order issues - it can be a static field
        var source = @"
def get_value() -> int:
    return 42

result: int = get_value()
";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding);

        computer.ComputeForModule(module);
        semanticBinding.MaterializeCodeGenInfo(semanticInfo: null);

        var symbol = symbolTable.Lookup("result") as VariableSymbol;
        symbol.Should().NotBeNull();
        var cgi = semanticBinding.GetCodeGenInfo(symbol!);
        cgi.Should().NotBeNull();
        cgi!.HasExecutionOrderIssues.Should().BeFalse();
        cgi.IsModuleLevel.Should().BeTrue();
    }

    [Fact]
    public void ComputeForModule_ModuleLevelVariable_AssignmentBeforeDeclaration_HasExecutionOrderIssues()
    {
        // Assignment before declaration is a true execution order issue
        var source = @"
x = 5
x: int = 10
";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding);

        computer.ComputeForModule(module);
        semanticBinding.MaterializeCodeGenInfo(semanticInfo: null);

        var symbol = symbolTable.Lookup("x") as VariableSymbol;
        symbol.Should().NotBeNull();
        var cgi = semanticBinding.GetCodeGenInfo(symbol!);
        cgi.Should().NotBeNull();
        cgi!.HasExecutionOrderIssues.Should().BeTrue();
        cgi.IsModuleLevel.Should().BeFalse();
    }

    [Fact]
    public void ComputeForModule_ModuleLevelVariable_ReferencesAssignmentVariable_IsModuleLevel()
    {
        // What an initializer reads is not an execution order issue (plan-775c50 D1, #2420); the
        // sibling ..._AssignmentBeforeDeclaration_HasExecutionOrderIssues test above is the remaining kind's positive control.
        var source = @"
x = 5
y: int = x
";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding);

        computer.ComputeForModule(module);
        semanticBinding.MaterializeCodeGenInfo(semanticInfo: null);

        var symbol = symbolTable.Lookup("y") as VariableSymbol;
        symbol.Should().NotBeNull();
        var cgi = semanticBinding.GetCodeGenInfo(symbol!);
        cgi.Should().NotBeNull();
        cgi!.HasExecutionOrderIssues.Should().BeFalse();
        cgi.IsModuleLevel.Should().BeTrue();
    }

    [Fact]
    public void ComputeForModule_ModuleLevelVariable_WithLiteral_NoExecutionOrderIssues()
    {
        var source = @"
value: int = 42
";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding);

        computer.ComputeForModule(module);
        semanticBinding.MaterializeCodeGenInfo(semanticInfo: null);

        var symbol = symbolTable.Lookup("value") as VariableSymbol;
        symbol.Should().NotBeNull();
        var cgi = semanticBinding.GetCodeGenInfo(symbol!);
        cgi.Should().NotBeNull();
        cgi!.HasExecutionOrderIssues.Should().BeFalse();
    }

    [Fact]
    public void ComputeForModule_ModuleLevelConstant_NeverHasExecutionOrderIssues()
    {
        var source = @"
const CONST_VALUE: int = 100
";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding);

        computer.ComputeForModule(module);
        semanticBinding.MaterializeCodeGenInfo(semanticInfo: null);

        var symbol = symbolTable.Lookup("CONST_VALUE") as VariableSymbol;
        symbol.Should().NotBeNull();
        var cgi = semanticBinding.GetCodeGenInfo(symbol!);
        cgi.Should().NotBeNull();
        cgi!.HasExecutionOrderIssues.Should().BeFalse();
    }

    [Fact]
    public void ComputeForModule_TwoMethodsSameMangledName_EmitsSPY0522()
    {
        var source = @"
class Foo:
    def foo_bar(self) -> None:
        pass
    def FooBar(self) -> None:
        pass
";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var diagnostics = new DiagnosticBag();
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding, diagnostics);

        computer.ComputeForModule(module);

        diagnostics.HasErrors.Should().BeTrue();
        diagnostics.GetErrors().Should().Contain(d =>
            d.Code == DiagnosticCodes.CodeGen.MemberNameCollision &&
            d.Message.Contains("Name collision"));
    }

    [Fact]
    public void ComputeForModule_MemberCollision_CarriesBothPositions()
    {
        // The member arm's position source returned a line and nothing else until #1388, so the
        // refusal rendered at column 0 and the FIRST declaration existed only as "(line N)" prose.
        // Both are pinned here: a real column on the reported declaration, and the other one as a
        // structured related location an editor can navigate to.
        var source = "\nclass Foo:\n    foo_bar: int = 1\n    def FooBar(self) -> None:\n        pass\n";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var diagnostics = new DiagnosticBag();
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding, diagnostics);

        computer.ComputeForModule(module);

        var collision = diagnostics.GetErrors()
            .Single(d => d.Code == DiagnosticCodes.CodeGen.MemberNameCollision);

        // `def FooBar` on line 4; the caret sits on the NAME, not on the `def` keyword at column 5.
        collision.Line.Should().Be(4);
        collision.Column.Should().Be(9);

        collision.Message.Should().Contain("(line 3)", "the prose form stays for renderers and .error sidecars");

        collision.RelatedLocations.Should().NotBeNull();
        var first = collision.RelatedLocations!.Single();
        first.Message.Should().Contain("foo_bar");
        first.Line.Should().Be(3);
        first.Column.Should().Be(5);
    }

    [Fact]
    public void ComputeForModule_MethodAndFieldSameMangledName_EmitsSPY0522()
    {
        var source = @"
class Foo:
    foo_bar: int = 1
    def FooBar(self) -> None:
        pass
";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var diagnostics = new DiagnosticBag();
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding, diagnostics);

        computer.ComputeForModule(module);

        diagnostics.HasErrors.Should().BeTrue();
        diagnostics.GetErrors().Should().Contain(d =>
            d.Code == DiagnosticCodes.CodeGen.MemberNameCollision &&
            d.Message.Contains("Name collision"));
    }

    /// <summary>
    /// #2039: a function and a type of one emitted name live in two scopes — the function in the
    /// members class, the type beside it in the module namespace — so they no longer collide (was
    /// SPY0522). Two TYPES of one emitted name still do (the control).
    /// </summary>
    [Theory]
    [InlineData("class FooBar:\n    pass\n\ndef foo_bar() -> None:\n    pass\n", false)]
    [InlineData("class foo_bar:\n    pass\n\nclass FooBar:\n    pass\n", true)]
    public void ComputeForModule_SameMangledName_CollidesOnlyWithinOneScope(string source, bool collides)
    {
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var diagnostics = new DiagnosticBag();
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding, diagnostics);

        computer.ComputeForModule(module);

        diagnostics.GetErrors().Any(d =>
            d.Code == DiagnosticCodes.CodeGen.MemberNameCollision &&
            d.Message.Contains("Name collision")).Should().Be(collides);
    }

    [Fact]
    public void ComputeForModule_DifferentMangledNames_NoCollision()
    {
        var source = @"
class Bar:
    pass

def foo_bar() -> None:
    pass
";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var diagnostics = new DiagnosticBag();
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding, diagnostics);

        computer.ComputeForModule(module);

        diagnostics.HasErrors.Should().BeFalse();
    }

    [Fact]
    public void ComputeForModule_IteratorWithCurrentField_EmitsSPY0522()
    {
        var source = @"
class MyIterator:
    current: int = 0

    def __next__(self) -> int:
        self.current += 1
        return self.current
";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var diagnostics = new DiagnosticBag();
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding, diagnostics);

        computer.ComputeForModule(module);

        diagnostics.HasErrors.Should().BeTrue();
        diagnostics.GetErrors().Should().Contain(d =>
            d.Code == DiagnosticCodes.CodeGen.MemberNameCollision &&
            d.Message.Contains("conflicts with a synthesized iterator protocol member"));
    }

    [Fact]
    public void ComputeForModule_IteratorWithMoveNextMethod_EmitsSPY0522()
    {
        var source = @"
class MyIterator:
    def move_next(self) -> bool:
        return True

    def __next__(self) -> int:
        return 42
";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var diagnostics = new DiagnosticBag();
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding, diagnostics);

        computer.ComputeForModule(module);

        diagnostics.HasErrors.Should().BeTrue();
        diagnostics.GetErrors().Should().Contain(d =>
            d.Code == DiagnosticCodes.CodeGen.MemberNameCollision &&
            d.Message.Contains("conflicts with a synthesized iterator protocol member"));
    }

    [Fact]
    public void ComputeForModule_IteratorWithNonCollidingMembers_NoCollision()
    {
        var source = @"
class MyIterator:
    value: int = 0
    counter: int = 0

    def __next__(self) -> int:
        self.counter += 1
        return self.value

    def get_value(self) -> int:
        return self.value
";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var diagnostics = new DiagnosticBag();
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding, diagnostics);

        computer.ComputeForModule(module);

        diagnostics.HasErrors.Should().BeFalse();
    }

    /// <summary>
    /// SPY0523 under the module-as-namespace layout (#2039, ruling 15): a module's members class is
    /// <c>&lt;Stem&gt;Module</c>, and a top-level function or variable spelled like it collides. A
    /// function named like the FILE no longer does — it was SPY0523 while the module class was the stem.
    /// </summary>
    [Theory]
    [InlineData("def foo_bar_module() -> None:\n    pass\n", true)]
    [InlineData("foo_bar_module: int = 42\n", true)]
    [InlineData("def foo_bar() -> None:\n    pass\n", false)]
    [InlineData("foo_bar: int = 42\n", false)]
    public void ComputeForModule_NameMatchesMembersClass_EmitsSPY0523(string source, bool collides)
    {
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var diagnostics = new DiagnosticBag();
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding, diagnostics);

        computer.ComputeForModule(module, sourceFilePath: "foo_bar.spy");

        diagnostics.GetErrors().Any(d =>
            d.Code == DiagnosticCodes.CodeGen.FunctionModuleClassCollision
            && d.Message.Contains("members class")
            && d.Message.Contains("'FooBarModule'")).Should().Be(collides, source);
        diagnostics.HasErrors.Should().Be(collides, source);
    }

    [Fact]
    public void ComputeForModule_FunctionDoesNotMatchModuleClassName_NoSPY0523()
    {
        var source = @"
def sort() -> None:
    pass
";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var diagnostics = new DiagnosticBag();
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding, diagnostics);

        computer.ComputeForModule(module, sourceFilePath: "bubble_sort.spy");

        diagnostics.GetErrors().Should().NotContain(d =>
            d.Code == DiagnosticCodes.CodeGen.FunctionModuleClassCollision);
    }

    [Fact]
    public void ComputeForModule_NoSourceFilePath_NoSPY0523()
    {
        var source = @"
def foo_bar_module() -> None:
    pass
";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var diagnostics = new DiagnosticBag();
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding, diagnostics);

        computer.ComputeForModule(module, sourceFilePath: null);

        diagnostics.GetErrors().Should().NotContain(d =>
            d.Code == DiagnosticCodes.CodeGen.FunctionModuleClassCollision);
    }

    /// <summary>
    /// A package's <c>__init__.spy</c> members class is <c>&lt;Dir&gt;Module</c> (#1948, ruling X3): a
    /// function spelled like it collides (SPY0523, ruling 15); a function named like the directory
    /// does not.
    /// </summary>
    [Theory]
    [InlineData("my_package_module", true)]
    [InlineData("my_package", false)]
    public void ComputeForModule_InitSpy_FunctionMatchesMembersClass_EmitsSPY0523(string functionName, bool collides)
    {
        var source = $"def {functionName}() -> None:\n    pass\n";
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var diagnostics = new DiagnosticBag();
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding, diagnostics);

        computer.ComputeForModule(module, sourceFilePath: "my_package/__init__.spy");

        diagnostics.GetErrors().Any(d =>
            d.Code == DiagnosticCodes.CodeGen.FunctionModuleClassCollision &&
            d.Message.Contains("members class")
            && d.Message.Contains("'MyPackageModule'")).Should().Be(collides, functionName);
        diagnostics.HasErrors.Should().Be(collides, functionName);
    }

    /// <summary>
    /// <c>main.spy</c>'s members class is <c>MainModule</c> whether or not it declares the entry point
    /// (#2039: the <c>Program</c> special case, which kept <c>Main()</c> from being named like its own
    /// class, is gone — the entry point now lives in <c>MainModule</c>). So <c>def program</c> and
    /// <c>def Main</c> no longer collide (they were SPY0523 against <c>Program</c> / <c>Main</c>), and
    /// <c>def main_module</c> does, escaped or not.
    /// </summary>
    [Theory]
    [InlineData("def program() -> None:\n    pass\n", null)]
    [InlineData("def main() -> None:\n    pass\n\ndef program() -> None:\n    pass\n", null)]
    [InlineData("def Main() -> None:\n    pass\n", null)]
    [InlineData("def `main`() -> None:\n    pass\n", null)]
    [InlineData("def main_module() -> None:\n    pass\n", "MainModule")]
    [InlineData("def main() -> None:\n    pass\n\ndef main_module() -> None:\n    pass\n", "MainModule")]
    [InlineData("def `MainModule`() -> None:\n    pass\n", "MainModule")]
    public void ComputeForModule_MainSpy_MembersClassIsMainModule(string source, string? collidesWith)
    {
        var (module, symbolTable, semanticBinding) = ParseAndResolve(source);
        var diagnostics = new DiagnosticBag();
        var computer = new CodeGenInfoComputer(symbolTable, semanticBinding, diagnostics);

        computer.ComputeForModule(module, sourceFilePath: "main.spy");

        var collisions = diagnostics.GetErrors()
            .Where(d => d.Code == DiagnosticCodes.CodeGen.FunctionModuleClassCollision).ToList();
        if (collidesWith == null)
        {
            collisions.Should().BeEmpty();
        }
        else
        {
            collisions.Should().ContainSingle().Which.Message.Should().Contain($"compiles to '{collidesWith}'");
        }
    }
}
