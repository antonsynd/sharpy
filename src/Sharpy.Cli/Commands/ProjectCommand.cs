using System.CommandLine;
using Sharpy.Cli.Services;
using Sharpy.Compiler;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Project;
using Sharpy.Compiler.Shared;

namespace Sharpy.Cli.Commands;

internal static class ProjectCommand
{
    internal static void Configure(RootCommand root, GlobalOptions globals)
    {
        var command = new Command("project", "Build a Sharpy project from a .spyproj file. Copies its runtime dependencies and references beside the output, so it runs from there (--no-deps writes the assembly only)");

        var projFileArg = new Argument<FileInfo?>("project") { Description = "Path to .spyproj file (auto-discovers if not specified)", Arity = ArgumentArity.ZeroOrOne };
        var configOpt = new Option<string?>("--configuration") { Description = "Build configuration (Debug or Release)" };
        configOpt.Aliases.Add("-c");
        var cleanOpt = new Option<bool>("--clean") { Description = "Delete bin/ and obj/ directories before building" };
        var emitCsOpt = new Option<DirectoryInfo?>("--emit-cs-to") { Description = "Save generated C# code to the specified directory" };
        var incrementalOpt = new Option<bool>("--incremental") { Description = "Enable incremental compilation (only recompile changed files)" };
        // `compile app.spyproj` takes these and `project` did not (a parse error), so the two project
        // commands diverged (#2223); both now merge them through CliHelpers.MergeCommandLineIntoProject.
        var refOpt = new Option<string[]>("--reference") { Description = "Add a .NET assembly reference (repeatable)" };
        refOpt.Aliases.Add("-r");
        var modPathOpt = new Option<string[]>("--module-path") { Description = "Additional path to search for modules (repeatable)" };
        modPathOpt.Aliases.Add("-m");
        // The spelling `compile` has always used (#2313 cell 0, R-HF c).
        var noDepsOpt = new Option<bool>("--no-deps") { Description = "Skip copying runtime dependencies alongside the output" };
        var serverOpt = new Option<string?>("--server") { Description = "Compile via a keep-alive 'sharpyc server' on the given pipe (default pipe if no name); falls back to in-process if none is running, it is busy or it is another build of sharpyc", Arity = ArgumentArity.ZeroOrOne };

        command.Arguments.Add(projFileArg);
        command.Options.Add(configOpt);
        command.Options.Add(cleanOpt);
        command.Options.Add(emitCsOpt);
        command.Options.Add(incrementalOpt);
        command.Options.Add(refOpt);
        command.Options.Add(modPathOpt);
        command.Options.Add(noDepsOpt);
        command.Options.Add(serverOpt);

        command.SetAction((parseResult) =>
        {
            var project = parseResult.GetValue(projFileArg);
            var configuration = parseResult.GetValue(configOpt) ?? "Debug";
            var clean = parseResult.GetValue(cleanOpt);
            var emitCsTo = parseResult.GetValue(emitCsOpt);
            var incremental = parseResult.GetValue(incrementalOpt);
            var logLevel = globals.ResolveLogLevel(parseResult);
            CliHelpers.ShowDiagnosticProvenance = parseResult.GetValue(globals.Verbose);
            var logFile = parseResult.GetValue(globals.LogFile);
            var metricsFormat = parseResult.GetValue(globals.MetricsFormat);
            var metricsOutput = parseResult.GetValue(globals.MetricsOutput);
            var warnAsError = parseResult.GetValue(globals.WarnAsError);
            var nowarn = parseResult.GetValue(globals.Nowarn);
            var maxErrors = parseResult.GetValue(globals.MaxErrors);
            var features = parseResult.GetValue(globals.EnableFeature);
            var reference = parseResult.GetValue(refOpt) ?? Array.Empty<string>();
            var modulePath = parseResult.GetValue(modPathOpt) ?? Array.Empty<string>();
            var noDeps = parseResult.GetValue(noDepsOpt);

            // `project --server app.spyproj` gives the file to --server, whose value is optional, and
            // leaves the project to be discovered: another one may be built than the one named. With a
            // project named, a pipe may be called what it likes.
            if (project == null && parseResult.GetValue(serverOpt) is { Length: > 0 } pipe
                && CliHelpers.ClassifyInput(new FileInfo(pipe)) == InputKind.SpyProject)
            {
                Console.Error.WriteLine($"Error: --server took '{pipe}' for the name of its pipe, and no project is named. Put the project first: sharpyc project {pipe} --server");
                return CliHelpers.ExitCompileError;
            }

            // The input-kind refusal comes before anything is written or validated: a .spy (Sharpy
            // source, not XML) or a directory used to reach the XML loader as "Unexpected error:
            // Data at the root level is invalid", and until P46 verify the refusal ran after the
            // logger had created --log-file and -m had been validated (#2223).
            if (project != null && !CliHelpers.RefuseInputKind(project, CliHelpers.ProjectInputKinds))
            {
                return CliHelpers.ExitCompileError;
            }

            if (!CliHelpers.ValidateModulePaths(modulePath))
            {
                return CliHelpers.ExitCompileError;
            }

            var serverPipe = parseResult.GetResult(serverOpt) is not null && CliHelpers.ServerRouteOrInProcess(parseResult, globals)
                ? parseResult.GetValue(serverOpt) ?? CompileServerProtocol.DefaultPipeName
                : null;

            var logger = CliHelpers.CreateLogger(logLevel, logFile);
            return HandleProjectCommand(project, configuration, clean, incremental, emitCsTo, logger, logLevel, metricsFormat, metricsOutput, warnAsError, nowarn, maxErrors, features, reference, modulePath, noDeps, serverPipe, verbose: parseResult.GetValue(globals.Verbose));
        });

        root.Subcommands.Add(command);
    }

    static int HandleProjectCommand(
        FileInfo? projectFile,
        string configuration,
        bool clean,
        bool incremental,
        DirectoryInfo? emitCsTo,
        ICompilerLogger logger,
        CompilerLogLevel logLevel,
        string? metricsFormat,
        FileInfo? metricsOutput,
        bool warnAsError = false,
        string? nowarn = null,
        int? maxErrors = null,
        string[]? features = null,
        string[]? references = null,
        string[]? modulePaths = null,
        bool noDeps = false,
        string? serverPipe = null,
        bool verbose = false)
    {
        FileInfo? resolvedProjectFile = projectFile;

        if (resolvedProjectFile == null)
        {
            var currentDir = Directory.GetCurrentDirectory();
            var discoveredPath = ProjectFileParser.FindProjectFile(currentDir);

            if (discoveredPath == null)
            {
                Console.Error.WriteLine("Error: No .spyproj file found in current directory.");
                Console.Error.WriteLine("Specify a project file with the first argument, or use 'sharpyc build' for single-file compilation.");
                return 1;
            }

            resolvedProjectFile = new FileInfo(discoveredPath);
            Console.WriteLine($"Building project: {Path.GetFileName(discoveredPath)}");
        }

        // --server: a null result means that no usable server answered, and the project is compiled
        // here, as for `build` (#1049). The server runs the same CompileProject.
        if (serverPipe != null)
        {
            var request = new CompileServerRequest
            {
                Command = CompileServerProtocol.CommandProject,
                Input = resolvedProjectFile.FullName,
                Configuration = configuration,
                Clean = clean,
                Incremental = incremental,
                EmitCsTo = emitCsTo?.FullName,
                WarnAsError = warnAsError,
                Nowarn = nowarn,
                MaxErrors = maxErrors,
                Features = features ?? Array.Empty<string>(),
                References = references ?? Array.Empty<string>(),
                ModulePaths = modulePaths ?? Array.Empty<string>(),
                NoDeps = noDeps,
                Verbose = verbose,
                WorkingDirectory = Directory.GetCurrentDirectory(),
            };
            var serverExit = CompileServerClient.TryRun(
                serverPipe, request, Console.Out, Console.Error, out _, verbose, CompileServerClient.ProjectBusyTimeoutMs);
            if (serverExit.HasValue)
            {
                return serverExit.Value;
            }
        }

        if (!ProjectLock.TakeOrRefuse(resolvedProjectFile.FullName, out var held))
        {
            return CliHelpers.ExitCompileError;
        }

        using var projectLock = held;
        return CompileProject(resolvedProjectFile, configuration, clean, incremental, emitCsTo, logger, out _, logLevel, metricsFormat, metricsOutput, warnAsError, nowarn, maxErrors, features, references, modulePaths, noDeps);
    }

    /// <summary>
    /// Restores the project's <c>&lt;PackageReference&gt;</c> items, recording the versions NuGet chose;
    /// <c>false</c> after reporting the failure. With no packages it does nothing. The one restore path
    /// (the compile server leaves such projects to the client, <see cref="HasPackageReferences"/>); it
    /// refuses before any work when there is no <c>dotnet</c> to restore with (#2292) — the self-contained
    /// release archive carries none.
    /// </summary>
    static bool RestorePackages(ProjectConfig projectConfig, ICompilerLogger logger)
    {
        if (projectConfig.PackageReferences.Count == 0)
        {
            return true;
        }

        if (!CliHelpers.TryResolveDotnet(NuGetRestorer.Purpose, DotnetRequirement.Sdk, out var dotnetPath))
        {
            return false;
        }

        Console.WriteLine($"Restoring {projectConfig.PackageReferences.Count} NuGet package(s)...");
        var restoreResult = NuGetRestorer.RestorePackages(
            projectConfig.PackageReferences,
            projectConfig.TargetFramework,
            logger,
            dotnetPath);
        if (!restoreResult)
        {
            if (restoreResult.Diagnostic != null)
            {
                CliHelpers.RenderDiagnostic(restoreResult.Diagnostic, null, Console.Error);
            }

            Console.Error.WriteLine("Error: NuGet package restore failed.");
            return false;
        }

        projectConfig.ResolvedVersions = restoreResult.ResolvedVersions;
        return true;
    }

    /// <summary>
    /// Whether compiling the project would restore NuGet packages. A project that does not load has
    /// none: <see cref="CompileProject"/> reports why it does not.
    /// </summary>
    internal static bool HasPackageReferences(FileInfo projectFile, string configuration)
    {
        try
        {
            return ProjectFileParser.Load(projectFile.FullName, configuration).PackageReferences.Count > 0;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// The whole of <c>sharpyc project</c> for a known file, in this process: the command runs it, and
    /// so does the compile server (D2, #1049), which ships what it prints and the per-phase
    /// <paramref name="metrics"/> back. One method, so that the two cannot differ. Both hold the
    /// <see cref="ProjectLock"/> of the project.
    /// </summary>
    internal static int CompileProject(FileInfo projectFile, string configuration, bool clean, bool incremental, DirectoryInfo? emitCsTo, ICompilerLogger logger, out ProjectCompilationMetrics? metrics, CompilerLogLevel logLevel = CompilerLogLevel.None, string? metricsFormat = null, FileInfo? metricsOutput = null, bool warnAsError = false, string? nowarn = null, int? maxErrors = null, string[]? features = null, string[]? references = null, string[]? modulePaths = null, bool noDeps = false)
    {
        metrics = null;
        try
        {
            var projectConfig = ProjectFileParser.Load(projectFile.FullName, configuration);

            // -r/-m join the project's items exactly as for `compile app.spyproj`; a -r that resolves
            // nowhere is refused before anything is cleaned, restored or compiled (#2223).
            var unresolved = CliHelpers.MergeCommandLineIntoProject(
                projectConfig, references ?? Array.Empty<string>(), modulePaths ?? Array.Empty<string>());
            if (unresolved.Count > 0)
            {
                Console.Error.WriteLine("Compilation FAILED.");
                Console.Error.WriteLine();
                CliHelpers.RenderDiagnosticsFromFiles(unresolved, Console.Error, projectConfig.EntryPoint);
                return CliHelpers.ExitCompileError;
            }

            if (clean)
            {
                CliHelpers.CleanProject(projectConfig);
            }

            if (!RestorePackages(projectConfig, logger))
            {
                return CliHelpers.ExitCompileError;
            }

            Console.WriteLine($"Project: {projectConfig.RootNamespace}");
            Console.WriteLine($"Configuration: {projectConfig.Configuration}");
            Console.WriteLine($"Output: {projectConfig.OutputType}");
            Console.WriteLine($"Source files: {projectConfig.SourceFiles.Count}");
            if (incremental)
            {
                Console.WriteLine("Mode: Incremental");
            }
            Console.WriteLine();

            // The deployment seed's user half, captured before the default references join the list
            // below: the .spyproj's own <Reference> items plus the merged `-r` — the seed
            // `compile app.spyproj` forms (#2223).
            var userReferences = projectConfig.References.ToList();
            var defaultReferences = CliHelpers.GetDefaultReferences();

            var compilerOptions = CompilerOptionsFactory.ForProject(
                projectConfig,
                defaultReferences: defaultReferences,
                warningsAsErrors: warnAsError,
                additionalSuppressedWarnings: CliHelpers.ParseNowarnCodes(nowarn),
                maxErrors: maxErrors ?? 0,
                incremental: incremental,
                features: CliHelpers.ParseFeatures(features));

            // Inject CLI default references into ProjectConfig so AssemblyCompiler
            // can resolve types from Sharpy.Core/Stdlib during Roslyn compilation
            DefaultReferences.ApplyTo(projectConfig, defaultReferences);

            var compiler = new Sharpy.Compiler.Compiler(compilerOptions, logger);

            var result = compiler.CompileProject(projectConfig);
            metrics = result.Metrics;

            if (emitCsTo != null && result.GeneratedCSharpFiles.Any())
            {
                SaveGeneratedCSharp(emitCsTo, result.GeneratedCSharpFiles);
            }

            var projectWarnings = result.Diagnostics.GetWarnings();
            if (projectWarnings.Count > 0)
            {
                CliHelpers.RenderDiagnosticsFromFiles(projectWarnings, Console.Out, projectConfig.EntryPoint);
            }

            if (!result.Success)
            {
                Console.Error.WriteLine("Build FAILED.");
                Console.Error.WriteLine();
                var errors = result.Diagnostics.GetErrors();
                CliHelpers.RenderDiagnosticsFromFiles(errors, Console.Error, projectConfig.EntryPoint);
                return CliHelpers.MapFailureExitCode(errors);
            }

            if (!noDeps)
            {
                CliHelpers.DeployOutput(result, defaultReferences, userReferences);
            }

            Console.WriteLine("Build succeeded.");
            Console.WriteLine($"Output: {result.OutputAssemblyPath}");

            CliHelpers.OutputVerboseTimingSummary(result.Metrics, logger);
            CliHelpers.OutputProjectMetrics(result.Metrics, metricsFormat, metricsOutput);
            return 0;
        }
        catch (Exception ex) when (ex is FileNotFoundException or InvalidDataException or InvalidOperationException)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            return 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Unexpected error: {ex.Message}");
            if (logLevel == CompilerLogLevel.Debug)
            {
                Console.Error.WriteLine(ex.StackTrace);
            }
            return 1;
        }
    }

    static void SaveGeneratedCSharp(DirectoryInfo outputDir, Dictionary<string, string> generatedFiles)
    {
        try
        {
            if (!outputDir.Exists)
            {
                outputDir.Create();
            }

            Console.WriteLine($"Saving generated C# code to: {outputDir.FullName}");

            // Each unit mirrors its path relative to the project directory (or to the pinned
            // <SourceRoot>, when the .spyproj sets one) under the output directory, so two
            // units sharing a file stem in different directories land at distinct paths; a unit
            // mapping to an already-written path is refused loudly, never written over the first
            // (#2060). CliHelpers.WriteMirroredCSharp is the one writer every command shares (#2159).
            foreach (var (_, outputPath) in CliHelpers.WriteMirroredCSharp(outputDir.FullName, generatedFiles))
            {
                Console.WriteLine($"  Saved: {Path.GetRelativePath(outputDir.FullName, outputPath)}");
            }

            Console.WriteLine();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Warning: Could not save generated C# code: {ex.Message}");
        }
    }
}
