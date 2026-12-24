using Sharpy.Compiler.Analysis.ControlFlow;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Semantic.Registry;
using Sharpy.Compiler.Services;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Shared context for all semantic validators.
/// Contains symbols, types, caches, and diagnostics.
///
/// Design notes for future features:
/// - LSP: Context can be snapshotted and compared for incremental validation
/// - Parallel: Context is designed to be shared across validators (caches are thread-safe)
/// - Incremental: Context can track which parts have changed since last validation
/// </summary>
internal class SemanticContext
{
    // Core semantic data — exposed via the read-only IGlobalSymbolTable interface
    // because validators only read symbols. Write access is performed by NameResolver,
    // ImportResolver, and TypeChecker via the concrete SymbolTable.
    public IGlobalSymbolTable SymbolTable { get; }
    public BuiltinRegistry Builtins { get; }
    public SemanticInfo SemanticInfo { get; }
    public TypeResolver TypeResolver { get; }

    // Shared caches (avoid duplicate work across validators)
    public ClrMemberCache ClrCache { get; }

    /// <summary>
    /// Shared, per-compilation cache of control flow graphs keyed by AST node identity.
    /// The three CFG-consuming validators (ControlFlowValidator, StructRulesValidator,
    /// PropertyValidator) draw from this instead of each rebuilding graphs. Threaded in by
    /// the TypeChecker (via <see cref="TypeChecker.CreateSemanticContext"/>) so the same
    /// instance is reachable from the TypeChecker side too; defaults to a fresh cache so a
    /// context created without a TypeChecker still works.
    /// </summary>
    public ControlFlowGraphCache ControlFlowGraphs { get; set; } = new();

    /// <summary>
    /// Resolves a type DECLARATION node to its symbol through nesting (#1461). Built once per
    /// module by <c>ValidationPipeline</c> and shared by every validator, because a global
    /// <c>SymbolTable.LookupType(node.Name)</c> returns null for a nested type and silently kills
    /// whatever check the caller was about to run. Use <see cref="LookupDeclaredType"/> rather than
    /// this property.
    /// </summary>
    public NestedTypeIndex? DeclaredTypes { get; set; }

    /// <summary>
    /// The symbol for a type DECLARATION, resolved through nesting. Every validator that has the
    /// declaration node in hand should call this instead of <c>SymbolTable.LookupType(node.Name)</c>
    /// — that spelling cannot see a nested type and turns the caller's check into dead code for
    /// nested declarations (#1461, the #1371 gap one consumer over).
    ///
    /// <para>Falls back to the global lookup when no index is present, so a context built outside
    /// <c>ValidationPipeline</c> resolves exactly as it did before rather than regressing to null.
    /// A lookup by NAME ALONE — a decorator's name, a type reference, an annotation — is a different
    /// question and correctly keeps using <c>SymbolTable.LookupType</c>: there is no declaration
    /// node to resolve through.</para>
    ///
    /// <para><b>Identity, not names (the P54 rule, #2250; #2316 cell 3).</b> The answer is the symbol
    /// declared FOR <paramref name="declaration"/> or null: a candidate qualifies only if it is not a
    /// builtin and <see cref="Symbol.IsDeclaredAt"/> the declaration — the same predicate the
    /// TypeChecker's <c>IsDeclaredBy</c> applies before writing a definition's symbol. It is applied to
    /// the index's answer and to the by-name fallback alike, because both resolve by NAME: a definition
    /// that owns no symbol (a type definition in a function body or a block, refused with SPY0708; a
    /// duplicate, refused with SPY0204) otherwise answered with whatever the name already meant — the
    /// master <c>list</c>, or an enclosing user type — and every validator then ran its checks against
    /// that symbol (SPY0701 "both at line  and line", SPY0325 against the master). Every caller
    /// treats null as "no rule applies" — an early return, or an empty member set.</para>
    /// </summary>
    public TypeSymbol? LookupDeclaredType(Parser.Ast.Statement declaration, string name)
        => (DeclaredTypes?.SymbolFor(declaration, name, SymbolTable) ?? SymbolTable.LookupType(name)) is { } candidate
           && !Builtins.IsBuiltinSymbol(candidate)
           && candidate.IsDeclaredAt(declaration)
            ? candidate
            : null;

    // Diagnostics collection
    public DiagnosticBag Diagnostics { get; }

    // Logging
    public ICompilerLogger Logger { get; }

    // File context (for multi-file compilation)
    public string? CurrentFilePath { get; set; }

    /// <summary>
    /// The experimental feature flags in effect for the file being validated (the union of
    /// compilation-wide and per-file <c>from __future__ import</c> features, exactly as the
    /// TypeChecker computed them). Exposed so validators can gate feature-conditional diagnostics.
    /// After <c>failable_cast</c> graduated (#1096) no validator currently consults this — the
    /// SPY0479 <c>to</c>→<c>as?</c>/<c>as!</c> migration hint that once did went unconditional and
    /// was then removed along with the <c>to</c> operator (#1127) — but it is retained deliberately
    /// for future feature-conditional diagnostics; do not remove it as dead code. Defaults to an
    /// empty set so contexts created without a TypeChecker behave as "no features enabled".
    /// </summary>
    public Shared.FeatureFlags Features { get; set; } = Shared.FeatureFlags.None;

    /// <summary>
    /// The project's assembly references, as seen at validation time. Threaded so an absence proof
    /// can consult the assemblies the program will actually be compiled against, rather than
    /// refusing a name it never looked for (#1492). Empty for single-file and REPL shapes.
    /// </summary>
    internal Discovery.ReferenceClosure ReferenceClosure { get; set; } = Discovery.ReferenceClosure.Empty;

    /// <summary>
    /// The CLR types and namespaces this compilation may see — the framework set plus its registry's
    /// references, never another compilation's loads (#2250). <see cref="Discovery.AssemblyVisibility.FrameworkOnly"/>
    /// for a compilation with no registry.
    /// </summary>
    internal Discovery.AssemblyVisibility Visibility { get; set; } = Discovery.AssemblyVisibility.FrameworkOnly;

    // Configuration
    public bool ContinueAfterErrors { get; set; } = true;
    public int MaxErrors { get; set; } = 100;

    /// <summary>
    /// Whether this file is the entry point (main executable file).
    /// Entry point files require a main() function.
    /// </summary>
    public bool IsEntryPoint { get; set; } = false;

    /// <summary>
    /// Optional CompilerServices for centralized service access.
    /// When set, provides access to all compiler services.
    /// </summary>
    public CompilerServices? Services { get; }

    /// <summary>
    /// Optional SemanticBinding for reading inheritance data.
    /// When set, validators should prefer this over direct symbol property access.
    /// </summary>
    public SemanticBinding SemanticBinding { get; set; } = new();

    /// <summary>
    /// The same <see cref="TypeInferenceService"/> instance the TypeChecker used during
    /// inference. Exposed so validators (e.g. <c>OperatorValidator</c>) can answer
    /// "is this operation supported?" with the exact rules used during type checking,
    /// avoiding logic drift. May be null when a context is created without a TypeChecker.
    /// </summary>
    internal TypeInferenceService? TypeInference { get; set; }

    /// <summary>
    /// Symbol names imported from deferred circular imports (stubs).
    /// These symbols are only valid in type annotation positions.
    /// Null when no circular imports were deferred.
    /// </summary>
    public IReadOnlySet<string>? DeferredCycleSymbols { get; set; }

    /// <summary>
    /// Normalized file paths involved in deferred circular import cycles.
    /// The validator only enforces annotation-only usage for files in this set.
    /// Null when no circular imports were deferred.
    /// </summary>
    public IReadOnlySet<string>? DeferredCycleFiles { get; set; }

    // Centralized AST traversal state (recommended for new validators)
    /// <summary>
    /// Centralized AST traversal state for validators.
    /// Use this instead of the individual state properties for stack-based scope tracking.
    /// </summary>
    public AstTraversalContext Traversal { get; } = new();

    public SemanticContext(
        SymbolTable symbolTable,
        SemanticInfo semanticInfo,
        TypeResolver typeResolver,
        ICompilerLogger? logger = null)
        : this((IGlobalSymbolTable)symbolTable, symbolTable.BuiltinRegistry, semanticInfo, typeResolver, logger)
    {
    }

    /// <summary>
    /// Internal constructor used when only the read-only symbol-table view is available.
    /// Callers must provide the BuiltinRegistry separately because it is not exposed on
    /// <see cref="IGlobalSymbolTable"/>.
    /// </summary>
    internal SemanticContext(
        IGlobalSymbolTable symbolTable,
        BuiltinRegistry builtins,
        SemanticInfo semanticInfo,
        TypeResolver typeResolver,
        ICompilerLogger? logger = null)
    {
        using var orderProbe185 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SemanticContext.cs:186");
        orderProbe185.At(187);
        SymbolTable = symbolTable;
        orderProbe185.At(188);
        Builtins = builtins;
        orderProbe185.At(189);
        SemanticInfo = semanticInfo;
        orderProbe185.At(190);
        TypeResolver = typeResolver;
        orderProbe185.At(191);
        Logger = logger ?? NullLogger.Instance;

        orderProbe185.At(193);
        Diagnostics = new DiagnosticBag();
        orderProbe185.At(194);
        ClrCache = new ClrMemberCache();
    }

    /// <summary>
    /// Create a context backed by CompilerServices.
    /// Preferred constructor for new code.
    /// </summary>
    public SemanticContext(CompilerServices services)
    {
        using var orderProbe201 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SemanticContext.cs:202");
        orderProbe201.At(203);
        Services = services ?? throw new ArgumentNullException(nameof(services));
        orderProbe201.At(204);
        SymbolTable = services.SymbolTable;
        orderProbe201.At(205);
        Builtins = services.SymbolTable.BuiltinRegistry;
        orderProbe201.At(206);
        SemanticInfo = services.SemanticInfo;
        orderProbe201.At(207);
        TypeResolver = (services.TypeResolver as TypeResolverAdapter)?.UnderlyingResolver
            ?? throw new InvalidOperationException("TypeResolver must be a TypeResolverAdapter");
        orderProbe201.At(209);
        Logger = services.Logger;
        orderProbe201.At(210);
        Diagnostics = services.DiagnosticReporter.Diagnostics;
        orderProbe201.At(211);
        ClrCache = services.ClrMemberCache;
        orderProbe201.At(212);
        CurrentFilePath = services.CurrentFilePath;

        // Propagate configuration from CompilerServices
        orderProbe201.At(215);
        ContinueAfterErrors = services.Configuration.ContinueAfterErrors;
        orderProbe201.At(216);
        MaxErrors = services.Configuration.MaxErrors;
    }

    /// <summary>
    /// Create a context with shared infrastructure but fresh diagnostics.
    /// Useful for validating individual files in a project.
    /// </summary>
    public SemanticContext CreateForFile(string filePath)
    {
        return new SemanticContext(SymbolTable, Builtins, SemanticInfo, TypeResolver, Logger)
        {
            CurrentFilePath = filePath,
            ContinueAfterErrors = ContinueAfterErrors,
            MaxErrors = MaxErrors,
            SemanticBinding = SemanticBinding,
            DeferredCycleSymbols = DeferredCycleSymbols,
            DeferredCycleFiles = DeferredCycleFiles,
            ControlFlowGraphs = ControlFlowGraphs,
            Features = Features,
            // Share the ClrCache across files for efficiency
        };
    }

    /// <summary>
    /// Check if we should continue validation (based on error count and configuration).
    /// </summary>
    public bool ShouldContinue()
    {
        using var orderProbe242 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SemanticContext.cs:243");
        orderProbe242.At(244);
        if (!ContinueAfterErrors && Diagnostics.HasErrors)
            return false;
        orderProbe242.At(246);
        if (Diagnostics.ErrorCount >= MaxErrors)
            return false;
        orderProbe242.At(248);
        return true;
    }

}
