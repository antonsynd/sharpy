using System.Collections.Immutable;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Lowering;
using Sharpy.Compiler.Model;
using Sharpy.Compiler.Project;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>
/// What a compilation leaves behind besides its units and its list of diagnostics: every store of the project model and
/// the lowered program (<see cref="SemanticFacts"/>), the diagnostics as reported, the files' own bags and the log.
/// </summary>
public partial class EmittedCodeIdentityTests
{
    /// <summary>
    /// <see cref="Text"/> is kept outside the input's file, compressed and by its digest; <see cref="ClrSymbols"/> once
    /// per record. <see cref="Reported"/> is the project's bag before suppression, promotion, cap and the drop of repeats.
    /// </summary>
    private sealed record Detail(
        string Text, IReadOnlyDictionary<string, string> ClrSymbols, IReadOnlyList<CompilerDiagnostic> Reported);

    private static Detail DetailOf(
        ProjectModel? model, ImportResolver? resolver, FeatureFlags features, DiagnosticBag diagnostics, PipelineLogger log,
        string directory, Workspace workspace)
    {
        string Normalize(string? text) => workspace.Normalize(text).Replace(workspace.Normalize(directory), "<DIR>", StringComparison.Ordinal);

        var text = new StringBuilder();
        IReadOnlyDictionary<string, string> clrSymbols = new Dictionary<string, string>();
        if (model is not null)
        {
            // A project whose imports form a ring stops before the log's first line.
            if (model.DependencyGraph is { } graph)
                PinBuildOrder(graph);
            var also = new List<object>();
            if (resolver is not null)
                also.Add(resolver);
            if (model.IrCompilation is { } ir && model.SemanticInfo is { } info)
            {
                FeatureFlags RunOn(IrModule module) => resolver?.GetEffectiveFeatures(features, module.FilePath) ?? features;
                also.AddRange(ir.Modules.Select(m => RewrittenByTheOtherPasses(m, RunOn(m), model.GlobalSymbols, info)).Except(ir.Modules));
            }
            (var facts, clrSymbols) = SemanticFacts.Of(model, also, Normalize, HalfMerged(diagnostics.GetAll()));
            text.Append(facts);
            foreach (var unit in model.Units.Values)
            {
                text.Append("== unit ").Append(Normalize(unit.FilePath)).Append(" bag\n");
                if (unit.Metrics is { } metrics)
                    text.Append($"metrics symbols={metrics.SymbolCount} diagnostics={metrics.DiagnosticCount} validators={string.Join(',', metrics.ValidatorTimes.Keys)}\n");
                AppendDiagnostics(text, "reported", unit.Diagnostics.Reported, Normalize);
                AppendDiagnostics(text, "kept", unit.Diagnostics.GetAll(), Normalize);
            }
        }

        text.Append("== log\n");
        foreach (var line in log.Lines)
            text.Append(Escaped(Normalize(line))).Append('\n');
        return new Detail(text.ToString(), clrSymbols, diagnostics.Reported);
    }

    /// <summary>The table of <c>SemanticInfo</c> whose merge a conflict stopped, or null: the exception's text names it.</summary>
    private static string? HalfMerged(IReadOnlyList<CompilerDiagnostic> diagnostics) => diagnostics
        .Where(d => d.Code == DiagnosticCodes.Infrastructure.InternalCompilerError)
        .Select(d => Regex.Match(d.Message, @"^internal compiler error \(SemanticInfoMergeConflictException\): .*? conflict in (\w+) at "))
        .FirstOrDefault(m => m.Success)?.Groups[1].Value;

    private static void AppendDiagnostics(StringBuilder text, string what, IReadOnlyList<CompilerDiagnostic> diagnostics, Func<string?, string> normalize)
    {
        foreach (var diagnostic in InOneOrder(diagnostics))
            text.Append(what).Append(' ').Append(Escaped(RenderDiagnostic(diagnostic, normalize))).Append('\n');
    }

    /// <summary>
    /// The optimisation passes run only where a program asks for them, and few fixtures do. They are pure, so the
    /// recorder runs all of them over every module that was lowered, except those the compiler has run on it: it never
    /// runs a pass on what that pass made, and whether that would build a new tree or return the old one is no fact.
    /// </summary>
    private static IrModule RewrittenByTheOtherPasses(IrModule module, FeatureFlags run, SymbolTable symbols, SemanticInfo info) =>
        IrPassManager.Default.Run(module, FeatureFlags.None.Enable(Passes.Where(p => !run.IsEnabled(p))), new IrRewriteContext(symbols, info));

    private static readonly IReadOnlyList<string> Passes =
        FeatureFlags.KnownFeatures.Values.Where(f => f.Scope == FeatureScope.CodeGen).Select(f => f.Name).ToList();

    private static readonly FieldInfo ModelOf =
        typeof(ProjectCompiler).GetField("_projectModel", BindingFlags.Instance | BindingFlags.NonPublic)!;

    /// <summary>
    /// The compiler analyses sibling modules in the order of a hash set of their paths, and string hashes change from
    /// process to process (#2914). Every scope number, every line of the log and every repeated label would follow. The
    /// sets of the graph are therefore rebuilt to enumerate by path: one of the orders the compiler can take, the same
    /// one in every run. What this hides is a change in which of those orders is taken.
    /// </summary>
    private static void PinBuildOrder(DependencyGraph graph)
    {
        if (graph.AllFiles is ImmutableHashSet<string> { KeyComparer: ByPath } || graph.AllFiles.Count < 2)
            return;
        var files = graph.AllFiles.Order(StringComparer.Ordinal).ToList();
        var byPath = new ByPath(files.Select((f, i) => (f, i)).ToDictionary(StringComparer.Ordinal));
        IReadOnlyDictionary<string, ImmutableHashSet<string>> Pinned(IReadOnlyDictionary<string, ImmutableHashSet<string>> map) =>
            files.Where(map.ContainsKey).ToDictionary(f => f, f => map[f].ToImmutableHashSet(byPath));
        void Replace(string property, object value) =>
            typeof(DependencyGraph).GetField($"<{property}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(graph, value);

        Replace(nameof(DependencyGraph.FileDependencies), Pinned(graph.FileDependencies));
        Replace(nameof(DependencyGraph.ReverseDependencies), Pinned(graph.ReverseDependencies));
        Replace(nameof(DependencyGraph.AllFiles), files.ToImmutableHashSet(byPath));
    }

    /// <summary>Hashes a path to its place among the graph's paths: an immutable set enumerates by ascending hash.</summary>
    private sealed class ByPath(Dictionary<string, int> places) : IEqualityComparer<string>
    {
        public bool Equals(string? x, string? y) => string.Equals(x, y, StringComparison.Ordinal);
        public int GetHashCode(string path) => places.GetValueOrDefault(path, -1);
    }

    private static string Escaped(string line) => line.Replace("\\", "\\\\").Replace("\r", "\\r").Replace("\n", "\\n");

    /// <summary>
    /// What the pipeline says at the levels of a verbose run, without durations and stack frames. What the lexer and the parser say of
    /// every token and rule is left out: no semantic phase writes it.
    /// </summary>
    /// <remarks>
    /// The log is also the one place inside the pipeline that the recorder is called from between the building of the
    /// dependency graph and its first use, so it is where <see cref="PinBuildOrder"/> is applied.
    /// </remarks>
    private sealed class PipelineLogger : ICompilerLogger
    {
        /// <summary>The compiler this log belongs to.</summary>
        public ProjectCompiler? Compiler { get; set; }

        private static readonly Regex Duration = new(@"\b\d+([.,]\d+)? ?ms\b", RegexOptions.Compiled);

        /// <summary>The frames below a logged exception name the compiler's own methods and lines, which every edit moves.</summary>
        private static readonly Regex Frames = new(@"(\r?\n\s+at [^\r\n]+)+", RegexOptions.Compiled);
        private readonly List<string> _lines = [];

        public IReadOnlyList<string> Lines => _lines;

        public bool IsEnabled(CompilerLogLevel level) => level != CompilerLogLevel.Trace;
        public bool SupportsStructuredLogging => true;
        public void LogEvent(CompilerEvent evt) => _lines.Add($"event {Timeless(evt)}");
        public void LogError(string message, int line, int column) => Add($"error {line}:{column} {message}");
        public void LogWarning(string message, int line, int column) => Add($"warning {line}:{column} {message}");
        public void LogInfo(string message) => Add($"info {message}");
        public void LogDebug(string message) => Add($"debug {message}");
        public void LogTrace(string message) => Add($"trace {message}");
        public void LogMetrics(string metricsOutput) { }
        public void LogTokenRead(string tokenType, int line, int column, string value) { }
        public void LogIndentChange(int oldLevel, int newLevel) { }
        public void LogParseEnter(string rule, int tokenPosition) { }
        public void LogParseExit(string rule, bool success) { }

        private void Add(string line)
        {
            _lines.Add(Frames.Replace(Duration.Replace(line, "<n>ms"), "\n   at <frames>"));
            if (Compiler is not null && ModelOf.GetValue(Compiler) is ProjectModel { DependencyGraph: { } graph })
                PinBuildOrder(graph);
        }

        private static CompilerEvent Timeless(CompilerEvent evt) =>
            (evt is PhaseEndEvent end ? end with { Duration = default } : evt) with { Timestamp = default };
    }
}
