extern alias SharpyRT;

using System.Collections.Immutable;
using System.Reflection;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpy.Compiler.CodeGen;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Project;
using Sharpy.Compiler.Semantic.Registry;

namespace Sharpy.Compiler.Services;

/// <summary>
/// Result of evaluating a single REPL input.
/// </summary>
/// <param name="Success">True if the input compiled and executed without errors.</param>
/// <param name="Output">Standard output produced by executing the new input
/// (excludes output produced by previous accumulated history).</param>
/// <param name="Diagnostics">All diagnostics (errors, warnings, info) emitted by the
/// compiler for this evaluation. May be non-empty even when <see cref="Success"/> is true
/// (e.g., warnings).</param>
public record ReplResult(
    bool Success,
    string Output,
    IReadOnlyList<CompilerDiagnostic> Diagnostics);

/// <summary>
/// Programmatic REPL service that compiles and executes individual Sharpy
/// statements or expressions, preserving prior definitions across evaluations.
/// </summary>
/// <remarks>
/// <para>
/// Each call to <see cref="EvaluateAsync(string, CancellationToken)"/> recompiles the
/// cumulative history (all previously accepted inputs concatenated) plus the new input
/// as a single in-memory compilation unit. Bare expressions are automatically wrapped
/// in <c>print(...)</c> for display, mirroring Python's interactive prompt.
/// </para>
/// <para>
/// Output capture: the cumulative history is re-executed on every call, but only the
/// output produced beyond the previous run's output is returned. Side effects in prior
/// snippets are therefore re-run on each evaluation; users should avoid REPL inputs
/// with non-idempotent side effects (file writes, network calls). For typical
/// definitional and expression evaluation this is invisible to callers.
/// </para>
/// <para>
/// Thread safety: a single <see cref="ReplSession"/> is intended for use by one logical
/// REPL loop. Concurrent <c>EvaluateAsync</c> calls on the same instance are not
/// supported.
/// </para>
/// </remarks>
public class ReplSession
{
    private readonly ICompilerLogger _logger;
    private readonly ICodeEmitterFactory _emitterFactory;

    // Snippets that go at module level (function defs, classes, imports, typed
    // variable declarations, etc.). These accumulate across evaluations so prior
    // definitions remain visible.
    private readonly List<string> _moduleLevelSnippets = new();

    // Snippets of executable statements (assignments, expressions, control flow)
    // emitted inside a synthesized main() function. The cumulative main() body
    // is re-executed on every evaluation; output diffing isolates new output.
    private readonly List<string> _statementSnippets = new();

    private string _lastFullOutput = string.Empty;
    private int _evaluationCounter;

    // Session-wide experimental feature flags (from --enable-feature). Unioned with any
    // per-input `from __future__ import` features before gate checking, mirroring the
    // batch pipelines.
    private readonly Shared.FeatureFlags _features;

    /// <summary>
    /// Creates a new REPL session.
    /// </summary>
    /// <param name="logger">Optional compiler logger; defaults to <see cref="NullLogger.Instance"/>.</param>
    /// <param name="features">Optional experimental feature flags enabled for the whole session.</param>
    public ReplSession(ICompilerLogger? logger = null, Shared.FeatureFlags? features = null)
        : this(logger, emitterFactory: null, features)
    {
    }

    internal ReplSession(
        ICompilerLogger? logger,
        ICodeEmitterFactory? emitterFactory,
        Shared.FeatureFlags? features = null)
    {
        _logger = logger ?? NullLogger.Instance;
        _emitterFactory = emitterFactory ?? new RoslynEmitterFactory();
        _features = features ?? Shared.FeatureFlags.None;
    }

    /// <summary>
    /// The number of inputs that have been successfully evaluated so far.
    /// </summary>
    public int EvaluationCount => _evaluationCounter;

    /// <summary>
    /// The accumulated source code of all successfully evaluated inputs, in the
    /// shape that the compiler actually sees: definitions at module level
    /// followed by a synthesized <c>main()</c> containing executable statements.
    /// </summary>
    public string GetAccumulatedSource() => BuildFullSource(extraModuleLevel: null, extraStatement: null);

    /// <summary>
    /// Compiles and executes a single REPL input, returning its output and diagnostics.
    /// On failure the input is not appended to the cumulative history; on success the
    /// snippet (possibly rewritten to wrap a bare expression in <c>print(...)</c>) is
    /// appended so future evaluations can see its definitions.
    /// </summary>
    public Task<ReplResult> EvaluateAsync(string input, CancellationToken cancellationToken = default)
    {
        if (input == null)
            throw new ArgumentNullException(nameof(input));

        // Run the synchronous compilation/execution pipeline on a worker thread to
        // satisfy the async contract without blocking the caller's thread. The
        // compiler itself has no async surface today, so wrapping in Task.Run is
        // the most honest signal of "this is potentially long-running CPU work".
        return Task.Run(() => EvaluateCore(input, cancellationToken), cancellationToken);
    }

    private ReplResult EvaluateCore(string input, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // Step 1: Pre-parse the new input on its own to (a) report syntax errors
        // before they get tangled with cumulative history, and (b) categorize
        // statements as module-level vs. executable. Sharpy disallows bare
        // executable statements at module scope, so executable inputs must be
        // emitted inside a synthesized main() function.
        var classification = ClassifyInput(input, out var preParseDiagnostics);
        if (preParseDiagnostics.Count > 0)
        {
            return new ReplResult(false, string.Empty, preParseDiagnostics);
        }

        // Step 2: Build the cumulative source (including the new snippet) and
        // compile/run it as a single in-memory module.
        var (newModuleSnippet, newStatementSnippet) = classification.Snippets();

        var fullSource = BuildFullSource(newModuleSnippet, newStatementSnippet);

        var pipelineResult = CompileAndExecute(fullSource, cancellationToken);

        if (!pipelineResult.Success)
        {
            return new ReplResult(false, string.Empty, pipelineResult.Diagnostics);
        }

        // Step 3: Diff the captured stdout against the previous run so callers only
        // see new output. New output is whatever extends the previous full output as
        // a prefix; if the prefix relationship breaks (e.g., due to changed control
        // flow), we conservatively return the entire output to avoid hiding data.
        string newOutput;
        if (pipelineResult.Output.StartsWith(_lastFullOutput, StringComparison.Ordinal))
        {
            newOutput = pipelineResult.Output.Substring(_lastFullOutput.Length);
        }
        else
        {
            newOutput = pipelineResult.Output;
        }

        // Commit the snippet to history and update the output baseline. Both halves of a
        // split mixed submission are committed here, together, and only on success: a failed
        // evaluation returns above, so neither half persists (atomic rollback).
        if (newModuleSnippet != null)
            _moduleLevelSnippets.Add(newModuleSnippet);
        if (newStatementSnippet != null)
            _statementSnippets.Add(newStatementSnippet);

        _lastFullOutput = pipelineResult.Output;
        _evaluationCounter++;

        return new ReplResult(true, newOutput, pipelineResult.Diagnostics);
    }

    /// <summary>
    /// Lex + parse the input alone to (a) catch syntax errors early and (b) decide
    /// whether the input is a module-level definition or an executable statement.
    /// Inputs containing only one bare expression are rewritten as <c>print(expr)</c>.
    /// </summary>
    private InputClassification ClassifyInput(string input, out IReadOnlyList<CompilerDiagnostic> diagnostics)
    {
        var lexer = new Sharpy.Compiler.Lexer.Lexer(input, _logger);
        var tokens = lexer.TokenizeAll();
        if (lexer.Diagnostics.HasErrors)
        {
            diagnostics = lexer.Diagnostics.GetAll().ToList();
            return InputClassification.Empty;
        }

        var parser = new Sharpy.Compiler.Parser.Parser(tokens, _logger);
        var statements = parser.ParseStatements();
        if (parser.Diagnostics.HasErrors)
        {
            diagnostics = parser.Diagnostics.GetAll().ToList();
            return InputClassification.Empty;
        }

        diagnostics = Array.Empty<CompilerDiagnostic>();

        if (statements.Count == 0)
        {
            // Whitespace-only input — treat as a no-op statement snippet so that
            // history bookkeeping stays consistent.
            return new InputClassification(InputKind.Statement, "pass");
        }

        // If every statement is a valid module-level construct, classify the entire
        // input as module-level. Otherwise treat it as executable and (when it is
        // a single bare expression) rewrite into a print() call.
        bool allModuleLevel = statements.All(IsModuleLevelStatement);
        if (allModuleLevel)
        {
            return new InputClassification(InputKind.ModuleLevel, input.TrimEnd());
        }

        if (statements.Count == 1
            && statements[0] is ExpressionStatement exprStmt
            && !IsPrintCall(exprStmt.Expression))
        {
            return new InputClassification(InputKind.Statement, $"print({input.TrimEnd()})");
        }

        return SplitMixedSubmission(input, statements);
    }

    /// <summary>
    /// A MIXED submission (some statements module-level, some executable) is hoisted into the
    /// synthesized <c>main()</c> — except its imports and type definitions, which are split out and
    /// registered at module level (P21e route cell of R-CS, #2063). The user wrote them at top level;
    /// hoisting them into <c>main()</c> would synthesize a function position around them, where a type
    /// definition or an import is SPY0708 (DeclarationPositionValidator). At the base they were broken
    /// there anyway: the import bound nothing (SPY0200 at a use) and the class owned no symbol (SPY0202).
    ///
    /// <para>The split is deliberately NARROW: a <c>def</c>, a <c>type</c> alias, a variable declaration
    /// and every executable statement stay in <c>main()</c> in source order exactly as before, because
    /// a nested def or alias there is legal and may capture <c>main</c>'s locals. Each split-out
    /// statement keeps its own source lines — from its first decorator (or its keyword) to the line
    /// before the next statement — and the two halves are committed together, only on success
    /// (<see cref="EvaluateCore"/>).</para>
    /// </summary>
    private static InputClassification SplitMixedSubmission(string input, IReadOnlyList<Statement> statements)
    {
        var lines = input.Split('\n');
        var module = new StringBuilder();
        var executable = new StringBuilder();
        for (var i = 0; i < statements.Count; i++)
        {
            var first = FirstLine(statements[i]);
            var last = i + 1 < statements.Count ? FirstLine(statements[i + 1]) - 1 : lines.Length;
            var target = IsHoistedToModuleLevel(statements[i]) ? module : executable;
            for (var line = first; line <= last && line <= lines.Length; line++)
                target.Append(lines[line - 1].TrimEnd('\r')).Append('\n');
        }

        var moduleSource = module.ToString().TrimEnd();
        return new InputClassification(
            InputKind.Statement,
            executable.ToString().TrimEnd(),
            moduleSource.Length > 0 ? moduleSource : null);
    }

    /// <summary>
    /// The statements of a mixed submission registered at module level: an import, or a type
    /// definition (class, struct, interface, union, delegate, enum — the declaration kinds
    /// <see cref="StatementExtensions.TryGetNestedDeclaration"/> names, minus the alias). A
    /// statement-scoped <c>@suppress</c> wrapper is transparent; a type decorator such as
    /// <c>@dataclass</c> is part of the definition.
    /// </summary>
    private static bool IsHoistedToModuleLevel(Statement statement)
    {
        var stmt = statement.UnwrapDecorated();
        return stmt is ImportStatement or FromImportStatement
            || (stmt.TryGetNestedDeclaration(out var declaration)
                && declaration.Kind != NestedDeclarationKind.Alias);
    }

    /// <summary>
    /// The 1-based first source line of a top-level statement: a <c>@suppress</c> wrapper already
    /// starts at its first decorator; a definition's own decorators (<c>@dataclass</c>, <c>@static</c>)
    /// are carried on the definition and precede its keyword line.
    /// </summary>
    private static int FirstLine(Statement statement)
    {
        var first = statement.LineStart;
        var stmt = statement.UnwrapDecorated();
        var decorators = stmt.TryGetNestedDeclaration(out var declaration)
            ? declaration.Decorators
            : stmt is FunctionDef function
                ? function.Decorators
                : stmt is PropertyDef property ? property.Decorators : ImmutableArray<Decorator>.Empty;
        foreach (var decorator in decorators)
        {
            if (decorator.LineStart > 0 && decorator.LineStart < first)
                first = decorator.LineStart;
        }

        return first;
    }

    private static bool IsModuleLevelStatement(Statement stmt) => stmt.UnwrapDecorated() switch
    {
        FunctionDef => true,
        ClassDef => true,
        StructDef => true,
        InterfaceDef => true,
        EnumDef => true,
        UnionDef => true,
        DelegateDef => true,
        PropertyDef => true,
        TypeAlias => true,
        ImportStatement => true,
        FromImportStatement => true,
        // Module-level VariableDeclarations are allowed only when typed (or const).
        // The TypeChecker enforces this; we conservatively classify as module-level
        // and let the validator surface a precise error if untyped.
        VariableDeclaration => true,
        _ => false,
    };

    private static bool IsPrintCall(Expression expression)
    {
        return expression is FunctionCall call
            && call.Function is Identifier id
            && id.Name == "print";
    }

    /// <summary>
    /// Compose the cumulative source: module-level definitions, optionally a new
    /// definition, then a synthesized <c>main()</c> containing all accumulated
    /// statements (and optionally a new statement) indented as its body.
    /// </summary>
    private string BuildFullSource(string? extraModuleLevel, string? extraStatement)
    {
        var sb = new StringBuilder();

        var moduleSnippets = new List<string>(_moduleLevelSnippets);
        if (extraModuleLevel != null)
            moduleSnippets.Add(extraModuleLevel);
        var statementSnippets = new List<string>(_statementSnippets);
        if (extraStatement != null)
            statementSnippets.Add(extraStatement);

        var promptGlobals = PromptGlobalDeclaration(moduleSnippets, statementSnippets);

        for (var i = 0; i < moduleSnippets.Count; i++)
        {
            sb.AppendLine(moduleSnippets[i]);
            // The blank separator after the last module snippet is where `def main()` would stand;
            // when the `global` line is added below, `def main()` moves up into the separator so every
            // main-body line — and so every diagnostic in a user's input — keeps its line number.
            if (promptGlobals == null || i + 1 < moduleSnippets.Count)
                sb.AppendLine();
        }

        sb.AppendLine("def main() -> None:");
        if (promptGlobals != null)
        {
            sb.Append("    ");
            sb.AppendLine(promptGlobals);
        }

        foreach (var snippet in statementSnippets)
            AppendIndented(sb, snippet, "    ");

        if (statementSnippets.Count == 0)
        {
            sb.AppendLine("    pass");
        }

        return sb.ToString();
    }

    /// <summary>
    /// The prompt is the module scope to the user, so a prompt-level store over a name the session
    /// bound at module level writes that binding, as python's prompt does. The synthesized
    /// <c>main()</c> is a function, where N6 keeps a bare store over a module binding in its own
    /// function (SPY0621) unless the function declares <c>global</c>; the REPL states the declaration
    /// the user cannot write. Returns <c>global a, b, ...</c>, or null when no name needs it.
    /// </summary>
    /// <remarks>
    /// A name is declared when (a) a module-level snippet binds it as a module variable (not a
    /// <c>const</c> or a <c>let</c>, which no store writes: SPY0225) or a module property — never an
    /// import, whose store has its own ruled meaning, nor a def or a type (SPY0622); (b) a main-body
    /// statement stores it with a bare store form (<c>=</c>, an augmented operator, <c>??=</c>, a
    /// tuple / list / star leaf, a walrus, an <c>out</c> / <c>ref</c> argument); and (c) no main-body
    /// statement binds it with a fresh binder (a <c>for</c>, <c>with ... as</c>, <c>except ... as</c>,
    /// match capture or comprehension target, a <c>let</c>, an annotated or <c>const</c> declaration,
    /// an inline <c>out</c> declaration, a nested <c>def</c> or <c>type</c>), which N6 refuses under
    /// the declaration (SPY0623) and which therefore keeps today's meaning. The switch over module
    /// snippets is deliberately partial (contract): only a variable declaration or a property is a
    /// module binding a prompt store writes.
    /// </remarks>
    private string? PromptGlobalDeclaration(IReadOnlyList<string> moduleSnippets, IReadOnlyList<string> statementSnippets)
    {
        // Module binding name -> its spelling in source (backticked when the declaration escaped it).
        var moduleBindings = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var snippet in moduleSnippets)
        {
            foreach (var statement in ParseSnippet(snippet))
            {
                switch (statement.UnwrapDecorated())
                {
                    case VariableDeclaration { IsConst: false, IsLet: false } variable:
                        moduleBindings[variable.Name] = Spelling(variable.Name, variable.IsNameBacktickEscaped);
                        break;
                    case PropertyDef property:
                        moduleBindings[property.Name] = Spelling(property.Name, property.IsNameBacktickEscaped);
                        break;
                }
            }
        }

        if (moduleBindings.Count == 0)
            return null;

        var stores = new List<string>();
        var binders = new HashSet<string>(StringComparer.Ordinal);
        foreach (var snippet in statementSnippets)
        {
            foreach (var statement in ParseSnippet(snippet))
                CollectPromptStores(statement, stores, binders);
        }

        var declared = stores
            .Where(name => moduleBindings.ContainsKey(name) && !binders.Contains(name))
            .Distinct(StringComparer.Ordinal)
            .Select(name => moduleBindings[name])
            .ToList();
        return declared.Count == 0 ? null : "global " + string.Join(", ", declared);

        static string Spelling(string name, bool escaped) => escaped ? $"`{name}`" : name;
    }

    /// <summary>
    /// Parses an accepted snippet (it parsed when <see cref="ClassifyInput"/> accepted it) to its
    /// top-level statements; empty if it no longer parses on its own.
    /// </summary>
    private IReadOnlyList<Statement> ParseSnippet(string snippet)
    {
        var lexer = new Sharpy.Compiler.Lexer.Lexer(snippet, _logger);
        var tokens = lexer.TokenizeAll();
        if (lexer.Diagnostics.HasErrors)
            return Array.Empty<Statement>();

        var parser = new Sharpy.Compiler.Parser.Parser(tokens, _logger);
        var statements = parser.ParseStatements();
        return parser.Diagnostics.HasErrors ? Array.Empty<Statement>() : statements;
    }

    /// <summary>
    /// Walks one main-body node, collecting the names it stores with a bare store form into
    /// <paramref name="stores"/> (in source order) and the names it binds afresh into
    /// <paramref name="binders"/> — the binder sites N6's use check refuses under a declaration.
    /// A nested def's, lambda's or type's body is a function of its own: its stores are its own.
    /// The dispatch is deliberately partial (contract): only the store forms and binder sites listed
    /// below collect a name; every other node is a read or holds none, and the walk only descends.
    /// </summary>
    private static void CollectPromptStores(Node node, List<string> stores, HashSet<string> binders)
    {
        switch (node)
        {
            case FunctionDef def:
                binders.Add(def.Name);
                return;
            case LambdaExpression or ClassDef or StructDef or InterfaceDef or EnumDef or UnionDef
                or PropertyDef or EventDef or DelegateDef:
                return;
            case TypeAlias alias:
                binders.Add(alias.Name);
                return;
            case VariableDeclaration declaration:
                binders.Add(declaration.Name);
                break;
            case Assignment assignment:
                foreach (var target in TargetNames(assignment.Target))
                {
                    if (assignment.IsLet)
                        binders.Add(target);
                    else
                        stores.Add(target);
                }
                break;
            case WalrusExpression walrus:
                stores.Add(walrus.Target);
                break;
            case ModifiedArgument { InlineName: { } inline }:
                binders.Add(inline);
                return;
            case ModifiedArgument { Modifier: Parser.Ast.ParameterModifier.Out or Parser.Ast.ParameterModifier.Ref } modified:
                foreach (var target in TargetNames(modified.Argument))
                    stores.Add(target);
                break;
            case ForStatement forStatement:
                binders.UnionWith(TargetNames(forStatement.Target));
                break;
            case ForClause clause:
                binders.UnionWith(TargetNames(clause.Target));
                break;
            case WithStatement withStatement:
                foreach (var item in withStatement.Items)
                {
                    if (item.Target != null)
                        binders.UnionWith(TargetNames(item.Target));
                }
                break;
            case TryStatement tryStatement:
                foreach (var handler in tryStatement.Handlers)
                {
                    if (handler.Name != null)
                        binders.Add(handler.Name);
                }
                break;
            case BindingPattern binding:
                binders.Add(binding.Name.Name);
                break;
            case AsPattern asPattern:
                binders.Add(asPattern.Name.Name);
                break;
        }

        // A target identifier visited below is a read to this walk, which collects nothing for it.
        foreach (var child in node.GetChildNodes())
            CollectPromptStores(child, stores, binders);
    }

    /// <summary>
    /// The names a store or binder target names: a name, or each name of a tuple, list, star or
    /// parenthesized target. Deliberately partial (contract): an attribute or subscript target is
    /// not a bare store of a name, so it yields none.
    /// </summary>
    private static IEnumerable<string> TargetNames(Expression target)
    {
        switch (target)
        {
            case Identifier id:
                yield return id.Name;
                break;
            case TupleLiteral tuple:
                foreach (var name in tuple.Elements.SelectMany(TargetNames))
                    yield return name;
                break;
            case ListLiteral list:
                foreach (var name in list.Elements.SelectMany(TargetNames))
                    yield return name;
                break;
            case Parenthesized parenthesized:
                foreach (var name in TargetNames(parenthesized.Expression))
                    yield return name;
                break;
            case StarExpression star:
                foreach (var name in TargetNames(star.Operand))
                    yield return name;
                break;
        }
    }

    private static void AppendIndented(StringBuilder sb, string snippet, string indent)
    {
        // Re-indent each non-empty line so that the snippet sits inside the
        // synthesized main() function. Blank lines are preserved verbatim to
        // keep diagnostic line numbers reasonable.
        foreach (var line in snippet.Split('\n'))
        {
            var trimmed = line.TrimEnd('\r');
            if (trimmed.Length == 0)
            {
                sb.AppendLine();
            }
            else
            {
                sb.Append(indent);
                sb.AppendLine(trimmed);
            }
        }
    }

    private CompilationOutcome CompileAndExecute(string source, CancellationToken cancellationToken)
    {
        try
        {
            // The REPL's replayed source becomes a synthetic project-of-one-file driven through
            // the unified ProjectCompiler (#1087) — no hand-rolled phase pipeline. The REPL keeps
            // only its in-memory Roslyn emit + execute. Feature gating (SPY0331), entry-point
            // rules, and all analysis diagnostics come from ProjectCompiler.
            var result = RunReplProjectCompiler(source, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            var diagnostics = result.Diagnostics.GetAll();

            // Pull the entry file's generated C# out of the project model. Absent on any
            // analysis/codegen failure, in which case the diagnostics carry the reason.
            string? generatedCSharp = null;
            if (result.ProjectModel != null)
            {
                foreach (var unit in result.ProjectModel.Units.Values)
                {
                    if (SyntheticProject.PathsEqual(unit.FilePath, ReplFileName))
                    {
                        generatedCSharp = unit.GeneratedCSharp;
                        break;
                    }
                }
            }

            if (!result.Success || generatedCSharp == null)
                return CompilationOutcome.Failure(diagnostics);

            // Carry warnings/info forward so a successful eval still surfaces them.
            var replDiagnostics = diagnostics.ToList();

            cancellationToken.ThrowIfCancellationRequested();

            // Compile generated C# to an in-memory assembly, then load and run it in-process.
            var (assemblyBytes, csharpDiagnostics) = CompileCSharp(generatedCSharp, cancellationToken);
            if (assemblyBytes == null)
            {
                replDiagnostics.AddRange(csharpDiagnostics);
                return CompilationOutcome.Failure(replDiagnostics);
            }

            cancellationToken.ThrowIfCancellationRequested();

            var output = ExecuteAssembly(assemblyBytes, cancellationToken);
            return CompilationOutcome.SuccessfulRun(output, replDiagnostics);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Surface unexpected failures as a synthetic diagnostic so callers see them.
            var diag = new CompilerDiagnostic(
                Message: $"REPL evaluation failed: {ex.Message}",
                Severity: CompilerDiagnosticSeverity.Error,
                Code: DiagnosticCodes.Infrastructure.CompilationFailed,
                Phase: CompilerPhase.Unknown);
            return CompilationOutcome.Failure(new[] { diag });
        }
    }

    /// <summary>
    /// Builds the REPL's synthetic project-of-one-file and runs it through the unified
    /// <see cref="ProjectCompiler"/> (analysis + code generation, no assembly emit). Shared by
    /// <see cref="CompileAndExecute"/> — which then Roslyn-compiles and executes the generated C# —
    /// and by <see cref="ProbeFrontEndDiagnostics"/>, the front-end diagnostic-parity harness seam,
    /// so both observe the exact same REPL front-door pipeline (options, references, OutputType,
    /// features) with no risk of the two drifting apart. EmitLineDirectives is off so the emitted
    /// C# carries no source-line mapping (it is compiled and run in memory).
    /// </summary>
    private ProjectCompilationResult RunReplProjectCompiler(string source, CancellationToken cancellationToken)
    {
        var moduleRegistry = new ModuleRegistry(_logger);
        moduleRegistry.LoadReference(SharpyCoreAssembly.Location);
        var stdlibPath = Path.Combine(Path.GetDirectoryName(SharpyCoreAssembly.Location)!, "Sharpy.Stdlib.dll");
        if (File.Exists(stdlibPath))
            moduleRegistry.LoadReference(stdlibPath);
        else
            _logger.LogWarning("Sharpy.Stdlib.dll not found — stdlib modules will not be available.", 0, 0);

        // The REPL's option surface goes through the same seam as every other entry point (#1144);
        // its bespoke in-memory config takes the shared fields from these options rather than
        // hard-coding a second set of defaults.
        var options = CompilerOptionsFactory.ForRepl(_features);

        var config = new ProjectConfig
        {
            ProjectFilePath = ReplFileName,
            ProjectDirectory = Directory.GetCurrentDirectory(),
            // Empty root namespace keeps generated code in the global namespace, matching the
            // single-file compile path (and what the REPL's own codegen produced before).
            RootNamespace = options.Namespace ?? string.Empty,
            OutputType = options.OutputType,
            EntryPoint = ReplFileName,
            SourceFiles = new List<string> { ReplFileName },
            InMemorySources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [ReplFileName] = source
            },
            WarningsAsErrors = options.WarningsAsErrors,
            SuppressedWarnings = new HashSet<string>(options.SuppressedWarnings, StringComparer.OrdinalIgnoreCase),
            EmitLineDirectives = false
        };

        var projectCompiler = new ProjectCompiler(
            _logger, moduleRegistry,
            ProjectOptionsMerge.Merge(options, config, incremental: false), _emitterFactory);

        return projectCompiler.Compile(config, cancellationToken, emitAssembly: false);
    }

    /// <summary>
    /// Runs the REPL front door — the real <see cref="ClassifyInput"/> classification and, for
    /// accepted inputs, the same <see cref="BuildFullSource"/> replay and
    /// <see cref="RunReplProjectCompiler"/> pipeline that <see cref="EvaluateAsync"/> uses — but
    /// stops after producing diagnostics: no Roslyn C# compile, no assembly load/execute. This is
    /// the seam the cross-front-end diagnostic-parity sweep uses to compare the REPL's diagnostics
    /// against the other entry points without executing arbitrary fixture code in-process. The
    /// returned <see cref="ReplFrontEndProbe.Classification"/> lets the harness record-and-skip
    /// inputs the REPL treats structurally differently (executable-statement wrapping in a
    /// synthesized <c>main()</c>, pre-parse rejection) rather than mis-compare them.
    /// </summary>
    /// <remarks>
    /// A fresh <see cref="ReplSession"/> has no accumulated history, so the replayed source is just
    /// this input's contribution plus the synthesized empty <c>main()</c> — a single whole-module
    /// submission. Session-wide <c>_features</c> flow through unchanged, so feature gating is
    /// exercised identically to the executing path.
    /// </remarks>
    internal ReplFrontEndProbe ProbeFrontEndDiagnostics(string input, CancellationToken cancellationToken = default)
    {
        var classification = ClassifyInput(input, out var preParseDiagnostics);
        if (preParseDiagnostics.Count > 0)
            return new ReplFrontEndProbe(ReplInputClassification.PreParseError, false, preParseDiagnostics);

        var (newModuleSnippet, newStatementSnippet) = classification.Snippets();
        var fullSource = BuildFullSource(newModuleSnippet, newStatementSnippet);

        var result = RunReplProjectCompiler(fullSource, cancellationToken);
        var mapped = classification.Kind == InputKind.ModuleLevel
            ? ReplInputClassification.ModuleLevel
            : ReplInputClassification.Statement;
        return new ReplFrontEndProbe(mapped, result.Success, result.Diagnostics.GetAll());
    }

    // internal (not private) so the SPY0908 no-CS-leak net can be exercised directly with
    // deliberately invalid generated C# (#1059). InternalsVisibleTo covers Sharpy.Compiler.Tests.
    internal static (byte[]? Assembly, IReadOnlyList<CompilerDiagnostic> Diagnostics) CompileCSharp(
        string generatedCSharp,
        CancellationToken cancellationToken)
    {
        var syntaxTree = CSharpSyntaxTree.ParseText(generatedCSharp, cancellationToken: cancellationToken);
        var references = BuildMetadataReferences();

        var compilation = CSharpCompilation.Create(
            $"SharpyRepl_{Guid.NewGuid():N}",
            new[] { syntaxTree },
            references,
            new CSharpCompilationOptions(OutputKind.ConsoleApplication));

        using var ms = new MemoryStream();
        var emitResult = compilation.Emit(ms, cancellationToken: cancellationToken);

        if (!emitResult.Success)
        {
            // Share the assembly path's SPY0908 net so a compiler bug that emits invalid
            // C# surfaces as an internal-error diagnostic, never a bare CSxxxx code (#1059).
            // EmitLineDirectives is off in the REPL, so nothing here carries a mapping and the
            // diagnostic is reported with no position at all rather than a generated-C# one
            // (#1427); SPY0908 + the preserved CS text is the point.
            //
            // The net stays fully armed here, and front-end parity holds without threading the
            // #1387 gate through: CompileAndExecute only reaches this method when the front-end
            // ProjectCompilationResult reported Success, so the REPL never Roslyn-compiles a
            // submission whose bag already carries an error. The condition the project path gates
            // on is unreachable from this seam rather than merely unhandled.
            var mapping = AssemblyCompiler.MapGeneratedCodeDiagnostics(emitResult.Diagnostics);
            return (null, mapping.Reported);
        }

        return (ms.ToArray(), Array.Empty<CompilerDiagnostic>());
    }

    private static List<MetadataReference> BuildMetadataReferences()
    {
        var references = new List<MetadataReference>
        {
            MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(Console).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(System.Linq.Enumerable).Assembly.Location),
            MetadataReference.CreateFromFile(Assembly.Load("System.Runtime").Location),
            MetadataReference.CreateFromFile(Assembly.Load("System.Collections").Location),
            MetadataReference.CreateFromFile(SharpyCoreAssembly.Location),
        };

        var stdlibPath = Path.Combine(Path.GetDirectoryName(SharpyCoreAssembly.Location)!, "Sharpy.Stdlib.dll");
        if (File.Exists(stdlibPath))
            references.Add(MetadataReference.CreateFromFile(stdlibPath));

        // netstandard.dll is required because Sharpy.Core targets netstandard2.1.
        // Note: missing Stdlib warning for metadata references is handled by the
        // instance method CompileAndEvaluate() via _logger (above), not here.
        try
        {
            var netstandardAssembly = Assembly.Load("netstandard");
            references.Add(MetadataReference.CreateFromFile(netstandardAssembly.Location));
        }
        catch
        {
            var runtimeDir = Path.GetDirectoryName(typeof(object).Assembly.Location);
            if (!string.IsNullOrEmpty(runtimeDir))
            {
                var netstandardPath = Path.Combine(runtimeDir, "netstandard.dll");
                if (File.Exists(netstandardPath))
                    references.Add(MetadataReference.CreateFromFile(netstandardPath));
            }
        }

        return references;
    }

    /// <summary>
    /// Loads the compiled assembly into the current AppDomain and invokes its
    /// entry point with stdout redirected to a string buffer.
    /// </summary>
    private static string ExecuteAssembly(byte[] assemblyBytes, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var assembly = Assembly.Load(assemblyBytes);
        var entryPoint = assembly.EntryPoint
            ?? throw new InvalidOperationException("Generated assembly has no entry point.");

        var capturedOut = new StringWriter();
        var originalOut = Console.Out;
        Console.SetOut(capturedOut);
        try
        {
            var parameters = entryPoint.GetParameters().Length == 0
                ? null
                : new object?[] { Array.Empty<string>() };
            entryPoint.Invoke(null, parameters);
        }
        catch (TargetInvocationException tie) when (tie.InnerException != null)
        {
            // Surface user-program exceptions as part of captured output so the
            // REPL displays them rather than crashing the host process.
            capturedOut.WriteLine($"Unhandled exception: {tie.InnerException.GetType().Name}: {tie.InnerException.Message}");
        }
        finally
        {
            Console.SetOut(originalOut);
        }

        return capturedOut.ToString();
    }

    private const string ReplFileName = "<repl>.spy";

    /// <summary>
    /// Local helper that resolves the Sharpy.Core assembly via the externally aliased
    /// <c>SharpyRT</c> reference. Centralized so all reference-building paths agree.
    /// </summary>
    private static class SharpyCoreAssembly
    {
        public static Assembly Assembly => typeof(SharpyRT::Sharpy.Builtins).Assembly;
        public static string Location => Assembly.Location;
    }

    /// <summary>
    /// Internal carrier for compile-and-execute pipeline results. Distinct from
    /// the public <see cref="ReplResult"/> because callers don't need to see the
    /// full cumulative output; only the new output since the previous evaluation.
    /// </summary>
    private readonly record struct CompilationOutcome(
        bool Success,
        string Output,
        IReadOnlyList<CompilerDiagnostic> Diagnostics)
    {
        public static CompilationOutcome SuccessfulRun(string output, IReadOnlyList<CompilerDiagnostic> diagnostics)
            => new(true, output, diagnostics);

        public static CompilationOutcome Failure(IEnumerable<CompilerDiagnostic> diagnostics)
            => new(false, string.Empty, diagnostics.ToList());
    }

    /// <summary>
    /// Whether an input snippet should be emitted at module level or inside the
    /// synthesized <c>main()</c> function.
    /// </summary>
    private enum InputKind
    {
        ModuleLevel,
        Statement,
    }

    /// <param name="Kind">Where <paramref name="Source"/> goes.</param>
    /// <param name="Source">The snippet: module level, or the body appended to <c>main()</c>.</param>
    /// <param name="HoistedModuleSource">For a split mixed submission (<see cref="SplitMixedSubmission"/>),
    /// its imports and type definitions, registered at module level alongside the statement snippet.</param>
    private readonly record struct InputClassification(InputKind Kind, string Source, string? HoistedModuleSource = null)
    {
        public static InputClassification Empty => new(InputKind.Statement, string.Empty);

        /// <summary>The (module-level, main-body) snippets this classification contributes — one
        /// reading shared by evaluation and the front-end probe so the two cannot drift.</summary>
        public (string? Module, string? Statement) Snippets() => Kind == InputKind.ModuleLevel
            ? (Source, null)
            : (HoistedModuleSource, Source);
    }

    /// <summary>
    /// How the REPL front door (<see cref="ClassifyInput"/>) classified a whole submission,
    /// surfaced by <see cref="ProbeFrontEndDiagnostics"/> so the front-end parity sweep can decide
    /// whether the REPL sees the same program the other entry points do.
    /// </summary>
    internal enum ReplInputClassification
    {
        /// <summary>Every statement is a module-level construct; compiled roughly as-is (plus the
        /// synthesized empty <c>main()</c>). The only shape the parity sweep compares.</summary>
        ModuleLevel,

        /// <summary>Contains executable statements, which the REPL wraps in a synthesized
        /// <c>main()</c> — a different program shape than the other front ends analyze.</summary>
        Statement,

        /// <summary>The REPL's own pre-parse (<see cref="ClassifyInput"/> via <c>ParseStatements</c>)
        /// rejected the input before it reached the compiler.</summary>
        PreParseError,
    }

    /// <summary>Result of <see cref="ProbeFrontEndDiagnostics"/>: the classification the REPL front
    /// door assigned, whether the (non-executing) pipeline succeeded, and the diagnostics it
    /// produced.</summary>
    internal readonly record struct ReplFrontEndProbe(
        ReplInputClassification Classification,
        bool Success,
        IReadOnlyList<CompilerDiagnostic> Diagnostics);
}
