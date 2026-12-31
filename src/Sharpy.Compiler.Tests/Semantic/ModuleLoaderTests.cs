using Xunit;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using System.Collections.Immutable;

namespace Sharpy.Compiler.Tests.Semantic;

public class ModuleLoaderTests : IDisposable
{
    private readonly string _testDir;
    private readonly ModuleLoader _loader;

    public ModuleLoaderTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), $"sharpy_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_testDir);
        _loader = new ModuleLoader();
    }

    public void Dispose()
    {
        if (Directory.Exists(_testDir))
            Directory.Delete(_testDir, recursive: true);
    }

    private string CreateModule(string name, string content)
    {
        var path = Path.Combine(_testDir, name);
        var dir = Path.GetDirectoryName(path);
        if (dir != null && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(path, content);
        return path;
    }

    /// <summary>
    /// The split halves of one module property (<c>property get sp: int</c> + <c>property set sp: int</c>) are ONE
    /// export carrying both accessors, as the two halves are one symbol in the declaring module (P21i D4). The project
    /// route re-points an in-source export at that declaration, so no compiled program reads the extraction's flags —
    /// the verify-implementation class-cure mutation (drop the merge's <c>|=</c>) stayed green on every behavioural
    /// cell — and this fact on the extraction itself is the guard. The lone halves are the positive control: one
    /// accessor each, so the merged export's two flags come from the merge, not a default.
    /// </summary>
    [Fact]
    public void LoadModule_SplitModulePropertyHalves_AreOneExportWithBothAccessors()
    {
        var path = CreateModule("lib.spy",
            "property get sp: int = 8\nproperty set sp: int\nproperty get ro: int = 1\nproperty set wo: int\n");
        _loader.CurrentModulePath = path;

        var moduleInfo = _loader.LoadModule(path, 1, 1);

        Assert.NotNull(moduleInfo);
        var split = Assert.IsType<VariableSymbol>(moduleInfo!.ExportedSymbols["sp"]);
        Assert.True(split.IsModuleProperty);
        Assert.True(split.HasPropertyGetter, "the get half's accessor survives the merge");
        Assert.True(split.HasPropertySetter, "the set half merges its accessor into the one export");
        var readOnly = Assert.IsType<VariableSymbol>(moduleInfo.ExportedSymbols["ro"]);
        Assert.True(readOnly.HasPropertyGetter);
        Assert.False(readOnly.HasPropertySetter);
        var writeOnly = Assert.IsType<VariableSymbol>(moduleInfo.ExportedSymbols["wo"]);
        Assert.False(writeOnly.HasPropertyGetter);
        Assert.True(writeOnly.HasPropertySetter);
    }

    /// <summary>
    /// A type alias nested in a class of an extracted module carries the module's FILE as its
    /// declaring path, like the top-level alias beside it. plan-6ce1a5 (#2242) gave aliases a declaring
    /// path; the nested-alias extractor passed <c>definingModulePath</c> — the canonical module NAME its
    /// siblings put in <c>DefiningModule</c> — so rename, go-to-definition and the incremental cache
    /// would have read a module name as a file. This door (<c>LoadModule</c>) is where name and file
    /// differ; on the single-file analyze door they coincide and no test can see the swap. Found by
    /// the /verify-implementation class-cure review; the top-level alias is the positive control.
    /// </summary>
    [Fact]
    public void LoadModule_ClassNestedTypeAlias_DeclaringFilePathIsTheModuleFile_NotItsName()
    {
        var path = CreateModule("lib.spy", "type Top = int\n\nclass Outer:\n    type Handle = int\n");
        // ImportResolver.UpdateCurrentModule sets the loader's CurrentModulePath to the module under
        // resolution before its symbols are extracted (ImportResolver.cs:262); every extractor reads
        // it as the declaring FILE. Mirror that protocol — a bare loader leaves it null.
        _loader.CurrentModulePath = path;

        var moduleInfo = _loader.LoadModule(path, 1, 1);

        Assert.NotNull(moduleInfo);
        var top = Assert.IsType<TypeAliasSymbol>(moduleInfo!.ExportedSymbols["Top"]);
        Assert.Equal("lib.spy", Path.GetFileName(top.DeclaringFilePath));

        var outer = Assert.IsType<TypeSymbol>(moduleInfo.ExportedSymbols["Outer"]);
        Assert.NotEqual(top.DeclaringFilePath, outer.DefiningModule); // the two values differ on this door
        var nested = Assert.Single(outer.NestedTypeAliases);
        Assert.Equal("Handle", nested.Name);
        Assert.Equal(top.DeclaringFilePath, nested.DeclaringFilePath);
    }

    [Fact]
    public void LoadModule_CacheHit_ReturnsCachedResult()
    {
        var path = CreateModule("cached.spy", "x: int = 42");

        var first = _loader.LoadModule(path, 1, 1);
        var second = _loader.LoadModule(path, 1, 1);

        Assert.NotNull(first);
        Assert.Same(first, second);
    }

    [Fact]
    public void LoadModule_CircularImport_CreatesStub()
    {
        // Create two modules that import each other
        var pathA = CreateModule("a.spy", "from b import foo\nclass MyClass:\n    pass");
        var pathB = CreateModule("b.spy", "from a import bar");

        ModuleInfo? circularResult = null;

        // Load module A, which will try to load B via the callback
        var result = _loader.LoadModule(pathA, 1, 1, (module, moduleInfo, searchPath) =>
        {
            // Simulate resolving imports within module A: it tries to load B
            _loader.LoadModule(pathB, 1, 1, (innerModule, innerModuleInfo, innerSearchPath) =>
            {
                // B tries to load A again - this returns a stub (not an error)
                circularResult = _loader.LoadModule(pathA, 1, 1);
            });
        });

        // Circular import creates a stub instead of reporting an error
        Assert.NotNull(circularResult);
        Assert.True(circularResult!.IsStub);
        Assert.Contains(pathA, _loader.DeferredCycleModules);
        Assert.False(_loader.Diagnostics.HasErrors);
    }

    [Fact]
    public void LoadModule_ExtractsFunction()
    {
        var path = CreateModule("funcs.spy", @"
def greet(name: str) -> str:
    return f""Hello, {name}""
");

        var moduleInfo = _loader.LoadModule(path, 1, 1);

        Assert.NotNull(moduleInfo);
        Assert.True(moduleInfo!.ExportedSymbols.ContainsKey("greet"));
        var symbol = moduleInfo.ExportedSymbols["greet"];
        Assert.IsType<FunctionSymbol>(symbol);
        var func = (FunctionSymbol)symbol;
        Assert.Equal("greet", func.Name);
        Assert.Single(func.Parameters);
        Assert.Equal("name", func.Parameters[0].Name);
    }

    [Fact]
    public void LoadModule_ExtractsClass()
    {
        var path = CreateModule("classes.spy", @"
class Animal:
    name: str
    age: int

    def __init__(self, name: str, age: int):
        self.name = name
        self.age = age

    def speak(self) -> str:
        return self.name
");

        var moduleInfo = _loader.LoadModule(path, 1, 1);

        Assert.NotNull(moduleInfo);
        Assert.True(moduleInfo!.ExportedSymbols.ContainsKey("Animal"));
        var symbol = moduleInfo.ExportedSymbols["Animal"];
        Assert.IsType<TypeSymbol>(symbol);
        var typeSymbol = (TypeSymbol)symbol;
        Assert.Equal(TypeKind.Class, typeSymbol.TypeKind);
        Assert.Equal(2, typeSymbol.Fields.Count);
        Assert.True(typeSymbol.Methods.Count >= 2); // __init__ + speak
        Assert.Single(typeSymbol.Constructors);
    }

    [Fact]
    public void LoadModule_ExtractsStruct()
    {
        var path = CreateModule("structs.spy", @"
struct Point:
    x: int
    y: int

    def magnitude(self) -> float:
        return 0.0
");

        var moduleInfo = _loader.LoadModule(path, 1, 1);

        Assert.NotNull(moduleInfo);
        Assert.True(moduleInfo!.ExportedSymbols.ContainsKey("Point"));
        var symbol = moduleInfo.ExportedSymbols["Point"];
        Assert.IsType<TypeSymbol>(symbol);
        var typeSymbol = (TypeSymbol)symbol;
        Assert.Equal(TypeKind.Struct, typeSymbol.TypeKind);
        Assert.Equal(2, typeSymbol.Fields.Count);
    }

    [Fact]
    public void LoadModule_ExtractsEnum()
    {
        var path = CreateModule("enums.spy", @"
enum Color:
    RED
    GREEN
    BLUE
");

        var moduleInfo = _loader.LoadModule(path, 1, 1);

        Assert.NotNull(moduleInfo);
        Assert.True(moduleInfo!.ExportedSymbols.ContainsKey("Color"));
        var symbol = moduleInfo.ExportedSymbols["Color"];
        Assert.IsType<TypeSymbol>(symbol);
        var typeSymbol = (TypeSymbol)symbol;
        Assert.Equal(TypeKind.Enum, typeSymbol.TypeKind);
    }

    [Fact]
    public void LoadModule_ExtractsInterface()
    {
        var path = CreateModule("interfaces.spy", @"
interface Drawable:
    def draw(self) -> None:
        ...
");

        var moduleInfo = _loader.LoadModule(path, 1, 1);

        Assert.NotNull(moduleInfo);
        Assert.True(moduleInfo!.ExportedSymbols.ContainsKey("Drawable"));
        var symbol = moduleInfo.ExportedSymbols["Drawable"];
        Assert.IsType<TypeSymbol>(symbol);
        var typeSymbol = (TypeSymbol)symbol;
        Assert.Equal(TypeKind.Interface, typeSymbol.TypeKind);
        Assert.Single(typeSymbol.Methods);
    }

    [Fact]
    public void LoadModule_FileNotFound_ReportsError()
    {
        var result = _loader.LoadModule("/nonexistent/module.spy", 1, 1);

        Assert.Null(result);
        Assert.True(_loader.Diagnostics.HasErrors);
        Assert.Contains(_loader.Diagnostics.GetErrors(),
            d => d.Message.Contains("Module file not found"));
    }

    [Fact]
    public void ComputeCanonicalModuleName_SimpleFile()
    {
        var path = CreateModule("helpers.spy", "x: int = 1");
        var name = _loader.ComputeCanonicalModuleName(path);
        Assert.Equal("helpers", name);
    }

    [Fact]
    public void ComputeCanonicalModuleName_PackageModule()
    {
        // Create a package structure with __init__.spy
        var pkgDir = Path.Combine(_testDir, "mypkg");
        Directory.CreateDirectory(pkgDir);
        File.WriteAllText(Path.Combine(pkgDir, "__init__.spy"), "");
        var modulePath = Path.Combine(pkgDir, "utils.spy");
        File.WriteAllText(modulePath, "x: int = 1");

        var name = _loader.ComputeCanonicalModuleName(modulePath);
        Assert.Equal("mypkg.utils", name);
    }

    [Fact]
    public void GetAccessLevel_PublicName()
    {
        Assert.Equal(AccessLevel.Public, _loader.GetAccessLevel("foo", isBacktickEscaped: false));
    }

    [Fact]
    public void GetAccessLevel_ProtectedName()
    {
        Assert.Equal(AccessLevel.Protected, _loader.GetAccessLevel("_bar", isBacktickEscaped: false));
    }

    [Fact]
    public void GetAccessLevel_PrivateName()
    {
        Assert.Equal(AccessLevel.Private, _loader.GetAccessLevel("__baz", isBacktickEscaped: false));
    }

    [Fact]
    public void GetAccessLevel_BacktickEscapedName_IsPublic()
    {
        // #2033 (R-CA): an escaped name is a literal and carries no underscore convention.
        Assert.Equal(AccessLevel.Public, _loader.GetAccessLevel("_bar", isBacktickEscaped: true));
        Assert.Equal(AccessLevel.Public, _loader.GetAccessLevel("__baz", isBacktickEscaped: true));
    }

    [Fact]
    public void ConvertTypeAnnotation_PrimitiveTypes()
    {
        Assert.Equal(SemanticType.Int, _loader.ConvertTypeAnnotationToSemanticType(new TypeAnnotation { Name = "int" }));
        Assert.Equal(SemanticType.Str, _loader.ConvertTypeAnnotationToSemanticType(new TypeAnnotation { Name = "str" }));
        Assert.Equal(SemanticType.Bool, _loader.ConvertTypeAnnotationToSemanticType(new TypeAnnotation { Name = "bool" }));
        Assert.Equal(SemanticType.Float, _loader.ConvertTypeAnnotationToSemanticType(new TypeAnnotation { Name = "float" }));
        Assert.Equal(SemanticType.Void, _loader.ConvertTypeAnnotationToSemanticType(new TypeAnnotation { Name = "None" }));
    }

    [Fact]
    public void ConvertTypeAnnotation_NullReturnsUnknown()
    {
        Assert.Equal(SemanticType.Unknown, _loader.ConvertTypeAnnotationToSemanticType(null));
    }

    [Fact]
    public void ConvertTypeAnnotation_UserDefinedType()
    {
        var result = _loader.ConvertTypeAnnotationToSemanticType(new TypeAnnotation { Name = "MyClass" });
        Assert.IsType<UserDefinedType>(result);
        Assert.Equal("MyClass", ((UserDefinedType)result).Name);
    }

    [Fact]
    public void FindTypeInLoadedModules_FindsType()
    {
        var path = CreateModule("types.spy", @"
class Widget:
    name: str
");

        _loader.LoadModule(path, 1, 1);

        var found = _loader.FindTypeInLoadedModules("Widget");
        Assert.NotNull(found);
        Assert.Equal("Widget", found!.Name);
    }

    [Fact]
    public void FindTypeInLoadedModules_ReturnsNullForUnknown()
    {
        var found = _loader.FindTypeInLoadedModules("NonExistent");
        Assert.Null(found);
    }

    [Fact]
    public void GetCachedModule_ReturnsNullForUncached()
    {
        var result = _loader.GetCachedModule("/nonexistent/path.spy");
        Assert.Null(result);
    }

    [Fact]
    public void CacheModule_StoresAndRetrieves()
    {
        var moduleInfo = new ModuleInfo
        {
            Path = "test_cache",
            ExportedSymbols = new ModuleExports(),
            IsNetModule = true
        };

        _loader.CacheModule("test_cache", moduleInfo);
        var retrieved = _loader.GetCachedModule("test_cache");

        Assert.Same(moduleInfo, retrieved);
    }

    [Fact]
    public void LoadedSpyModules_ExcludesNetModules()
    {
        var spyPath = CreateModule("real.spy", "x: int = 1");
        _loader.LoadModule(spyPath, 1, 1);

        var netModule = new ModuleInfo
        {
            Path = ".net:system",
            ExportedSymbols = new ModuleExports(),
            IsNetModule = true
        };
        _loader.CacheModule(".net:system", netModule);

        var spyModules = _loader.LoadedSpyModules;
        Assert.Single(spyModules);
        Assert.DoesNotContain(spyModules.Values, m => m.IsNetModule);
    }

    /// <summary>
    /// #1363: a class declared inside an imported class used to be invisible to the importer —
    /// the body loop matched only fields, methods, properties and events, so
    /// <c>TypeSymbol.NestedTypes</c> arrived empty and <c>Outer.Inner</c>, which
    /// <c>TypeResolver.LookupNestedType</c> answers by walking exactly that list, reported SPY0202.
    /// All four nested kinds are cells because the extraction dispatches on the statement type.
    /// </summary>
    [Fact]
    public void LoadModule_ExtractsNestedTypes()
    {
        var path = CreateModule("nested.spy", @"
class Registry:
    class Entry:
        key: str

    struct Slot:
        index: int

    interface Visitor:
        def visit(self) -> None:
            ...

    enum Kind:
        FIRST
        SECOND
");

        var moduleInfo = _loader.LoadModule(path, 1, 1);

        Assert.NotNull(moduleInfo);
        var registry = Assert.IsType<TypeSymbol>(moduleInfo!.ExportedSymbols["Registry"]);

        Assert.Equal(
            new[] { "Entry", "Kind", "Slot", "Visitor" },
            registry.NestedTypes.Select(n => n.Name).OrderBy(n => n, StringComparer.Ordinal));

        Assert.Equal(TypeKind.Class, NestedNamed(registry, "Entry").TypeKind);
        Assert.Equal(TypeKind.Struct, NestedNamed(registry, "Slot").TypeKind);
        Assert.Equal(TypeKind.Interface, NestedNamed(registry, "Visitor").TypeKind);
        Assert.Equal(TypeKind.Enum, NestedNamed(registry, "Kind").TypeKind);

        // The members of a nested type come along — a name-only nested symbol would resolve
        // Outer.Inner and then refuse every access through it.
        Assert.Single(NestedNamed(registry, "Entry").Fields);
        Assert.Single(NestedNamed(registry, "Visitor").Methods);
        Assert.Equal(2, NestedNamed(registry, "Kind").Fields.Count);

        // DeclaringType is what codegen and the access validator read to reconstruct the chain;
        // NameResolver.ResolveNestedTypeDeclaration sets it for the same-file declaration.
        Assert.All(registry.NestedTypes, n => Assert.Same(registry, n.DeclaringType));
    }

    /// <summary>
    /// #1363: nesting is recursive, and so is the extraction — the class extractor calls back into
    /// the nested-type walk, so an inner type's own inner types are not a second special case.
    /// </summary>
    [Fact]
    public void LoadModule_ExtractsNestedTypes_Recursively()
    {
        var path = CreateModule("deep.spy", @"
class Outer:
    class Middle:
        class Inner:
            value: int
");

        var moduleInfo = _loader.LoadModule(path, 1, 1);

        var outer = Assert.IsType<TypeSymbol>(moduleInfo!.ExportedSymbols["Outer"]);
        var middle = Assert.Single(outer.NestedTypes);
        Assert.Equal("Middle", middle.Name);
        var inner = Assert.Single(middle.NestedTypes);
        Assert.Equal("Inner", inner.Name);
        Assert.Same(middle, inner.DeclaringType);
        Assert.Single(inner.Fields);
    }

    /// <summary>
    /// #1363: struct and interface bodies drop nested types identically to the class body — they
    /// simply carried no TODO marker, which is why the issue names only the class extractor.
    /// </summary>
    [Fact]
    public void LoadModule_ExtractsNestedTypes_FromStructAndInterfaceBodies()
    {
        var path = CreateModule("hosts.spy", @"
struct Grid:
    class Cell:
        value: int

interface Shape:
    enum Kind:
        ROUND
        FLAT
");

        var moduleInfo = _loader.LoadModule(path, 1, 1);

        var grid = Assert.IsType<TypeSymbol>(moduleInfo!.ExportedSymbols["Grid"]);
        var cell = Assert.Single(grid.NestedTypes);
        Assert.Equal("Cell", cell.Name);
        Assert.Same(grid, cell.DeclaringType);

        var shape = Assert.IsType<TypeSymbol>(moduleInfo.ExportedSymbols["Shape"]);
        var kind = Assert.Single(shape.NestedTypes);
        Assert.Equal("Kind", kind.Name);
        Assert.Equal(TypeKind.Enum, kind.TypeKind);
        Assert.Same(shape, kind.DeclaringType);
    }

    /// <summary>
    /// #1363: a module-level <c>type X = ...</c> is an export like any other declaration. The
    /// top-level switch had no <c>TypeAlias</c> arm at all, so <c>from lib import Handle</c>
    /// reported SPY0202 for a name the module plainly declares.
    /// </summary>
    [Fact]
    public void LoadModule_ExtractsTypeAlias()
    {
        var path = CreateModule("aliases.spy", @"
type Handle = int
type Pair[T] = tuple[T, T]
");

        var moduleInfo = _loader.LoadModule(path, 1, 1);

        Assert.NotNull(moduleInfo);
        var handle = Assert.IsType<TypeAliasSymbol>(moduleInfo!.ExportedSymbols["Handle"]);
        Assert.Equal(SymbolKind.TypeAlias, handle.Kind);
        Assert.Equal("int", handle.TypeAnnotation?.Name);

        var pair = Assert.IsType<TypeAliasSymbol>(moduleInfo.ExportedSymbols["Pair"]);
        Assert.Single(pair.TypeParameters);
        Assert.Equal("T", pair.TypeParameters[0].Name);

        // An alias is not a TypeSymbol, so it does NOT join the types-only view — which is exactly
        // why the qualified spelling `lib.Handle` still fails (#1436): ResolveQualifiedType needs a
        // TypeSymbol for the final segment. Pinned so the follow-up fix has a visible starting state.
        Assert.False(moduleInfo.ExportedSymbols.ContainsType("Handle"));
    }

    /// <summary>
    /// #1365: the facts NameResolver stamps on a declaration must survive re-extraction for
    /// importers. SignatureKey is what overload dedup compares, Documentation is what hover shows,
    /// DeprecationMessage is SPY0466's text and IsMustUse is SPY0480's trigger — an imported symbol
    /// missing them is not the same symbol.
    /// </summary>
    [Fact]
    public void LoadModule_ThreadsFunctionFacts()
    {
        var path = CreateModule("facts.spy", @"
@must_use
@deprecated(""use parse_v2"")
def parse(text: str, limit: int) -> int:
    """"""Parse text.""""""
    return limit
");

        var moduleInfo = _loader.LoadModule(path, 1, 1);

        var parse = Assert.IsType<FunctionSymbol>(moduleInfo!.ExportedSymbols["parse"]);
        Assert.Equal("str,int", parse.SignatureKey);
        Assert.Equal("Parse text.", parse.Documentation);
        Assert.Equal("use parse_v2", parse.DeprecationMessage);
        Assert.True(parse.IsMustUse);
    }

    /// <summary>
    /// #1365: the facts ride on the RESOLVED overload, not on the name. ImportResolver registers
    /// this overload list (extraction symbols) through SymbolTable.DefineFunctionOverloads, and
    /// overload resolution answers from it — which is why an imported overloaded @must_use call is
    /// the shape that actually reads the extraction rather than the project's own symbol.
    /// </summary>
    [Fact]
    public void LoadModule_ThreadsPerOverloadFacts()
    {
        var path = CreateModule("overloads.spy", @"
@must_use
def pick(x: int) -> int:
    return x


def pick(x: str) -> str:
    return x
");

        var moduleInfo = _loader.LoadModule(path, 1, 1);

        var overloads = moduleInfo!.FunctionOverloads["pick"];
        Assert.Equal(2, overloads.Count);

        var intOverload = overloads.Single(o => o.SignatureKey == "int");
        var strOverload = overloads.Single(o => o.SignatureKey == "str");

        Assert.True(intOverload.IsMustUse);
        Assert.False(strOverload.IsMustUse);
    }

    /// <summary>
    /// #1365: type declarations carry the same three decorator/doc facts, and methods carry the
    /// function set. A @must_use TYPE is SPY0480's other trigger (UserDefinedType.Symbol.IsMustUse).
    /// </summary>
    [Fact]
    public void LoadModule_ThreadsTypeAndMethodFacts()
    {
        var path = CreateModule("typefacts.spy", @"
@must_use
@deprecated(""use Receipt2"")
class Receipt:
    """"""A receipt.""""""

    @must_use
    def total(self, tax: float) -> float:
        """"""Total with tax.""""""
        return tax


@must_use
struct Token:
    """"""A token.""""""
    value: int


@must_use
interface Closer:
    """"""Closes things.""""""
    def close(self) -> None:
        ...


@must_use
enum Status:
    """"""Status codes.""""""
    OK
");

        var moduleInfo = _loader.LoadModule(path, 1, 1);

        var receipt = Assert.IsType<TypeSymbol>(moduleInfo!.ExportedSymbols["Receipt"]);
        Assert.True(receipt.IsMustUse);
        Assert.Equal("A receipt.", receipt.Documentation);
        Assert.Equal("use Receipt2", receipt.DeprecationMessage);

        var total = receipt.Methods.Single(m => m.Name == "total");
        Assert.True(total.IsMustUse);
        Assert.Equal("Total with tax.", total.Documentation);
        Assert.Equal("float", total.SignatureKey);

        // Struct, interface and enum are separate extractors and each dropped the facts
        // independently — one cell per extractor, not one cell for "types".
        Assert.True(Assert.IsType<TypeSymbol>(moduleInfo.ExportedSymbols["Token"]).IsMustUse);
        Assert.True(Assert.IsType<TypeSymbol>(moduleInfo.ExportedSymbols["Closer"]).IsMustUse);
        Assert.True(Assert.IsType<TypeSymbol>(moduleInfo.ExportedSymbols["Status"]).IsMustUse);
        Assert.Equal("A token.", moduleInfo.ExportedSymbols["Token"].Documentation);
        Assert.Equal("Closes things.", moduleInfo.ExportedSymbols["Closer"].Documentation);
        Assert.Equal("Status codes.", moduleInfo.ExportedSymbols["Status"].Documentation);
    }

    /// <summary>
    /// #1365: a field's <c>IsFinal</c> decides whether assignment outside a constructor is legal
    /// and whether the emitted field is <c>readonly</c>; <c>HasDefaultValue</c> decides whether a
    /// constructor must initialize it. Both dropped at the import boundary, for module-level
    /// variables and for class/struct fields alike.
    /// </summary>
    [Fact]
    public void LoadModule_ThreadsFieldFacts()
    {
        var path = CreateModule("fields.spy", @"
MODULE_LEVEL: int = 5

class Holder:
    @final
    locked: int = 1
    loose: int

struct Packed:
    @final
    tag: str = ""t""
    other: str
");

        var moduleInfo = _loader.LoadModule(path, 1, 1);

        var moduleVar = Assert.IsType<VariableSymbol>(moduleInfo!.ExportedSymbols["MODULE_LEVEL"]);
        Assert.True(moduleVar.HasDefaultValue);
        Assert.False(moduleVar.IsFinal);

        var holder = Assert.IsType<TypeSymbol>(moduleInfo.ExportedSymbols["Holder"]);
        var locked = holder.Fields.Single(f => f.Name == "locked");
        Assert.True(locked.IsFinal);
        Assert.True(locked.HasDefaultValue);
        var loose = holder.Fields.Single(f => f.Name == "loose");
        Assert.False(loose.IsFinal);
        Assert.False(loose.HasDefaultValue);

        var packed = Assert.IsType<TypeSymbol>(moduleInfo.ExportedSymbols["Packed"]);
        var tag = packed.Fields.Single(f => f.Name == "tag");
        Assert.True(tag.IsFinal);
        Assert.True(tag.HasDefaultValue);
        Assert.False(packed.Fields.Single(f => f.Name == "other").IsFinal);
    }

    /// <summary>
    /// #1403: the extraction records the written interface ANNOTATION, not its name.
    /// <c>class Repo(Base, Comparable[int])</c> means Comparable AT int, and a name-only record
    /// leaves InheritanceResolver no way to build anything but an argument-less reference. All
    /// three extractors are cells: the class arm (base list minus the first entry), the struct arm
    /// and the interface arm each built their own name-only list.
    /// </summary>
    [Fact]
    public void LoadModule_UnresolvedInterfaces_CarryWrittenTypeArguments()
    {
        var path = CreateModule("ifaces.spy", @"
interface Comparable[T]:
    def compare(self, other: T) -> int:
        ...

interface Sized:
    def size(self) -> int:
        ...

class Repo(Sized, Comparable[int]):
    def size(self) -> int:
        return 0

    def compare(self, other: int) -> int:
        return other

struct Cell(Comparable[str]):
    def compare(self, other: str) -> int:
        return 0

interface Ranked(Comparable[float]):
    def rank(self) -> int:
        ...
");

        var moduleInfo = _loader.LoadModule(path, 1, 1);

        // Class: the FIRST base parks in UnresolvedBaseName/UnresolvedBaseTypeArgs (extraction
        // cannot tell class from interface); the rest are the interface list.
        var repo = Assert.IsType<TypeSymbol>(moduleInfo!.ExportedSymbols["Repo"]);
        Assert.Equal("Sized", repo.UnresolvedBaseName);
        var repoComparable = Assert.Single(repo.UnresolvedInterfaces);
        Assert.Equal("Comparable", repoComparable.Name);
        Assert.Equal(new[] { "int" }, repoComparable.TypeArguments.Select(a => a.Name));

        var cell = Assert.IsType<TypeSymbol>(moduleInfo.ExportedSymbols["Cell"]);
        var cellComparable = Assert.Single(cell.UnresolvedInterfaces);
        Assert.Equal(new[] { "str" }, cellComparable.TypeArguments.Select(a => a.Name));

        var ranked = Assert.IsType<TypeSymbol>(moduleInfo.ExportedSymbols["Ranked"]);
        var rankedComparable = Assert.Single(ranked.UnresolvedInterfaces);
        Assert.Equal(new[] { "float" }, rankedComparable.TypeArguments.Select(a => a.Name));
    }

    /// <summary>
    /// Where the names of an imported module's declarations stand, as numbers. The mirror test compares the loader's symbol
    /// with the declaring file's, so it says nothing once one helper makes both.
    /// </summary>
    [Fact]
    public void LoadModule_RecordsWhereEveryNameStands()
    {
        var path = CreateModule("lib.spy", """
            def alpha(x: int) -> int:
                return x

            class Box:
                width: int = 1

                def beta(self) -> int:
                    return 1

            enum Hue:
                Dark = 1
                Light = 2

            """.ReplaceLineEndings("\n"));

        var exports = _loader.LoadModule(path, 1, 1)!.ExportedSymbols;

        var box = Assert.IsType<TypeSymbol>(exports["Box"]);
        Assert.Equal((1, 5, 10), NameOf(exports["alpha"]));
        Assert.Equal((5, 5, 10), NameOf(Assert.Single(box.Fields)));
        Assert.Equal((7, 9, 13), NameOf(Assert.Single(box.Methods)));
        Assert.Equal((12, 5, 10), NameOf(Assert.IsType<TypeSymbol>(exports["Hue"]).Fields.Single(f => f.Name == "Light")));
    }

    /// <summary>A cycle whose first file is gone when it closes is told in the order of the imports.</summary>
    [Fact]
    public void LoadModule_ACycleWhoseFileIsGone_NamesTheFilesInTheOrderOfTheImports()
    {
        var a = CreateModule("a.spy", "import b\n");
        var b = CreateModule("b.spy", "import c\n");
        var c = CreateModule("c.spy", "import a\n");

        _loader.LoadModule(a, 1, 1, (_, _, _) => _loader.LoadModule(b, 1, 1, (_, _, _) => _loader.LoadModule(c, 1, 1, (_, _, _) =>
        {
            File.Delete(a);
            _loader.LoadModule(a, 1, 1);
        })));

        Assert.Equal(["Circular import detected:\n  -> a.spy\n  -> b.spy\n  -> c.spy\n  -> a.spy (cycle)"],
            _loader.Diagnostics.GetErrors().Select(d => d.Message.ReplaceLineEndings("\n")));
    }

    /// <summary>
    /// How the declarations of an imported module are written: escaped or not, with which access decorator, in which file and
    /// over which text; and that an enum member is a static constant. As above: one helper makes the loader's symbol and the
    /// declaring file's, so the mirror test cannot see that it drops one of these.
    /// </summary>
    [Fact]
    public void LoadModule_RecordsHowEveryNameIsWritten()
    {
        var source = """
            delegate Notify() -> None

            def `alpha`(`x`: int) -> int:
                return x

            class Box:
                @private
                `width`: int = 1

                property get `depth`: int = 0

                event `moved`: Notify

                @private
                def `beta`(self) -> int:
                    return 1

            enum Hue:
                `Dark` = 1

            """.ReplaceLineEndings("\n");
        var path = CreateModule("lib.spy", source);
        _loader.CurrentModulePath = path;
        var exports = _loader.LoadModule(path, 1, 1)!.ExportedSymbols;

        (bool, AccessLevel?, string?, string) Written(Symbol symbol) => (symbol.IsNameBacktickEscaped,
            symbol.ExplicitAccessLevel, symbol.DeclaringFilePath,
            source.Substring(symbol.DeclarationSpan!.Value.Start, symbol.DeclarationSpan.Value.Length).Split('\n')[0]);

        var alpha = Assert.IsType<FunctionSymbol>(exports["alpha"]);
        var box = Assert.IsType<TypeSymbol>(exports["Box"]);
        Assert.Equal((true, null, path, "def `alpha`(`x`: int) -> int:"), Written(alpha));
        Assert.Equal((true, AccessLevel.Private, path, "`width`: int = 1"), Written(Assert.Single(box.Fields)));
        Assert.Equal((true, AccessLevel.Private, path, "def `beta`(self) -> int:"), Written(Assert.Single(box.Methods)));
        var dark = Assert.Single(Assert.IsType<TypeSymbol>(exports["Hue"]).Fields);
        Assert.Equal((true, null, null, "`Dark` = 1"), Written(dark));
        Assert.True(dark is { IsStatic: true, IsConstant: true });
        Assert.True(Assert.Single(alpha.Parameters).IsNameBacktickEscaped);
        Assert.True(Assert.Single(box.Properties).IsNameBacktickEscaped);
        Assert.True(Assert.Single(box.Events).IsNameBacktickEscaped);
    }

    private static (int?, int?, int?) NameOf(Symbol symbol) =>
        (symbol.NameDeclarationLine, symbol.NameDeclarationColumn, symbol.NameDeclarationColumnEnd);

    private static TypeSymbol NestedNamed(TypeSymbol owner, string name)
        => owner.NestedTypes.Single(n => n.Name == name);
}
