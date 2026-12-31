using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Semantic.Registry;
using Sharpy.Compiler.Tests.Helpers;
using Sharpy.Compiler.Tests.Integration;
using Sharpy.TestInfrastructure;
using Sharpy.TestInfrastructure.Integration;
using Xunit;
using Xunit.Abstractions;

namespace Sharpy.Compiler.Tests.Semantic;

/// <summary>
/// Tests for import error recovery, which prevents cascading errors when imports fail.
/// When a module import fails, error recovery symbols are injected to suppress
/// "undefined identifier" errors that would otherwise cascade from the import failure.
/// </summary>
public class ImportErrorRecoveryTests : IntegrationTestBase
{
    public ImportErrorRecoveryTests(ITestOutputHelper output) : base(output)
    {
    }

    /// <summary>Analyzes through the live route (CompilerApi → ProjectCompiler Phase 4).</summary>
    private static SemanticResult AnalyzeLive(string source)
        => new CompilerApi(null, new[] { SharpyCoreReference.Location }).Analyze(source);

    /// <summary>Every error as <c>code@line:col</c>, sorted.</summary>
    private static List<string> ErrorCodes(SemanticResult result)
        => result.Diagnostics.Where(d => d.IsError).Select(d => $"{d.Code}@{d.Line}:{d.Column}")
            .OrderBy(x => x, StringComparer.Ordinal).ToList();

    [Fact]
    public void FromImport_ModuleNotFound_NoUndefinedIdentifierError()
    {
        // When import fails, only the import error should be reported
        // The imported symbol should be available as an error recovery symbol
        var source = @"
from nonexistent_module import helper

def main():
    helper(42)
";

        var result = CompileAndExecute(source);

        // Should have exactly one error: the import error
        Assert.False(result.Success);
        Assert.Single(result.CompilationErrors, e => e.Contains("Cannot find module"));
        Assert.DoesNotContain(result.CompilationErrors, e => e.Contains("Undefined"));
    }

    [Fact]
    public void FromImport_ModuleNotFound_MultipleSymbols_AllRecovered()
    {
        // Multiple imported symbols should all be recovered
        var source = @"
from nonexistent_module import foo, bar, baz

def main():
    foo()
    bar()
    baz()
";

        var result = CompileAndExecute(source);

        // Should have exactly one error: the import error
        Assert.False(result.Success);
        Assert.Single(result.CompilationErrors, e => e.Contains("Cannot find module"));
        Assert.DoesNotContain(result.CompilationErrors, e => e.Contains("Undefined"));
    }

    [Fact]
    public void FromImport_ModuleNotFound_WithValidTypeError_BothReported()
    {
        // Type errors unrelated to the import should still be reported
        var source = @"
from nonexistent_module import helper

def main():
    x: int = ""not an int""
";

        var result = CompileAndExecute(source);

        // Should have two errors: import error and type mismatch
        Assert.False(result.Success);
        Assert.Contains(result.CompilationErrors, e => e.Contains("Cannot find module"));
        Assert.Contains(result.CompilationErrors, e => e.Contains("Cannot assign"));
    }

    [Fact]
    public void FromImport_ModuleNotFound_AliasedImport_NoUndefinedError()
    {
        // Aliased imports should also be recovered
        var source = @"
from nonexistent_module import helper as h

def main():
    h(42)
";

        var result = CompileAndExecute(source);

        // Should have exactly one error: the import error
        Assert.False(result.Success);
        Assert.Single(result.CompilationErrors, e => e.Contains("Cannot find module"));
        Assert.DoesNotContain(result.CompilationErrors, e => e.Contains("Undefined"));
    }

    [Fact]
    public void FromImport_ModuleNotFound_UsedInExpression_NoUndefinedError()
    {
        // Error recovery symbols should work in expressions
        var source = @"
from nonexistent_module import helper

def main():
    x: int = helper(1) + helper(2)
";

        var result = CompileAndExecute(source);

        // Should have exactly one error: the import error
        Assert.False(result.Success);
        Assert.Single(result.CompilationErrors, e => e.Contains("Cannot find module"));
        Assert.DoesNotContain(result.CompilationErrors, e => e.Contains("Undefined"));
    }

    [Fact]
    public void FromImport_ModuleNotFound_UsedAsVariable_NoUndefinedError()
    {
        // Error recovery symbols should work when used as variables (not called)
        var source = @"
from nonexistent_module import helper

def main():
    x = helper
";

        var result = CompileAndExecute(source);

        // Should have exactly one error: the import error
        Assert.False(result.Success);
        Assert.Single(result.CompilationErrors, e => e.Contains("Cannot find module"));
        Assert.DoesNotContain(result.CompilationErrors, e => e.Contains("Undefined"));
    }

    [Fact]
    public void SuccessfulImport_NoErrorRecovery()
    {
        // Successful imports should not create error recovery symbols
        using var helper = new ProjectCompilationHelper(Output);
        helper.WithRootNamespace("Test")
            .AddSourceFile("main.spy", @"
from lib import greet

def main():
    greet()
")
            .AddSourceFile("lib.spy", @"
def greet():
    print(""Hello"")
")
            .CreateProjectFile();

        var result = helper.Compile();

        Assert.True(result.Success, string.Join("; ", result.Diagnostics.GetErrors().Select(d => d.Message)));
        Assert.Empty(result.Diagnostics.GetErrors());
    }

    [Fact]
    public void ErrorRecoverySymbol_HasCorrectProperties()
    {
        // A from-import of a missing module binds an error-recovery symbol for each name, so the
        // name's use draws no SPY0200 — exactly one SPY0300, at the import.
        var result = AnalyzeLive("from nonexistent import foo\n\ndef main() -> None:\n    foo(42)\n");

        Assert.Equal(new[] { "SPY0300@1:1" }, ErrorCodes(result));
        var symbol = result.SymbolTable!.Lookup("foo");
        Assert.NotNull(symbol);
        Assert.True(symbol.IsErrorRecovery);
        Assert.Equal("nonexistent", symbol.OriginalModule);

        // Positive control on the same use: with no import binding the name, the instrument sees
        // the SPY0200 the recovery suppresses.
        Assert.Equal(new[] { "SPY0200@4:5" }, ErrorCodes(AnalyzeLive("\n\ndef main() -> None:\n    foo(42)\n")));
    }

    [Fact]
    public void RegularImport_ModuleNotFound_NoUndefinedIdentifierError()
    {
        // Regular 'import' statement should also use error recovery
        var source = @"
import nonexistent

def main():
    x = nonexistent.foo(42)
";

        var result = CompileAndExecute(source);

        // Should have exactly one error: the import error
        Assert.False(result.Success);
        Assert.Single(result.CompilationErrors, e => e.Contains("Cannot find module"));
        Assert.DoesNotContain(result.CompilationErrors, e => e.Contains("Undefined"));
    }

    [Fact]
    public void RegularImport_ModuleNotFound_MemberAccess_NoUndefinedError()
    {
        // Member access on error recovery modules should not produce cascading errors
        var source = @"
import nonexistent

def main():
    a = nonexistent.foo
    b = nonexistent.bar.baz
    c = nonexistent.helper(1, 2, 3)
";

        var result = CompileAndExecute(source);

        // Should have exactly one error: the import error
        Assert.False(result.Success);
        Assert.Single(result.CompilationErrors, e => e.Contains("Cannot find module"));
        Assert.DoesNotContain(result.CompilationErrors, e => e.Contains("Undefined"));
        Assert.DoesNotContain(result.CompilationErrors, e => e.Contains("has no member"));
    }

    [Fact]
    public void RegularImport_ModuleNotFound_AliasedImport_NoUndefinedError()
    {
        // Aliased regular imports should also use error recovery
        var source = @"
import nonexistent as ne

def main():
    x = ne.foo(42)
";

        var result = CompileAndExecute(source);

        // Should have exactly one error: the import error
        Assert.False(result.Success);
        Assert.Single(result.CompilationErrors, e => e.Contains("Cannot find module"));
        Assert.DoesNotContain(result.CompilationErrors, e => e.Contains("Undefined"));
    }

    [Fact]
    public void RegularImport_ModuleNotFound_WithValidTypeError_BothReported()
    {
        // Type errors unrelated to the import should still be reported
        var source = @"
import nonexistent

def main():
    x: int = ""not an int""
    y = nonexistent.foo
";

        var result = CompileAndExecute(source);

        // Should have two errors: import error and type mismatch
        Assert.False(result.Success);
        Assert.Contains(result.CompilationErrors, e => e.Contains("Cannot find module"));
        Assert.Contains(result.CompilationErrors, e => e.Contains("Cannot assign"));
    }

    [Fact]
    public void RegularImport_ErrorRecoveryModule_HasCorrectProperties()
    {
        // A plain import of a missing module binds an error-recovery MODULE, so a member access on
        // it draws no SPY0200 — exactly one SPY0300, at the import.
        var result = AnalyzeLive("import nonexistent\n\ndef main() -> None:\n    nonexistent.foo(42)\n");

        Assert.Equal(new[] { "SPY0300@1:8" }, ErrorCodes(result));
        var symbol = result.SymbolTable!.Lookup("nonexistent");
        Assert.NotNull(symbol);
        Assert.IsType<ModuleSymbol>(symbol);
        Assert.True(symbol.IsErrorRecovery);

        // Positive control on the same use: without the import the module name is SPY0200.
        Assert.Equal(new[] { "SPY0200@4:5" }, ErrorCodes(AnalyzeLive("\n\ndef main() -> None:\n    nonexistent.foo(42)\n")));

        // The ALIAS spelling: the root-cause mark is keyed by the module name, which `ne` does not
        // spell, so only the bound module's recovery flag keeps `ne.foo` from cascading (SPY0203).
        var aliased = AnalyzeLive("import nonexistent as ne\n\ndef main() -> None:\n    ne.foo(42)\n");
        Assert.Equal(new[] { "SPY0300@1:8" }, ErrorCodes(aliased));
        var aliasSymbol = aliased.SymbolTable!.Lookup("ne");
        Assert.NotNull(aliasSymbol);
        Assert.True(aliasSymbol.IsErrorRecovery);
    }

    [Fact]
    public void FromImport_ModuleNotFound_UsedAsTypeAnnotation_NoTypeNotFoundError()
    {
        // Error recovery symbols should suppress "type not found" errors when used in type annotations
        var source = @"
from nonexistent_module import SomeType

def main():
    x: SomeType = None
    print(x)
";

        var result = CompileAndExecute(source);

        // Should have exactly one error: the import error
        Assert.False(result.Success);
        Assert.Single(result.CompilationErrors, e => e.Contains("Cannot find module"));
        Assert.DoesNotContain(result.CompilationErrors, e => e.Contains("Type") && e.Contains("not found"));
    }

    [Fact]
    public void FromImport_ModuleNotFound_UsedAsMultipleTypeAnnotations_NoTypeNotFoundErrors()
    {
        // Multiple uses of error recovery symbol as type annotation should all be suppressed
        var source = @"
from nonexistent_module import SomeType

def process(item: SomeType) -> SomeType:
    return item

def main():
    x: SomeType = None
    y: list[SomeType] = []
    print(x)
";

        var result = CompileAndExecute(source);

        // Should have exactly one error: the import error
        Assert.False(result.Success);
        Assert.Single(result.CompilationErrors, e => e.Contains("Cannot find module"));
        Assert.DoesNotContain(result.CompilationErrors, e => e.Contains("Type") && e.Contains("not found"));
    }

    [Fact]
    public void MultiFile_ImportErrorInOneFile_TypeErrorInOtherFile_BothReported()
    {
        // Multi-file scenario: import fails in lib.spy, type error in main.spy
        // Both errors should be reported - the import error doesn't mask the type error
        using var helper = new ProjectCompilationHelper(Output);
        helper.WithRootNamespace("Test")
            .AddSourceFile("main.spy", @"
from lib import helper

def main():
    # Type error unrelated to import
    x: int = ""not an int""
    print(x)
")
            .AddSourceFile("lib.spy", @"
# This file has a bad import
from nonexistent import foo

def helper() -> int:
    return 42
")
            .CreateProjectFile();

        var result = helper.Compile();

        // Should fail with both errors: import error and type error
        Assert.False(result.Success, "Compilation should fail");
        var errors = result.Diagnostics.GetErrors().Select(d => d.Message).ToList();
        Assert.Contains(errors, e => e.Contains("Cannot find module 'nonexistent'"));
        Assert.Contains(errors, e => e.Contains("Cannot assign"));
    }

    [Fact]
    public void MultiFile_TransitiveImportError_NoCascadingErrors()
    {
        // Multi-file scenario: main imports lib which imports nonexistent
        // Only the import error should be reported, not cascading "undefined" errors
        using var helper = new ProjectCompilationHelper(Output);
        helper.WithRootNamespace("Test")
            .AddSourceFile("main.spy", @"
from lib import process

def main():
    result = process(42)
    print(result)
")
            .AddSourceFile("lib.spy", @"
from nonexistent import helper

def process(x: int) -> int:
    return helper(x)
")
            .CreateProjectFile();

        var result = helper.Compile();

        // Should fail with import error but no cascading "undefined" errors
        Assert.False(result.Success, "Compilation should fail");
        var errors = result.Diagnostics.GetErrors().Select(d => d.Message).ToList();
        Assert.Contains(errors, e => e.Contains("Cannot find module 'nonexistent'"));
        Assert.DoesNotContain(errors, e => e.Contains("Undefined identifier 'helper'"));
    }

    [Fact]
    public void FromImport_ModuleNotFound_BinaryOperations_NoOperatorError()
    {
        // Error recovery symbols used in binary operations should not cause operator errors
        var source = @"
from nonexistent_module import value

def main():
    x = value + 10
    y = value * 2
    z = value - 5
";

        var result = CompileAndExecute(source);

        // Should have exactly one error: the import error
        Assert.False(result.Success);
        Assert.Single(result.CompilationErrors, e => e.Contains("Cannot find module"));
        Assert.DoesNotContain(result.CompilationErrors, e => e.Contains("does not support operator"));
    }

    [Fact]
    public void FromImport_ModuleNotFound_ChainedMemberAccess_NoCascadingErrors()
    {
        // Chained member access on error recovery symbol should not cascade
        var source = @"
from nonexistent_module import helper

def main():
    result = helper.first.second.third
    print(result)
";

        var result = CompileAndExecute(source);

        // Should have exactly one error: the import error
        Assert.False(result.Success);
        Assert.Single(result.CompilationErrors, e => e.Contains("Cannot find module"));
        Assert.DoesNotContain(result.CompilationErrors, e => e.Contains("has no member"));
    }

    [Fact]
    public void FromImport_ModuleNotFound_InListComprehension_NoCascadingErrors()
    {
        // Error recovery symbol used in list comprehension should not cause cascading errors
        var source = @"
from nonexistent_module import process

def main():
    items = [1, 2, 3]
    results = [process(x) for x in items]
    print(results)
";

        var result = CompileAndExecute(source);

        // Should have exactly one error: the import error
        Assert.False(result.Success);
        Assert.Single(result.CompilationErrors, e => e.Contains("Cannot find module"));
        Assert.DoesNotContain(result.CompilationErrors, e => e.Contains("Undefined"));
    }

    [Fact]
    public void FromImport_ModuleNotFound_InConditionalExpression_NoCascadingErrors()
    {
        // Error recovery symbol used in conditional expression should not cascade
        var source = @"
from nonexistent_module import check

def main():
    value = 42 if check(True) else 0
    print(value)
";

        var result = CompileAndExecute(source);

        // Should have exactly one error: the import error
        Assert.False(result.Success);
        Assert.Single(result.CompilationErrors, e => e.Contains("Cannot find module"));
        Assert.DoesNotContain(result.CompilationErrors, e => e.Contains("Undefined"));
    }

    [Fact]
    public void FromImport_ModuleNotFound_InMethodCall_NoCascadingErrors()
    {
        // Error recovery symbol used as method call receiver should not cascade
        var source = @"
from nonexistent_module import obj

def main():
    result = obj.method(1, 2, 3)
    print(result)
";

        var result = CompileAndExecute(source);

        // Should have exactly one error: the import error
        Assert.False(result.Success);
        Assert.Single(result.CompilationErrors, e => e.Contains("Cannot find module"));
        Assert.DoesNotContain(result.CompilationErrors, e => e.Contains("has no member"));
        Assert.DoesNotContain(result.CompilationErrors, e => e.Contains("is not callable"));
    }

    [Fact]
    public void FromImport_ModuleNotFound_AsParameter_NoCascadingErrors()
    {
        // Error recovery symbol passed as function parameter should not cascade
        var source = @"
from nonexistent_module import helper

def process(x: int) -> int:
    return x * 2

def main():
    result = process(helper)
    print(result)
";

        var result = CompileAndExecute(source);

        // Should have the import error (type mismatch might also be reported since
        // we pass unknown type where int is expected, but no "undefined" error)
        Assert.False(result.Success);
        Assert.Contains(result.CompilationErrors, e => e.Contains("Cannot find module"));
        Assert.DoesNotContain(result.CompilationErrors, e => e.Contains("Undefined"));
    }

    /// <summary>A module that is refused by its name is not marked as an error recovery; one that is not found is.</summary>
    [Theory]
    [InlineData("from typing import List\n", false)]
    [InlineData("from no_such_module import x\n", true)]
    public void ResolveFromImport_MarksAMissingModuleAsErrorRecovery_AndNotARefusedOne(string source, bool expected)
    {
        var tokens = new Sharpy.Compiler.Lexer.Lexer(source, NullLogger.Instance).TokenizeAll();
        var import = (FromImportStatement)new Sharpy.Compiler.Parser.Parser(tokens, NullLogger.Instance).ParseModule().Body[0];

        Assert.Equal(expected, new ImportResolver(NullLogger.Instance).ResolveFromImport(import, Path.GetTempPath())!.IsErrorRecovery);
    }
}
