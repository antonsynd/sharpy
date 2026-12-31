using Sharpy.Compiler.Discovery.Caching;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Semantic.Registry;
using Xunit;

using Sharpy.TestInfrastructure;

namespace Sharpy.Compiler.Tests.Semantic;

public class ModuleRegistryTests : IDisposable
{
    private readonly string _testCacheDir;
    private readonly OverloadIndexCache _cache;

    public ModuleRegistryTests()
    {
        // Use a unique temporary directory for each test instance to avoid conflicts
        _testCacheDir = Path.Combine(Path.GetTempPath(), "sharpy-test-cache", Guid.NewGuid().ToString());
        _cache = new OverloadIndexCache(_testCacheDir);
    }

    public void Dispose()
    {
        // Clean up test cache directory
        if (Directory.Exists(_testCacheDir))
        {
            try
            {
                Directory.Delete(_testCacheDir, recursive: true);
            }
            catch
            {
                // Ignore cleanup errors
            }
        }
    }

    [Fact]
    public void Constructor_InitializesSuccessfully()
    {
        var registry = new ModuleRegistry(cache: _cache);

        Assert.NotNull(registry);
        Assert.False(registry.Diagnostics.HasErrors);
    }

    [Fact]
    public void LoadReference_WithSharpyCore_LoadsSuccessfully()
    {
        var registry = new ModuleRegistry(cache: _cache);
        var sharpyCoreAssembly = SharpyCoreReference.Location;

        var result = registry.LoadReference(sharpyCoreAssembly);

        Assert.True(result);
        Assert.False(registry.Diagnostics.HasErrors);
        Assert.Contains("builtins", registry.GetLoadedModules());
    }

    [Fact]
    public void LoadReference_WithNonExistentAssembly_ReturnsFalse()
    {
        var registry = new ModuleRegistry(cache: _cache);

        var result = registry.LoadReference("NonExistent.dll");

        Assert.False(result);
        Assert.True(registry.Diagnostics.HasErrors);
    }

    [Fact]
    public void LoadReference_SameAssemblyTwice_DoesNotDuplicate()
    {
        var registry = new ModuleRegistry(cache: _cache);
        var sharpyCoreAssembly = SharpyCoreReference.Location;

        var result1 = registry.LoadReference(sharpyCoreAssembly);
        var result2 = registry.LoadReference(sharpyCoreAssembly);

        Assert.True(result1);
        Assert.True(result2);
        Assert.Single(registry.GetLoadedModules(), m => m == "builtins");
    }

    [Fact]
    public void GetModuleFunctions_WithBuiltins_ReturnsFunctions()
    {
        var registry = new ModuleRegistry(cache: _cache);
        var sharpyCoreAssembly = SharpyCoreReference.Location;
        registry.LoadReference(sharpyCoreAssembly);

        var functions = registry.GetModuleFunctions("builtins");

        Assert.NotEmpty(functions);
        Assert.Contains(functions, f => f.Name == "print");
        Assert.Contains(functions, f => f.Name == "range");
        Assert.Contains(functions, f => f.Name == "len");
    }

    [Fact]
    public void GetModuleFunctions_WithNonExistentModule_ReturnsEmpty()
    {
        var registry = new ModuleRegistry(cache: _cache);

        var functions = registry.GetModuleFunctions("nonexistent");

        Assert.Empty(functions);
    }

    [Fact]
    public void IsModuleLoaded_WithLoadedModule_ReturnsTrue()
    {
        var registry = new ModuleRegistry(cache: _cache);
        var sharpyCoreAssembly = SharpyCoreReference.Location;
        registry.LoadReference(sharpyCoreAssembly);

        var result = registry.IsModuleLoaded("builtins");

        Assert.True(result);
    }

    [Fact]
    public void IsModuleLoaded_WithNonLoadedModule_ReturnsFalse()
    {
        var registry = new ModuleRegistry(cache: _cache);

        var result = registry.IsModuleLoaded("nonexistent");

        Assert.False(result);
    }

    [Fact]
    public void AddModulePath_WithValidPath_AddsSuccessfully()
    {
        var registry = new ModuleRegistry(cache: _cache);
        var tempPath = Path.GetTempPath();

        registry.AddModulePath(tempPath);

        // No direct way to verify, but should not throw
        Assert.False(registry.Diagnostics.HasErrors);
    }

    [Fact]
    public void AddModulePath_WithNonExistentPath_LogsWarning()
    {
        var registry = new ModuleRegistry(cache: _cache);
        var nonExistentPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());

        // Should not throw, just log warning
        registry.AddModulePath(nonExistentPath);

        Assert.False(registry.Diagnostics.HasErrors);
    }

    [Fact]
    public void ClearCache_DoesNotThrow()
    {
        var registry = new ModuleRegistry(cache: _cache);

        // Should not throw
        registry.ClearCache();

        Assert.False(registry.Diagnostics.HasErrors);
    }

    /// <summary>The defaults of the library's parameters as they are spelled in the index: a double to its last digit, a bool in lower case.</summary>
    [Fact]
    public void DefaultValues_AreReadBackAsTheyWereWritten()
    {
        var registry = new ModuleRegistry(cache: _cache);
        Assert.True(registry.LoadReference(SharpyStdlibReference.Location));
        Sharpy.Compiler.Parser.Ast.Expression? Default(string module, string function, string parameter) => registry.GetModuleFunctions(module)
            .Where(f => f.Name == function).SelectMany(f => f.Parameters).First(p => p.Name == parameter).DefaultValue;

        Assert.Equal("1.0000000000000001E-09", Assert.IsType<Sharpy.Compiler.Parser.Ast.FloatLiteral>(Default("math", "isclose", "relTol")).Value);
        Assert.True(Assert.IsType<Sharpy.Compiler.Parser.Ast.BooleanLiteral>(Default("html", "escape", "quote")).Value);
    }

    /// <summary>Whoever takes only a type, or only a field, of a module uses its assembly as well.</summary>
    [Fact]
    public void GetUsedAssemblyPaths_CountsTypesAndFields()
    {
        var registry = new ModuleRegistry(cache: _cache);
        Assert.True(registry.LoadReference(SharpyStdlibReference.Location));

        registry.BeginCompilation();
        Assert.Empty(registry.GetUsedAssemblyPaths());
        Assert.NotEmpty(registry.GetModuleTypes("fractions"));
        Assert.Single(registry.GetUsedAssemblyPaths());

        registry.BeginCompilation();
        Assert.Empty(registry.GetUsedAssemblyPaths());
        Assert.NotEmpty(registry.GetModuleFields("string"));
        Assert.Single(registry.GetUsedAssemblyPaths());
    }

    /// <summary>A module that exports functions alone is used by whoever takes one, not by whoever asks it for a type.</summary>
    [Fact]
    public void GetUsedAssemblyPaths_CountsFunctions_AndNotAnEmptyAnswer()
    {
        var registry = new ModuleRegistry(cache: _cache);
        Assert.True(registry.LoadReference(SharpyStdlibReference.Location));

        registry.BeginCompilation();
        Assert.Empty(registry.GetModuleTypes("textwrap"));
        Assert.Empty(registry.GetModuleFields("textwrap"));
        Assert.Empty(registry.GetUsedAssemblyPaths());
        Assert.NotEmpty(registry.GetModuleFunctions("textwrap"));
        Assert.Single(registry.GetUsedAssemblyPaths());
    }
}
