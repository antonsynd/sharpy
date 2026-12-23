using System.Reflection;
using Sharpy.Compiler.CodeGen;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>
/// The configurations a record must cover, derived from <see cref="CodeGenContext"/>: a property the emitter could
/// read is mapped to the values the record must hold, or to the reason it is not varied.
/// </summary>
public partial class EmittedCodeIdentityTests
{
    /// <summary>One property of the context: its values and how to read them, or a reason.</summary>
    private sealed record Axis(IReadOnlyList<string> Values, Func<CodeGenContext, IEnumerable<string>> Read, string? NotVaried)
    {
        public static Axis Flag(Func<CodeGenContext, bool> read) => new(["on", "off"], c => [OnOff(read(c))], null);

        public static Axis Of(IReadOnlyList<string> values, Func<CodeGenContext, IEnumerable<string>> read) => new(values, read, null);

        public static Axis Fixed(string reason) => new([], _ => [], reason);
    }

    private static readonly IReadOnlyDictionary<string, Axis> ContextAxes = new Dictionary<string, Axis>(StringComparer.Ordinal)
    {
        [nameof(CodeGenContext.TargetsTestHost)] = Axis.Flag(c => c.TargetsTestHost),
        [nameof(CodeGenContext.EmitLineDirectives)] = Axis.Flag(c => c.EmitLineDirectives),
        [nameof(CodeGenContext.IsEntryPoint)] = Axis.Flag(c => c.IsEntryPoint),
        [nameof(CodeGenContext.IsPackageInit)] = Axis.Flag(c => c.IsPackageInit),
        [nameof(CodeGenContext.ProjectNamespace)] = Axis.Of(["none", "simple", "dotted"], c => [NamespaceKind(c.ProjectNamespace)]),
        [nameof(CodeGenContext.ProjectRootPath)] = Axis.Of(["the file's directory", "above it"], c => [RootKind(c)]),
        [nameof(CodeGenContext.Features)] = Axis.Of(
            FeatureFlags.KnownFeatures.Values.Where(f => f.Scope == FeatureScope.CodeGen).Select(f => f.Name).ToList(),
            c => c.Features.EnabledFeatures.Where(f => FeatureFlags.KnownFeatures[f].Scope == FeatureScope.CodeGen)),
        [nameof(CodeGenContext.SourceFilePath)] = Axis.Fixed("names the input"),
        [nameof(CodeGenContext.ModuleShape)] = Axis.Fixed("the emitter computes it from the module"),
        [nameof(CodeGenContext.Logger)] = Axis.Fixed("a sink: the recorder puts its own there and records the lines"),
        [nameof(CodeGenContext.SemanticBinding)] = Axis.Fixed("the front end computes it from the source and the features"),
        [nameof(CodeGenContext.SemanticInfo)] = Axis.Fixed("the front end computes it from the source and the features"),
        [nameof(CodeGenContext.Ir)] = Axis.Fixed("lowering computes it from the front end's facts and the features"),
    };

    /// <summary>
    /// The combinations the product's routes give the emitter. Not here: the test host together with an entry point and
    /// a namespace, which no emitter branch reads together.
    /// </summary>
    private static readonly string[] RequiredCombinations =
    [
        Combination(false, true, true, "none"), Combination(false, true, false, "none"),
        Combination(false, true, true, "simple"), Combination(false, true, false, "simple"),
        Combination(false, true, true, "dotted"), Combination(false, true, false, "dotted"),
        Combination(true, true, true, "none"), Combination(true, true, false, "dotted"),
        Combination(false, false, true, "none"),
        "package init, namespace=simple", "package init, namespace=dotted",
        "called from " + GeneratorRoute,
    ];

    private static IReadOnlyList<string> RequiredSeen { get; } =
        ContextAxes.SelectMany(a => a.Value.Values.Select(v => $"{a.Key}={v}")).Concat(RequiredCombinations).ToList();

    /// <summary>What one emitter call contributes to the seen configurations.</summary>
    private static List<string> SeenIn(CodeGenContext context, string route)
    {
        var kind = NamespaceKind(context.ProjectNamespace);
        var seen = ContextAxes.SelectMany(a => a.Value.Read(context).Select(v => $"{a.Key}={v}")).ToList();
        seen.Add(Combination(context.TargetsTestHost, context.EmitLineDirectives, context.IsEntryPoint, kind));
        if (context.IsPackageInit)
            seen.Add($"package init, namespace={kind}");
        seen.Add("called from " + route);
        return seen;
    }

    private static string Combination(bool host, bool lines, bool entry, string namespaceKind) =>
        $"host={OnOff(host)} lines={OnOff(lines)} entry={OnOff(entry)} namespace={namespaceKind}";

    private static string NamespaceKind(string? ns) =>
        string.IsNullOrEmpty(ns) ? "none" : ns.Contains('.', StringComparison.Ordinal) ? "dotted" : "simple";

    private static string RootKind(CodeGenContext context) =>
        Path.GetDirectoryName(context.SourceFilePath) == context.ProjectRootPath ? "the file's directory" : "above it";

    /// <summary>What the map gets wrong about the type: a property it lacks, one that is gone, or one it maps to nothing.</summary>
    private static List<string> MapProblems(IReadOnlyDictionary<string, Axis> axes, Type context)
    {
        var settable = context.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Where(p => p.CanWrite).Select(p => p.Name).ToList();
        return settable.Except(axes.Keys, StringComparer.Ordinal).Select(p => $"{p} is settable and not mapped")
            .Concat(axes.Keys.Except(settable, StringComparer.Ordinal).Select(p => $"{p} is mapped and not a settable property"))
            .Concat(axes.Where(a => a.Value.Values.Count == 0 && string.IsNullOrWhiteSpace(a.Value.NotVaried))
                .Select(a => $"{a.Key} has neither values nor a reason"))
            .ToList();
    }
}
