using System.Collections.Concurrent;
using System.Collections.Immutable;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic;

/// <summary>
/// Loads, parses, and caches .spy modules. Extracts exported symbols from parsed AST.
/// Separated from ImportResolver to isolate module loading/caching/symbol-extraction concerns.
/// </summary>
internal class ModuleLoader
{
    private readonly ICompilerLogger _logger;
    private readonly DiagnosticBag _diagnostics = new();
    private readonly ConcurrentDictionary<string, bool> _loadedModules = new();
    private readonly Stack<ImportChainEntry> _importChain = new();
    private readonly object _importChainLock = new();
    private readonly ConcurrentDictionary<string, ModuleInfo> _moduleCache = new();
    private CancellationToken _cancellationToken;

    /// <summary>
    /// All loaded .spy modules (excludes .NET modules).
    /// Key is the full file path, value is the ModuleInfo.
    /// </summary>
    public IReadOnlyDictionary<string, ModuleInfo> LoadedSpyModules =>
        _moduleCache
            .Where(kvp => !kvp.Value.IsNetModule && kvp.Value.Module != null)
            .ToDictionary(kvp => kvp.Key, kvp => kvp.Value);

    public DiagnosticBag Diagnostics => _diagnostics;

    /// <summary>
    /// The current module path (set externally by ImportResolver).
    /// </summary>
    public string? CurrentModulePath { get; set; }

    public ModuleLoader(ICompilerLogger? logger = null)
    {
        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>
    /// Load and parse a module. Returns cached result if already loaded.
    /// </summary>
    /// <param name="modulePath">Full path to the .spy file.</param>
    /// <param name="lineStart">Source line of the import statement (for diagnostics).</param>
    /// <param name="columnStart">Source column of the import statement (for diagnostics).</param>
    /// <param name="resolveModuleImports">Callback to resolve imports within the loaded module.
    /// Parameters: (Module, ModuleInfo, searchPath). The ModuleInfo is provided so callers
    /// can add re-exported symbols before the module is cached.</param>
    public ModuleInfo? LoadModule(string modulePath, int? lineStart, int? columnStart,
        Action<Module, ModuleInfo, string?>? resolveModuleImports = null,
        CancellationToken cancellationToken = default)
    {
        _cancellationToken = cancellationToken;
        // Check cache first
        if (_moduleCache.TryGetValue(modulePath, out var cached))
        {
            _logger.LogDebug($"[ModuleLoader] LoadModule: {Path.GetFileName(modulePath)} (from cache)");
            return cached;
        }

        // Check for circular imports — defer rejection by creating a stub
        if (IsModuleInChain(modulePath))
        {
            _logger.LogDebug($"[ModuleLoader] Circular import detected, creating stub: {Path.GetFileName(modulePath)}");
            try
            {
                var stub = CreateStubModuleInfo(modulePath);
                _moduleCache[modulePath] = stub;
                _deferredCycleModules.TryAdd(modulePath, true);
                return stub;
            }
            catch (Exception ex)
            {
                _logger.LogDebug($"[ModuleLoader] Failed to create stub: {ex.Message}");
                var chainMessage = FormatCircularImportChain(modulePath);
                AddError(chainMessage, lineStart, columnStart, code: DiagnosticCodes.Semantic.CircularImportStubError);
                return null;
            }
        }

        // Check if already loaded
        if (_loadedModules.ContainsKey(modulePath))
        {
            _logger.LogDebug($"[ModuleLoader] LoadModule: {Path.GetFileName(modulePath)} (already loaded)");
            _moduleCache.TryGetValue(modulePath, out var loaded);
            return loaded;
        }

        _logger.LogInfo($"Loading module: {modulePath}");
        _logger.LogDebug($"[ModuleLoader] LoadModule: {Path.GetFileName(modulePath)} (parsing)");

        // Compute the canonical module name for this file (used for DefiningModule tracking)
        var canonicalModuleName = ComputeCanonicalModuleName(modulePath);
        _logger.LogDebug($"[ModuleLoader]   Canonical module name: {canonicalModuleName}");

        // Push to import chain before loading
        lock (_importChainLock)
        {
            _importChain.Push(new ImportChainEntry(
                modulePath,
                lineStart,
                columnStart,
                CurrentModulePath
            ));
        }

        try
        {
            // Read the source file
            if (!File.Exists(modulePath))
            {
                AddError($"Module file not found: {modulePath}", lineStart, columnStart, code: DiagnosticCodes.Semantic.ModuleNotFound);
                return null;
            }

            var source = File.ReadAllText(modulePath);

            _cancellationToken.ThrowIfCancellationRequested();

            // Parse the module
            var sourceText = new Text.SourceText(source, modulePath);
            var lexer = new Lexer.Lexer(sourceText, _logger, cancellationToken: _cancellationToken);
            var tokens = lexer.TokenizeAll();
            var parser = new Parser.Parser(tokens, _logger, cancellationToken: _cancellationToken);
            var module = parser.ParseModule();

            // Create module info
            var moduleInfo = new ModuleInfo
            {
                Path = modulePath,
                Module = module,
                ExportedSymbols = new ModuleExports(),
                CanonicalModuleName = canonicalModuleName
            };

            // Extract exported symbols (all top-level declarations). The module's own import
            // qualifiers are in scope for the duration, so an annotation this module wrote as
            // `inner.Box[int]` converts to the same type `Box[int]` does (#1448). Saved and restored
            // because the import-resolution callback below re-enters LoadModule for other modules.
            var previousQualifiers = _moduleImportQualifiers;
            _moduleImportQualifiers = CollectImportQualifiers(module);
            try
            {
                foreach (var statement in module.Body)
                {
                    ExtractExportedSymbol(statement, moduleInfo);
                }
            }
            finally
            {
                _moduleImportQualifiers = previousQualifiers;
            }

            // Recursively resolve imports within this module to detect transitive cycles
            resolveModuleImports?.Invoke(module, moduleInfo, Path.GetDirectoryName(modulePath));

            _moduleCache[modulePath] = moduleInfo;
            _loadedModules.TryAdd(modulePath, true);

            // Log final exported symbols
            _logger.LogDebug($"[ModuleLoader] Module {Path.GetFileName(modulePath)} loaded with {moduleInfo.ExportedSymbols.Count} exports:");
            foreach (var (name, symbol) in moduleInfo.ExportedSymbols)
            {
                if (symbol is TypeSymbol typeSymbol)
                {
                    _logger.LogDebug($"[ModuleLoader]   - {name} ({symbol.Kind}:{typeSymbol.TypeKind}), DefiningModule: {typeSymbol.DefiningModule ?? "null"}, IsReExport: {typeSymbol.IsReExport}");
                }
                else
                {
                    _logger.LogDebug($"[ModuleLoader]   - {name} ({symbol.Kind})");
                }
            }

            return moduleInfo;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            AddError($"Error loading module '{modulePath}': {ex.Message}", lineStart, columnStart, code: DiagnosticCodes.Semantic.ModuleLoadError);
            return null;
        }
        finally
        {
            lock (_importChainLock)
            {
                _importChain.Pop();
            }
        }
    }

    /// <summary>
    /// Get a cached module by path. Returns null if not cached.
    /// </summary>
    public ModuleInfo? GetCachedModule(string modulePath)
    {
        _moduleCache.TryGetValue(modulePath, out var moduleInfo);
        return moduleInfo;
    }

    /// <summary>
    /// Cache a module (used by ImportResolver for .NET modules).
    /// </summary>
    public void CacheModule(string key, ModuleInfo moduleInfo)
    {
        _moduleCache[key] = moduleInfo;
        _loadedModules.TryAdd(key, true);
    }

    /// <summary>
    /// Search all loaded modules in the cache for a TypeSymbol with the given name.
    /// Used to discover transitive base types that were parsed but not explicitly imported.
    /// </summary>
    public TypeSymbol? FindTypeInLoadedModules(string typeName)
    {
        foreach (var (_, moduleInfo) in _moduleCache)
        {
            if (moduleInfo.ExportedSymbols.TryGetValue(typeName, out var symbol) && symbol is TypeSymbol typeSymbol)
            {
                return typeSymbol;
            }
        }
        return null;
    }

    /// <summary>
    /// Extract exported symbols from a statement.
    /// All top-level symbols are added to ExportedSymbols, but visibility is enforced during import.
    /// </summary>
    /// <summary>
    /// The const-reference hook for <see cref="ConstEligibility.IsExportedConstCompileTime"/>: a
    /// name in an exported const's initializer resolves iff it names another export of the SAME
    /// module that is itself a compile-time constant. Extraction is in declaration order, so a
    /// FORWARD reference answers false here — conservative, and the only consequence is a refusal
    /// by name at the importing site rather than an acceptance.
    /// </summary>
    private static bool IsExportedCompileTimeConst(ModuleInfo moduleInfo, Identifier id)
        => moduleInfo.ExportedSymbols.TryGetValue(id.Name, out var symbol)
            && symbol is VariableSymbol { IsConstant: true } constSymbol
            && constSymbol.IsNameBacktickEscaped == id.IsNameBacktickEscaped
            && (constSymbol.IsCompileTimeConstant || constSymbol.ConstantValue != null);

    /// <summary>
    /// The folded values of the consts this module has exported so far (declaration order, like
    /// <see cref="IsExportedCompileTimeConst"/>), for the <c>/</c> divisor rule (#2517).
    /// </summary>
    private static TrueDivisionRules.ConstantLookup ExportedConstantLookup(ModuleInfo moduleInfo)
    {
        VariableSymbol? Const(Identifier id)
            => moduleInfo.ExportedSymbols.TryGetValue(id.Name, out var symbol)
                && symbol is VariableSymbol { IsConstant: true } constSymbol
                && constSymbol.IsNameBacktickEscaped == id.IsNameBacktickEscaped
                    ? constSymbol
                    : null;
        return new TrueDivisionRules.ConstantLookup(Const);
    }

    internal void ExtractExportedSymbol(Statement statement, ModuleInfo moduleInfo)
    {
        switch (statement)
        {
            case FunctionDef functionDef:
                var accessLevel = GetAccessLevel(functionDef.Name, functionDef.IsNameBacktickEscaped);
                // Names of this function's own type parameters (T, U in identity[T]/pair[T, U]) so
                // annotations naming them convert to TypeParameterType, enabling cross-module
                // generic inference to unify them like a bare same-file call (#1142).
                ISet<string>? funcTypeParamNames = functionDef.TypeParameters.Length > 0
                    ? new HashSet<string>(functionDef.TypeParameters.Select(tp => tp.Name), StringComparer.Ordinal)
                    : null;
                var parameters = functionDef.Parameters.Select(p => new ParameterSymbol
                {
                    Name = p.Name,
                    IsNameBacktickEscaped = SxdPlant.Off("ExtractExportedSymbol:ParameterSymbol.IsNameBacktickEscaped") ? default! : (p.IsNameBacktickEscaped),
                    Type = SxdPlant.Off("ExtractExportedSymbol:ParameterSymbol.Type") ? SemanticType.Unknown : (ConvertTypeAnnotationToSemanticType(p.Type, funcTypeParamNames)),
                    HasDefault = SxdPlant.Off("ExtractExportedSymbol:ParameterSymbol.HasDefault") ? default! : (p.DefaultValue != null),
                    DefaultValue = SxdPlant.Off("ExtractExportedSymbol:ParameterSymbol.DefaultValue") ? default! : (p.DefaultValue),
                    IsVariadic = SxdPlant.Off("ExtractExportedSymbol:ParameterSymbol.IsVariadic") ? default! : (p.IsVariadic),
                    IsPositionalOnly = SxdPlant.Off("ExtractExportedSymbol:ParameterSymbol.IsPositionalOnly") ? default! : (p.Kind == Parser.Ast.ParameterKind.PositionalOnly),
                    IsKeywordOnly = SxdPlant.Off("ExtractExportedSymbol:ParameterSymbol.IsKeywordOnly") ? default! : (p.Kind == Parser.Ast.ParameterKind.KeywordOnly),
                    Modifier = SxdPlant.Off("ExtractExportedSymbol:ParameterSymbol.Modifier") ? default! : (p.Modifier)
                }).ToList();

                var funcSymbol = new FunctionSymbol
                {
                    Name = functionDef.Name,
                    Kind = SymbolKind.Function,
                    IsNameBacktickEscaped = SxdPlant.Off("ExtractExportedSymbol:FunctionSymbol.IsNameBacktickEscaped") ? default! : (functionDef.IsNameBacktickEscaped),
                    Parameters = SxdPlant.Off("ExtractExportedSymbol:FunctionSymbol.Parameters") ? new() : (parameters),
                    ReturnType = SxdPlant.Off("ExtractExportedSymbol:FunctionSymbol.ReturnType") ? SemanticType.Unknown : (functionDef.ReturnType != null
                        ? ConvertTypeAnnotationToSemanticType(functionDef.ReturnType, funcTypeParamNames)
                        : SemanticType.Void),
                    // Module-level generic functions must export their type parameters, exactly as
                    // ExtractMethodSymbol and the class/struct/interface extractions do. Without
                    // this a cross-module generic export reports IsGeneric == false, defeating
                    // explicit-type-args resolution and inference (#1142). Note this is the SYMBOL's
                    // TypeParameters list, which is a different thing from the type-parameter NAMES
                    // threaded into ConvertTypeAnnotationToSemanticType just above — a symbol can
                    // carry the first and still convert `key: K` to a UserDefinedType without the
                    // second, which is precisely what #1208 was.
                    TypeParameters = SxdPlant.Off("ExtractExportedSymbol:FunctionSymbol.TypeParameters") ? new() : (functionDef.TypeParameters.ToList()),
                    AccessLevel = SxdPlant.Off("ExtractExportedSymbol:FunctionSymbol.AccessLevel") ? default! : (accessLevel),
                    DeclaringFilePath = SxdPlant.Off("ExtractExportedSymbol:FunctionSymbol.DeclaringFilePath") ? default! : (CurrentModulePath),
                    DeclarationSpan = SxdPlant.Off("ExtractExportedSymbol:FunctionSymbol.DeclarationSpan") ? default! : (functionDef.Span),
                    DeclarationLine = SxdPlant.Off("ExtractExportedSymbol:FunctionSymbol.DeclarationLine") ? (int?)null : (functionDef.LineStart),
                    DeclarationColumn = SxdPlant.Off("ExtractExportedSymbol:FunctionSymbol.DeclarationColumn") ? (int?)null : (functionDef.ColumnStart),
                    NameDeclarationLine = SxdPlant.Off("ExtractExportedSymbol:FunctionSymbol.NameDeclarationLine") ? (int?)null : (functionDef.NameLineStart),
                    NameDeclarationColumn = SxdPlant.Off("ExtractExportedSymbol:FunctionSymbol.NameDeclarationColumn") ? (int?)null : (functionDef.NameColumnStart),
                    NameDeclarationColumnEnd = SxdPlant.Off("ExtractExportedSymbol:FunctionSymbol.NameDeclarationColumnEnd") ? (int?)null : (functionDef.NameColumnEnd),
                    // #1365 — the facts NameResolver stamps on the same declaration. An imported
                    // symbol that lacks them is not the same symbol: overload dedup compares
                    // SignatureKey, hover reads Documentation, SPY0466 reads DeprecationMessage and
                    // SPY0480 reads IsMustUse. SignatureKey CALLS NameResolver's formula rather
                    // than restating it, so the two can never disagree about one signature.
                    SignatureKey = SxdPlant.Off("ExtractExportedSymbol:FunctionSymbol.SignatureKey") ? default! : (NameResolver.GetMethodSignatureKey(functionDef)),
                    Documentation = SxdPlant.Off("ExtractExportedSymbol:FunctionSymbol.Documentation") ? default! : (functionDef.DocString),
                    DeprecationMessage = SxdPlant.Off("ExtractExportedSymbol:FunctionSymbol.DeprecationMessage") ? default! : (NameResolver.GetDeprecationMessage(functionDef.Decorators)),
                    IsMustUse = SxdPlant.Off("ExtractExportedSymbol:FunctionSymbol.IsMustUse") ? default! : (NameResolver.HasMustUse(functionDef.Decorators))
                };
                moduleInfo.ExportedSymbols.Add(functionDef.Name, funcSymbol);

                if (!moduleInfo.FunctionOverloads.TryGetValue(functionDef.Name, out var overloadList))
                {
                    overloadList = new List<FunctionSymbol>();
                    moduleInfo.FunctionOverloads[functionDef.Name] = overloadList;
                }
                overloadList.Add(funcSymbol);
                break;

            case ClassDef classDef:
                var classSymbol = ExtractFullClassSymbol(classDef, moduleInfo.CanonicalModuleName ?? moduleInfo.Path);
                moduleInfo.ExportedSymbols.Add(classDef.Name, classSymbol);
                break;

            case StructDef structDef:
                var structSymbol = ExtractFullStructSymbol(structDef, moduleInfo.CanonicalModuleName ?? moduleInfo.Path);
                moduleInfo.ExportedSymbols.Add(structDef.Name, structSymbol);
                break;

            case InterfaceDef interfaceDef:
                var interfaceSymbol = ExtractFullInterfaceSymbol(interfaceDef, moduleInfo.CanonicalModuleName ?? moduleInfo.Path);
                moduleInfo.ExportedSymbols.Add(interfaceDef.Name, interfaceSymbol);
                break;

            case EnumDef enumDef:
                var enumSymbol = ExtractFullEnumSymbol(enumDef, moduleInfo.CanonicalModuleName ?? moduleInfo.Path);
                moduleInfo.ExportedSymbols.Add(enumDef.Name, enumSymbol);
                break;

            case UnionDef unionDef:
                // Joins the same construction ExtractNestedTypes already uses for a union nested
                // in a type body (#1729, R-I) — a module-level union was the one export kind that
                // fell to `default:` below, so `import lib` + `lib.U` reported SPY0203 "no member"
                // and `from lib import U` reported SPY0301, even though the checker's export-type
                // switch already knows how to type a TypeSymbol (#1674, #1906).
                var unionSymbol = ExtractFullUnionSymbol(unionDef, moduleInfo.CanonicalModuleName ?? moduleInfo.Path);
                moduleInfo.ExportedSymbols.Add(unionDef.Name, unionSymbol);
                break;

            case DelegateDef delegateDef:
                // Same join, same construction as the nested case (#1729, R-I); same defect as
                // UnionDef above (#1674, #1906).
                var delegateSymbol = ExtractFullDelegateSymbol(delegateDef, moduleInfo.CanonicalModuleName ?? moduleInfo.Path);
                moduleInfo.ExportedSymbols.Add(delegateDef.Name, delegateSymbol);
                break;

            case VariableDeclaration varDecl:
                var varAccessLevel = GetAccessLevel(varDecl.Name, varDecl.IsNameBacktickEscaped);
                var varType = ConvertTypeAnnotationToSemanticType(varDecl.Type);
                var varConstValue = varDecl.IsConst
                    ? IntegerConstantEvaluator.TryFoldConstDeclaration(varType, varDecl.InitialValue)
                    : null;
                // The exported const's compile-time fact travels with the symbol (#1791, plan E
                // Phase 1 Task 5): without it the importing module fell back to "an integer with a
                // folded value", so an imported float/str/bool const used as a parameter default was
                // refused by name while the exporting module emitted it as `public const`.
                var exportedValues = ExportedConstantLookup(moduleInfo);
                var varFloatValue = varDecl.IsConst
                    && (Registry.PrimitiveCatalog.IsFloatingPoint(varType) || Registry.PrimitiveCatalog.IsDecimal(varType))
                        ? TrueDivisionRules.FoldFloatConstant(varDecl.InitialValue, exportedValues, varType)
                        : null;
                var varIsCompileTime = varDecl.IsConst
                    && ConstEligibility.IsExportedConstCompileTime(
                        varType, varDecl.InitialValue, varConstValue,
                        id => IsExportedCompileTimeConst(moduleInfo, id), exportedValues);
                var varSymbol = new VariableSymbol
                {
                    Name = varDecl.Name,
                    Kind = SymbolKind.Variable,
                    Type = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol.Type") ? SemanticType.Unknown : (varType),
                    IsConstant = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol.IsConstant") ? default! : (varDecl.IsConst),
                    IsFinal = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol.IsFinal") ? default! : (varDecl.Decorators.Any(d => d.Name == DecoratorNames.Final)),
                    HasDefaultValue = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol.HasDefaultValue") ? default! : (!varDecl.IsConst && varDecl.InitialValue != null),
                    ConstantValue = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol.ConstantValue") ? default! : (varConstValue),
                    FloatConstantValue = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol.FloatConstantValue") ? default! : (varFloatValue),
                    IsCompileTimeConstant = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol.IsCompileTimeConstant") ? default! : (varIsCompileTime),
                    AccessLevel = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol.AccessLevel") ? default! : (varAccessLevel),
                    DeclarationLine = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol.DeclarationLine") ? (int?)null : (varDecl.LineStart),
                    DeclarationColumn = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol.DeclarationColumn") ? (int?)null : (varDecl.ColumnStart),
                    NameDeclarationLine = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol.NameDeclarationLine") ? (int?)null : (varDecl.NameLineStart),
                    NameDeclarationColumn = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol.NameDeclarationColumn") ? (int?)null : (varDecl.NameColumnStart),
                    NameDeclarationColumnEnd = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol.NameDeclarationColumnEnd") ? (int?)null : (varDecl.NameColumnEnd),
                    DeclarationSpan = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol.DeclarationSpan") ? default! : (varDecl.Span),
                    DeclaringFilePath = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol.DeclaringFilePath") ? default! : (CurrentModulePath)
                };
                moduleInfo.ExportedSymbols.Add(varDecl.Name, varSymbol);
                break;

            case PropertyDef propDef:
                // A module property is an export like every other module-level declaration (#2386, the
                // #2131 cell): without this arm `from lib import level`, `lib.level`, `l.level` and the
                // star spelling all missed a name the module plainly declares (SPY0301 / SPY0203 /
                // SPY0200). The accessor flags are NameResolver's formula; a second half of a split
                // property (`property get` + `property set`) merges into the one export, as the two
                // halves merge onto one symbol in the declaring module. For a module of this
                // compilation the export is re-pointed at that declaration (ResolveOwnExportedSymbol).
                var (propHasGetter, propHasSetter) = NameResolver.ModulePropertyAccessors(propDef);
                var propType = ConvertTypeAnnotationToSemanticType(propDef.DeclaredTypeAnnotation());
                if (moduleInfo.ExportedSymbols.TryGetValue(propDef.Name, out var existingExport)
                    && existingExport is VariableSymbol { IsModuleProperty: true } existingProp)
                {
                    existingProp.HasPropertyGetter |= propHasGetter;
                    existingProp.HasPropertySetter |= propHasSetter;
                    if (existingProp.Type is UnknownType)
                        existingProp.Type = propType;
                    break;
                }

                moduleInfo.ExportedSymbols.Add(propDef.Name, new VariableSymbol
                {
                    Name = propDef.Name,
                    Kind = SymbolKind.Variable,
                    IsNameBacktickEscaped = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol#2.IsNameBacktickEscaped") ? default! : (propDef.IsNameBacktickEscaped),
                    Type = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol#2.Type") ? SemanticType.Unknown : (propType),
                    // Module-level members are implicitly static (emitted on the static module class)
                    IsStatic = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol#2.IsStatic") ? default! : (true),
                    IsModuleProperty = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol#2.IsModuleProperty") ? default! : (true),
                    HasPropertyGetter = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol#2.HasPropertyGetter") ? default! : (propHasGetter),
                    HasPropertySetter = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol#2.HasPropertySetter") ? default! : (propHasSetter),
                    HasDefaultValue = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol#2.HasDefaultValue") ? default! : (propDef.DefaultValue != null),
                    AccessLevel = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol#2.AccessLevel") ? default! : (GetAccessLevel(propDef.Name, propDef.IsNameBacktickEscaped)),
                    DeclarationLine = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol#2.DeclarationLine") ? (int?)null : (propDef.LineStart),
                    DeclarationColumn = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol#2.DeclarationColumn") ? (int?)null : (propDef.ColumnStart),
                    NameDeclarationLine = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol#2.NameDeclarationLine") ? (int?)null : (propDef.NameLineStart),
                    NameDeclarationColumn = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol#2.NameDeclarationColumn") ? (int?)null : (propDef.NameColumnStart),
                    NameDeclarationColumnEnd = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol#2.NameDeclarationColumnEnd") ? (int?)null : (propDef.NameColumnEnd),
                    DeclarationSpan = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol#2.DeclarationSpan") ? default! : (propDef.Span),
                    DeclaringFilePath = SxdPlant.Off("ExtractExportedSymbol:VariableSymbol#2.DeclaringFilePath") ? default! : (CurrentModulePath)
                });
                break;

            case TypeAlias typeAlias:
                // A module-level alias is an export like any other declaration; without this arm
                // `from lib import Handle` reported SPY0202 for a name the module plainly declares
                // (#1363). Built by the same factory NameResolver and the TypeChecker use, so the
                // imported alias and the same-file one are the same construction.
                //
                // Note the qualified spelling `lib.Handle` still does NOT resolve: ModuleSymbol's
                // ResolveQualifiedType requires a TypeSymbol for the final segment and an alias is
                // not one (Shared/ModuleSymbolExtensions.cs:88-97). That is tracked separately
                // (#1436); the export itself is the prerequisite for either spelling.
                moduleInfo.ExportedSymbols.Add(typeAlias.Name, TypeAliasSymbol.CreateFrom(typeAlias, CurrentModulePath));
                break;

            default:
                // Other statements (imports, etc.) are handled by ImportResolver
                break;
        }
    }

    /// <summary>
    /// Extract full type information from a class definition.
    /// </summary>
    internal TypeSymbol ExtractFullClassSymbol(ClassDef classDef, string definingModulePath)
    {
        var accessLevel = GetAccessLevel(classDef.Name, classDef.IsNameBacktickEscaped);
        bool isAbstract = Shared.MemberClassification.HasAbstractDecorator(classDef.Decorators);

        string? unresolvedBase = classDef.BaseClasses.Length > 0 ? classDef.BaseClasses[0].Name : null;
        var unresolvedBaseTypeArgs = classDef.BaseClasses.Length > 0
            ? classDef.BaseClasses[0].TypeArguments
            : ImmutableArray<TypeAnnotation>.Empty;
        // The written annotations, not their names (#1403): `class Repo(Base, Comparable[int])`
        // means Comparable AT int, and a name-only record cannot say so.
        var unresolvedInterfaces = classDef.BaseClasses.Length > 1
            ? classDef.BaseClasses.Skip(1).ToList()
            : new List<TypeAnnotation>();

        var fields = ExtractFields(classDef.Body, TypeKind.Class);

        var methods = new List<FunctionSymbol>();
        var ctors = new List<FunctionSymbol>();
        foreach (var stmt in classDef.Body)
        {
            if (stmt is FunctionDef method)
            {
                var methodSymbol = ExtractMethodSymbol(method, classDef.TypeParameters,
                    ownerKind: TypeKind.Class, ownerIsAbstract: isAbstract,
                    ownerTypeName: classDef.Name);

                methods.Add(methodSymbol);
                if (method.Name == DunderNames.Init)
                    ctors.Add(methodSymbol);
            }
        }

        // Extract properties and events so imported types carry them — without this,
        // TypeChecker.Utilities resolves event/property access by walking TypeSymbol.Events
        // and .Properties, so imported types with these members silently dropped them (#1267).
        var properties = ExtractProperties(classDef.Body, TypeKind.Class, isAbstract);
        var events = ExtractEvents(classDef.Body, TypeKind.Class, isAbstract);
        var (nestedTypes, nestedAliases) = ExtractNestedTypes(classDef.Body, definingModulePath);

        var classSymbol = new TypeSymbol
        {
            Name = classDef.Name,
            Kind = SymbolKind.Type,
            TypeKind = TypeKind.Class,
            AccessLevel = accessLevel,
            IsAbstract = isAbstract,
            IsNameBacktickEscaped = classDef.IsNameBacktickEscaped,
            TypeParameters = classDef.TypeParameters.ToList(),
            DeclarationLine = classDef.LineStart,
            DeclarationColumn = classDef.ColumnStart,
            NameDeclarationLine = classDef.NameLineStart,
            NameDeclarationColumn = classDef.NameColumnStart,
            NameDeclarationColumnEnd = classDef.NameColumnEnd,
            DeclarationSpan = classDef.Span,
            // Which file declared this is what LSP go-to-definition, rename and document-highlight
            // all resolve through, and no extracted symbol carried it — the extractor has the path
            // its own diagnostics already use (#1441).
            DeclaringFilePath = CurrentModulePath,
            DefiningFilePath = CurrentModulePath,
            DefiningModule = definingModulePath,
            UnresolvedBaseName = unresolvedBase,
            UnresolvedBaseTypeArgs = unresolvedBaseTypeArgs,
            UnresolvedInterfaces = unresolvedInterfaces,
            Fields = fields,
            Methods = methods,
            Constructors = ctors,
            Properties = properties,
            Events = events,
            NestedTypes = nestedTypes,
            NestedTypeAliases = nestedAliases,
            MethodOverloads = TypeSymbol.BuildMethodOverloads(methods),
            // #1365 — same three facts NameResolver stamps on the same declaration.
            Documentation = classDef.DocString,
            DeprecationMessage = NameResolver.GetDeprecationMessage(classDef.Decorators),
            IsMustUse = NameResolver.HasMustUse(classDef.Decorators)
        };

        LinkNestedTypes(classSymbol, nestedTypes);

        // An imported @dataclass is a dataclass (#1442). Without this it arrived as an ordinary
        // class — IsDataclass false and none of __init__/__eq__/__hash__/__repr__ present — so two
        // equal imported values compared unequal and printing one produced a type name. The
        // decorator is in the AST this extractor already walks, exactly as @must_use and @deprecated
        // are; the meaning comes from the authority the declaring pass uses, not from a second copy
        // of it. A field contributes the type of the annotation just converted, which is what the
        // extraction has in place of the checker's resolved binding.
        if (DataclassSynthesis.ReadOptions(classDef) is { } dataclassOptions)
        {
            classSymbol.IsDataclass = true;
            classSymbol.DataclassInfo = dataclassOptions;
            var dataclassFields = DataclassSynthesis.CollectFields(classSymbol, classDef);
            classSymbol.DataclassFields = dataclassFields;
            DataclassSynthesis.SynthesizeMembers(
                classSymbol, classDef, dataclassFields, dataclassOptions, field => field.Type);
        }

        if (unresolvedBase != null)
        {
            _logger.LogDebug($"[ModuleLoader] Stored unresolved base for {classDef.Name}: {classSymbol.UnresolvedBaseName}");
        }

        return classSymbol;
    }

    /// <summary>
    /// Extract full type information from a struct definition.
    /// </summary>
    internal TypeSymbol ExtractFullStructSymbol(StructDef structDef, string definingModulePath)
    {
        var accessLevel = GetAccessLevel(structDef.Name, structDef.IsNameBacktickEscaped);

        var fields = ExtractFields(structDef.Body, TypeKind.Struct);

        var methods = new List<FunctionSymbol>();
        var ctors = new List<FunctionSymbol>();
        foreach (var stmt in structDef.Body)
        {
            if (stmt is FunctionDef method)
            {
                var methodSymbol = ExtractMethodSymbol(method, structDef.TypeParameters,
                    ownerKind: TypeKind.Struct, ownerIsAbstract: false,
                    ownerTypeName: structDef.Name);
                methods.Add(methodSymbol);
                if (method.Name == DunderNames.Init)
                    ctors.Add(methodSymbol);
            }
        }

        var properties = ExtractProperties(structDef.Body, TypeKind.Struct, false);
        var events = ExtractEvents(structDef.Body, TypeKind.Struct, false);
        var (nestedTypes, nestedAliases) = ExtractNestedTypes(structDef.Body, definingModulePath);

        var structSymbol = new TypeSymbol
        {
            Name = structDef.Name,
            Kind = SymbolKind.Type,
            TypeKind = TypeKind.Struct,
            AccessLevel = accessLevel,
            IsNameBacktickEscaped = structDef.IsNameBacktickEscaped,
            TypeParameters = structDef.TypeParameters.ToList(),
            DeclarationLine = structDef.LineStart,
            DeclarationColumn = structDef.ColumnStart,
            NameDeclarationLine = structDef.NameLineStart,
            NameDeclarationColumn = structDef.NameColumnStart,
            NameDeclarationColumnEnd = structDef.NameColumnEnd,
            DeclarationSpan = structDef.Span,
            DeclaringFilePath = CurrentModulePath,
            DefiningFilePath = CurrentModulePath,
            DefiningModule = definingModulePath,
            UnresolvedInterfaces = structDef.BaseClasses.ToList(),
            Fields = fields,
            Methods = methods,
            Constructors = ctors,
            Properties = properties,
            Events = events,
            NestedTypes = nestedTypes,
            NestedTypeAliases = nestedAliases,
            MethodOverloads = TypeSymbol.BuildMethodOverloads(methods),
            Documentation = structDef.DocString,
            DeprecationMessage = NameResolver.GetDeprecationMessage(structDef.Decorators),
            IsMustUse = NameResolver.HasMustUse(structDef.Decorators)
        };

        LinkNestedTypes(structSymbol, nestedTypes);
        return structSymbol;
    }

    /// <summary>
    /// Extract full type information from an interface definition.
    /// </summary>
    internal TypeSymbol ExtractFullInterfaceSymbol(InterfaceDef interfaceDef, string definingModulePath)
    {
        var accessLevel = GetAccessLevel(interfaceDef.Name, interfaceDef.IsNameBacktickEscaped);

        var methods = new List<FunctionSymbol>();
        foreach (var stmt in interfaceDef.Body)
        {
            if (stmt is FunctionDef method)
            {
                var methodSymbol = ExtractMethodSymbol(method, interfaceDef.TypeParameters,
                    ownerKind: TypeKind.Interface, ownerIsAbstract: true,
                    ownerTypeName: interfaceDef.Name);
                methods.Add(methodSymbol);
            }
        }

        var properties = ExtractProperties(interfaceDef.Body, TypeKind.Interface, true);
        var events = ExtractEvents(interfaceDef.Body, TypeKind.Interface, true);
        var (nestedTypes, nestedAliases) = ExtractNestedTypes(interfaceDef.Body, definingModulePath);

        var interfaceSymbol = new TypeSymbol
        {
            Name = interfaceDef.Name,
            Kind = SymbolKind.Type,
            TypeKind = TypeKind.Interface,
            AccessLevel = accessLevel,
            IsNameBacktickEscaped = interfaceDef.IsNameBacktickEscaped,
            TypeParameters = interfaceDef.TypeParameters.ToList(),
            DeclarationLine = interfaceDef.LineStart,
            DeclarationColumn = interfaceDef.ColumnStart,
            NameDeclarationLine = interfaceDef.NameLineStart,
            NameDeclarationColumn = interfaceDef.NameColumnStart,
            NameDeclarationColumnEnd = interfaceDef.NameColumnEnd,
            DeclarationSpan = interfaceDef.Span,
            DeclaringFilePath = CurrentModulePath,
            DefiningFilePath = CurrentModulePath,
            DefiningModule = definingModulePath,
            UnresolvedInterfaces = interfaceDef.BaseInterfaces.ToList(),
            Methods = methods,
            Properties = properties,
            Events = events,
            NestedTypes = nestedTypes,
            NestedTypeAliases = nestedAliases,
            Documentation = interfaceDef.DocString,
            DeprecationMessage = NameResolver.GetDeprecationMessage(interfaceDef.Decorators),
            IsMustUse = NameResolver.HasMustUse(interfaceDef.Decorators)
        };

        LinkNestedTypes(interfaceSymbol, nestedTypes);
        return interfaceSymbol;
    }

    /// <summary>
    /// Extracts a type body's field declarations. One loop shared by the class and struct
    /// extractors, which held byte-identical copies of it.
    /// </summary>
    /// <remarks>
    /// <c>IsFinal</c> and <c>HasDefaultValue</c> are threaded here (#1365): the first decides
    /// whether an assignment outside a constructor is legal and whether the emitted field is
    /// <c>readonly</c>, the second whether a constructor must initialize it. Dropping them made an
    /// imported <c>@final</c> field freely assignable and an imported defaulted field look
    /// mandatory — both on the import path only.
    /// </remarks>
    private List<VariableSymbol> ExtractFields(ImmutableArray<Statement> body, TypeKind ownerKind)
    {
        var fields = new List<VariableSymbol>();
        foreach (var stmt in body)
        {
            if (stmt is not VariableDeclaration varDecl)
                continue;

            // Classified by the declaring pass's own authority rather than by a restated formula
            // (#1441): the local `Any(@static)`/`Any(@final)`/name-convention triple this replaces
            // had no notion of @private, so an explicitly-private imported field read as public and
            // the decorator that said so was not recorded at all.
            var classification = Shared.MemberClassification.ClassifyField(varDecl, ownerKind);

            fields.Add(new VariableSymbol
            {
                Name = varDecl.Name,
                Kind = SymbolKind.Variable,
                IsNameBacktickEscaped = SxdPlant.Off("ExtractFields:VariableSymbol.IsNameBacktickEscaped") ? default! : (varDecl.IsNameBacktickEscaped),
                Type = SxdPlant.Off("ExtractFields:VariableSymbol.Type") ? SemanticType.Unknown : (ConvertTypeAnnotationToSemanticType(varDecl.Type)),
                IsConstant = SxdPlant.Off("ExtractFields:VariableSymbol.IsConstant") ? default! : (varDecl.IsConst),
                IsStatic = SxdPlant.Off("ExtractFields:VariableSymbol.IsStatic") ? default! : (classification.IsStatic),
                IsFinal = SxdPlant.Off("ExtractFields:VariableSymbol.IsFinal") ? default! : (classification.IsFinal),
                HasDefaultValue = SxdPlant.Off("ExtractFields:VariableSymbol.HasDefaultValue") ? default! : (varDecl.InitialValue != null),
                AccessLevel = SxdPlant.Off("ExtractFields:VariableSymbol.AccessLevel") ? default! : (classification.Access),
                ExplicitAccessLevel = SxdPlant.Off("ExtractFields:VariableSymbol.ExplicitAccessLevel") ? default! : (classification.ExplicitAccess),
                DeclaringFilePath = SxdPlant.Off("ExtractFields:VariableSymbol.DeclaringFilePath") ? default! : (CurrentModulePath),
                DeclarationSpan = SxdPlant.Off("ExtractFields:VariableSymbol.DeclarationSpan") ? default! : (varDecl.Span),
                DeclarationLine = SxdPlant.Off("ExtractFields:VariableSymbol.DeclarationLine") ? (int?)null : (varDecl.LineStart),
                DeclarationColumn = SxdPlant.Off("ExtractFields:VariableSymbol.DeclarationColumn") ? (int?)null : (varDecl.ColumnStart),
                NameDeclarationLine = SxdPlant.Off("ExtractFields:VariableSymbol.NameDeclarationLine") ? (int?)null : (varDecl.NameLineStart),
                NameDeclarationColumn = SxdPlant.Off("ExtractFields:VariableSymbol.NameDeclarationColumn") ? (int?)null : (varDecl.NameColumnStart),
                NameDeclarationColumnEnd = SxdPlant.Off("ExtractFields:VariableSymbol.NameDeclarationColumnEnd") ? (int?)null : (varDecl.NameColumnEnd)
            });
        }
        return fields;
    }

    /// <summary>
    /// Extracts nested type declarations (class/struct/interface/enum inside a type body) into
    /// <see cref="TypeSymbol.NestedTypes"/>, the same destination
    /// <c>NameResolver.ResolveNestedTypeDeclaration</c> fills for a same-file declaration (#1363).
    /// Without it an imported <c>Outer</c> arrived childless, so <c>Outer.Inner</c> — which
    /// <c>TypeResolver.LookupNestedType</c> answers by walking exactly this list — reported SPY0202
    /// for a type the module plainly declares. Recursion is free: the three extractors call back
    /// into this method, so an inner type's own nested types come along.
    /// </summary>
    private (List<TypeSymbol> Types, List<TypeAliasSymbol> Aliases) ExtractNestedTypes(
        ImmutableArray<Statement> body, string definingModulePath)
    {
        List<TypeSymbol>? nested = null;
        List<TypeAliasSymbol>? aliases = null;
        foreach (var stmt in body)
        {
            // Mirrors NameResolver.ResolveNestedTypeDeclaration over the same seven kinds so an
            // imported type carries its nested union/delegate/alias on the import route exactly as
            // the same-file route resolves them (#1729, R-I). Union/delegate are TypeSymbols and
            // join Types; an alias is a TypeAliasSymbol and joins Aliases (→ NestedTypeAliases).
            switch (stmt)
            {
                case ClassDef classDef:
                    (nested ??= new List<TypeSymbol>()).Add(
                        ExtractFullClassSymbol(classDef, definingModulePath));
                    break;
                case StructDef structDef:
                    (nested ??= new List<TypeSymbol>()).Add(
                        ExtractFullStructSymbol(structDef, definingModulePath));
                    break;
                case InterfaceDef interfaceDef:
                    (nested ??= new List<TypeSymbol>()).Add(
                        ExtractFullInterfaceSymbol(interfaceDef, definingModulePath));
                    break;
                case EnumDef enumDef:
                    (nested ??= new List<TypeSymbol>()).Add(
                        ExtractFullEnumSymbol(enumDef, definingModulePath));
                    break;
                case UnionDef unionDef:
                    (nested ??= new List<TypeSymbol>()).Add(
                        ExtractFullUnionSymbol(unionDef, definingModulePath));
                    break;
                case DelegateDef delegateDef:
                    (nested ??= new List<TypeSymbol>()).Add(
                        ExtractFullDelegateSymbol(delegateDef, definingModulePath));
                    break;
                case TypeAlias typeAlias:
                    (aliases ??= new List<TypeAliasSymbol>()).Add(
                        // CurrentModulePath is the FILE; definingModulePath is the module NAME (the
                        // sibling extractors above put it in DefiningModule, never DeclaringFilePath).
                        TypeAliasSymbol.CreateFrom(typeAlias, CurrentModulePath));
                    break;
            }
        }

        return (nested ?? new List<TypeSymbol>(), aliases ?? new List<TypeAliasSymbol>());
    }

    /// <summary>
    /// Points each nested type back at its enclosing declaration, mirroring
    /// <c>NameResolver.ResolveNestedTypeDeclaration</c>'s <c>DeclaringType</c> assignment. Separate
    /// from the initializer because <see cref="TypeSymbol.DeclaringType"/> is <c>internal set</c>,
    /// not <c>init</c> — the enclosing symbol does not exist yet while its own initializer runs.
    /// </summary>
    private static void LinkNestedTypes(TypeSymbol enclosing, List<TypeSymbol> nestedTypes)
    {
        foreach (var nested in nestedTypes)
            nested.DeclaringType = enclosing;
    }

    /// <summary>
    /// Extract full type information from an enum definition. One construction shared by the
    /// module-level export path, the circular-import stub, and nested extraction (#1363) — the
    /// first two used to hold byte-identical copies of it.
    /// </summary>
    internal TypeSymbol ExtractFullEnumSymbol(EnumDef enumDef, string definingModulePath)
    {
        var enumSymbol = new TypeSymbol
        {
            Name = enumDef.Name,
            Kind = SymbolKind.Type,
            TypeKind = TypeKind.Enum,
            AccessLevel = SxdPlant.Off("ExtractFullEnumSymbol:TypeSymbol.AccessLevel") ? default! : (GetAccessLevel(enumDef.Name, enumDef.IsNameBacktickEscaped)),
            IsNameBacktickEscaped = SxdPlant.Off("ExtractFullEnumSymbol:TypeSymbol.IsNameBacktickEscaped") ? default! : (enumDef.IsNameBacktickEscaped),
            DeclarationLine = SxdPlant.Off("ExtractFullEnumSymbol:TypeSymbol.DeclarationLine") ? (int?)null : (enumDef.LineStart),
            DeclarationColumn = SxdPlant.Off("ExtractFullEnumSymbol:TypeSymbol.DeclarationColumn") ? (int?)null : (enumDef.ColumnStart),
            NameDeclarationLine = SxdPlant.Off("ExtractFullEnumSymbol:TypeSymbol.NameDeclarationLine") ? (int?)null : (enumDef.NameLineStart),
            NameDeclarationColumn = SxdPlant.Off("ExtractFullEnumSymbol:TypeSymbol.NameDeclarationColumn") ? (int?)null : (enumDef.NameColumnStart),
            NameDeclarationColumnEnd = SxdPlant.Off("ExtractFullEnumSymbol:TypeSymbol.NameDeclarationColumnEnd") ? (int?)null : (enumDef.NameColumnEnd),
            DeclarationSpan = SxdPlant.Off("ExtractFullEnumSymbol:TypeSymbol.DeclarationSpan") ? default! : (enumDef.Span),
            DeclaringFilePath = SxdPlant.Off("ExtractFullEnumSymbol:TypeSymbol.DeclaringFilePath") ? default! : (CurrentModulePath),
            DefiningFilePath = SxdPlant.Off("ExtractFullEnumSymbol:TypeSymbol.DefiningFilePath") ? default! : (CurrentModulePath),
            DefiningModule = SxdPlant.Off("ExtractFullEnumSymbol:TypeSymbol.DefiningModule") ? default! : (definingModulePath),
            // The same predicate NameResolver applies at the declaration, shared rather than
            // restated (#1442/#1284): without it an imported string enum is checked as an int enum,
            // so `.value` types int, `str` assignment is refused and iteration answers wrong.
            IsStringEnum = SxdPlant.Off("ExtractFullEnumSymbol:TypeSymbol.IsStringEnum") ? default! : (NameResolver.IsStringEnum(enumDef)),
            Documentation = SxdPlant.Off("ExtractFullEnumSymbol:TypeSymbol.Documentation") ? default! : (enumDef.DocString),
            DeprecationMessage = SxdPlant.Off("ExtractFullEnumSymbol:TypeSymbol.DeprecationMessage") ? default! : (NameResolver.GetDeprecationMessage(enumDef.Decorators)),
            IsMustUse = SxdPlant.Off("ExtractFullEnumSymbol:TypeSymbol.IsMustUse") ? default! : (NameResolver.HasMustUse(enumDef.Decorators))
        };

        // Register enum members as static fields for pattern matching resolution
        foreach (var member in enumDef.Members)
        {
            enumSymbol.Fields.Add(new VariableSymbol
            {
                Name = member.Name,
                IsNameBacktickEscaped = SxdPlant.Off("ExtractFullEnumSymbol:VariableSymbol.IsNameBacktickEscaped") ? default! : (member.IsNameBacktickEscaped),
                Kind = SymbolKind.Variable,
                IsStatic = SxdPlant.Off("ExtractFullEnumSymbol:VariableSymbol.IsStatic") ? default! : (true),
                IsConstant = SxdPlant.Off("ExtractFullEnumSymbol:VariableSymbol.IsConstant") ? default! : (true),
                AccessLevel = SxdPlant.Off("ExtractFullEnumSymbol:VariableSymbol.AccessLevel") ? default! : (AccessLevel.Public),
                DeclarationLine = SxdPlant.Off("ExtractFullEnumSymbol:VariableSymbol.DeclarationLine") ? (int?)null : (member.LineStart),
                DeclarationColumn = SxdPlant.Off("ExtractFullEnumSymbol:VariableSymbol.DeclarationColumn") ? (int?)null : (member.ColumnStart),
                NameDeclarationLine = SxdPlant.Off("ExtractFullEnumSymbol:VariableSymbol.NameDeclarationLine") ? (int?)null : (member.LineStart),
                NameDeclarationColumn = SxdPlant.Off("ExtractFullEnumSymbol:VariableSymbol.NameDeclarationColumn") ? (int?)null : (member.NameColumnStart),
                NameDeclarationColumnEnd = SxdPlant.Off("ExtractFullEnumSymbol:VariableSymbol.NameDeclarationColumnEnd") ? (int?)null : (member.NameColumnEnd),
                DeclarationSpan = SxdPlant.Off("ExtractFullEnumSymbol:VariableSymbol.DeclarationSpan") ? default! : (member.Span)
            });
        }

        return enumSymbol;
    }

    /// <summary>
    /// Extract full type information from a union definition, mirroring
    /// <c>NameResolver.ResolveUnionDeclaration</c> on the import route (#1729, R-I): the union is an
    /// abstract <see cref="TypeKind.Union"/> type, each case a concrete class whose
    /// <see cref="TypeSymbol.BaseType"/> is the union and whose fields carry the case's declared
    /// field types, so a from-imported <c>Outer.Shape.Circle(...)</c> constructs and its
    /// <c>match</c> arms resolve.
    /// </summary>
    internal TypeSymbol ExtractFullUnionSymbol(UnionDef unionDef, string definingModulePath)
    {
        var typeParamNames = CollectTypeParameterNames(
            default, unionDef.TypeParameters);

        var unionSymbol = new TypeSymbol
        {
            Name = unionDef.Name,
            Kind = SymbolKind.Type,
            TypeKind = TypeKind.Union,
            AccessLevel = SxdPlant.Off("ExtractFullUnionSymbol:TypeSymbol.AccessLevel") ? default! : (GetAccessLevel(unionDef.Name, unionDef.IsNameBacktickEscaped)),
            IsAbstract = SxdPlant.Off("ExtractFullUnionSymbol:TypeSymbol.IsAbstract") ? default! : (true),
            IsNameBacktickEscaped = SxdPlant.Off("ExtractFullUnionSymbol:TypeSymbol.IsNameBacktickEscaped") ? default! : (unionDef.IsNameBacktickEscaped),
            TypeParameters = SxdPlant.Off("ExtractFullUnionSymbol:TypeSymbol.TypeParameters") ? new() : (unionDef.TypeParameters.ToList()),
            DeclarationLine = SxdPlant.Off("ExtractFullUnionSymbol:TypeSymbol.DeclarationLine") ? (int?)null : (unionDef.LineStart),
            DeclarationColumn = SxdPlant.Off("ExtractFullUnionSymbol:TypeSymbol.DeclarationColumn") ? (int?)null : (unionDef.ColumnStart),
            NameDeclarationLine = SxdPlant.Off("ExtractFullUnionSymbol:TypeSymbol.NameDeclarationLine") ? (int?)null : (unionDef.NameLineStart),
            NameDeclarationColumn = SxdPlant.Off("ExtractFullUnionSymbol:TypeSymbol.NameDeclarationColumn") ? (int?)null : (unionDef.NameColumnStart),
            NameDeclarationColumnEnd = SxdPlant.Off("ExtractFullUnionSymbol:TypeSymbol.NameDeclarationColumnEnd") ? (int?)null : (unionDef.NameColumnEnd),
            DeclarationSpan = SxdPlant.Off("ExtractFullUnionSymbol:TypeSymbol.DeclarationSpan") ? default! : (unionDef.Span),
            DeclaringFilePath = SxdPlant.Off("ExtractFullUnionSymbol:TypeSymbol.DeclaringFilePath") ? default! : (CurrentModulePath),
            DefiningFilePath = SxdPlant.Off("ExtractFullUnionSymbol:TypeSymbol.DefiningFilePath") ? default! : (CurrentModulePath),
            DefiningModule = SxdPlant.Off("ExtractFullUnionSymbol:TypeSymbol.DefiningModule") ? default! : (definingModulePath),
            Documentation = SxdPlant.Off("ExtractFullUnionSymbol:TypeSymbol.Documentation") ? default! : (unionDef.DocString),
            DeprecationMessage = SxdPlant.Off("ExtractFullUnionSymbol:TypeSymbol.DeprecationMessage") ? default! : (NameResolver.GetDeprecationMessage(unionDef.Decorators)),
            IsMustUse = SxdPlant.Off("ExtractFullUnionSymbol:TypeSymbol.IsMustUse") ? default! : (NameResolver.HasMustUse(unionDef.Decorators))
        };

        foreach (var caseDef in unionDef.Cases)
        {
            var caseFields = new List<VariableSymbol>();
            foreach (var field in caseDef.Fields)
            {
                caseFields.Add(new VariableSymbol
                {
                    Name = field.Name,
                    Kind = SymbolKind.Variable,
                    Type = SxdPlant.Off("ExtractFullUnionSymbol:VariableSymbol.Type") ? SemanticType.Unknown : (ConvertTypeAnnotationToSemanticType(field.Type, typeParamNames)),
                    AccessLevel = SxdPlant.Off("ExtractFullUnionSymbol:VariableSymbol.AccessLevel") ? default! : (AccessLevel.Public),
                    DeclaringFilePath = SxdPlant.Off("ExtractFullUnionSymbol:VariableSymbol.DeclaringFilePath") ? default! : (CurrentModulePath),
                    DeclarationSpan = SxdPlant.Off("ExtractFullUnionSymbol:VariableSymbol.DeclarationSpan") ? default! : (field.Span),
                    DeclarationLine = SxdPlant.Off("ExtractFullUnionSymbol:VariableSymbol.DeclarationLine") ? (int?)null : (field.LineStart),
                    DeclarationColumn = SxdPlant.Off("ExtractFullUnionSymbol:VariableSymbol.DeclarationColumn") ? (int?)null : (field.ColumnStart)
                });
            }

            var caseSymbol = new TypeSymbol
            {
                Name = caseDef.Name,
                Kind = SymbolKind.Type,
                TypeKind = TypeKind.Class,
                IsNameBacktickEscaped = SxdPlant.Off("ExtractFullUnionSymbol:TypeSymbol#2.IsNameBacktickEscaped") ? default! : (caseDef.IsNameBacktickEscaped),
                AccessLevel = SxdPlant.Off("ExtractFullUnionSymbol:TypeSymbol#2.AccessLevel") ? default! : (AccessLevel.Public),
                BaseType = unionSymbol,
                TypeParameters = SxdPlant.Off("ExtractFullUnionSymbol:TypeSymbol#2.TypeParameters") ? new() : (unionDef.TypeParameters.ToList()),
                Fields = SxdPlant.Off("ExtractFullUnionSymbol:TypeSymbol#2.Fields") ? new() : (caseFields),
                DeclaringFilePath = SxdPlant.Off("ExtractFullUnionSymbol:TypeSymbol#2.DeclaringFilePath") ? default! : (CurrentModulePath),
                DefiningFilePath = SxdPlant.Off("ExtractFullUnionSymbol:TypeSymbol#2.DefiningFilePath") ? default! : (CurrentModulePath),
                DefiningModule = SxdPlant.Off("ExtractFullUnionSymbol:TypeSymbol#2.DefiningModule") ? default! : (definingModulePath),
                DeclarationSpan = SxdPlant.Off("ExtractFullUnionSymbol:TypeSymbol#2.DeclarationSpan") ? default! : (caseDef.Span),
                DeclarationLine = SxdPlant.Off("ExtractFullUnionSymbol:TypeSymbol#2.DeclarationLine") ? (int?)null : (caseDef.LineStart),
                DeclarationColumn = SxdPlant.Off("ExtractFullUnionSymbol:TypeSymbol#2.DeclarationColumn") ? (int?)null : (caseDef.ColumnStart),
                NameDeclarationLine = SxdPlant.Off("ExtractFullUnionSymbol:TypeSymbol#2.NameDeclarationLine") ? (int?)null : (caseDef.NameLineStart),
                NameDeclarationColumn = SxdPlant.Off("ExtractFullUnionSymbol:TypeSymbol#2.NameDeclarationColumn") ? (int?)null : (caseDef.NameColumnStart),
                NameDeclarationColumnEnd = SxdPlant.Off("ExtractFullUnionSymbol:TypeSymbol#2.NameDeclarationColumnEnd") ? (int?)null : (caseDef.NameColumnEnd)
            };

            unionSymbol.UnionCases.Add(caseSymbol);
        }

        foreach (var stmt in unionDef.Body)
        {
            if (stmt is FunctionDef method)
            {
                unionSymbol.Methods.Add(ExtractMethodSymbol(
                    method, unionDef.TypeParameters,
                    ownerKind: TypeKind.Union, ownerIsAbstract: true,
                    ownerTypeName: unionDef.Name));
            }
        }

        return unionSymbol;
    }

    /// <summary>
    /// Extract full type information from a delegate definition, mirroring
    /// <c>NameResolver.ResolveDelegateDeclaration</c> on the import route (#1729, R-I): a
    /// <see cref="TypeKind.Delegate"/> type carrying a synthetic <c>Invoke</c> method with the
    /// delegate's resolved parameter and return types, so an imported delegate is usable as a field
    /// or member type.
    /// </summary>
    internal TypeSymbol ExtractFullDelegateSymbol(DelegateDef delegateDef, string definingModulePath)
    {
        var typeParamNames = CollectTypeParameterNames(
            default, delegateDef.TypeParameters);

        var delegateSymbol = new TypeSymbol
        {
            Name = delegateDef.Name,
            Kind = SymbolKind.Type,
            TypeKind = TypeKind.Delegate,
            AccessLevel = SxdPlant.Off("ExtractFullDelegateSymbol:TypeSymbol.AccessLevel") ? default! : (GetAccessLevel(delegateDef.Name, delegateDef.IsNameBacktickEscaped)),
            IsNameBacktickEscaped = SxdPlant.Off("ExtractFullDelegateSymbol:TypeSymbol.IsNameBacktickEscaped") ? default! : (delegateDef.IsNameBacktickEscaped),
            TypeParameters = SxdPlant.Off("ExtractFullDelegateSymbol:TypeSymbol.TypeParameters") ? new() : (delegateDef.TypeParameters.ToList()),
            DeclarationLine = SxdPlant.Off("ExtractFullDelegateSymbol:TypeSymbol.DeclarationLine") ? (int?)null : (delegateDef.LineStart),
            DeclarationColumn = SxdPlant.Off("ExtractFullDelegateSymbol:TypeSymbol.DeclarationColumn") ? (int?)null : (delegateDef.ColumnStart),
            NameDeclarationLine = SxdPlant.Off("ExtractFullDelegateSymbol:TypeSymbol.NameDeclarationLine") ? (int?)null : (delegateDef.NameLineStart),
            NameDeclarationColumn = SxdPlant.Off("ExtractFullDelegateSymbol:TypeSymbol.NameDeclarationColumn") ? (int?)null : (delegateDef.NameColumnStart),
            NameDeclarationColumnEnd = SxdPlant.Off("ExtractFullDelegateSymbol:TypeSymbol.NameDeclarationColumnEnd") ? (int?)null : (delegateDef.NameColumnEnd),
            DeclarationSpan = SxdPlant.Off("ExtractFullDelegateSymbol:TypeSymbol.DeclarationSpan") ? default! : (delegateDef.Span),
            DeclaringFilePath = SxdPlant.Off("ExtractFullDelegateSymbol:TypeSymbol.DeclaringFilePath") ? default! : (CurrentModulePath),
            DefiningFilePath = SxdPlant.Off("ExtractFullDelegateSymbol:TypeSymbol.DefiningFilePath") ? default! : (CurrentModulePath),
            DefiningModule = SxdPlant.Off("ExtractFullDelegateSymbol:TypeSymbol.DefiningModule") ? default! : (definingModulePath),
            Documentation = SxdPlant.Off("ExtractFullDelegateSymbol:TypeSymbol.Documentation") ? default! : (delegateDef.DocString)
        };

        var parameters = delegateDef.Parameters.Select(p => new ParameterSymbol
        {
            Name = p.Name,
            IsNameBacktickEscaped = SxdPlant.Off("ExtractFullDelegateSymbol:ParameterSymbol.IsNameBacktickEscaped") ? default! : (p.IsNameBacktickEscaped),
            Type = SxdPlant.Off("ExtractFullDelegateSymbol:ParameterSymbol.Type") ? SemanticType.Unknown : (ConvertTypeAnnotationToSemanticType(p.Type, typeParamNames)),
            HasDefault = SxdPlant.Off("ExtractFullDelegateSymbol:ParameterSymbol.HasDefault") ? default! : (p.DefaultValue != null),
            DefaultValue = SxdPlant.Off("ExtractFullDelegateSymbol:ParameterSymbol.DefaultValue") ? default! : (p.DefaultValue),
            IsVariadic = SxdPlant.Off("ExtractFullDelegateSymbol:ParameterSymbol.IsVariadic") ? default! : (p.IsVariadic),
            IsPositionalOnly = SxdPlant.Off("ExtractFullDelegateSymbol:ParameterSymbol.IsPositionalOnly") ? default! : (p.Kind == Parser.Ast.ParameterKind.PositionalOnly),
            IsKeywordOnly = SxdPlant.Off("ExtractFullDelegateSymbol:ParameterSymbol.IsKeywordOnly") ? default! : (p.Kind == Parser.Ast.ParameterKind.KeywordOnly),
            Modifier = SxdPlant.Off("ExtractFullDelegateSymbol:ParameterSymbol.Modifier") ? default! : (p.Modifier)
        }).ToList();

        delegateSymbol.Methods.Add(new FunctionSymbol
        {
            Name = "Invoke",
            Kind = SymbolKind.Function,
            AccessLevel = SxdPlant.Off("ExtractFullDelegateSymbol:FunctionSymbol.AccessLevel") ? default! : (AccessLevel.Public),
            Parameters = SxdPlant.Off("ExtractFullDelegateSymbol:FunctionSymbol.Parameters") ? new() : (parameters),
            ReturnType = SxdPlant.Off("ExtractFullDelegateSymbol:FunctionSymbol.ReturnType") ? SemanticType.Unknown : (delegateDef.ReturnType != null
                ? ConvertTypeAnnotationToSemanticType(delegateDef.ReturnType, typeParamNames)
                : SemanticType.Void),
            IsAbstract = SxdPlant.Off("ExtractFullDelegateSymbol:FunctionSymbol.IsAbstract") ? default! : (true),
            DeclaringFilePath = SxdPlant.Off("ExtractFullDelegateSymbol:FunctionSymbol.DeclaringFilePath") ? default! : (CurrentModulePath),
            DeclarationSpan = SxdPlant.Off("ExtractFullDelegateSymbol:FunctionSymbol.DeclarationSpan") ? default! : (delegateDef.Span),
            DeclarationLine = SxdPlant.Off("ExtractFullDelegateSymbol:FunctionSymbol.DeclarationLine") ? (int?)null : (delegateDef.LineStart),
            DeclarationColumn = SxdPlant.Off("ExtractFullDelegateSymbol:FunctionSymbol.DeclarationColumn") ? (int?)null : (delegateDef.ColumnStart),
            NameDeclarationLine = SxdPlant.Off("ExtractFullDelegateSymbol:FunctionSymbol.NameDeclarationLine") ? (int?)null : (delegateDef.NameLineStart),
            NameDeclarationColumn = SxdPlant.Off("ExtractFullDelegateSymbol:FunctionSymbol.NameDeclarationColumn") ? (int?)null : (delegateDef.NameColumnStart),
            NameDeclarationColumnEnd = SxdPlant.Off("ExtractFullDelegateSymbol:FunctionSymbol.NameDeclarationColumnEnd") ? (int?)null : (delegateDef.NameColumnEnd)
        });

        return delegateSymbol;
    }

    /// <summary>
    /// The set of type-parameter names in scope for a method's annotations: the enclosing
    /// declaration's parameters unioned with the method's own. Returns null when there are none, so
    /// the non-generic path allocates nothing and behaves exactly as before (#1208).
    /// </summary>
    private static ISet<string>? CollectTypeParameterNames(
        ImmutableArray<TypeParameterDef> enclosing, ImmutableArray<TypeParameterDef> own)
    {
        bool hasEnclosing = !enclosing.IsDefaultOrEmpty;
        bool hasOwn = !own.IsDefaultOrEmpty;
        if (!hasEnclosing && !hasOwn)
            return null;

        var names = new HashSet<string>(StringComparer.Ordinal);
        if (hasEnclosing)
        {
            foreach (var tp in enclosing)
                names.Add(tp.Name);
        }

        if (hasOwn)
        {
            foreach (var tp in own)
                names.Add(tp.Name);
        }

        return names;
    }

    /// <summary>
    /// Extract method symbol with parameter and return type information.
    /// </summary>
    /// <param name="ownerTypeName">
    /// The declaring type's name, so <c>self</c> can be typed as the type it denotes. The declaring
    /// pass types it <c>UserDefinedType { Name = _currentClass.Name }</c> when it checks the body
    /// (<c>TypeChecker.Definitions</c>); the extraction left it <c>Unknown</c>, which is the whole
    /// of the <c>FunctionSymbol.Parameters</c> divergence the mirror reported for every method role
    /// (#1441). Null only where no owner exists.
    /// </param>
    internal FunctionSymbol ExtractMethodSymbol(
        FunctionDef method,
        ImmutableArray<TypeParameterDef> enclosingTypeParameters = default,
        TypeKind ownerKind = TypeKind.Class,
        bool ownerIsAbstract = false,
        string? ownerTypeName = null)
    {
        var classification = Shared.MemberClassification.Classify(method, ownerKind, ownerIsAbstract);

        // The type-parameter names in scope for this method's annotations: the declaring
        // class/struct/interface's, UNIONED with the method's own. Without them
        // ConvertTypeAnnotationToSemanticType turns `key: K` into a UserDefinedType named "K"
        // rather than a TypeParameterType, so cross-module inference has nothing to unify and
        // `genlib.Slot(1, "a")` reports SPY0237 where the from-import spelling infers (#1208).
        // Module-level functions have threaded their own names since #1142 (:233); methods
        // threaded NEITHER set until now.
        var typeParamNames = CollectTypeParameterNames(enclosingTypeParameters, method.TypeParameters);

        var parameters = method.Parameters.Select((p, index) => new ParameterSymbol
        {
            Name = p.Name,
            IsNameBacktickEscaped = SxdPlant.Off("ExtractMethodSymbol:ParameterSymbol.IsNameBacktickEscaped") ? default! : (p.IsNameBacktickEscaped),
            // `self` denotes the declaring type, which the extractor knows because it is extracting
            // that type's body. Same rule and same shape as TypeChecker.Definitions' body check
            // (#1441); leaving it Unknown made every imported method's parameter vector differ from
            // the declaration's in its first slot.
            Type = SxdPlant.Off("ExtractMethodSymbol:ParameterSymbol.Type") ? SemanticType.Unknown : (index == 0 && p.Name == PythonNames.Self && ownerTypeName != null
                ? new UserDefinedType { Name = ownerTypeName }
                : ConvertTypeAnnotationToSemanticType(p.Type, typeParamNames)),
            HasDefault = SxdPlant.Off("ExtractMethodSymbol:ParameterSymbol.HasDefault") ? default! : (p.DefaultValue != null),
            DefaultValue = SxdPlant.Off("ExtractMethodSymbol:ParameterSymbol.DefaultValue") ? default! : (p.DefaultValue),
            IsVariadic = SxdPlant.Off("ExtractMethodSymbol:ParameterSymbol.IsVariadic") ? default! : (p.IsVariadic),
            IsPositionalOnly = SxdPlant.Off("ExtractMethodSymbol:ParameterSymbol.IsPositionalOnly") ? default! : (p.Kind == Parser.Ast.ParameterKind.PositionalOnly),
            IsKeywordOnly = SxdPlant.Off("ExtractMethodSymbol:ParameterSymbol.IsKeywordOnly") ? default! : (p.Kind == Parser.Ast.ParameterKind.KeywordOnly),
            Modifier = SxdPlant.Off("ExtractMethodSymbol:ParameterSymbol.Modifier") ? default! : (p.Modifier)
        }).ToList();

        return new FunctionSymbol
        {
            Name = method.Name,
            Kind = SymbolKind.Function,
            // The escape is part of what the name denotes (#1325/#1328): a `def `class`` method
            // arriving unescaped emits the mangled spelling and the program is CS0103.
            IsNameBacktickEscaped = SxdPlant.Off("ExtractMethodSymbol:FunctionSymbol.IsNameBacktickEscaped") ? default! : (method.IsNameBacktickEscaped),
            Parameters = SxdPlant.Off("ExtractMethodSymbol:FunctionSymbol.Parameters") ? new() : (parameters),
            ReturnType = SxdPlant.Off("ExtractMethodSymbol:FunctionSymbol.ReturnType") ? SemanticType.Unknown : (method.ReturnType != null
                ? ConvertTypeAnnotationToSemanticType(method.ReturnType, typeParamNames)
                : SemanticType.Void),
            IsStatic = SxdPlant.Off("ExtractMethodSymbol:FunctionSymbol.IsStatic") ? default! : (classification.IsStatic),
            IsAbstract = SxdPlant.Off("ExtractMethodSymbol:FunctionSymbol.IsAbstract") ? default! : (classification.IsAbstract),
            IsVirtual = SxdPlant.Off("ExtractMethodSymbol:FunctionSymbol.IsVirtual") ? default! : (classification.IsVirtual),
            IsOverride = SxdPlant.Off("ExtractMethodSymbol:FunctionSymbol.IsOverride") ? default! : (classification.IsOverride),
            TypeParameters = SxdPlant.Off("ExtractMethodSymbol:FunctionSymbol.TypeParameters") ? new() : (method.TypeParameters.ToList()),
            AccessLevel = SxdPlant.Off("ExtractMethodSymbol:FunctionSymbol.AccessLevel") ? default! : (classification.Access),
            // Classify already computed it; only the copy onto the symbol was missing, which left a
            // @private method indistinguishable from a convention-private one (#1441).
            ExplicitAccessLevel = SxdPlant.Off("ExtractMethodSymbol:FunctionSymbol.ExplicitAccessLevel") ? default! : (classification.ExplicitAccess),
            DeclaringFilePath = SxdPlant.Off("ExtractMethodSymbol:FunctionSymbol.DeclaringFilePath") ? default! : (CurrentModulePath),
            DeclarationSpan = SxdPlant.Off("ExtractMethodSymbol:FunctionSymbol.DeclarationSpan") ? default! : (method.Span),
            DeclarationLine = SxdPlant.Off("ExtractMethodSymbol:FunctionSymbol.DeclarationLine") ? (int?)null : (method.LineStart),
            DeclarationColumn = SxdPlant.Off("ExtractMethodSymbol:FunctionSymbol.DeclarationColumn") ? (int?)null : (method.ColumnStart),
            NameDeclarationLine = SxdPlant.Off("ExtractMethodSymbol:FunctionSymbol.NameDeclarationLine") ? (int?)null : (method.NameLineStart),
            NameDeclarationColumn = SxdPlant.Off("ExtractMethodSymbol:FunctionSymbol.NameDeclarationColumn") ? (int?)null : (method.NameColumnStart),
            NameDeclarationColumnEnd = SxdPlant.Off("ExtractMethodSymbol:FunctionSymbol.NameDeclarationColumnEnd") ? (int?)null : (method.NameColumnEnd),
            // #1365 — see the module-level function arm; SignatureKey is what overload dedup
            // compares, so an imported overload set without it cannot tell two signatures apart.
            SignatureKey = SxdPlant.Off("ExtractMethodSymbol:FunctionSymbol.SignatureKey") ? default! : (NameResolver.GetMethodSignatureKey(method)),
            Documentation = SxdPlant.Off("ExtractMethodSymbol:FunctionSymbol.Documentation") ? default! : (method.DocString),
            DeprecationMessage = SxdPlant.Off("ExtractMethodSymbol:FunctionSymbol.DeprecationMessage") ? default! : (NameResolver.GetDeprecationMessage(method.Decorators)),
            IsMustUse = SxdPlant.Off("ExtractMethodSymbol:FunctionSymbol.IsMustUse") ? default! : (NameResolver.HasMustUse(method.Decorators))
        };
    }

    /// <summary>
    /// Convert a type annotation to a semantic type.
    /// </summary>
    internal SemanticType ConvertTypeAnnotationToSemanticType(TypeAnnotation? typeAnnotation)
        => ConvertTypeAnnotationToSemanticType(typeAnnotation, typeParameterNames: null);

    /// <summary>
    /// Convert a type annotation to a semantic type, resolving bare names that match one of
    /// <paramref name="typeParameterNames"/> to a <see cref="TypeParameterType"/> rather than a
    /// <see cref="UserDefinedType"/>. This mirrors <c>TypeResolver</c>'s <c>TypeParameterSymbol</c>
    /// path so a module-level generic export (e.g. <c>def identity[T](x: T)</c>) carries genuine
    /// type-parameter references in its parameter/return types. Without it, a plain call through
    /// the module member (<c>mathlib.identity(5)</c>) cannot unify the parameter — inference sees
    /// <c>UserDefinedType T</c>, not a type parameter — and reports SPY0237 (#1142).
    /// </summary>
    internal SemanticType ConvertTypeAnnotationToSemanticType(
        TypeAnnotation? typeAnnotation, ISet<string>? typeParameterNames)
    {
        if (typeAnnotation == null)
            return SemanticType.Unknown;

        // A module qualifier is a lookup instruction, not part of the type's name — the rule
        // TypeResolver.ResolveGenericType states at TypeResolver.cs:716-721, applied here so the
        // extraction reaches the same representation. Before it, an annotation written INSIDE an
        // extracted module kept its qualifier (`inner.Box[int]` where the resolver produces
        // `Box[int]`), and the two spellings of one program named two different types (#1448).
        var annotationName = NormalizeQualifiedAnnotationName(typeAnnotation.Name);

        SemanticType? baseType = annotationName switch
        {
            BuiltinNames.Int => SemanticType.Int,
            BuiltinNames.Long => SemanticType.Long,
            BuiltinNames.Float => SemanticType.Float,
            BuiltinNames.Double => SemanticType.Double,
            BuiltinNames.Float32 => SemanticType.Float32,
            BuiltinNames.Decimal => SemanticType.Decimal,
            BuiltinNames.Bool => SemanticType.Bool,
            BuiltinNames.Str or "string" => SemanticType.Str,
            "void" or BuiltinNames.None => SemanticType.Void,
            BuiltinNames.Object => SemanticType.Object,
            _ => null
        };

        if (baseType == null)
        {
            // A bare name matching an enclosing declaration's type parameter (T in identity[T])
            // is a type-parameter reference, not a user-defined type. Type-argument-bearing names
            // (list[T]) fall through to the generic handling below, which threads the same set into
            // the element conversions.
            if (typeParameterNames != null
                && typeAnnotation.TypeArguments.Length == 0
                && typeParameterNames.Contains(annotationName))
            {
                baseType = new TypeParameterType { Name = annotationName };
            }
            else
            {
                baseType = new UserDefinedType { Name = annotationName };
            }
        }

        // Handle generic type arguments (list[int], dict[str, int], etc.)
        if (typeAnnotation.TypeArguments.Length > 0)
        {
            var typeArgs = typeAnnotation.TypeArguments
                .Select(a => ConvertTypeAnnotationToSemanticType(a, typeParameterNames))
                .ToList();

            if (annotationName == BuiltinNames.Tuple)
            {
                baseType = new TupleType { ElementTypes = typeArgs };
            }
            else if (annotationName == BuiltinNames.Optional && typeArgs.Count == 1)
            {
                baseType = new OptionalType { UnderlyingType = typeArgs[0] };
            }
            else if (annotationName == BuiltinNames.Result && typeArgs.Count == 2)
            {
                baseType = new ResultType { OkType = typeArgs[0], ErrorType = typeArgs[1] };
            }
            else if (annotationName == BuiltinNames.Function)
            {
                var returnType = typeArgs[^1];
                var paramTypes = typeArgs.Take(typeArgs.Count - 1).ToList();
                baseType = new FunctionType { ParameterTypes = paramTypes, ReturnType = returnType };
            }
            else
            {
                baseType = new GenericType { Name = annotationName, TypeArguments = typeArgs };
            }
        }

        // Handle T !E (Result type) syntax
        if (typeAnnotation.ErrorType != null)
        {
            var errorType = ConvertTypeAnnotationToSemanticType(typeAnnotation.ErrorType, typeParameterNames);
            baseType = new ResultType { OkType = baseType, ErrorType = errorType };
        }

        // Handle T? (Optional type) — Sharpy native optional
        if (typeAnnotation.IsOptional && baseType != SemanticType.Void)
        {
            baseType = new OptionalType { UnderlyingType = baseType };
        }

        // Handle T | None (C# nullable) — .NET interop
        if (typeAnnotation.IsCSharpNullable && baseType != SemanticType.Void)
        {
            baseType = new NullableType { UnderlyingType = baseType };
        }

        return baseType;
    }

    /// <summary>
    /// The module qualifiers in scope while the module currently being extracted is walked — the
    /// names its own <c>import</c> statements bind. Null outside an extraction.
    /// </summary>
    private ISet<string>? _moduleImportQualifiers;

    /// <summary>
    /// The names a module's <c>import</c> statements make usable as a qualifier: the alias for
    /// <c>import a.b as c</c>, and for <c>import a.b</c> both the bound root <c>a</c> and the full
    /// <c>a.b</c>, either of which can lead a written annotation.
    /// </summary>
    private static HashSet<string> CollectImportQualifiers(Module module)
    {
        var qualifiers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var statement in module.Body)
        {
            if (statement.UnwrapDecorated() is not ImportStatement import)
                continue;

            foreach (var alias in import.Names)
            {
                if (alias.AsName != null)
                {
                    qualifiers.Add(alias.AsName);
                    continue;
                }

                qualifiers.Add(alias.Name);
                var firstDot = alias.Name.IndexOf('.', StringComparison.Ordinal);
                if (firstDot > 0)
                    qualifiers.Add(alias.Name[..firstDot]);
            }
        }

        return qualifiers;
    }

    /// <summary>
    /// Strips a leading MODULE qualifier from a written annotation name, leaving anything else
    /// dotted alone. <c>inner.Box</c> is <c>Box</c> when this module imports <c>inner</c>;
    /// <c>Outer.Inner</c> is not, because <c>Outer</c> is a type and the dotted name is the nested
    /// type's own (#1448).
    /// </summary>
    private string NormalizeQualifiedAnnotationName(string name)
    {
        var lastDot = name.LastIndexOf('.');
        if (lastDot <= 0 || _moduleImportQualifiers == null)
            return name;

        return _moduleImportQualifiers.Contains(name[..lastDot]) ? name[(lastDot + 1)..] : name;
    }

    /// <summary>
    /// Determine access level based on naming convention; a backtick-escaped name is a literal and
    /// public (#2033).
    /// </summary>
    internal AccessLevel GetAccessLevel(string name, bool isBacktickEscaped)
        => Shared.AccessLevelConventions.FromName(name, isBacktickEscaped);

    /// <summary>
    /// Extracts <see cref="PropertySymbol"/>s from a type body so imported types carry them (#1267).
    /// Handles accessor merging (getter + setter defined separately).
    /// </summary>
    private List<PropertySymbol> ExtractProperties(
        ImmutableArray<Statement> body, TypeKind ownerKind, bool ownerIsAbstract)
    {
        var properties = new List<PropertySymbol>();
        // The halves of one property merge by member key, as NameResolver.ResolvePropertyDeclaration
        // merges them: a bare `area` and an explicit `IShape.area` are two properties (R-JH, #2390).
        var indexByKey = new Dictionary<(string Name, string? ExplicitInterface), int>();
        foreach (var stmt in body)
        {
            if (stmt is not PropertyDef propDef)
                continue;

            // The one access rule with the host axis, as NameResolver.ResolvePropertyDeclaration (#1937).
            var (accessLevel, _) = Shared.MemberClassification.ClassifyAccess(
                propDef.Name, propDef.Decorators, ownerKind, propDef.IsNameBacktickEscaped);

            // The SAME authority NameResolver consumes, not a mirror of it (#1374). This site and
            // NameResolver.ResolvePropertyDeclaration used to hold copies of one rule, which is how
            // #1258/#1266/#1368 happened; a copy cannot drift if it does not exist.
            bool isAbstract = Shared.MemberClassification.IsAbstract(propDef, ownerKind, ownerIsAbstract);
            bool hasGetter = propDef.Accessor == PropertyAccessor.Get || propDef.Accessor == PropertyAccessor.None;
            bool hasSetter = propDef.Accessor == PropertyAccessor.Set;
            bool hasInit = propDef.Accessor == PropertyAccessor.Init;

            if (indexByKey.TryGetValue(propDef.MemberKey(), out var existingIndex))
            {
                var existing = properties[existingIndex];
                var merged = existing with
                {
                    HasGetter = SxdPlant.Off("ExtractProperties:with.HasGetter") ? default! : (existing.HasGetter || hasGetter),
                    HasSetter = SxdPlant.Off("ExtractProperties:with.HasSetter") ? default! : (existing.HasSetter || hasSetter),
                    HasInit = SxdPlant.Off("ExtractProperties:with.HasInit") ? default! : (existing.HasInit || hasInit),
                    GetterAccess = SxdPlant.Off("ExtractProperties:with.GetterAccess") ? default! : (hasGetter && !existing.HasGetter ? accessLevel : existing.GetterAccess),
                    SetterAccess = SxdPlant.Off("ExtractProperties:with.SetterAccess") ? default! : (hasSetter || hasInit ? accessLevel : existing.SetterAccess),
                };
                properties[existingIndex] = merged;
            }
            else
            {
                indexByKey[propDef.MemberKey()] = properties.Count;
                properties.Add(new PropertySymbol
                {
                    Name = propDef.Name,
                    IsNameBacktickEscaped = SxdPlant.Off("ExtractProperties:PropertySymbol.IsNameBacktickEscaped") ? default! : (propDef.IsNameBacktickEscaped),
                    HasGetter = SxdPlant.Off("ExtractProperties:PropertySymbol.HasGetter") ? default! : (hasGetter),
                    HasSetter = SxdPlant.Off("ExtractProperties:PropertySymbol.HasSetter") ? default! : (hasSetter),
                    HasInit = SxdPlant.Off("ExtractProperties:PropertySymbol.HasInit") ? default! : (hasInit),
                    IsStatic = SxdPlant.Off("ExtractProperties:PropertySymbol.IsStatic") ? default! : (propDef.Decorators.Any(d => d.Name == DecoratorNames.Static)),
                    IsVirtual = SxdPlant.Off("ExtractProperties:PropertySymbol.IsVirtual") ? default! : (propDef.Decorators.Any(d => d.Name == DecoratorNames.Virtual)),
                    IsAbstract = SxdPlant.Off("ExtractProperties:PropertySymbol.IsAbstract") ? default! : (isAbstract),
                    IsOverride = SxdPlant.Off("ExtractProperties:PropertySymbol.IsOverride") ? default! : (propDef.Decorators.Any(d => d.Name == DecoratorNames.Override)),
                    IsFinal = SxdPlant.Off("ExtractProperties:PropertySymbol.IsFinal") ? default! : (propDef.Decorators.Any(d => d.Name == DecoratorNames.Final)),
                    GetterAccess = SxdPlant.Off("ExtractProperties:PropertySymbol.GetterAccess") ? default! : (hasGetter ? accessLevel : AccessLevel.Public),
                    SetterAccess = SxdPlant.Off("ExtractProperties:PropertySymbol.SetterAccess") ? default! : (hasSetter || hasInit ? accessLevel : AccessLevel.Public),
                    ExplicitInterface = SxdPlant.Off("ExtractProperties:PropertySymbol.ExplicitInterface") ? default! : (propDef.ExplicitInterface),
                    Observers = SxdPlant.Off("ExtractProperties:PropertySymbol.Observers") ? System.Collections.Immutable.ImmutableArray<PropertyObserver>.Empty : (propDef.Observers),
                });
            }
        }
        return properties;
    }

    /// <summary>
    /// Extracts <see cref="EventSymbol"/>s from a type body so imported types carry them (#1267).
    /// Handles accessor merging (add + remove defined separately).
    /// </summary>
    private List<EventSymbol> ExtractEvents(
        ImmutableArray<Statement> body, TypeKind ownerKind, bool ownerIsAbstract)
    {
        var events = new List<EventSymbol>();
        foreach (var stmt in body)
        {
            if (stmt is not EventDef eventDef)
                continue;

            // The one access rule with the host axis, as NameResolver.ResolveEventDeclaration (#1937).
            var (accessLevel, _) = Shared.MemberClassification.ClassifyAccess(
                eventDef.Name, eventDef.Decorators, ownerKind, eventDef.IsNameBacktickEscaped);

            // Same authority as NameResolver.ResolveEventDeclaration (#1374) — see the property
            // extractor above for why this is a call and not a copy.
            bool isAbstract = Shared.MemberClassification.IsAbstract(eventDef, ownerKind, ownerIsAbstract);
            bool hasAdd = eventDef.Accessor == EventAccessor.Add;
            bool hasRemove = eventDef.Accessor == EventAccessor.Remove;
            if (!eventDef.IsFunctionStyle)
            {
                hasAdd = true;
                hasRemove = true;
            }

            var existing = events.FirstOrDefault(e => e.Name == eventDef.Name);
            if (existing != null)
            {
                var merged = existing with
                {
                    HasAdd = SxdPlant.Off("ExtractEvents:with.HasAdd") ? default! : (existing.HasAdd || hasAdd),
                    HasRemove = SxdPlant.Off("ExtractEvents:with.HasRemove") ? default! : (existing.HasRemove || hasRemove),
                    AddAccessLevel = SxdPlant.Off("ExtractEvents:with.AddAccessLevel") ? default! : (hasAdd ? accessLevel : existing.AddAccessLevel),
                    RemoveAccessLevel = SxdPlant.Off("ExtractEvents:with.RemoveAccessLevel") ? default! : (hasRemove ? accessLevel : existing.RemoveAccessLevel),
                };
                events[events.IndexOf(existing)] = merged;
            }
            else
            {
                events.Add(new EventSymbol
                {
                    Name = eventDef.Name,
                    IsNameBacktickEscaped = SxdPlant.Off("ExtractEvents:EventSymbol.IsNameBacktickEscaped") ? default! : (eventDef.IsNameBacktickEscaped),
                    HasAdd = SxdPlant.Off("ExtractEvents:EventSymbol.HasAdd") ? default! : (hasAdd),
                    HasRemove = SxdPlant.Off("ExtractEvents:EventSymbol.HasRemove") ? default! : (hasRemove),
                    IsStatic = SxdPlant.Off("ExtractEvents:EventSymbol.IsStatic") ? default! : (eventDef.Decorators.Any(d => d.Name == DecoratorNames.Static)),
                    IsVirtual = SxdPlant.Off("ExtractEvents:EventSymbol.IsVirtual") ? default! : (eventDef.Decorators.Any(d => d.Name == DecoratorNames.Virtual)),
                    IsAbstract = SxdPlant.Off("ExtractEvents:EventSymbol.IsAbstract") ? default! : (isAbstract),
                    IsOverride = SxdPlant.Off("ExtractEvents:EventSymbol.IsOverride") ? default! : (eventDef.Decorators.Any(d => d.Name == DecoratorNames.Override)),
                    IsFinal = SxdPlant.Off("ExtractEvents:EventSymbol.IsFinal") ? default! : (eventDef.Decorators.Any(d => d.Name == DecoratorNames.Final)),
                    AccessLevel = SxdPlant.Off("ExtractEvents:EventSymbol.AccessLevel") ? default! : (accessLevel),
                    AddAccessLevel = SxdPlant.Off("ExtractEvents:EventSymbol.AddAccessLevel") ? default! : (hasAdd ? accessLevel : AccessLevel.Public),
                    RemoveAccessLevel = SxdPlant.Off("ExtractEvents:EventSymbol.RemoveAccessLevel") ? default! : (hasRemove ? accessLevel : AccessLevel.Public),
                });
            }
        }
        return events;
    }

    /// <summary>
    /// Compute the canonical (fully-qualified) module name from a file path.
    /// </summary>
    internal string ComputeCanonicalModuleName(string filePath)
    {
        var fullPath = Path.GetFullPath(filePath);
        var fullPathDir = Path.GetDirectoryName(fullPath);
        var fileName = Path.GetFileNameWithoutExtension(fullPath);

        if (fullPathDir == null)
            return fileName;

        var packageParts = new List<string>();
        var currentDir = fullPathDir;

        while (currentDir != null)
        {
            var dirName = Path.GetFileName(currentDir);
            var initFile = Path.Combine(currentDir, "__init__.spy");

            if (File.Exists(initFile))
            {
                packageParts.Insert(0, dirName);
                currentDir = Path.GetDirectoryName(currentDir);
            }
            else
            {
                break;
            }
        }

        if (fileName != DunderNames.Init)
        {
            packageParts.Add(fileName);
        }

        if (packageParts.Count == 0)
        {
            return fileName;
        }

        return string.Join(".", packageParts);
    }

    /// <summary>
    /// Modules that were loaded as stubs due to circular import deferral.
    /// Uses ConcurrentDictionary for thread safety since LoadModule may be called concurrently.
    /// </summary>
    private readonly ConcurrentDictionary<string, bool> _deferredCycleModules = new();

    /// <summary>
    /// Modules whose circular imports have been deferred (loaded as stubs).
    /// </summary>
    public IReadOnlySet<string> DeferredCycleModules =>
        _deferredCycleModules.Keys.ToHashSet();

    /// <summary>
    /// Create a stub ModuleInfo containing only type declarations (class/struct/interface/enum).
    /// Used when a circular import is detected — the stub provides enough information for
    /// type annotation resolution while deferring full module loading.
    /// </summary>
    internal ModuleInfo CreateStubModuleInfo(string modulePath)
    {
        var source = File.ReadAllText(modulePath);
        var sourceText = new Text.SourceText(source, modulePath);
        var lexer = new Lexer.Lexer(sourceText, _logger, cancellationToken: _cancellationToken);
        var tokens = lexer.TokenizeAll();
        var parser = new Parser.Parser(tokens, _logger, cancellationToken: _cancellationToken);
        var module = parser.ParseModule();

        var canonicalModuleName = ComputeCanonicalModuleName(modulePath);

        var moduleInfo = new ModuleInfo
        {
            Path = modulePath,
            Module = module,
            ExportedSymbols = new ModuleExports(),
            CanonicalModuleName = canonicalModuleName,
            IsStub = true,
            StubSourcePath = CurrentModulePath
        };

        foreach (var statement in module.Body)
        {
            switch (statement)
            {
                case ClassDef classDef:
                    var classSymbol = ExtractFullClassSymbol(classDef, canonicalModuleName);
                    moduleInfo.ExportedSymbols.Add(classDef.Name, classSymbol);
                    break;
                case StructDef structDef:
                    var structSymbol = ExtractFullStructSymbol(structDef, canonicalModuleName);
                    moduleInfo.ExportedSymbols.Add(structDef.Name, structSymbol);
                    break;
                case InterfaceDef interfaceDef:
                    var interfaceSymbol = ExtractFullInterfaceSymbol(interfaceDef, canonicalModuleName);
                    moduleInfo.ExportedSymbols.Add(interfaceDef.Name, interfaceSymbol);
                    break;
                case EnumDef enumDef:
                    moduleInfo.ExportedSymbols.Add(
                        enumDef.Name, ExtractFullEnumSymbol(enumDef, canonicalModuleName));
                    break;
                case UnionDef unionDef:
                    // Joins the full-export switch's UnionDef arm (#1674, #1906, P5.1): the stub is
                    // used for type-annotation resolution during a circular import, and a module
                    // exporting only a union needs the same TypeSymbol here that the non-circular
                    // path builds, or a self-referencing import cycle through a union type reports
                    // SPY0202 for a type the module plainly declares.
                    moduleInfo.ExportedSymbols.Add(
                        unionDef.Name, ExtractFullUnionSymbol(unionDef, canonicalModuleName));
                    break;
                case DelegateDef delegateDef:
                    // Same join as UnionDef above (#1674, #1906, P5.1).
                    moduleInfo.ExportedSymbols.Add(
                        delegateDef.Name, ExtractFullDelegateSymbol(delegateDef, canonicalModuleName));
                    break;
                    // Module-level alias exports are NOT part of this stub (pre-existing: TypeAlias
                    // was never a stub arm even before #1729/#1674) — a TypeAliasSymbol is not a
                    // TypeSymbol, so it cannot be added to this ModuleInfo the same way, and no
                    // circular-import cell in this plan's scope exercises it. Out of scope here.
            }
        }

        _logger.LogDebug($"[ModuleLoader] Created stub for {Path.GetFileName(modulePath)} with {moduleInfo.ExportedSymbols.Count} type declarations");

        return moduleInfo;
    }

    private bool IsModuleInChain(string modulePath)
    {
        lock (_importChainLock)
        {
            return _importChain.Any(e => e.ModulePath == modulePath);
        }
    }

    private string FormatCircularImportChain(string cycleStartModule)
    {
        lock (_importChainLock)
        {
            var chain = new System.Text.StringBuilder();
            chain.AppendLine("Circular import detected:");

            var entries = _importChain.Reverse().ToList();
            var cycleStartIndex = entries.FindIndex(e => e.ModulePath == cycleStartModule);

            for (int i = cycleStartIndex; i < entries.Count; i++)
            {
                var entry = entries[i];
                chain.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"  -> {Path.GetFileName(entry.ModulePath)}");
            }

            chain.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"  -> {Path.GetFileName(cycleStartModule)} (cycle)");

            return chain.ToString().TrimEnd();
        }
    }

    private void AddError(string message, int? line, int? column, string? code = null)
    {
        var errorMessage = CurrentModulePath != null
            ? $"{message} (in {Path.GetFileName(CurrentModulePath)})"
            : message;
        _diagnostics.AddPhaseError(errorMessage, CompilerPhase.ImportResolution,
            line: line, column: column, filePath: CurrentModulePath, code: code);
    }
}
