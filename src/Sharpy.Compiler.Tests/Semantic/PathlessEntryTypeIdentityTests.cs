using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FluentAssertions;
using Sharpy.TestInfrastructure;
using Xunit;

namespace Sharpy.Compiler.Tests.Semantic;

/// <summary>
/// Type identity of two same-spelled types in one entry file does not depend on whether the entry
/// file carries a path. <see cref="CompilerApi.AnalyzeDocument"/> strips the entry file's path
/// identity (#1087, <c>ProjectConfig.NullifyEntryFilePath</c>), so its source types reach
/// <c>TypeHierarchyService.IsSameType</c> with neither a module nor a file. That branch compared the
/// bare name, so a module <c>T</c> and a nested <c>Host.T</c> were one type there while the path-named
/// doors (<see cref="CompilerApi.Analyze(string, string, CompilerOptions, System.Threading.CancellationToken)"/>,
/// compile) called them two: the editor dropped a SPY0220 the compiler reports (P78 T5b's a1 control,
/// <c>scoping/own_method_annotation_keeps_nested_2423</c>). Every program here is analyzed through both
/// doors; the path-named one is the positive control that the expected count is the compiler's own.
/// </summary>
public class PathlessEntryTypeIdentityTests : IDisposable
{
    private readonly string _tempDir;

    public PathlessEntryTypeIdentityTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"sharpy_pathless_identity_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    private const string ModuleAndNested =
        "class T:\n    def tag(self) -> int:\n        return 94\n\n\n"
        + "class Host:\n    class T:\n        def tag(self) -> int:\n            return 4\n\n";

    private const string TwoHosts =
        "class A:\n    class T:\n        def tag(self) -> int:\n            return 1\n\n\n"
        + "class B:\n    class T:\n        def tag(self) -> int:\n            return 2\n\n";

    /// <summary>(name, source, expected SPY0220 count).</summary>
    private static readonly (string Name, string Source, int Mismatches)[] Programs =
    {
        // Ruling A (plan-777361): the annotation keeps Host.T, the value T() yields to the module T.
        ("own-method-a1", ModuleAndNested
            + "    def own(self) -> int:\n        x: T = T()\n        return x.tag()\n", 1),
        // No P78 rule: a module type assigned to its nested namesake, both spelled out.
        ("module-to-nested", ModuleAndNested
            + "\ndef f() -> int:\n    x: Host.T = T()\n    return x.tag()\n", 1),
        ("nested-to-module", ModuleAndNested
            + "\ndef f() -> int:\n    x: T = Host.T()\n    return x.tag()\n", 1),
        // Two nested namesakes under differently named hosts.
        ("nested-to-nested", TwoHosts
            + "\ndef f() -> int:\n    x: A.T = B.T()\n    return x.tag()\n", 1),
        // Absence controls on the same declarations: each type is still itself.
        ("same-nested", ModuleAndNested
            + "\ndef f() -> int:\n    x: Host.T = Host.T()\n    return x.tag()\n", 0),
        ("same-module", ModuleAndNested
            + "\ndef f() -> int:\n    x: T = T()\n    return x.tag()\n", 0),
        ("same-two-hosts", TwoHosts
            + "\ndef f() -> int:\n    x: B.T = B.T()\n    return x.tag()\n", 0),
    };

    public static IEnumerable<object[]> Cases()
        => from p in Programs
           from door in new[] { "document", "analyze" }
           select new object[] { p.Name, door };

    [Theory]
    [MemberData(nameof(Cases))]
    public void SameSpelledTypes_KeepTheirIdentity_WithOrWithoutAnEntryPath(string program, string door)
    {
        var (_, source, expected) = Programs.Single(p => p.Name == program);
        var path = Path.Combine(_tempDir, "main.spy");
        File.WriteAllText(path, source);

        var api = new CompilerApi(null, new[] { SharpyCoreReference.Location });
        var options = new CompilerOptions { OutputType = "library" };
        var result = door == "document"
            ? api.AnalyzeDocument(source, path, options, null, default)
            : api.Analyze(source, path, options, default);

        var codes = result.Diagnostics.Where(d => d.IsError).Select(d => $"{d.Code}: {d.Message}").ToList();
        codes.Count(c => c.StartsWith("SPY0220", StringComparison.Ordinal)).Should().Be(expected,
            because: $"{door} must type '{program}' as compile does; errors: [{string.Join("; ", codes)}]");
        codes.Should().HaveCount(expected, "no other error is in play");
    }
}
