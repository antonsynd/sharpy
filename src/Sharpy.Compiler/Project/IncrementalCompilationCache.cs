extern alias SharpyRT;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Shared;
using Sharpy.Compiler.Utilities;

namespace Sharpy.Compiler.Project;

/// <summary>
/// Metadata wrapper for the hash cache, including compiler version for cache invalidation.
/// </summary>
/// <param name="ProjectFacts">
/// The project facts every cached unit's recorded layout and entry bit were computed from
/// (<see cref="IncrementalCompilationCache.ProjectFactsOf"/>). A cache written before this field
/// existed deserializes it as null, which never equals a computed value, so it invalidates once.
/// </param>
/// <param name="EmittedAssembly">
/// The assembly the last successful build wrote (<see cref="EmittedAssemblyRecord"/>), so a warm build
/// whose Phase 7 inputs are unchanged can skip IL emission. Null in a cache written before the field
/// existed, which only means the next build emits.
/// </param>
/// <param name="LastBuild">
/// The last successful build's whole-build record (<see cref="UpToDateRecord"/>), so a warm build whose
/// every input matches can replay it without compiling (#2468). Null in a cache written before the field
/// existed, which only means the next build is not up to date.
/// </param>
internal record CacheMetadata(string CompilerVersion, Dictionary<string, string> FileHashes, string? ProjectFacts = null,
    EmittedAssemblyRecord? EmittedAssembly = null, UpToDateRecord? LastBuild = null);

/// <summary>
/// What the last successful build was given and reported, beyond what the cache already keys (#2468):
/// <see cref="SourceSet"/> is its source files (<see cref="IncrementalCompilationCache.SourceSetOf"/>),
/// <see cref="Environment"/> its build environment (<see cref="IncrementalCompilationCache.EnvironmentOf"/>),
/// and <see cref="Diagnostics"/> everything it reported, policy-free
/// (<see cref="Sharpy.Compiler.Diagnostics.DiagnosticBag.Reported"/>), so a replay applies the current policy.
/// </summary>
internal record UpToDateRecord(string SourceSet, string Environment, List<CachedDiagnostic>? Diagnostics);

/// <summary>
/// What Phase 7 of the last successful build consumed and produced (#2114). <see cref="EmissionKey"/>
/// is every Phase 7 input the facts key does not already hold
/// (<see cref="IncrementalCompilationCache.EmissionKeyOf"/>); <see cref="Outputs"/> is the identity of
/// each file Phase 7 wrote, as it wrote them (<see cref="IncrementalCompilationCache.OutputIdentityOf"/>);
/// <see cref="Diagnostics"/> is what Phase 7 reported, policy-free like every cached diagnostic (#1553),
/// so a skipped Phase 7 can replay it.
/// </summary>
internal record EmittedAssemblyRecord(string EmissionKey, string Outputs, List<CachedDiagnostic>? Diagnostics);

/// <summary>
/// Versioned envelope for the symbol cache to handle schema evolution.
/// </summary>
/// <remarks>
/// Schema version history:
///   v1 (2026-02): Initial versioned format
///   v2 (2026-02): Added CodeGenInfo, exports, re-exports
///   v3 (2026-02): InterfaceIds replaced with InterfaceEntries (CachedInterfaceEntry) to preserve type args
///   v4 (2026-02): Added IsGenerator to CachedSymbol for generator function persistence
///   v7 (2026-03): Added Documentation to CachedSymbol and CachedParameter
///   v9 (2026-04): SharpyModuleType attribute supports python-name aliasing (DateTime→datetime, etc.)
///   v12 (2026-05): Added NameDeclarationLine/Column to CachedSymbol
///   v13 (2026-05): Added GeneratorOutputs to FileCacheEntry for source generator caching (#636)
///
/// When making breaking changes:
///   1. Increment CurrentSchemaVersion
///   2. Add migration logic if data can be upgraded
///   3. Document the change here
/// </remarks>
internal record SymbolCacheEnvelope(int SchemaVersion, Dictionary<string, FileCacheEntry> Files);

/// <summary>
/// Manages file content hashes and symbol caches for incremental compilation.
/// Persists hashes and compiled artifacts to disk between builds to enable skipping unchanged files.
/// </summary>
internal class IncrementalCompilationCache
{
    /// <summary>
    /// Current schema version for the symbol cache.
    /// Increment this when making breaking changes to FileCacheEntry or CachedSymbol structures.
    /// </summary>
    // v13: Added GeneratorOutputs to FileCacheEntry for source generator caching (#636)
    // v14: Added ClrMethodName to CachedCodeGenInfo for CLR name preservation (#705)
    // v15: Added IsModuleProperty/HasPropertyGetter/HasPropertySetter to VariableSymbol properties (#844)
    // v16: Added ExportedTypeIds/IsNetModule/NetNamespaceName to ModuleSymbol round-trip (#1105)
    // v17: Added TypeParameters round-trip for FunctionSymbol/TypeSymbol so generic exports stay generic (#1142)
    // v18: ModuleSymbol exports round-trip as one ModuleExports unit; the types-only view is now
    //      derived from every export, so v17 caches record fewer type entries than a fresh compile (#1145)
    // v19: GenericType round-trips ClrOriginTypeName, so a formal mapped from CLR metadata keeps its
    //      provenance across a warm build; without the bump a v18 cache would restore provenance-less
    //      formals and silently revert the #1260/#1252 widening
    // v20: ExtractFileSymbols now walks module scopes — the cache serializes real symbols instead
    //      of always-empty lists (#1309)
    // v21: BaseTypeArgs round-trip in CachedSymbol so generic base class arguments survive
    //      a warm build (#1287)
    // v22: TypeSymbol.IsStringEnum round-trips — a string-backed enum now emits singleton
    //      instances with an implicit string conversion, so restoring it as an int-backed enum
    //      would emit a different type from a cold build (#1284)
    // v23: Symbol.IsNameBacktickEscaped round-trips for every serialized kind. The flag is part of
    //      what a name denotes — every binding seam compares it to decide whether a reference means
    //      the escaped declaration or the bare one — so a warm build that restored it as false bound
    //      escaped declarations to bare references and emitted the mangled spelling: CS0103 where a
    //      cold build compiles (#1275, #1328)
    // v24: CachedSymbol.UnresolvedInterfaces round-trips serialized TypeAnnotations instead of bare
    //      interface NAMES, so `class Repo(Comparable[int])` keeps its written type arguments across
    //      a warm build. A v23 entry stores names only; restoring it would produce an argument-less
    //      InterfaceReference and diverge from the cold build, the same failure #1287 fixed for the
    //      base class (#1403)
    // v25: One bump for two fixes to the same fidelity gap — what a v24 cache holds is both
    //      MIS-DECODED and INCOMPLETE, so v24 entries have to be discarded rather than read.
    //      (a) #1474: the builtin channel's decoder was a hand-written switch spelled in a
    //          different naming channel than the encoder, so nine encoded names had no arm at all
    //          and decoded to UnknownType, while two more decoded to a DIFFERENTLY-NAMED singleton.
    //          A v24 entry can therefore hold `builtin:long` written by a build whose reader
    //          answered `int64`; the decode is now catalog-resolved and idempotent.
    //      (b) #1444: ten facts a cold build computes were never written — SignatureKey, IsMustUse
    //          (function and type), DeprecationMessage, ExplicitAccessLevel, IsFinal, IsStatic,
    //          TypeSymbol.Properties, TypeSymbol.Events, IsDataclass. A v24 entry is missing them
    //          outright, so a warm build silenced SPY0466/SPY0480 and let a @final field be
    //          assigned outside a constructor.
    //      The bump is necessary but NOT sufficient for (a): a discarded cache is rewritten by the
    //      same encoder, and it is the DECODER that had to change for the next build to read it
    //      back — which is why both fixes land before this bump rather than behind it.
    // v26: CachedSymbol.NameDeclarationColumnEnd round-trips the recorded name extent (#1454).
    //      A v25 entry has no end column, so a restored symbol falls back to the
    //      Name.Length + backtick-pair derivation Symbol.EffectiveNameColumnEnd keeps for node-less
    //      symbols — which is exactly the derivation the recorded extent exists to retire. A warm
    //      build would therefore hand the rename handler a differently-sized extent than a cold one
    //      for any name whose token length differs from its spelling, the same cold/warm divergence
    //      class as v23's IsNameBacktickEscaped.
    // v27: UnmappedClrType serializer channel (#1534) and BuiltinType CLR-origin encoding (#1538).
    //      A v26 cache encodes every UnmappedClrType producer site as "user:object" (the old
    //      UserDefinedType singleton); the new "unmappedclr:ClrTypeName" channel carries the CLR
    //      identity the bridge failed to map. A stale cache decodes it as a bare UserDefinedType,
    //      losing the structural distinction and potentially re-enabling the #1389 refusal the
    //      new type exists to prevent. BuiltinType's ClrType origin is encoded as "name@FullName"
    //      so that warm-cache iterator/CLR-backed builtins round-trip record-equal.
    // v28: One bump for two wire-format changes that landed after v27 in the same batch (the v25
    //      combined-bump precedent).
    //      (a) #1517 honest borders: concrete HashSet<>/Dictionary<,>/SCG List<> now map to their
    //          own StripArity names instead of collapsing to set/dict/list, and display names
    //          round-trip the caches via TypeSignature (two-mapper agreement, #1294). A cache
    //          written before the split decodes `set[int]` where a cold build now says
    //          `HashSet[int]` — exactly the warm≠cold divergence this schema constant exists to
    //          prevent.
    //      (b) #1553: FileCacheEntry gains Diagnostics. The decode is tolerant (nullable), so a
    //          pre-#1553 entry would load with NO diagnostics and the warm build would silently
    //          drop them for every cache-served file — the precise disease #1553 fixes. Discarding
    //          such entries is the fix; tolerant decode alone is the disease with better manners.
    //          CachedDiagnostic mirrors CompilerDiagnostic's nullability verbatim (nullable
    //          Code/Line/Column/Span) and carries RelatedLocations — the first cut coerced nulls
    //          to defaults, and the warm-fidelity sweep measured the 0-vs-null divergence on three
    //          fixtures before the entries ever shipped in a release.
    // v33: CachedInterfaceEntry carries dunder-synthesized rows by CLR interface NAME (#1746).
    //      The hoist now resolves every synthesized definition to a CLR-backed symbol, and the
    //      write side skipped every CLR-backed reference, so a v32 warm build restored a type
    //      whose closure had lost its synthesized rows: no ISized in the emitted base list, a
    //      null CodeGenInfo.SynthesizedInterfaces where the cold build had one, and a closure
    //      gate that could not see the second instantiation a `__eq__` contributes.
    // v34: CachedSymbol carries NestedTypeAliases WITH their targets (#1897). A nested `type Id = …`
    //      is a member of its enclosing type but rode nowhere on the wire, so a warm build restored a
    //      type with an empty alias list and `Outer.Id` reported SPY0202 where the cold build resolved
    //      it. Module-level aliases are unaffected (they re-extract fresh on import); only the
    //      cache-restored, TryDefine'd enclosing type shadowed re-extraction and needed the fact.
    // v35: the "template" SemanticType codec tag is retired (#1996). A t-string / `Template`
    //      annotation is now the registry symbol's UserDefinedType ("user:Template"); a v34 entry can
    //      carry "template" payloads the codec no longer decodes.
    // v36: FileCacheEntry carries DeclaresEntryMain (#2013). A cache-served unit has no AST, so the
    //      SPY0526 check assumed it declared main() and spelled its module class "Program": a warm
    //      build refused a library program/main.spy without main() that the cold build accepted.
    // v37: the "user" SemanticType codec carries the declaring symbol's origin, `name@origin`
    //      (#2027). A v36 entry carries bare names, which decode symbol-less and relink to nothing —
    //      the warm build would type every cached user-defined type's members as Unknown again.
    // v38: CachedSymbol carries a union's cases (#2071). A v37 entry restores a union with no
    //      cases, so a warm consumer's `case Shape.Circle(r)` is SPY0202 where the cold build matches.
    // v39: CachedCodeGenInfo carries the module-as-namespace layout (#2039) — NamespaceSegments and
    //      MembersClassName on a module symbol, IsNamespaceSibling (and its NamespaceSegments) on a
    //      type; FileCacheEntry carries the file's own layout in place of v36's DeclaresEntryMain (the
    //      entry type of a warm exe build, #2094). A v38 entry restores a type with no sibling bit, so
    //      a warm consumer would spell a sibling type inside <X>.
    // v40: FileCacheEntry carries the .NET type names the file's C# spells (#2039, SPY0615). A v39
    //      entry carries none, so a module added in a warm build would not see that a served file
    //      uses the type its namespace shadows (SPY0908 where the cold build refuses).
    // v41: the "generic" SemanticType codec carries a Sharpy-declared definition's origin,
    //      `Name@file:<path>[args]` (#2027), a file entry lists each symbol once, and a Result held
    //      directly in ok position is parenthesized. A v40 entry restores a constructed user generic
    //      with no definition (members Unknown warm), lists an imported class once per importing
    //      scope (its interfaces doubled on restore → SPY0909), and writes a nested ok Result the
    //      depth-aware decoder cannot split.
    // v42: CachedCodeGenInfo carries StaticStorage, IsOnGenericHost and HasSweep, CachedProperty the
    //      first two, and FileCacheEntry the module's own HasSweep (plan-775c50 D2). A v41 entry restores
    //      every module and static value with no storage fact and every module with no sweep fact.
    // v43: a module property carries its explicit access level and its setter's (#2998). A v42 entry has
    //      neither, so a warm build would refuse `lib.__p` for a `@public` property the cold build reads.
    // v44: a module variable carries whether `let` declares it (#1974). A v43 entry does not, so a warm build
    //      would accept a store to an imported `let` that the cold build refuses.
    internal const int CurrentSchemaVersion = 44;

    private readonly string _cacheFilePath;
    private readonly string _symbolCachePath;
    private readonly string _projectFacts;
    private readonly ICompilerLogger _logger;
    private Dictionary<string, string> _fileHashes;
    private Dictionary<string, FileCacheEntry>? _fileCache;

    /// <summary>
    /// The last successful build's Phase 7 record, loaded with the hash cache and only when the
    /// compiler version and the project facts still match (it is invalidated with them).
    /// </summary>
    private EmittedAssemblyRecord? _emittedAssembly;

    /// <summary>
    /// The last successful build's whole-build record, loaded beside <see cref="_emittedAssembly"/> and
    /// under the same compiler-version and project-facts checks (#2468).
    /// </summary>
    private UpToDateRecord? _lastBuild;

    /// <summary>
    /// File identities for this cache instance's own keys (<see cref="FileContentIdentity"/>): one hash
    /// per file per instance, never shared with another instance, a registry or a later build.
    /// </summary>
    private readonly FileContentIdentity _identities;

    /// <summary>
    /// Generator outputs cached via <see cref="CacheGeneratorOutput"/> before the
    /// owning <see cref="FileCacheEntry"/> exists. Merged into the entry by
    /// <see cref="SaveFileCache"/>.
    /// </summary>
    private Dictionary<string, Dictionary<string, GeneratedCacheEntry>>? _pendingGeneratorOutputs;

    private static readonly JsonSerializerOptions s_jsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    /// <summary>
    /// Gets the number of files that are stale (need recompilation).
    /// </summary>
    public int StaleFileCount { get; private set; }

    /// <summary>
    /// Gets the number of files that are up-to-date (skipped).
    /// </summary>
    public int UpToDateFileCount { get; private set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="IncrementalCompilationCache"/> class.
    /// </summary>
    /// <param name="projectConfig">The project configuration.</param>
    /// <param name="logger">Optional logger for debug output.</param>
    /// <param name="features">
    /// The EFFECTIVE feature set the compilation runs with — CLI <c>--enable-feature</c> flags unioned
    /// with the project's <c>&lt;Features&gt;</c> (<see cref="Services.ProjectOptionsMerge"/>). Null
    /// means the project's own <c>&lt;Features&gt;</c> only, for callers that have no option layer.
    /// </param>
    public IncrementalCompilationCache(ProjectConfig projectConfig, ICompilerLogger? logger = null,
        FeatureFlags? features = null)
    {
        _logger = logger ?? NullLogger.Instance;
        _identities = new FileContentIdentity();

        // Store cache in obj/{Configuration}/.sharpy-cache
        var objDir = Path.Combine(projectConfig.ProjectDirectory, "obj", projectConfig.Configuration);
        Directory.CreateDirectory(objDir);
        _cacheFilePath = Path.Combine(objDir, ".sharpy-cache");
        _symbolCachePath = Path.Combine(objDir, ".sharpy-symbols");
        _projectFacts = ProjectFactsOf(projectConfig, features, _identities);

        _fileHashes = LoadHashCache();
    }

    /// <summary>
    /// Every compilation input that is not a source file but decides what a cached unit holds — its
    /// generated C#, its symbols, its diagnostics, its recorded layout. A content hash cannot see any
    /// of them change, so the whole set is compared as one fingerprint and a change to any of them
    /// invalidates the whole cache.
    /// <list type="bullet">
    ///   <item>Layout (#2013 warm axis): the entry point and output type decide which unit carries
    ///   <c>Main</c>; the root namespace and the module root spell every module's namespace. Editing
    ///   only the <c>.spyproj</c> served the stale entry bit and layout (CS1558/CS1555 behind
    ///   SPY0908; the base commit built and ran the OLD entry point).</item>
    ///   <item>Options: the effective feature set (a lowering flag such as <c>opt_const_fold</c>
    ///   changes the C# a unit emits; toggling it served the other setting's C#), the target
    ///   framework, the configuration, the test-host bit and <c>#line</c> emission, all of which reach
    ///   code generation.</item>
    ///   <item>The reference closure (#2114): each <c>-r</c> assembly, each module search path's
    ///   assemblies and each package's resolved assemblies, by path, size, write time and content
    ///   (<see cref="FileContentIdentity"/>). A changed
    ///   assembly changes what the cached units' symbols bind to, so serving them was SPY0908 where
    ///   a cold build reports SPY0301.</item>
    /// </list>
    /// Warnings-as-errors and suppressed warnings are deliberately absent: the cache stores
    /// policy-free per-unit diagnostics and the project bag applies the policy at replay (#1553).
    /// The compiler's own identity is checked separately (<see cref="GetCompilerVersion"/>).
    /// Each line is <c>key=value</c>, so <see cref="ChangedFactKeys"/> can name what moved.
    /// </summary>
    internal static string ProjectFactsOf(ProjectConfig config, FeatureFlags? features = null,
        FileContentIdentity? identities = null)
    {
        identities ??= new FileContentIdentity();
        var effectiveFeatures = features ?? FeatureFlags.None.Enable(config.Features);
        var lines = new List<string>
        {
            "entry=" + (config.EntryPoint ?? string.Empty),
            "output=" + config.OutputType,
            "root-namespace=" + config.RootNamespace,
            "source-root=" + PathNormalizer.Normalize(ProjectCompiler.ComputeSourceRootPath(config)),
            "features=" + string.Join(",", effectiveFeatures.EnabledFeatures),
            "target-framework=" + config.TargetFramework,
            "configuration=" + config.Configuration,
            "test-host=" + config.TestHost,
            "line-directives=" + config.EmitLineDirectives,
        };

        // Order is kept as written: the registry loads references in this order, so a reorder can
        // change which assembly answers a name.
        foreach (var reference in config.References)
            lines.Add("reference=" + identities.Of(reference));

        foreach (var modulePath in config.ModulePaths)
        {
            var full = Path.GetFullPath(modulePath);
            lines.Add("module-path=" + PathNormalizer.Normalize(full));
            if (!Directory.Exists(full))
                continue;
            foreach (var assembly in SourceGlob.EnumerateArtifacts(full, "*.dll").OrderBy(f => f, StringComparer.Ordinal))
                lines.Add("module-path-assembly=" + identities.Of(assembly));
        }

        // Files below neither the source root nor a module path are named by these folders' positions.
        var moduleRoots = ProjectCompiler.ComputeModuleRoots(config);
        foreach (var folder in moduleRoots?.StrayFolders ?? Array.Empty<string>())
            lines.Add("outside-folder=" + PathNormalizer.Normalize(folder));

        // Whether a module is published under its dotted name depends on the modules of the other roots.
        foreach (var name in moduleRoots?.RenamedModules ?? Array.Empty<string>())
            lines.Add("renamed-module=" + name);

        foreach (var package in config.PackageReferences)
        {
            lines.Add($"package={package.Name}/{package.Version}");
            // The resolved assemblies, not just the declared identity: a re-restore (or a resolved
            // version that differs from the requested one, #1580) changes what the units bind to.
            // A local ~/.nuget scan, the same one CompilerApi.BuildAnalysisCacheKey keys on.
            foreach (var assembly in NuGetResolver.ResolvePackage(
                package, config.TargetFramework, logger: null, config.ResolvedVersions))
                lines.Add("package-assembly=" + identities.Of(assembly));
        }

        return string.Join("\n", lines);
    }

    /// <summary>
    /// The keys whose lines differ between two facts fingerprints, for the invalidation log line.
    /// A null <paramref name="before"/> (a cache written before facts existed) reports every key.
    /// </summary>
    internal static IReadOnlyList<string> ChangedFactKeys(string? before, string after)
    {
        static Dictionary<string, List<string>> Group(string? facts)
            => (facts ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(line => (Key: line.Split('=', 2)[0], Line: line))
                .GroupBy(x => x.Key, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.Select(x => x.Line).ToList(), StringComparer.Ordinal);

        var b = Group(before);
        var a = Group(after);
        return b.Keys.Union(a.Keys, StringComparer.Ordinal)
            .Where(key => !b.TryGetValue(key, out var bl) || !a.TryGetValue(key, out var al) || !bl.SequenceEqual(al))
            .OrderBy(key => key, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Every Phase 7 input that is not already in the facts key (<see cref="ProjectFactsOf"/>): the C#
    /// handed to Roslyn, by content, which covers every source, generator and cache-served unit at
    /// once; the assembly name, the output path and the exe's entry type; and the runtime the
    /// references and the runtime config come from (the framework version, the corlib and Sharpy.Core
    /// the compiler runs against). With the facts, the compiler version and these unchanged, Roslyn
    /// would be handed the same compilation, so the assembly it emitted last time is still the answer.
    /// </summary>
    internal static string EmissionKeyOf(
        ProjectConfig config, IReadOnlyDictionary<string, string> csharpSources, string? entryTypeName,
        FileContentIdentity? identities = null)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var (path, text) in csharpSources.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            sha.AppendData(Encoding.UTF8.GetBytes(path));
            sha.AppendData(new byte[] { 0 });
            sha.AppendData(Encoding.UTF8.GetBytes(text));
            sha.AppendData(new byte[] { 0 });
        }

        return string.Join("\n",
            "csharp=" + Convert.ToHexStringLower(sha.GetHashAndReset()),
            "entry-type=" + (entryTypeName ?? string.Empty),
            EnvironmentOf(config, identities));
    }

    /// <summary>
    /// The build environment: the lines of <see cref="EmissionKeyOf"/> that depend on neither the
    /// sources nor the facts — the assembly name, the output path, and the runtime the references and
    /// the runtime config come from. One definition for Phase 7's key and the whole-build record
    /// (<see cref="UpToDateRecord.Environment"/>, #2468).
    /// </summary>
    internal static string EnvironmentOf(ProjectConfig config, FileContentIdentity? identities = null)
    {
        // The corlib is a runtime file, identified by its disk identity: the runtime= line's exact
        // version fixes its bytes (FileContentIdentity.IsRuntimeFile).
        identities ??= new FileContentIdentity();
        return string.Join("\n",
            "assembly-name=" + (config.AssemblyName ?? config.RootNamespace),
            "output-path=" + PathNormalizer.Normalize(Path.GetFullPath(config.OutputAssemblyPath)),
            "runtime=" + Environment.Version,
            "corlib=" + identities.Of(typeof(object).Assembly.Location),
            "sharpy-core=" + identities.Of(typeof(SharpyRT::Sharpy.Builtins).Assembly.Location));
    }

    /// <summary>
    /// A build's source set: every source path, normalized, ordinal-sorted, one per line (#2468).
    /// </summary>
    internal static string SourceSetOf(IEnumerable<string> sourceFiles)
        => string.Join("\n", sourceFiles.Select(PathNormalizer.Normalize).OrderBy(p => p, StringComparer.Ordinal));

    /// <summary>
    /// The identity of every file Phase 7 writes beside the assembly — the assembly, its pdb, its
    /// runtime config, its deps file and a test project's scaffold — present or absent, and by content
    /// (<see cref="FileContentIdentity.Compute"/>, never a build's memo: the build itself rewrites them). A
    /// skip leaves these files as they are, so it is only sound while they
    /// hold the bytes the recorded build wrote; another build's output copied over them with its write
    /// time preserved is not that.
    /// </summary>
    internal static string OutputIdentityOf(ProjectConfig config)
    {
        var assembly = Path.GetFullPath(config.OutputAssemblyPath);
        var scaffold = Path.Combine(Path.GetDirectoryName(assembly) ?? string.Empty,
            Path.GetFileNameWithoutExtension(assembly) + ".csproj");
        return string.Join("\n", new[]
        {
            assembly,
            Path.ChangeExtension(assembly, ".pdb"),
            Path.ChangeExtension(assembly, ".runtimeconfig.json"),
            Path.ChangeExtension(assembly, ".deps.json"),
            scaffold,
        }.Select(path => File.Exists(path) ? FileContentIdentity.Compute(path) : path + ":absent"));
    }

    /// <summary>
    /// The diagnostics to replay when the last successful build's assembly is still the one this build
    /// would emit: the emission key matches and every output file is the one that build wrote. Null
    /// when Phase 7 has to run.
    /// </summary>
    public IReadOnlyList<CachedDiagnostic>? UpToDateAssemblyDiagnostics(string emissionKey, ProjectConfig config)
    {
        var outputs = OutputIdentityOf(config);
        if (_emittedAssembly is not { } record
            || FileContentIdentity.IsUnreadable(emissionKey)
            || FileContentIdentity.IsUnreadable(outputs)
            || !string.Equals(record.EmissionKey, emissionKey, StringComparison.Ordinal)
            || !string.Equals(record.Outputs, outputs, StringComparison.Ordinal))
        {
            return null;
        }

        return record.Diagnostics ?? (IReadOnlyList<CachedDiagnostic>)Array.Empty<CachedDiagnostic>();
    }

    /// <summary>
    /// Records the assembly Phase 7 just wrote, after it wrote every output file. Persisted with the
    /// hash cache by <see cref="SaveCache"/>, which only a successful build reaches.
    /// </summary>
    public void RecordEmittedAssembly(string emissionKey, ProjectConfig config, List<CachedDiagnostic>? diagnostics)
    {
        _emittedAssembly = new EmittedAssemblyRecord(
            emissionKey, OutputIdentityOf(config), diagnostics is { Count: > 0 } ? diagnostics : null);
    }

    /// <summary>
    /// Records the build that is about to be saved as the whole-build record (#2468): its source set,
    /// its environment and everything it reported, policy-free. Called on every successful save, so the
    /// record is never older than the hashes and the file cache beside it.
    /// </summary>
    public void RecordLastBuild(ProjectConfig config, IEnumerable<Diagnostics.CompilerDiagnostic> reported)
    {
        var diagnostics = reported.Select(CachedDiagnostic.From).ToList();
        _lastBuild = new UpToDateRecord(SourceSetOf(config.SourceFiles), EnvironmentOf(config, _identities),
            diagnostics.Count > 0 ? diagnostics : null);
    }

    /// <summary>
    /// The last successful build's report, when every input of this build is that build's: the compiler
    /// version and the facts (checked by the constructor, which drops the record on a mismatch), the
    /// source set, every source's content and its cached C# (<see cref="HasValidFileCache"/> re-hashes
    /// the file against its entry), the environment, and the output files as that build wrote them.
    /// Null when the build has to run (#2468).
    /// </summary>
    public IReadOnlyList<CachedDiagnostic>? UpToDateBuildDiagnostics(ProjectConfig config)
    {
        if (_lastBuild is not { } record
            || _emittedAssembly is not { } emitted
            || !string.Equals(record.SourceSet, SourceSetOf(config.SourceFiles), StringComparison.Ordinal)
            || !IsProvenEqual(record.Environment, EnvironmentOf(config, _identities))
            || !IsProvenEqual(emitted.Outputs, OutputIdentityOf(config))
            || !config.SourceFiles.All(HasValidFileCache))
        {
            return null;
        }

        return record.Diagnostics ?? (IReadOnlyList<CachedDiagnostic>)Array.Empty<CachedDiagnostic>();
    }

    /// <summary>
    /// Equal, and readable: a key holding an identity whose content could not be read proves nothing,
    /// so it never compares as unchanged, even with itself.
    /// </summary>
    private static bool IsProvenEqual(string? recorded, string current)
        => !FileContentIdentity.IsUnreadable(current)
           && string.Equals(recorded, current, StringComparison.Ordinal);

    /// <summary>
    /// Computes the SHA-256 hash of a file's contents (<see cref="FileContentIdentity.Sha256Of"/>).
    /// </summary>
    public static string ComputeFileHash(string filePath) => FileContentIdentity.Sha256Of(filePath);

    /// <summary>
    /// Checks if a file has changed since the last build.
    /// </summary>
    /// <param name="filePath">The path to the file.</param>
    /// <returns>True if the file is stale (changed or new), false if unchanged.</returns>
    public bool IsStale(string filePath)
    {
        if (!File.Exists(filePath))
            return true;

        var normalizedPath = PathNormalizer.Normalize(filePath);
        var currentHash = ComputeFileHash(filePath);

        if (!_fileHashes.TryGetValue(normalizedPath, out var cachedHash))
        {
            // File not in cache (new file)
            return true;
        }

        return !string.Equals(cachedHash, currentHash, StringComparison.Ordinal);
    }

    /// <summary>
    /// Determines which files need to be recompiled based on content hashes
    /// and dependency relationships.
    /// </summary>
    /// <param name="allFiles">All source files in the project.</param>
    /// <param name="dependencyGraph">The dependency graph, if available.</param>
    /// <returns>A set of files that need recompilation.</returns>
    public HashSet<string> GetFilesToRecompile(IEnumerable<string> allFiles, DependencyGraph? dependencyGraph)
    {
        var filesToRecompile = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var changedFiles = new List<string>();
        var sourceSet = new HashSet<string>(allFiles.Select(PathNormalizer.Normalize), StringComparer.Ordinal);

        // First pass: find directly changed files
        foreach (var file in allFiles)
        {
            if (IsStale(file) || ImportsAFileOutside(file, sourceSet))
            {
                changedFiles.Add(file);
                filesToRecompile.Add(file);
            }
        }

        // Second pass: include transitively affected files
        if (dependencyGraph != null && changedFiles.Count > 0)
        {
            var affected = dependencyGraph.GetAffectedFiles(changedFiles);
            foreach (var affectedFile in affected)
            {
                filesToRecompile.Add(affectedFile);
            }
        }

        StaleFileCount = filesToRecompile.Count;
        UpToDateFileCount = allFiles.Count() - StaleFileCount;

        if (_logger.IsEnabled(CompilerLogLevel.Debug))
        {
            _logger.LogDebug($"Incremental: {StaleFileCount} stale, {UpToDateFileCount} up-to-date");
            foreach (var file in changedFiles)
            {
                _logger.LogDebug($"  Changed: {Path.GetFileName(file)}");
            }
        }

        return filesToRecompile;
    }

    /// <summary>
    /// True when a file's recorded import targets include one that is no longer a source of the
    /// project (dropped from the <c>.spyproj</c>'s items, or deleted). Its content is unchanged, but
    /// served from the cache its generated C# still names that module's namespace, which no unit
    /// emits now (SPY0908, CS0234), so its imports are resolved again — and refused (#2234).
    /// </summary>
    private bool ImportsAFileOutside(string file, HashSet<string> sourceSet)
    {
        EnsureFileCacheLoaded();
        return _fileCache != null
            && _fileCache.TryGetValue(PathNormalizer.Normalize(file), out var entry)
            && entry.Dependencies.Any(dependency => !sourceSet.Contains(PathNormalizer.Normalize(dependency)));
    }

    /// <summary>
    /// Updates the hash for a successfully compiled file.
    /// </summary>
    /// <param name="filePath">The path to the file.</param>
    public void UpdateHash(string filePath)
    {
        if (!File.Exists(filePath))
            return;

        var normalizedPath = PathNormalizer.Normalize(filePath);
        var hash = ComputeFileHash(filePath);
        _fileHashes[normalizedPath] = hash;
    }

    /// <summary>
    /// Saves the hash cache to disk.
    /// </summary>
    public void SaveCache()
    {
        try
        {
            var metadata = new CacheMetadata(
                GetCompilerVersion(), OrdinalOrdered(_fileHashes), _projectFacts, _emittedAssembly, _lastBuild);
            var json = JsonSerializer.Serialize(metadata, s_jsonOptions);

            var directory = Path.GetDirectoryName(_cacheFilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(_cacheFilePath, json);
        }
        catch (IOException ex)
        {
            _logger.LogWarning($"Failed to save incremental cache: {ex.Message}", 0, 0);
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogWarning($"Failed to save incremental cache: {ex.Message}", 0, 0);
        }
    }

    /// <summary>
    /// Clears the cache, forcing a full rebuild on the next compilation.
    /// </summary>
    public void Clear()
    {
        _fileHashes.Clear();
        _fileCache?.Clear();
        _emittedAssembly = null;
        _lastBuild = null;
        _pendingGeneratorOutputs?.Clear();

        DeleteFileIfExists(_cacheFilePath);
        DeleteFileIfExists(_symbolCachePath);
    }

    #region File Cache (Symbols and Generated Code)

    /// <summary>
    /// Saves the file cache entry for a successfully compiled file.
    /// </summary>
    /// <param name="filePath">The path to the source file.</param>
    /// <param name="symbols">The symbols declared in this file.</param>
    /// <param name="generatedCSharp">The generated C# code.</param>
    /// <param name="dependencies">The file paths this file depends on (imports).</param>
    /// <param name="modulePath">Optional module path for this file.</param>
    /// <param name="layout">
    /// The file's own recorded module layout (#2039), for the warm build that serves the file without
    /// an AST (the exe's entry type, #2094).
    /// </param>
    /// <param name="referencedClrTypeNames">
    /// The .NET type names the file's C# spells, for the compilation-wide SPY0615 check (#2039).
    /// </param>
    public void SaveFileCache(
        string filePath,
        List<Symbol> symbols,
        string generatedCSharp,
        List<string> dependencies,
        string? modulePath = null,
        List<CachedDiagnostic>? diagnostics = null,
        SemanticBinding? binding = null,
        ModuleLayout? layout = null,
        IEnumerable<string>? referencedClrTypeNames = null)
    {
        EnsureFileCacheLoaded();

        var normalizedPath = PathNormalizer.Normalize(filePath);
        var contentHash = File.Exists(filePath) ? ComputeFileHash(filePath) : string.Empty;

        var cachedSymbols = symbols
            .Select(s => SymbolSerializer.Serialize(s, filePath, binding))
            .ToList();

        // Preserve any generator outputs cached earlier in this build (or carried
        // over from the previous build's entry) so they survive the SaveFileCache
        // overwrite.
        Dictionary<string, GeneratedCacheEntry>? generatorOutputs = null;
        if (_pendingGeneratorOutputs is not null
            && _pendingGeneratorOutputs.TryGetValue(normalizedPath, out var pending))
        {
            generatorOutputs = pending;
            _pendingGeneratorOutputs.Remove(normalizedPath);
        }
        if (_fileCache!.TryGetValue(normalizedPath, out var previous)
            && previous.GeneratorOutputs is { Count: > 0 } previousOutputs)
        {
            if (generatorOutputs is null)
            {
                generatorOutputs = new Dictionary<string, GeneratedCacheEntry>(previousOutputs, StringComparer.Ordinal);
            }
            else
            {
                foreach (var kvp in previousOutputs)
                {
                    generatorOutputs.TryAdd(kvp.Key, kvp.Value);
                }
            }
        }

        var entry = new FileCacheEntry
        {
            ContentHash = contentHash,
            Symbols = cachedSymbols,
            GeneratedCSharp = generatedCSharp,
            // A set, ordinal-ordered (the cell on #2114, issuecomment-7046628875): the graph's direct
            // dependencies are an ImmutableHashSet, whose order follows the per-process randomized
            // string hash, and every reader (the outside-import check, the cached dependency graph)
            // treats the list as a set.
            Dependencies = dependencies.Select(PathNormalizer.Normalize)
                .OrderBy(p => p, StringComparer.Ordinal).ToList(),
            ModulePath = modulePath,
            GeneratorOutputs = generatorOutputs is null ? null : OrdinalOrdered(generatorOutputs),
            Diagnostics = diagnostics,
            LayoutNamespaceSegments = layout?.NamespaceSegments.ToList(),
            LayoutMembersClassName = layout?.MembersClassName,
            HasSweep = binding?.GetModuleHasSweep(filePath),
            ReferencedClrTypeNames = referencedClrTypeNames?.ToList()
        };

        _fileCache[normalizedPath] = entry;
    }

    /// <summary>
    /// Gets the cached file entry for a source file.
    /// </summary>
    /// <param name="filePath">The path to the source file.</param>
    /// <returns>The cached entry, or null if not found or stale.</returns>
    public FileCacheEntry? GetFileCache(string filePath)
    {
        EnsureFileCacheLoaded();

        var normalizedPath = PathNormalizer.Normalize(filePath);
        if (!_fileCache!.TryGetValue(normalizedPath, out var entry))
        {
            return null;
        }

        // Verify the entry is still valid by checking the content hash
        if (!File.Exists(filePath))
        {
            return null;
        }

        var currentHash = ComputeFileHash(filePath);
        if (!string.Equals(entry.ContentHash, currentHash, StringComparison.Ordinal))
        {
            // File has changed since cache was created
            return null;
        }

        return entry;
    }

    /// <summary>
    /// Checks if a file has valid cached data available.
    /// </summary>
    /// <param name="filePath">The path to the source file.</param>
    /// <returns>True if valid cache exists, false otherwise.</returns>
    public bool HasValidFileCache(string filePath)
    {
        return GetFileCache(filePath) != null;
    }

    /// <summary>
    /// Loads all caches from disk (hash cache and symbol cache).
    /// </summary>
    public void LoadAllCaches()
    {
        _fileHashes = LoadHashCache();
        _fileCache = LoadSymbolCache();
    }

    /// <summary>
    /// Builds a dependency graph from cached file dependencies.
    /// This allows determining transitive affected files before parsing.
    /// </summary>
    /// <param name="allFiles">All source files in the project.</param>
    /// <returns>A dependency graph built from cached dependencies, or null if no cache exists.</returns>
    public DependencyGraph? BuildCachedDependencyGraph(IEnumerable<string> allFiles)
    {
        EnsureFileCacheLoaded();

        if (_fileCache == null || _fileCache.Count == 0)
        {
            return null;
        }

        var builder = new DependencyGraphBuilder();

        // Add all files first
        foreach (var file in allFiles)
        {
            builder.AddFile(file);
        }

        // Add cached dependency edges
        foreach (var file in allFiles)
        {
            var normalizedPath = PathNormalizer.Normalize(file);
            if (_fileCache.TryGetValue(normalizedPath, out var entry))
            {
                foreach (var dep in entry.Dependencies)
                {
                    // Only add dependencies to files that exist in the project
                    builder.AddDependency(file, dep);
                }
            }
        }

        return builder.Build();
    }

    /// <summary>
    /// Saves all caches to disk (hash cache and symbol cache).
    /// </summary>
    public void SaveAllCaches()
    {
        SaveCache(); // Hash cache

        if (_fileCache != null && _fileCache.Count > 0)
        {
            SaveSymbolCache();
        }
    }

    /// <summary>
    /// Checks whether a cached source-generator output is still valid for a given
    /// target. The output is valid when:
    /// <list type="bullet">
    ///   <item>A <see cref="GeneratedCacheEntry"/> exists for the target file
    ///       under the given <paramref name="generatorIdentity"/>.</item>
    ///   <item>The cached generator source hash matches the current generator
    ///       file hash.</item>
    ///   <item>The cached arguments hash matches.</item>
    /// </list>
    /// When all conditions hold, the cached <c>GeneratedSource</c> is returned
    /// via <paramref name="generatedSource"/> and the caller can reuse it
    /// instead of re-running the generator.
    /// </summary>
    /// <param name="targetFilePath">The path of the file containing the decorated declaration.</param>
    /// <param name="generatorIdentity">A stable key identifying the generator binding for the target (e.g., "GenerateEquals@MyClass").</param>
    /// <param name="generatorFilePath">The path of the file declaring the generator class.</param>
    /// <param name="argumentsHash">SHA-256 of the decorator arguments, or <c>null</c> if the decorator takes no args.</param>
    /// <param name="generatedSource">Receives the cached generated Sharpy source if the cache hit succeeds.</param>
    /// <returns>True if the cache is valid and <paramref name="generatedSource"/> was populated; false otherwise.</returns>
    public bool IsGeneratorCacheValid(
        string targetFilePath,
        string generatorIdentity,
        string generatorFilePath,
        string? argumentsHash,
        out string? generatedSource)
    {
        generatedSource = null;

        EnsureFileCacheLoaded();

        var normalizedTarget = PathNormalizer.Normalize(targetFilePath);
        if (!_fileCache!.TryGetValue(normalizedTarget, out var entry) || entry.GeneratorOutputs is null)
        {
            return false;
        }

        if (!entry.GeneratorOutputs.TryGetValue(generatorIdentity, out var cached))
        {
            return false;
        }

        if (!File.Exists(generatorFilePath))
        {
            return false;
        }

        var currentGeneratorHash = ComputeFileHash(generatorFilePath);
        if (!string.Equals(cached.GeneratorHash, currentGeneratorHash, StringComparison.Ordinal))
        {
            return false;
        }

        if (!string.Equals(cached.ArgumentsHash, argumentsHash, StringComparison.Ordinal))
        {
            return false;
        }

        generatedSource = cached.GeneratedSource;
        return true;
    }

    /// <summary>
    /// Stores the result of a source-generator invocation so a subsequent build
    /// with unchanged inputs can skip re-executing the generator. The output is
    /// keyed by <paramref name="generatorIdentity"/> under the target file's
    /// cache entry. If no <see cref="FileCacheEntry"/> exists yet for the
    /// target, the call is a no-op — the entry will be created by the normal
    /// <see cref="SaveFileCache"/> path, which preserves any generator outputs
    /// recorded here.
    /// </summary>
    public void CacheGeneratorOutput(
        string targetFilePath,
        string generatorIdentity,
        string generatorHash,
        string targetHash,
        string? argumentsHash,
        string generatedSource)
    {
        EnsureFileCacheLoaded();

        var normalizedTarget = PathNormalizer.Normalize(targetFilePath);
        var generated = new GeneratedCacheEntry
        {
            GeneratorHash = generatorHash,
            TargetHash = targetHash,
            ArgumentsHash = argumentsHash,
            GeneratedSource = generatedSource
        };

        if (_fileCache!.TryGetValue(normalizedTarget, out var existing))
        {
            var outputs = existing.GeneratorOutputs is null
                ? new Dictionary<string, GeneratedCacheEntry>(StringComparer.Ordinal)
                : new Dictionary<string, GeneratedCacheEntry>(existing.GeneratorOutputs, StringComparer.Ordinal);
            outputs[generatorIdentity] = generated;

            _fileCache[normalizedTarget] = existing with { GeneratorOutputs = OrdinalOrdered(outputs) };
        }
        else
        {
            // Stash the output in a pending dictionary so a subsequent SaveFileCache call
            // for this target picks it up. We can't construct a full FileCacheEntry yet
            // because Symbols/GeneratedCSharp/Dependencies aren't known at this point.
            _pendingGeneratorOutputs ??= new Dictionary<string, Dictionary<string, GeneratedCacheEntry>>(StringComparer.OrdinalIgnoreCase);
            if (!_pendingGeneratorOutputs.TryGetValue(normalizedTarget, out var pending))
            {
                pending = new Dictionary<string, GeneratedCacheEntry>(StringComparer.Ordinal);
                _pendingGeneratorOutputs[normalizedTarget] = pending;
            }
            pending[generatorIdentity] = generated;
        }
    }

    /// <summary>
    /// Restores symbols from the file cache into the symbol registry.
    /// </summary>
    /// <param name="filePath">The path to the source file.</param>
    /// <param name="symbolRegistry">The registry to populate with restored symbols.</param>
    /// <param name="visibility">
    /// The restoring compilation's CLR visibility — a CLR identity stored as text resolves against it,
    /// never against the process (#2250). The framework set alone when null.
    /// </param>
    /// <returns>True if symbols were restored, false if no valid cache.</returns>
    public bool RestoreSymbols(string filePath, Dictionary<string, Symbol> symbolRegistry, SemanticBinding? binding = null,
        Discovery.AssemblyVisibility? visibility = null)
    {
        var entry = GetFileCache(filePath);
        if (entry == null)
        {
            return false;
        }

        foreach (var cachedSymbol in entry.Symbols)
        {
            var symbol = SymbolSerializer.Deserialize(cachedSymbol, symbolRegistry, binding: binding, visibility: visibility);
            symbolRegistry[cachedSymbol.Id] = symbol;
        }

        // Resolve cross-references
        SymbolSerializer.ResolveReferences(entry.Symbols, symbolRegistry);

        if (_logger.IsEnabled(CompilerLogLevel.Debug))
        {
            _logger.LogDebug($"Restored {entry.Symbols.Count} symbols from cache for {Path.GetFileName(filePath)}");
        }

        return true;
    }

    #endregion

    #region Private Methods

    private void EnsureFileCacheLoaded()
    {
        _fileCache ??= LoadSymbolCache();
    }

    private Dictionary<string, string> LoadHashCache()
    {
        _emittedAssembly = null;
        _lastBuild = null;
        if (!File.Exists(_cacheFilePath))
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        try
        {
            var json = File.ReadAllText(_cacheFilePath);

            // Try to deserialize as new CacheMetadata format (with compiler version)
            var metadata = JsonSerializer.Deserialize<CacheMetadata>(json, s_jsonOptions);
            if (metadata != null)
            {
                var currentVersion = GetCompilerVersion();
                if (metadata.CompilerVersion != currentVersion)
                {
                    _logger.LogInfo($"Compiler version changed ({metadata.CompilerVersion} -> {currentVersion}); invalidating cache");
                    return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                }

                if (!IsProvenEqual(metadata.ProjectFacts, _projectFacts))
                {
                    _logger.LogInfo("Project facts changed ("
                        + string.Join(", ", ChangedFactKeys(metadata.ProjectFacts, _projectFacts))
                        + "); invalidating cache");
                    return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                }

                _emittedAssembly = metadata.EmittedAssembly;
                _lastBuild = metadata.LastBuild;

                // Convert to case-insensitive dictionary
                var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var kvp in metadata.FileHashes)
                {
                    result[kvp.Key] = kvp.Value;
                }
                return result;
            }

            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
        catch (JsonException)
        {
            // Try to load as legacy format (plain dictionary without version)
            try
            {
                var json = File.ReadAllText(_cacheFilePath);
                var legacyCache = JsonSerializer.Deserialize<Dictionary<string, string>>(json, s_jsonOptions);
                if (legacyCache != null)
                {
                    _logger.LogInfo("Legacy cache format detected; invalidating to upgrade");
                    return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                }
            }
            catch (JsonException)
            {
                // Ignore nested deserialization exception
            }
            catch (IOException)
            {
                // Ignore nested I/O exception
            }
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
        catch (IOException ex)
        {
            _logger.LogWarning($"Failed to load incremental cache, starting fresh: {ex.Message}", 0, 0);
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogWarning($"Failed to load incremental cache, starting fresh: {ex.Message}", 0, 0);
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private Dictionary<string, FileCacheEntry> LoadSymbolCache()
    {
        if (!File.Exists(_symbolCachePath))
        {
            return new Dictionary<string, FileCacheEntry>(StringComparer.OrdinalIgnoreCase);
        }

        try
        {
            var json = File.ReadAllText(_symbolCachePath);

            // Try to deserialize as new versioned envelope format
            var envelope = JsonSerializer.Deserialize<SymbolCacheEnvelope>(json, s_jsonOptions);
            if (envelope != null)
            {
                if (envelope.SchemaVersion != CurrentSchemaVersion)
                {
                    _logger.LogInfo($"Symbol cache schema version {envelope.SchemaVersion} != {CurrentSchemaVersion}; rebuilding");
                    return new Dictionary<string, FileCacheEntry>(StringComparer.OrdinalIgnoreCase);
                }

                // Convert to case-insensitive dictionary
                var result = new Dictionary<string, FileCacheEntry>(StringComparer.OrdinalIgnoreCase);
                foreach (var kvp in envelope.Files)
                {
                    result[kvp.Key] = kvp.Value;
                }
                return result;
            }

            return new Dictionary<string, FileCacheEntry>(StringComparer.OrdinalIgnoreCase);
        }
        catch (JsonException)
        {
            // Try to load as legacy format (plain dictionary without version)
            try
            {
                var legacyJson = File.ReadAllText(_symbolCachePath);
                var legacyCache = JsonSerializer.Deserialize<Dictionary<string, FileCacheEntry>>(legacyJson, s_jsonOptions);
                if (legacyCache != null)
                {
                    _logger.LogInfo("Legacy symbol cache format detected; rebuilding");
                    return new Dictionary<string, FileCacheEntry>(StringComparer.OrdinalIgnoreCase);
                }
            }
            catch (JsonException)
            {
                // Ignore nested deserialization exception
            }
            catch (IOException)
            {
                // Ignore nested I/O exception
            }
            return new Dictionary<string, FileCacheEntry>(StringComparer.OrdinalIgnoreCase);
        }
        catch (IOException ex)
        {
            _logger.LogWarning($"Failed to load symbol cache, starting fresh: {ex.Message}", 0, 0);
            return new Dictionary<string, FileCacheEntry>(StringComparer.OrdinalIgnoreCase);
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogWarning($"Failed to load symbol cache, starting fresh: {ex.Message}", 0, 0);
            return new Dictionary<string, FileCacheEntry>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private void SaveSymbolCache()
    {
        if (_fileCache == null)
        {
            return;
        }

        try
        {
            var envelope = new SymbolCacheEnvelope(CurrentSchemaVersion, OrdinalOrdered(_fileCache));
            var json = JsonSerializer.Serialize(envelope, s_jsonOptions);

            var directory = Path.GetDirectoryName(_symbolCachePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(_symbolCachePath, json);

            if (_logger.IsEnabled(CompilerLogLevel.Debug))
            {
                _logger.LogDebug($"Saved symbol cache v{CurrentSchemaVersion} with {_fileCache.Count} entries");
            }
        }
        catch (IOException ex)
        {
            _logger.LogWarning($"Failed to save symbol cache: {ex.Message}", 0, 0);
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogWarning($"Failed to save symbol cache: {ex.Message}", 0, 0);
        }
    }

    private static void DeleteFileIfExists(string path)
    {
        if (File.Exists(path))
        {
            try
            {
                File.Delete(path);
            }
            catch
            {
                // Ignore deletion failures
            }
        }
    }

    /// <summary>
    /// Gets the current compiler version string for cache invalidation.
    /// Delegates to the shared memoized <see cref="Shared.CompilerIdentity"/> so that
    /// both this cache and the overload index cache read the assembly exactly once (#1313).
    /// </summary>
    internal static string GetCompilerVersion() => Shared.CompilerIdentity.Version;

    /// <summary>
    /// A copy of a keyed map the cache writes, filled in ordinal key order, so the same cache state
    /// is written as the same bytes (the cell on #2114, issuecomment-7046628875). System.Text.Json
    /// writes a dictionary in its enumeration order, which for a dictionary nothing was removed from
    /// is its insertion order; the maps the cache holds are filled in whatever order this build or an earlier one reached their keys (a
    /// warm build appends a new file after the files the last build wrote). Every reader looks a key
    /// up, so the order carries no meaning and the copy keeps the map's comparer.
    /// </summary>
    internal static Dictionary<string, T> OrdinalOrdered<T>(Dictionary<string, T> map)
    {
        var ordered = new Dictionary<string, T>(map.Count, map.Comparer);
        foreach (var key in map.Keys.OrderBy(k => k, StringComparer.Ordinal))
            ordered.Add(key, map[key]);
        return ordered;
    }

    #endregion
}
