using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sharpy.Compiler.CodeGen;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Discovery.Caching;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Project;
using Sharpy.Compiler.Semantic.Registry;
using Sharpy.Compiler.Services;
using Sharpy.Compiler.Shared;
using Sharpy.TestInfrastructure.Integration;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>
/// The routes into the emitter, each stopped after emission, and the seam that observes it:
/// <see cref="ICodeEmitterFactory"/>, through which the product builds every emitter. The raw tree is digested there,
/// before any route prints it and parses it again.
/// </summary>
public partial class EmittedCodeIdentityTests
{
    private const string GeneratorRoute = "CompileGeneratorAssembly";

    /// <summary>What one input produced: its units and diagnostics, and every call of the emitter.</summary>
    private sealed record Outcome(
        IReadOnlyList<CompilerDiagnostic> Diagnostics, IReadOnlyDictionary<string, string> Units, IReadOnlyList<EmitterCall> Calls, string? EntryPath)
    {
        public string? Exception { get; init; }

        /// <summary>What the compilation left behind besides its result; null on a route that does not hand it out.</summary>
        public Detail? Detail { get; init; }

        /// <summary>The names of the files that the build read from its cache.</summary>
        public IReadOnlyList<string> Served { get; init; } = [];

        /// <summary>Why this outcome does not show what the input is for. No input is allowed that.</summary>
        public IReadOnlyList<string> Setup { get; init; } = [];

        public static Outcome Thrown(Exception exception) =>
            new([], new Dictionary<string, string>(), [], null) { Exception = $"{exception.GetType().FullName}: {exception.Message}" };
    }

    /// <summary>One call of the emitter: the context it was given and what it made of it.</summary>
    private sealed record EmitterCall(
        string? SourceFile, string Route, bool Logs, bool Host, bool Lines, bool IsEntryPoint, bool IsPackageInit, string Namespace, string? RootPath,
        IReadOnlyList<string> Features, IReadOnlyList<string> Seen, IReadOnlyList<string> Log,
        IReadOnlyList<CompilerDiagnostic> Diagnostics, string Digest, string? Exception)
    {
        public bool IsGenerator => Route == GeneratorRoute;
    }

    /// <summary>A scratch directory for one recording, and the path spellings a record must not depend on.</summary>
    private sealed class Workspace : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), $"sharpy_emit_identity_{Guid.NewGuid():N}");
        private readonly string? _recordDirectory;

        public Workspace(string? recordDirectory = null)
        {
            _recordDirectory = recordDirectory;
            Directory.CreateDirectory(_root);
            _shapeAssembly = new Lazy<string>(() =>
            {
                var path = Path.Combine(Directory.CreateDirectory(Path.Combine(_root, "built")).FullName, ShapesAssembly + ".dll");
                File.WriteAllBytes(path, BuildShapeAssembly());
                return path;
            });
        }

        private readonly Lazy<string> _shapeAssembly;

        /// <summary>The referenced assembly of the leg <c>shapes</c>. Written once: another write time is another input of a build.</summary>
        public string ShapeAssembly => _shapeAssembly.Value;

        public string Sources => Path.Combine(_root, "src");
        public string Crashes => Path.Combine(_root, "crash");

        public ModuleRegistry NewRegistry(IEnumerable<string> references)
        {
            var registry = new ModuleRegistry(NullLogger.Instance, new OverloadIndexCache(Path.Combine(_root, "cache")));
            foreach (var reference in references)
                registry.LoadReference(reference);
            return registry;
        }

        /// <summary>A crash bundle's directory is named after the time and the process.</summary>
        private static readonly Regex CrashBundle = new(@"(\.sharpy-crash/)[\d-]+", RegexOptions.Compiled);

        public string Normalize(string? text)
        {
            if (string.IsNullOrEmpty(text))
                return "";
            if (!text.Contains(Path.DirectorySeparatorChar))
                return text;
            text = text.Replace(_root, "<WORK>", StringComparison.Ordinal);
            if (_recordDirectory != null)
                text = text.Replace(_recordDirectory, "<OUT>", StringComparison.Ordinal);
            return CrashBundle.Replace(text.Replace(FixtureRoots.RepositoryRoot, "<REPO>", StringComparison.Ordinal), "$1<bundle>");
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_root, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A scratch directory left behind changes no record.
            }
        }
    }

    private static Outcome Run(Input input, Configuration passed, Workspace workspace)
    {
        try
        {
            return input.Compile(passed, workspace);
        }
        catch (Exception ex)
        {
            return Outcome.Thrown(ex);
        }
    }

    /// <summary>
    /// A single file, copied alone into a directory of its own as the fixture suite does, so that no sibling is
    /// importable. <see cref="CompilerApi"/> hands out neither the project model nor the lowered program, so only leg
    /// <c>b</c> goes through it; the others hand the same synthetic project to <see cref="ProjectCompiler"/> and keep both.
    /// </summary>
    private static Outcome CompileSingleFile(string id, string file, Configuration passed, string[] references, Workspace workspace, bool throughApi = false) =>
        CompileSource(id, Path.GetFileName(file), File.ReadAllText(file), passed, references, workspace, throughApi);

    private static Outcome CompileSource(
        string id, string name, string source, Configuration passed, string[] references, Workspace workspace, bool throughApi = false)
    {
        var path = Path.Combine(workspace.Sources, id, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, source);
        return passed.Lines
            ? CompileEntryFile(path, passed, references, workspace, throughApi)
            : CompileProject(ProjectOf(Path.GetDirectoryName(path)!, Path.GetFileName(path), [path], passed, workspace), passed, references, workspace);
    }

    /// <summary>The entry file and the local imports the compiler finds from it.</summary>
    private static Outcome CompileEntryFile(
        string path, Configuration passed, string[] references, Workspace workspace, bool throughApi = false)
    {
        var factory = new CapturingFactory(workspace, passed.Quiet);
        var rootNamespace = passed.Namespace is "" or SyntheticProject.DefaultMultiFileRootNamespace ? null : passed.Namespace;
        var options = passed.Host
            ? new CompilerOptions { OutputType = passed.Output, TargetsTestHost = true, Namespace = rootNamespace, Features = passed.FeatureFlags }
            : CompilerOptionsFactory.ForCli(outputType: passed.Output, features: passed.FeatureFlags, @namespace: rootNamespace);
        (options.MaxErrors, options.WarningsAsErrors) = (passed.MaxErrors, passed.WarningsAsErrors);
        if (!throughApi)
        {
            options.References = references;
            var config = SyntheticProject.BuildConfig(File.ReadAllText(path), path, options, NullLogger.Instance);
            return CompileProject(config, ProjectOptionsMerge.Merge(options, incremental: false), references, workspace, passed.Quiet)
                with
            { EntryPath = path };
        }

        var result = new CompilerApi(NullLogger.Instance, references, factory).CompileFile(path, options);
        return new Outcome(result.Diagnostics.ToList(), result.GeneratedCSharpFiles, factory.Calls, path);
    }

    /// <summary>Every source under a directory as one project, the way the multi-file fixture suite builds it.</summary>
    private static Outcome CompileDirectory(string directory, string entry, Configuration passed, string[] references, Workspace workspace)
    {
        var sources = SourceGlob.EnumerateSourceFiles(directory, "*.spy", SearchOption.AllDirectories)
            .OrderBy(f => f, StringComparer.Ordinal).ToList();
        return CompileProject(ProjectOf(directory, entry, sources, passed, workspace), passed, references, workspace);
    }

    private static Outcome CompileSpyProject(ProjectConfig config, string[] references, Workspace workspace)
    {
        var options = CompilerOptionsFactory.ForProject(config, defaultReferences: references);
        return CompileProject(config, ProjectOptionsMerge.Merge(options, config, incremental: false), options.References ?? [], workspace);
    }

    private static Outcome CompileProject(ProjectConfig config, Configuration passed, string[] references, Workspace workspace) =>
        CompileProject(config, ProjectCompilerOptions.Default with
        {
            Features = passed.FeatureFlags,
            MaxErrors = passed.MaxErrors,
            WarningsAsErrors = passed.WarningsAsErrors,
        }, references, workspace, passed.Quiet);

    private static Outcome CompileProject(
        ProjectConfig config, ProjectCompilerOptions options, string[] references, Workspace workspace, bool quiet = false)
    {
        var factory = new CapturingFactory(workspace, quiet);
        var log = new PipelineLogger();
        var compiler = new ProjectCompiler(log, workspace.NewRegistry(references), options, factory);
        log.Compiler = compiler;
        var result = compiler.Compile(config, CancellationToken.None, emitAssembly: false);
        var entry = config.OutputType == "exe" && config.EntryPoint is { } e ? Path.Combine(config.ProjectDirectory, e) : null;
        return new Outcome(result.Diagnostics.GetAll().ToList(), result.GeneratedCSharpFiles, factory.Calls, entry)
        {
            Detail = DetailOf(result.ProjectModel, result.ImportResolver, result.Diagnostics, log, config.ProjectDirectory, workspace),
            Served = result.Metrics?.SkippedFiles.Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal).ToList() ?? [],
        };
    }

    private static ProjectConfig ProjectOf(string directory, string entry, List<string> sources, Configuration passed, Workspace workspace, string? sourceRoot = null) => new()
    {
        ProjectDirectory = directory,
        SourceRoot = sourceRoot,
        ProjectFilePath = Path.Combine(directory, "test.spyproj"),
        RootNamespace = passed.Namespace,
        OutputType = passed.Output,
        EntryPoint = passed.IsExecutable ? entry : null,
        SourceFiles = sources,
        TestHost = passed.Host,
        EmitLineDirectives = passed.Lines,
        CrashRoot = workspace.Crashes,
    };

    private sealed class CapturingFactory(Workspace workspace, bool quiet) : ICodeEmitterFactory
    {
        private readonly RoslynEmitterFactory _inner = new();
        private readonly List<EmitterCall> _calls = [];

        public IReadOnlyList<EmitterCall> Calls => _calls;

        public ICodeEmitter Create(CodeGenContext context, CancellationToken cancellationToken = default)
        {
            var log = new CapturingLogger(quiet);
            context.Logger = log;
            return new CapturingEmitter(_inner.Create(context, cancellationToken), context, CallingRoute(), log, workspace, _calls);
        }

        private static string CallingRoute() =>
            new StackTrace().GetFrames().Select(f => f.GetMethod())
                .FirstOrDefault(m => m?.DeclaringType == typeof(ProjectCompiler))?.Name ?? "unknown";
    }

    private sealed class CapturingEmitter(
        ICodeEmitter inner, CodeGenContext context, string route, CapturingLogger log, Workspace workspace, List<EmitterCall> calls) : ICodeEmitter
    {
        public CompilationUnitSyntax GenerateCompilationUnit(Module module)
        {
            try
            {
                var unit = inner.GenerateCompilationUnit(module);
                Capture(TreeDigest(unit, workspace.Normalize), null);
                return unit;
            }
            catch (Exception ex)
            {
                Capture("none", $"{ex.GetType().FullName}: {ex.Message}");
                throw;
            }
        }

        /// <summary>The diagnostics are taken as reported: the bag's own list drops a repeated one, which a node visited twice makes.</summary>
        private void Capture(string digest, string? exception) => calls.Add(new EmitterCall(
            context.SourceFilePath, route, IsLogging(context), context.TargetsTestHost, context.EmitLineDirectives, context.IsEntryPoint, context.IsPackageInit,
            context.ProjectNamespace ?? "", context.ProjectRootPath?.Tree, context.Features.EnabledFeatures.ToList(), SeenIn(context, route),
            log.Lines, context.Diagnostics.Reported, digest, exception));
    }

    private static bool IsLogging(CodeGenContext context) => context.Logger.IsEnabled(CompilerLogLevel.Trace);

    /// <summary>Stores every line it is given. A quiet one says that nothing is enabled, as an ordinary compilation's does.</summary>
    private sealed class CapturingLogger(bool quiet) : ICompilerLogger
    {
        private readonly List<string> _lines = [];

        public IReadOnlyList<string> Lines => _lines;

        public bool IsEnabled(CompilerLogLevel level) => !quiet;
        public bool SupportsStructuredLogging => !quiet;
        public void LogEvent(CompilerEvent evt) => _lines.Add($"event {evt with { Timestamp = default }}");
        public void LogError(string message, int line, int column) => _lines.Add($"error {line}:{column} {message}");
        public void LogWarning(string message, int line, int column) => _lines.Add($"warning {line}:{column} {message}");
        public void LogInfo(string message) => _lines.Add($"info {message}");
        public void LogDebug(string message) => _lines.Add($"debug {message}");
        public void LogTrace(string message) => _lines.Add($"trace {message}");
        public void LogMetrics(string metricsOutput) => _lines.Add($"metrics {metricsOutput}");
        public void LogTokenRead(string tokenType, int line, int column, string value) => _lines.Add($"token {tokenType} {line}:{column} {value}");
        public void LogIndentChange(int oldLevel, int newLevel) => _lines.Add($"indent {oldLevel} {newLevel}");
        public void LogParseEnter(string rule, int tokenPosition) => _lines.Add($"enter {rule} {tokenPosition}");
        public void LogParseExit(string rule, bool success) => _lines.Add($"exit {rule} {success}");
    }
}
