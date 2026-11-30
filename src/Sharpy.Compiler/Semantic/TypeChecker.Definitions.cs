using System.Collections.Immutable;
using System.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Semantic.Registry;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic;

/// <summary>
/// TypeChecker partial class: Type definition checking (functions, classes, structs, interfaces, enums)
/// </summary>
internal partial class TypeChecker
{
    /// <summary>
    /// Pre-pass: resolve parameter and return types for a module-level function
    /// so forward references from class methods see resolved types instead of Unknown.
    /// Only resolves type annotations — does not check the function body.
    /// </summary>
    private void ResolveModuleFunctionSignature(FunctionDef functionDef)
    {
        // The symbol declared for THIS def, never one found by name alone (#2250).
        var functionSymbol = LookupFunctionSymbol(functionDef);
        if (functionSymbol == null)
            return;

        ResolveFunctionSignatureInto(functionSymbol, functionDef);
    }

    /// <summary>
    /// Pre-pass: resolve parameter and return types for all methods of a class so that
    /// forward references between methods (e.g., __init__ calling a method declared later
    /// in the body) see resolved types instead of Unknown. Without this, the type checker
    /// processes method bodies in declaration order, so a call to a method defined later
    /// reads a null/Unknown return type and produces an internal error (SPY0907).
    /// Must run after _currentClass is set so LookupFunctionSymbol resolves class members.
    /// </summary>
    private void ResolveClassMethodSignatures(IReadOnlyList<Statement> body)
    {
        foreach (var statement in body)
        {
            if (statement is FunctionDef methodDef)
            {
                var methodSymbol = LookupFunctionSymbol(methodDef);
                if (methodSymbol != null)
                    ResolveFunctionSignatureInto(methodSymbol, methodDef);
            }
        }
    }

    /// <summary>
    /// Resolves a function/method symbol's parameter and return types from its
    /// annotations and writes them onto the symbol in-place. Shared by the module-level
    /// and class-method signature pre-passes. The 'self' parameter is left untouched —
    /// it is typed as the enclosing class when the method body is checked.
    /// </summary>
    private void ResolveFunctionSignatureInto(FunctionSymbol functionSymbol, FunctionDef functionDef)
    {
        // Enter a temporary scope for generic type parameters
        _symbolTable.EnterScope($"pre-pass:{functionDef.Name}");

        foreach (var typeParam in functionDef.TypeParameters)
        {
            var typeParamSymbol = new TypeParameterSymbol
            {
                Name = typeParam.Name,
                Kind = SymbolKind.TypeParameter,
                DeclaringType = null,
                Constraints = typeParam.Constraints,
                Variance = typeParam.Variance,
                DeclarationLine = typeParam.LineStart,
                DeclarationColumn = typeParam.ColumnStart,
                NameDeclarationLine = typeParam.LineStart,
                NameDeclarationColumn = typeParam.ColumnStart
            };
            _symbolTable.Define(typeParamSymbol);
        }

        // Set static context for Self type validation before resolving types, mirroring
        // CheckFunction. A method is static if it has @static or no self parameter.
        // This must match the body-check path so the (cached) Self resolution emits the
        // correct diagnostic exactly once.
        bool isStaticMethod = _currentClass != null &&
            (functionDef.Decorators.Any(d => d.Name == DecoratorNames.Static) ||
             functionDef.Parameters.Length == 0 ||
             functionDef.Parameters[0].Name != PythonNames.Self);
        _typeResolver.SetIsStaticContext(isStaticMethod);

        // Resolve return type from annotation
        var returnType = _typeResolver.ResolveTypeAnnotation(functionDef.ReturnType, AnnotationPosition.Return);
        if (functionDef.Name == DunderNames.Init)
        {
            returnType = SemanticType.Void;
        }
        else if (returnType == SemanticType.Unknown && functionDef.ReturnType == null)
        {
            returnType = SemanticType.Void;
        }

        // Resolve parameter types from annotations (skip 'self' — it is typed during
        // body checking against the enclosing class).
        for (int i = 0; i < functionDef.Parameters.Length; i++)
        {
            var param = functionDef.Parameters[i];
            if (param.Name == PythonNames.Self)
                continue;
            var paramType = _typeResolver.ResolveTypeAnnotation(param.Type, AnnotationPosition.Value);
            if (param.Type == null)
            {
                paramType = SemanticType.Unknown;
            }
            if (i < functionSymbol.Parameters.Count)
            {
                functionSymbol.ReplaceParameter(i, functionSymbol.Parameters[i] with { Type = paramType });
            }
        }

        _typeResolver.SetIsStaticContext(false);

        // Mutate the function symbol in-place so that all scopes referencing
        // this symbol (e.g., importing module scopes) see the updated return type.
        // Using `with` would create a new record, breaking reference sharing.
        functionSymbol.ReturnType = returnType;

        // The body-derived signature facts, as the visit derives them (ProcessGeneratorMetadata,
        // ProcessAsyncMetadata), so a use above the def — or above its class, which D2 types before
        // any body (plan-777361, #2249) — reads what a use below it reads. The visit re-derives each
        // after UpdateFunctionSymbol clobbers the return type back to the annotation's, so this is
        // idempotent-by-clobber — no skip guard.
        // Generator: every def whose body yields. A non-dunder's return type is wrapped so callers see
        // IEnumerable<T>/IAsyncEnumerable<T>; a dunder (`__iter__`, `__reversed__`) keeps its element
        // type, which SynthesisAnalyzer and the iteration arms read beside IsGenerator.
        var isGenerator = ContainsYield(functionDef.Body);
        if (isGenerator)
        {
            functionSymbol.IsGenerator = true;
            if (!DunderDetector.IsDunderMethod(functionDef.Name) && returnType is not (VoidType or UnknownType))
            {
                var enumerableName = functionDef.IsAsync
                    ? CSharpTypeNames.IAsyncEnumerable
                    : CSharpTypeNames.IEnumerable;
                functionSymbol.ReturnType = new GenericType
                {
                    Name = enumerableName,
                    TypeArguments = new List<SemanticType> { returnType }
                };
            }
        }

        // Async: every async def but `__init__` (refused at the visit), a dunder included; a
        // non-generator's return type is a Task, `-> None` a result-less one.
        if (functionDef.IsAsync && functionDef.Name != DunderNames.Init)
        {
            functionSymbol.IsAsync = true;
            if (!isGenerator)
            {
                functionSymbol.ReturnType = new TaskType
                {
                    ResultType = returnType is VoidType or UnknownType ? null : returnType
                };
            }
        }

        _symbolTable.ExitScope();
    }

    private void CheckFunction(FunctionDef functionDef)
    {
        _logger.LogDebug($"Type checking function: {functionDef.Name}");

        // A def NameResolver did not declare declares its OWN symbol here, in the scope it appears in.
        // NameResolver walks only the direct members of a module or type body, so a def nested in a
        // function — or inside a block (try/if/for/while/with/match) at module or class level — has no
        // symbol yet. Without this, the lookup below found whatever the name already meant: for a
        // builtin's name inside a `try:` body that was the MASTER registry's symbol, which the
        // signature writes then retyped for every later document on the same CompilerApi (#2250).
        if (AtNonDeclaringPosition)
        {
            var existingSymbol = _symbolTable.Lookup(functionDef.Name, searchParents: false);
            if (existingSymbol == null)
            {
                var parameters = functionDef.Parameters.Select(p => new ParameterSymbol
                {
                    Name = p.Name,
                    IsNameBacktickEscaped = p.IsNameBacktickEscaped,
                    Type = SemanticType.Unknown,
                    HasDefault = p.DefaultValue != null,
                    DefaultValue = p.DefaultValue,
                    IsVariadic = p.IsVariadic,
                    IsPositionalOnly = p.Kind == ParameterKind.PositionalOnly,
                    IsKeywordOnly = p.Kind == ParameterKind.KeywordOnly,
                    Modifier = p.Modifier
                }).ToList();

                var nestedFuncSymbol = new FunctionSymbol
                {
                    Name = functionDef.Name,
                    Kind = SymbolKind.Function,
                    IsNameBacktickEscaped = functionDef.IsNameBacktickEscaped,
                    AccessLevel = AccessLevel.Private,
                    Parameters = parameters,
                    TypeParameters = functionDef.TypeParameters.ToList(),
                    DeclarationSpan = functionDef.Span,
                    DeclarationLine = functionDef.LineStart,
                    DeclarationColumn = functionDef.ColumnStart,
                    NameDeclarationLine = functionDef.NameLineStart,
                    NameDeclarationColumn = functionDef.NameColumnStart,
                    NameDeclarationColumnEnd = functionDef.NameColumnEnd,
                    Documentation = functionDef.DocString
                };

                _symbolTable.Define(nestedFuncSymbol);
            }
        }

        // Look up the function symbol to update its types
        var functionSymbol = LookupFunctionSymbol(functionDef);

        // Enter function scope FIRST so we can register type parameters before resolving types
        _symbolTable.EnterScope($"function:{functionDef.Name}");

        // Enter an isolated narrowing scope for this function.
        // Type narrowings from the enclosing scope should NOT be visible inside this function,
        // because nested functions can be called later when the narrowing condition no longer holds.
        // This is control-flow narrowing isolation, not lexical scoping.
        using var _ = _narrowingContext.EnterIsolatedScope();

        ValidateTypeParameterDefaultOrdering(functionDef.TypeParameters);

        // Register type parameters for generic functions so they can be resolved in parameter/return types
        foreach (var typeParam in functionDef.TypeParameters)
        {
            var typeParamSymbol = new TypeParameterSymbol
            {
                Name = typeParam.Name,
                Kind = SymbolKind.TypeParameter,
                DeclaringType = null,  // No declaring type for standalone generic functions
                Constraints = typeParam.Constraints,
                Variance = typeParam.Variance,
                DeclarationLine = typeParam.LineStart,
                DeclarationColumn = typeParam.ColumnStart,
                NameDeclarationLine = typeParam.LineStart,
                NameDeclarationColumn = typeParam.ColumnStart
            };
            _symbolTable.Define(typeParamSymbol);
        }

        // Detect bracket attributes that are source generators (module-level functions only)
        if (_currentClass == null && _currentFunctionReturnType == null)
            DetectGeneratorAttributes(functionDef);

        // Set static context for Self type validation before resolving types.
        // A method is static if it has @static decorator or doesn't have a self parameter.
        bool isStaticMethod = _currentClass != null &&
            (functionDef.Decorators.Any(d => d.Name == DecoratorNames.Static) ||
             functionDef.Parameters.Length == 0 ||
             functionDef.Parameters[0].Name != PythonNames.Self);
        _typeResolver.SetIsStaticContext(isStaticMethod);

        // Resolve return type AFTER type parameters are registered
        var returnType = ResolveReturnType(functionDef);

        // Save and set method context for super() validation and nested function restore
        var previousFunctionReturnType = _currentFunctionReturnType;
        _currentFunctionReturnType = returnType;

        var previousMethodName = _currentMethodName;
        var previousMethodSymbol = _currentMethodSymbol;
        var previousMethodIsOverride = _currentMethodIsOverride;
        var previousMethodIsDunder = _currentMethodIsDunder;
        var previousControlFlowDepth = _controlFlowDepth;
        var previousSuperInitCalled = _superInitCalled;
        var previousSelfInitCalled = _selfInitCalled;
        var previousHoistedInitializerCall = _hoistedInitializerCall;
        var previousHoistedInitializerCallRepeated = _hoistedInitializerCallRepeated;

        _currentMethodName = functionDef.Name;
        _currentMethodSymbol = functionSymbol;
        _currentMethodIsOverride = functionDef.Decorators.Any(d => d.Name == DecoratorNames.Override)
            || (_currentClass != null && IsDunderMethod(functionDef.Name)
                && ProtocolRegistry.IsObjectOverrideDunder(functionDef.Name));
        _currentMethodIsDunder = IsDunderMethod(functionDef.Name);
        _controlFlowDepth = 0;
        _superInitCalled = false;
        _selfInitCalled = false;
        _hoistedInitializerCall = null;
        _hoistedInitializerCallRepeated = false;
        if (_currentClass != null && functionDef.Name == DunderNames.Init)
        {
            var hoistedIndex = AstHelper.FindConstructorInitializerIndex(functionDef.Body);
            if (hoistedIndex >= 0
                && AstHelper.TryGetConstructorInitializerCall(functionDef.Body[hoistedIndex], out var hoisted, out var _))
                _hoistedInitializerCall = hoisted;
        }

        // Validate override requirements and abstract method constraints
        ValidateOverrideRequirements(functionDef);

        // Validate self parameter for instance methods
        ValidateSelfParameter(functionDef);

        // Validate parameter ordering and register parameters in scope
        RegisterFunctionParameters(functionDef, functionSymbol);

        var previousFunctionTypeParametersInScope = _functionTypeParametersInScope;
        _functionTypeParametersInScope = _functionTypeParametersInScope.Union(
            functionSymbol?.TypeParameters.Select(tp => tp.Name) ?? Enumerable.Empty<string>());

        // Update function symbol return type and sync with owning TypeSymbol
        UpdateFunctionSymbol(functionDef, functionSymbol, returnType);

        // Save and set async/generator flags before body checking
        var previousIsAsync = _currentFunctionIsAsync;
        _currentFunctionIsAsync = functionDef.IsAsync;

        var previousIsGenerator = _currentFunctionIsGenerator;
        var isGenerator = ContainsYield(functionDef.Body);
        _currentFunctionIsGenerator = isGenerator;

        // Async constructors are not supported (C# constructors cannot be async)
        if (functionDef.IsAsync && functionDef.Name == DunderNames.Init)
        {
            AddError(
                "Constructors cannot be declared as 'async'; remove 'async' from '__init__'",
                functionDef.LineStart, functionDef.ColumnStart,
                code: DiagnosticCodes.Semantic.UnsupportedFeature,
                span: functionDef.Span);
        }

        // Compute statement-level narrowing facts for this function body (#1042). Each function is its
        // own CFG, so control-flow narrowings never leak across function boundaries — this is the
        // dataflow equivalent of the isolated narrowing scope entered above.
        var previousFlow = _narrowingFlow;
        var previousFacts = _currentFacts;
        _narrowingFlow = ComputeNarrowingFlow(functionDef);
        _currentFacts = System.Array.Empty<Analysis.ControlFlow.NarrowingFact>();

        // Check function body. A @test-decorated body's `assert` statements are rewritten wholesale
        // into xUnit assertions by the emitter, so the type-test classifier steps aside inside them
        // (see _testAssertTest). Nested functions inherit the flag, mirroring how the emitter's
        // _isInTestFunction propagates through nested generation.
        //
        // Python class-scope rule (#1786, R-Y): class-body names are invisible by bare name inside
        // function bodies. Nothing is set here — the rule is a property of the scope chain, decided
        // in Scope.ResolveName, so every lookup from inside this `function:` scope inherits it.
        using (ScopedValue.Push(ref _inTestFunction,
                   _inTestFunction || functionDef.Decorators.Any(DecoratorNames.IsTestDecorator)))
        {
            foreach (var statement in functionDef.Body)
            {
                CheckStatement(statement);
            }
        }

        if (_currentClass != null && functionDef.Name == DunderNames.Init)
            ValidateConstructorInitializerPosition(functionDef);

        _narrowingFlow = previousFlow;
        _currentFacts = previousFacts;

        // Mark generator/async metadata and wrap return types
        ProcessGeneratorMetadata(functionDef, functionSymbol, isGenerator);
        ProcessAsyncMetadata(functionDef, functionSymbol, isGenerator);

        // Mark memoization decorator metadata (@lru_cache, @cache)
        ProcessCacheMetadata(functionDef, functionSymbol);

        // Detect an override of a CLR-backed base member (#1122) so codegen emits `override`.
        ProcessClrOverrideMetadata(functionDef);

        // Restore previous method context
        _currentMethodName = previousMethodName;
        _currentMethodSymbol = previousMethodSymbol;
        _currentMethodIsOverride = previousMethodIsOverride;
        _currentMethodIsDunder = previousMethodIsDunder;
        _currentFunctionIsGenerator = previousIsGenerator;
        _currentFunctionIsAsync = previousIsAsync;
        _controlFlowDepth = previousControlFlowDepth;
        _superInitCalled = previousSuperInitCalled;
        _selfInitCalled = previousSelfInitCalled;
        _hoistedInitializerCall = previousHoistedInitializerCall;
        _hoistedInitializerCallRepeated = previousHoistedInitializerCallRepeated;

        _symbolTable.ExitScope();
        _currentFunctionReturnType = previousFunctionReturnType;
        _functionTypeParametersInScope = previousFunctionTypeParametersInScope;
        _typeResolver.SetIsStaticContext(false);
    }

    /// <summary>
    /// Look up the function symbol for a FunctionDef — from the class's Methods/Constructors
    /// list for class methods, or from the symbol table for top-level functions.
    /// Nested functions inside class methods are looked up from the symbol table
    /// (they're registered there, not in the class methods list).
    /// </summary>
    private FunctionSymbol? LookupFunctionSymbol(FunctionDef functionDef)
    {
        if (_currentClass != null)
        {
            if (functionDef.Name == DunderNames.Init)
            {
                // Find the matching constructor by declaration line number
                // This uniquely identifies which overload we're checking
                return _currentClass.Constructors
                    .FirstOrDefault(c => c.DeclarationLine == functionDef.LineStart);
            }
            else
            {
                // Find the method in the class's Methods list by name and line number
                var classMethod = _currentClass.Methods
                    .FirstOrDefault(m => m.Name == functionDef.Name && m.DeclarationLine == functionDef.LineStart);
                if (classMethod != null)
                    return classMethod;

                // Not found in class methods — this is a nested function inside a class method.
                // Fall through to symbol table lookup below.
            }
        }

        // For top-level/nested functions, look up from symbol table.
        // When the function is overloaded, the symbol table only holds the first
        // overload, so resolve the specific symbol by declaration line.
        //
        // A name lookup answers with whatever the name MEANS here, which is not necessarily the
        // symbol this definition declared: when nothing declared one (a def NameResolver does not
        // walk), it is the enclosing binding — for a builtin's name, the master BuiltinRegistry's
        // symbol, shared by every analysis on the CompilerApi (#2250). Every caller writes the
        // signature onto what this returns, so it returns only the symbol declared AT this def.
        var overloads = _symbolTable.LookupFunctionOverloads(functionDef.Name);
        var candidate = overloads is { Count: > 1 }
            ? overloads.FirstOrDefault(o => o.DeclarationLine == functionDef.LineStart)
            : _symbolTable.LookupFunction(functionDef.Name);
        return candidate is not null && IsDeclaredBy(candidate, functionDef) ? candidate : null;
    }

    /// <summary>
    /// The symbol the generator/async/cache metadata passes mark, when the def is not a method of the
    /// current class: the symbol declared for this def (<see cref="LookupFunctionSymbol"/>) — never a
    /// same-named symbol it did not declare (#2250). A constructor is not a target: these passes never
    /// reached one by name, and <see cref="LookupFunctionSymbol"/>'s constructor arm must not make them.
    /// </summary>
    private FunctionSymbol? LookupMetadataTarget(FunctionDef functionDef)
        => _currentClass != null && functionDef.Name == DunderNames.Init ? null : LookupFunctionSymbol(functionDef);

    /// <summary>
    /// True when <paramref name="symbol"/> is the symbol declared for <paramref name="functionDef"/>
    /// in this compilation — the one a signature write may target. Both declaring sites
    /// (<c>NameResolver.ResolveFunctionDeclaration</c> and <see cref="CheckFunction"/>'s local
    /// declaration) stamp the definition's span; a builtin, an imported symbol or an enclosing
    /// definition of the same name carries another span or none (#2250). A definition built without
    /// a span (a synthesized AST) is matched by its start position, which both sites also stamp.
    /// </summary>
    private bool IsDeclaredBy(Symbol symbol, Statement definition)
        => !_symbolTable.BuiltinRegistry.IsBuiltinSymbol(symbol) && symbol.IsDeclaredAt(definition);

    /// <summary>
    /// The symbol declared FOR this type definition (class, struct, interface, union, delegate) —
    /// the one its checker writes fields, properties, constructors, dataclass facts and member types
    /// onto — or null when nothing declared one (#2250).
    /// </summary>
    /// <remarks>
    /// <para>
    /// NameResolver declares the type definitions of a module body and of a type body (nested types,
    /// which the host's checker re-registers in the host's scope). A type definition anywhere else —
    /// in a function body, or inside a block (<c>if</c>/<c>for</c>/<c>while</c>/<c>try</c>/<c>with</c>/
    /// <c>match</c>) — has no symbol: C# has no local types, so it is refused by
    /// <c>DeclarationPositionValidator</c> (SPY0708) and declined here
    /// (<see cref="SkipUndeclaredTypeDefinition"/>), never emitted. A bare name lookup there answered
    /// with whatever the name already meant — the master BuiltinRegistry's <c>str</c>, shared by every
    /// analysis on a CompilerApi, or an enclosing user type of the same name — and the checker then
    /// wrote that symbol: a later document on the same CompilerApi lost its <c>SPY0203</c> on
    /// <c>s._size</c>, and a function-local <c>class Foo</c> gave the module's <c>Foo</c> a
    /// <c>_size</c> field.
    /// </para>
    /// <para>
    /// The same rule as <see cref="LookupFunctionSymbol"/>: the declaration span identifies the
    /// symbol, and a builtin never qualifies. A second definition of a name in one scope (refused by
    /// NameResolver as a duplicate) has no symbol of its own either, so it no longer writes the first.
    /// </para>
    /// </remarks>
    private TypeSymbol? LookupTypeDefinitionSymbol(Statement typeDefinition, string name)
        => _symbolTable.Lookup(name) is TypeSymbol candidate && IsDeclaredBy(candidate, typeDefinition)
            ? candidate
            : null;

    /// <summary>
    /// The checker's answer for a type definition with no symbol of its own
    /// (<see cref="LookupTypeDefinitionSymbol"/>): DECLINE, silently. Every caller returns before writing
    /// anything, so nothing is checked against a scope that is not the definition's (#2250), and no
    /// diagnostic is reported here — the verdict has one owner per cause. A type definition outside the
    /// module body or a type body is refused by <c>DeclarationPositionValidator</c> with SPY0708 (R-CS,
    /// #2063; it replaced the "symbol for 'A' not found" SPY0202 this method used to report), and a
    /// duplicate definition at a declaring position carries NameResolver's SPY0204. Should a position ever
    /// slip past the validator, the definition reaches the emitter's SPY0510 arm — loud, never silent —
    /// and <c>TypeDefinitionOwnSymbolMatrixTests</c> is the guard against that hole.
    /// </summary>
    private static void SkipUndeclaredTypeDefinition()
    {
    }

    /// <summary>
    /// Resolve the return type for a function definition from its type annotation.
    /// </summary>
    private SemanticType ResolveReturnType(FunctionDef functionDef)
    {
        var returnType = _typeResolver.ResolveTypeAnnotation(functionDef.ReturnType, AnnotationPosition.Return);

        // Special case: __init__ always returns None/void
        // (signature validation is in SignatureValidator)
        if (functionDef.Name == DunderNames.Init)
        {
            returnType = SemanticType.Void;
        }
        // Functions without explicit return type annotation default to void
        else if (returnType == SemanticType.Unknown && functionDef.ReturnType == null)
        {
            returnType = SemanticType.Void;
        }

        return returnType;
    }

    /// <summary>
    /// Validate override decorator requirements: missing @override, invalid @override target,
    /// and abstract method constraints.
    /// </summary>
    private void ValidateOverrideRequirements(FunctionDef functionDef)
    {
        // Validate @override is required when a subclass method shadows a virtual, abstract, or override base method
        var currentClassBaseType = _currentClass != null ? GetBaseType(_currentClass) : null;
        if (_currentClass != null && !_currentMethodIsOverride && currentClassBaseType != null)
        {
            var (baseMethod, baseOwner) = FindMethodInHierarchy(currentClassBaseType, functionDef.Name);
            bool? baseIsAbstract = baseMethod != null
                && (baseMethod.IsVirtual || baseMethod.IsAbstract || baseMethod.IsOverride)
                    ? baseMethod.IsAbstract
                    : null;

            // A CLR base's members are read identically on every import route (#2138): a bare
            // CLR-namespace import bridges none into the base's symbol, so the member is found by
            // the one CLR-override decision instead — @override is required either way.
            if (baseMethod == null && FindClrOverrideTarget(functionDef) is { } clrTarget)
            {
                baseIsAbstract = clrTarget.IsAbstract;
                baseOwner = clrTarget.Owner;
            }

            if (baseIsAbstract is { } isAbstract)
            {
                var methodKind = isAbstract ? "an abstract" : "a virtual";
                AddError(
                    $"Method '{functionDef.Name}' overrides {methodKind} method in base class '{baseOwner?.Name ?? currentClassBaseType.Name}' and requires the @override decorator",
                    functionDef.LineStart,
                    functionDef.ColumnStart,
                    code: DiagnosticCodes.Semantic.InvalidOverride,
                    span: functionDef.Span);
            }
        }

        // Validate @override is required when a class method shadows an interface default method
        if (_currentClass != null && !_currentMethodIsOverride && _currentClass.TypeKind != TypeKind.Interface)
        {
            foreach (var iface in GetInterfaces(_currentClass))
            {
                var ifaceMethod = iface.Methods.FirstOrDefault(m => m.Name == functionDef.Name);
                if (ifaceMethod != null && !ifaceMethod.IsAbstract)
                {
                    AddError(
                        $"Method '{functionDef.Name}' overrides a default method in interface '{iface.Name}' and requires the @override decorator",
                        functionDef.LineStart,
                        functionDef.ColumnStart,
                        code: DiagnosticCodes.Semantic.InvalidOverride,
                        span: functionDef.Span);
                    break;
                }
            }
        }

        // Validate @override is only used when base class method is virtual, abstract, or override
        if (_currentClass != null && _currentMethodIsOverride && !_currentMethodIsDunder)
        {
            var (baseMethod, baseOwner) = currentClassBaseType != null
                ? FindMethodInHierarchy(currentClassBaseType, functionDef.Name)
                : (null, null);

            // If not found in base class, also check interfaces for default methods
            if (baseMethod == null)
            {
                foreach (var iface in GetInterfaces(_currentClass))
                {
                    var ifaceMethod = iface.Methods.FirstOrDefault(m => m.Name == functionDef.Name);
                    if (ifaceMethod != null)
                    {
                        baseMethod = ifaceMethod;
                        baseOwner = iface;
                        break;
                    }
                }
            }

            // A CLR base whose members are not bridged (a bare CLR-namespace import) is read through
            // the one CLR-override decision (#2138): `compare` finds `Comparer<T>.Compare`.
            bool overridesClrMember = baseMethod == null && FindClrOverrideTarget(functionDef) != null;

            if (overridesClrMember)
            {
                // Accepted: the method overrides an abstract/virtual CLR-base member.
            }
            else if (baseMethod == null)
            {
                // No matching method in base class or interfaces
                AddError(
                    $"Method '{functionDef.Name}' is marked @override but no matching method exists in base class",
                    functionDef.LineStart,
                    functionDef.ColumnStart,
                    code: DiagnosticCodes.Semantic.InvalidOverride,
                    span: functionDef.Span);
            }
            else if (!baseMethod.IsVirtual && !baseMethod.IsAbstract && !baseMethod.IsOverride)
            {
                // Check if the base owner is an interface - interface methods are implicitly abstract
                bool isInterfaceMethod = baseOwner?.TypeKind == TypeKind.Interface;

                // Also check if the base class method implements an interface method,
                // which makes it implicitly virtual in the generated C#
                if (!isInterfaceMethod && baseOwner != null)
                {
                    foreach (var iface in GetInterfaces(baseOwner))
                    {
                        if (iface.Methods.Any(m => m.Name == functionDef.Name))
                        {
                            isInterfaceMethod = true;
                            break;
                        }
                    }
                }

                if (!isInterfaceMethod)
                {
                    // Base method exists but is not virtual/abstract/override
                    AddError(
                        $"Cannot override '{functionDef.Name}' because the base class method in '{baseOwner?.Name}' is not marked @virtual or @abstract. Add @virtual to the method in the base class.",
                        functionDef.LineStart,
                        functionDef.ColumnStart,
                        code: DiagnosticCodes.Semantic.InvalidOverride,
                        span: functionDef.Span);
                }
            }

            // A mixed-escape override emits a different C# name than the member it overrides
            // (#2033): refused by name here rather than as CS0115 behind SPY0908.
            if (baseMethod != null && baseOwner?.ClrType == null
                && Shared.MemberClassification.MethodSpellingsDiffer(
                    functionDef.Name, baseMethod.IsNameBacktickEscaped, functionDef.IsNameBacktickEscaped))
            {
                AddError(
                    $"Method {Shared.MemberClassification.Spelling(functionDef.Name, functionDef.IsNameBacktickEscaped)} "
                    + $"overrides '{baseOwner?.Name}.{functionDef.Name}', which is declared as "
                    + $"{Shared.MemberClassification.Spelling(baseMethod.Name, baseMethod.IsNameBacktickEscaped)}; "
                    + "implement it with the same spelling",
                    functionDef.LineStart,
                    functionDef.ColumnStart,
                    code: DiagnosticCodes.Semantic.InvalidOverride,
                    span: functionDef.Span);
            }
        }

        // Determine if method is abstract:
        // 1. Has @abstract decorator explicitly, OR
        // 2. Is in an @abstract class AND has ellipsis body (implicit abstract)
        bool hasAbstractDecorator = Shared.MemberClassification.HasAbstractDecorator(functionDef.Decorators);
        bool isInAbstractClass = _currentClass?.IsAbstract == true;
        bool hasEllipsisBody = AstHelper.IsEllipsisStubBody(functionDef.Body);

        bool isAbstractMethod = hasAbstractDecorator || (isInAbstractClass && hasEllipsisBody);

        // Validation
        if (hasAbstractDecorator && !hasEllipsisBody)
        {
            AddError($"Abstract method '{functionDef.Name}' must have '...' as its body",
                functionDef.LineStart, functionDef.ColumnStart, code: DiagnosticCodes.Semantic.MissingMethodBody,
                span: functionDef.Span);
        }

        // "@abstract member in a non-abstract class" is AbstractMemberValidator's rule (SPY0493,
        // Order 146). It used to be reported here as well, under SPY0247 — one rule, two
        // diagnostics at the same position (#1414). The validator is the right owner: it covers
        // methods, properties AND events, where this arm only ever saw methods, so keeping this
        // one made the method cell inconsistent with its own siblings.
        //
        // The arm above stays. "@abstract without a '...' body" is a different rule and is
        // genuinely MissingMethodBody, which is what keeps SPY0247 Active.

        // Note: Ellipsis body in concrete class is valid (generates NotImplementedException)
        // So we don't error on that case - it generates a stub that throws at runtime
    }

    /// <summary>
    /// Validate self parameter for instance methods.
    /// In Sharpy, methods without 'self' as the first parameter are treated as static methods.
    /// </summary>
    private void ValidateSelfParameter(FunctionDef functionDef)
    {
        if (_currentClass == null)
            return;

        // Check if this is a static method (explicitly decorated OR no self parameter)
        bool hasStaticDecorator = functionDef.Decorators.Any(d =>
            d.Name == DecoratorNames.Static);

        bool hasSelfParameter = functionDef.Parameters.Length > 0 &&
            functionDef.Parameters[0].Name == PythonNames.Self;

        // Method is static if it has decorator OR doesn't have self parameter
        // No error needed - code generator will make it static
        if (!hasStaticDecorator && !hasSelfParameter)
        {
            // This is implicitly a static method - valid, no error
        }
        else if (hasSelfParameter && hasStaticDecorator)
        {
            // Warning: static decorator with self parameter - self will be ignored
            // This is allowed but could be confusing
        }
        // Instance methods with self are valid - no action needed
    }

    /// <summary>
    /// Validate parameter ordering (non-default cannot follow default) and register
    /// all parameters in scope, updating the function symbol's parameter types.
    /// </summary>
    private void RegisterFunctionParameters(FunctionDef functionDef, FunctionSymbol? functionSymbol)
    {
        // Python refuses `def f(b, b)` outright — `SyntaxError: duplicate argument 'b' in function
        // definition` — and so does C# (CS0100). Nothing here did, so the duplicate reached codegen
        // and Roslyn reported "The parameter name 'b' is a duplicate" against generated C# the user
        // never wrote (#1486, the #1035 class). Both axioms point the same way, so this is a
        // conflict-free error rather than a judgement call.
        var seenParameterNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var param in functionDef.Parameters)
        {
            if (!string.IsNullOrEmpty(param.Name) && !seenParameterNames.Add(param.Name))
            {
                AddError($"Duplicate parameter name '{param.Name}'",
                    param.LineStart, param.ColumnStart, code: DiagnosticCodes.Semantic.DuplicateParameter,
                    span: param.Span);
            }
        }

        // Validate parameter ordering: non-default parameters cannot follow default parameters
        // Keyword-only params (after * or *args) reset the default tracking since they
        // may be required even when previous normal/positional-only params have defaults
        bool hasSeenDefault = false;
        for (int i = 0; i < functionDef.Parameters.Length; i++)
        {
            var param = functionDef.Parameters[i];

            // Keyword-only zone resets the default tracking
            if (param.Kind == Parser.Ast.ParameterKind.KeywordOnly)
            {
                hasSeenDefault = false;
            }

            // Variadic parameters don't participate in default ordering validation
            if (param.IsVariadic)
                continue;

            if (param.DefaultValue != null)
            {
                hasSeenDefault = true;
            }
            else if (hasSeenDefault)
            {
                AddError($"Non-default parameter '{param.Name}' cannot follow default parameters",
                    param.LineStart, param.ColumnStart, code: DiagnosticCodes.Semantic.DuplicateParameter,
                    span: param.Span);
            }
        }

        // Default parameter validation is handled by ConstantPositionValidator in the validation pipeline

        // Register parameters in scope and update the function symbol's parameter types
        for (int i = 0; i < functionDef.Parameters.Length; i++)
        {
            var param = functionDef.Parameters[i];
            var paramType = _typeResolver.ResolveTypeAnnotation(param.Type, AnnotationPosition.Value);

            // Special handling for 'self' parameter in methods
            if (i == 0 && param.Name == PythonNames.Self && _currentClass != null)
            {
                paramType = new UserDefinedType { Name = _currentClass.Name, Symbol = _currentClass };
            }
            else if (param.Type == null)
            {
                // Require type annotations on all parameters except 'self'
                AddError($"Parameter '{param.Name}' requires a type annotation",
                    param.LineStart, param.ColumnStart, code: DiagnosticCodes.Semantic.MissingTypeAnnotation,
                    span: param.Span);
            }

            if (param.Modifier != Parser.Ast.ParameterModifier.None)
            {
                if (param.DefaultValue != null)
                {
                    AddError($"Parameter '{param.Name}' with '{param.Modifier.ToString().ToLowerInvariant()}' modifier cannot have a default value",
                        param.LineStart, param.ColumnStart, code: DiagnosticCodes.Semantic.ModifierWithDefault,
                        span: param.Span);
                }
                if (param.IsVariadic)
                {
                    AddError($"Variadic parameter '{param.Name}' cannot have a '{param.Modifier.ToString().ToLowerInvariant()}' modifier",
                        param.LineStart, param.ColumnStart, code: DiagnosticCodes.Semantic.ModifierWithVariadic,
                        span: param.Span);
                }
            }

            // Variadic *args: T binds as array[T] inside the function body (#1292).
            // The element type is the user-declared annotation; the outer array is the
            // spec's promise (function_variadic_arguments.md:9) — matches params T[] backing.
            var effectiveType = param.IsVariadic && paramType is not UnknownType
                ? new GenericType { Name = BuiltinNames.Array, TypeArguments = new List<SemanticType> { paramType } }
                : paramType;

            var paramSymbol = new VariableSymbol
            {
                Name = param.Name,
                Kind = SymbolKind.Parameter,
                Type = effectiveType,
                IsParameter = true,
                ParameterModifier = param.Modifier,
                // A parameter is a value-position binding like any other, and the escape is part of
                // its identity. Without this, `` def f(`int`: T) `` bound the bare `int` inside the
                // body to the parameter and the call ran it — silently, since both spellings mangle
                // to the same C# name (#1326).
                IsNameBacktickEscaped = param.IsNameBacktickEscaped,
                // These four were explicitly null — the one construction site in this file that
                // threw its node's positions away. A parameter symbol with no position is a symbol
                // rename cannot reach: RenameHandler bails on `DeclaringFilePath == null &&
                // DeclarationSpan == null` before any resolution arm runs, so renaming a parameter
                // produced zero edits even from a reference cursor (#1359).
                // Declaration = statement start (the `*` of `*args`); NameDeclaration = the name
                // token, so an edit lands on `args` and leaves the star alone.
                DeclarationLine = param.LineStart,
                DeclarationColumn = param.ColumnStart,
                NameDeclarationLine = param.NameLineStart,
                NameDeclarationColumn = param.NameColumnStart,
                NameDeclarationColumnEnd = param.NameColumnEnd,
                DeclarationSpan = param.Span,
                DeclaringFilePath = _currentFilePath
            };
            _symbolTable.Define(paramSymbol);
            _semanticInfo.SetParameterSymbol(param, paramSymbol);
            SemanticBinding.SetVariableType(paramSymbol, effectiveType);

            // The CLR array backing applies to the outer sequence (#1292), not the element.
            if (param.IsVariadic)
                _listBackingKinds[paramSymbol] = ListBackingKind.ClrArray;
            else if (paramType is GenericType { Name: BuiltinNames.List })
                _listBackingKinds[paramSymbol] = ListBackingKind.SharpyList;

            // Update the function symbol's parameter type
            if (functionSymbol != null && i < functionSymbol.Parameters.Count)
            {
                functionSymbol.ReplaceParameter(i, functionSymbol.Parameters[i] with { Type = paramType });
            }

            if (param.DefaultValue != null)
            {
                // An EAGER default (`x = expr`) belongs to the SIGNATURE, and C# resolves a
                // signature in the scope that declares the function — a method's default sees the
                // class body, its body does not (#1786, R-Y; the signature-position axis).
                // Resolving it in the declaring scope is what makes that true of the scope CHAIN,
                // so the walk needs no mode: the chain runs class body → module, with this
                // function's own scope suspended. Python agrees — a default evaluates in the
                // enclosing scope, so an earlier parameter is not in scope for it.
                //
                // A LATE-BOUND default (`x => expr`, PEP 671) is the opposite: it is evaluated at
                // CALL time, inside the body, and referring to an earlier parameter is the point
                // of the feature (`def f(x: int, y: int => x + 1)`). It resolves in the function
                // scope, where the class body is correctly invisible.
                //
                // An eager default in a METHOD therefore resolves a bare class-body sibling as a C#
                // parameter default does: a const only (P21h D8, TypeChecker.ClassScopeRule).
                SemanticType defaultType;
                using (_symbolTable.ResolveInDeclaringScope(enabled: !param.IsLateBound))
                using (ScopedValue.Push(ref _initializerOwner, ParameterDefaultReader(param, functionDef)))
                {
                    using (EnterStore(StorePosition.ParameterDefault, paramType, param.DefaultValue))
                        defaultType = CheckExpression(param.DefaultValue);
                    if (paramType is not UnknownType)
                    {
                        CheckStore(StorePosition.ParameterDefault, param.DefaultValue, defaultType, paramType,
                            param.DefaultValue, param.DefaultValue?.Span);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Writes the checked return type onto the function symbol.
    /// </summary>
    /// <remarks>
    /// <para>
    /// In place, not through a <c>with</c> expression — the same rule
    /// <see cref="ResolveFunctionSignatureInto"/> already states for the signature pre-pass: a clone
    /// is a SECOND representation of one declaration, and every holder of the pre-update reference
    /// keeps reading the old one. The holders are not hypothetical: an importing module's scope
    /// binds this object in Phase 4, before this runs in Phase 5, so the clone left
    /// <c>from lib import parse</c> naming a different object from <c>lib</c>'s own <c>parse</c>
    /// while both were the compilation's own symbols (#1491). It also cost a six-way manual sync
    /// back into <c>Methods</c>/<c>Constructors</c>/<c>MethodOverloads</c>/<c>OperatorMethods</c>/
    /// <c>ProtocolMethods</c> and the module overload list, each of which is now identity by
    /// construction. <see cref="FunctionSymbol.ReturnType"/> is <c>internal set</c> precisely so
    /// this is expressible, and the generator/async/cache passes below already mutate the same
    /// object the same way.
    /// </para>
    /// </remarks>
    private void UpdateFunctionSymbol(FunctionDef functionDef, FunctionSymbol? functionSymbol, SemanticType returnType)
    {
        if (functionSymbol == null)
            return;

        functionSymbol.ReturnType = returnType;

        // Key the definition node to the symbol so the declaration itself resolves — a nested def
        // nothing calls is in no reference collection and not in module scope, so the
        // name-and-position scan cannot find it at all (#1232).
        _semanticInfo.SetFunctionDeclarationSymbol(functionDef, functionSymbol);
    }

    /// <summary>
    /// Mark generator metadata on the function and wrap the return type
    /// so callers see IEnumerable&lt;T&gt;/IAsyncEnumerable&lt;T&gt;.
    /// </summary>
    private void ProcessGeneratorMetadata(FunctionDef functionDef, FunctionSymbol? functionSymbol, bool isGenerator)
    {
        if (!isGenerator)
            return;

        _semanticInfo.MarkAsGenerator(functionDef);
        if (functionSymbol == null)
            return;

        // For class methods, look up the current symbol from the TypeSymbol's Methods list,
        // because the TypeChecker creates a new class scope (NameResolver's scope was popped),
        // so the symbol table doesn't contain the method. The Methods list has the
        // updatedSymbol (from the return type update), which is also the same
        // reference stored in ProtocolMethods/OperatorMethods.
        // Otherwise the symbol declared for this def (LookupMetadataTarget) — never a same-named
        // symbol the def did not declare, such as a master builtin (#2250).
        var currentSymbol = _currentClass?.Methods.FirstOrDefault(m => m.Name == functionDef.Name && m.DeclarationLine == functionDef.LineStart)
            ?? LookupMetadataTarget(functionDef);
        Debug.Assert(currentSymbol != null, $"Generator function '{functionDef.Name}' not found in Methods list or SymbolTable");
        if (currentSymbol != null)
        {
            currentSymbol.IsGenerator = true;

            // For non-dunder generators (standalone functions and regular class methods),
            // wrap the return type so callers see IEnumerable<T>/IAsyncEnumerable<T> instead of T.
            // Dunder methods (__iter__, __reversed__) keep their element type as ReturnType
            // because SynthesisAnalyzer reads it to determine interface type arguments,
            // and codegen handles the wrapping independently via AST annotations.
            var isDunder = DunderDetector.IsDunderMethod(functionDef.Name);
            if (!isDunder && currentSymbol.ReturnType is not (VoidType or UnknownType))
            {
                var enumerableName = functionDef.IsAsync
                    ? Shared.CSharpTypeNames.IAsyncEnumerable
                    : Shared.CSharpTypeNames.IEnumerable;
                currentSymbol.ReturnType = new GenericType
                {
                    Name = enumerableName,
                    TypeArguments = new List<SemanticType> { currentSymbol.ReturnType }
                };
            }
        }
    }

    /// <summary>
    /// Mark async metadata on the function and wrap the return type in TaskType.
    /// Async generators skip Task wrapping since their type is already IAsyncEnumerable&lt;T&gt;.
    /// </summary>
    private void ProcessAsyncMetadata(FunctionDef functionDef, FunctionSymbol? functionSymbol, bool isGenerator)
    {
        // Skip if not async or if async was used in an invalid context (async __init__)
        // to avoid emitting broken C# (e.g., async constructor).
        var asyncHasError = functionDef.IsAsync && functionDef.Name == DunderNames.Init;
        if (!functionDef.IsAsync || asyncHasError)
            return;

        var asyncSymbol = _currentClass?.Methods.FirstOrDefault(m => m.Name == functionDef.Name && m.DeclarationLine == functionDef.LineStart)
            ?? LookupMetadataTarget(functionDef);
        if (asyncSymbol == null)
            return;

        asyncSymbol.IsAsync = true;

        // Async generators already have IAsyncEnumerable<T> return type — skip Task wrapping
        if (!isGenerator)
        {
            if (asyncSymbol.ReturnType is VoidType or UnknownType)
            {
                asyncSymbol.ReturnType = new TaskType { ResultType = null };
            }
            else
            {
                asyncSymbol.ReturnType = new TaskType { ResultType = asyncSymbol.ReturnType };
            }
        }
    }

    /// <summary>
    /// Marks a function symbol with memoization metadata when decorated with
    /// <c>@lru_cache</c> or <c>@cache</c>. The CodeGen layer reads
    /// <see cref="FunctionSymbol.IsCached"/> and <see cref="FunctionSymbol.CacheMaxSize"/>
    /// to emit a wrapper that delegates to <c>Sharpy.LruCache</c>.
    /// </summary>
    private void ProcessCacheMetadata(FunctionDef functionDef, FunctionSymbol? functionSymbol)
    {
        if (functionSymbol == null)
            return;

        var (isCached, maxSize) = ExtractCacheConfig(functionDef);
        if (!isCached)
            return;

        // Look up the current symbol the same way ProcessGeneratorMetadata/ProcessAsyncMetadata do,
        // because the TypeChecker class scope is already popped at this point.
        var currentSymbol = _currentClass?.Methods.FirstOrDefault(m =>
                m.Name == functionDef.Name && m.DeclarationLine == functionDef.LineStart)
            ?? LookupMetadataTarget(functionDef);
        if (currentSymbol == null)
            return;

        currentSymbol.IsCached = true;
        currentSymbol.CacheMaxSize = maxSize;

        // The wrapper the emitter writes for this symbol constructs Sharpy.LruCache, which lives in
        // the functools module's runtime assembly. A module is otherwise recorded as used only when
        // an import touches it, so a bare `@lru_cache` (no import) compiled but its program died
        // under `sharpyc run` with FileNotFoundException: Sharpy.Stdlib was never copied next to it,
        // while the `from functools import lru_cache` spelling of the same program ran (#2126).
        ModuleRegistry?.RecordModuleUsage(DecoratorNames.MemoizationModule);
    }

    /// <summary>
    /// Records that an instance method overrides an abstract/virtual member of a CLR-backed base
    /// type (#1122) in <see cref="SemanticBinding"/>, so code generation emits the <c>override</c>
    /// modifier from the same decision the override rule read (<see cref="FindClrOverrideTarget"/>).
    /// Since #2138 such a method must carry <c>@override</c> — <see cref="ValidateOverrideRequirements"/>
    /// refuses the omission — so for an accepted program the fact and the decorator coincide.
    /// </summary>
    private void ProcessClrOverrideMetadata(FunctionDef functionDef)
    {
        // Class instance methods only (not module-level/nested functions, structs, or interfaces).
        if (_currentClass is not { TypeKind: TypeKind.Class })
            return;

        // Re-look up the post-update method symbol from the class Methods list (the reference
        // passed into CheckFunction is stale after UpdateFunctionSymbol's `with` replacement),
        // mirroring ProcessGeneratorMetadata/ProcessAsyncMetadata/ProcessCacheMetadata.
        var currentSymbol = _currentClass.Methods.FirstOrDefault(m =>
            m.Name == functionDef.Name && m.DeclarationLine == functionDef.LineStart);
        if (currentSymbol == null)
            return;

        if (FindClrOverrideTarget(functionDef) != null)
            SemanticBinding.MarkOverridesClrBaseMember(currentSymbol);
    }

    /// <summary>
    /// The abstract/virtual CLR-base member <paramref name="functionDef"/>, a method of the current
    /// class, overrides, or <c>null</c> — the one decision read by both
    /// <see cref="ValidateOverrideRequirements"/> (#2138: <c>@override</c> required, and accepted,
    /// on every import route) and <see cref="ProcessClrOverrideMetadata"/> (emit <c>override</c>).
    /// </summary>
    /// <remarks>
    /// Matching is conservative: class instance methods only (not static, not <c>__init__</c>), by
    /// Sharpy-facing name plus parameter arity (excluding the implicit <c>self</c>/<c>cls</c>
    /// receiver), and the base member must be abstract or virtual and declared by a CLR-backed base.
    /// A bridged base (a <c>[SharpyModule]</c>-stamped module's type) is read from its Methods; an
    /// unbridged one (a bare CLR-namespace import) by reflection through the one forward name rule
    /// (<see cref="Discovery.ClrTypeHelper.FindOverridableClrMember"/>).
    /// </remarks>
    private ClrOverrideTarget? FindClrOverrideTarget(FunctionDef functionDef)
    {
        if (_currentClass is not { TypeKind: TypeKind.Class })
            return null;

        bool isStatic = functionDef.Decorators.Any(d => d.Name == DecoratorNames.Static)
            || functionDef.Parameters.Length == 0
            || functionDef.Parameters[0].Name != PythonNames.Self;

        // Sharpy-facing arity, excluding the implicit self/cls receiver. Bridged CLR instance
        // methods carry no self parameter, so this matches their parameter count directly.
        int arity = functionDef.Parameters.Count(p =>
            p.Name != PythonNames.Self && p.Name != PythonNames.Cls);

        var baseTypes = TypeHierarchyService.GetAllBaseTypes(_currentClass, SemanticBinding);

        return ClrBaseOverrideDetector.FindClrOverrideTarget(
            functionDef.Name,
            isStatic,
            isInitConstructor: functionDef.Name == DunderNames.Init,
            arity,
            baseTypes,
            clrMemberProbe: Discovery.ClrTypeHelper.FindOverridableClrMember);
    }

    /// <summary>
    /// Returns whether the function is decorated with <c>@lru_cache</c> or <c>@cache</c>
    /// and, when applicable, the integer maxsize. Validation of argument shape is performed
    /// by <c>DecoratorValidator</c>; this helper assumes the AST is well-formed when
    /// extracting the value.
    /// </summary>
    private static (bool IsCached, int? MaxSize) ExtractCacheConfig(FunctionDef functionDef)
    {
        // @cache → unbounded
        var cacheDecorator = functionDef.Decorators.FirstOrDefault(d => d.Name == DecoratorNames.Cache);
        if (cacheDecorator != null)
            return (true, null);

        var lruDecorator = functionDef.Decorators.FirstOrDefault(d => d.Name == DecoratorNames.LruCache);
        if (lruDecorator == null)
            return (false, null);

        // No-argument @lru_cache → default to Python's documented maxsize=128.
        if (lruDecorator.Arguments.Length == 0 && lruDecorator.KeywordArguments.Length == 0)
            return (true, 128);

        Expression? argExpr =
            lruDecorator.KeywordArguments.Length == 1
                && lruDecorator.KeywordArguments[0].Name == "maxsize"
                ? lruDecorator.KeywordArguments[0].Value
            : lruDecorator.Arguments.Length == 1
                ? lruDecorator.Arguments[0]
            : null;

        if (argExpr == null)
            return (true, 128);

        var literal = AstHelper.TryGetLiteralValue(argExpr);
        if (literal == AstHelper.NoneValue)
            return (true, null);

        // An integer literal is honoured at its exact value (R-DA, #2126) — every spelling the
        // lexer accepts (`1_000`, `0x10`) through the one integer evaluator. Before, an int.TryParse
        // miss (a value past int.MaxValue, a hex spelling) fell through to the 128 below: a silent
        // wrong. The runtime cache is int-sized, so a value past int.MaxValue SATURATES to it
        // (docs/deviations.yaml, lru-cache-maxsize-saturates); a negative one is 0, as in CPython
        // (the validator refuses it first, SPY0442 — this keeps the extractor total).
        if (argExpr is IntegerLiteral or UnaryOp { Operator: UnaryOperator.Minus, Operand: IntegerLiteral }
            && IntegerConstantEvaluator.TryGetConstantInteger(argExpr, out var n))
            return (true, ClampCacheMaxSize(n));
        return (true, 128);
    }

    /// <summary>
    /// The runtime capacity for an <c>@lru_cache(maxsize=n)</c> integer: negative → 0 (CPython's
    /// rule, no caching), past <see cref="int.MaxValue"/> → <see cref="int.MaxValue"/> (R-DA).
    /// </summary>
    internal static int ClampCacheMaxSize(System.Numerics.BigInteger n)
        => n.Sign < 0 ? 0 : n > int.MaxValue ? int.MaxValue : (int)n;

    /// <summary>
    /// Third of #1404's materialization obligations: the EMITTED base list.
    ///
    /// <para>The emitter writes a base list straight from the AST annotation
    /// (<c>RoslynEmitter.TypeDeclarations</c> maps <c>classDef.BaseClasses</c> through
    /// <c>TypeSyntaxMapper.MapType</c>), so a base whose type arguments came from a PEP-696
    /// default fill — arguments the source never spells — would reach Roslyn as a bare generic
    /// name, i.e. CS0305 behind SPY0908. That is exactly the leak the base-list arity refusal
    /// used to prevent, so accepting the fill without closing this hole would trade a clear
    /// diagnostic for an ICE.</para>
    ///
    /// <para>No new channel is needed: <c>MapType</c> consults
    /// <c>SemanticInfo.GetTypeAnnotation</c> FIRST and emits the resolved type when one is
    /// recorded, so recording the completed type against the base annotation node in the existing
    /// <c>_typeAnnotations</c> dictionary (already merged by <c>SemanticInfo.MergeFrom</c>) fixes
    /// the emitter with no emitter change. Only genuinely filled references are recorded, so
    /// every base list that compiles today keeps its existing spelling.</para>
    /// </summary>
    private void RecordCompletedBaseAnnotations(TypeSymbol typeSymbol)
    {
        var baseRef = SemanticBinding.GetBaseTypeReference(typeSymbol) ?? typeSymbol.BaseTypeRef;
        if (baseRef != null)
            RecordCompletedBaseAnnotation(baseRef.SourceAnnotation, baseRef.TypeArgAnnotations);

        foreach (var iface in SemanticBinding.GetInterfaces(typeSymbol) ?? (IReadOnlyList<InterfaceReference>)typeSymbol.Interfaces)
            RecordCompletedBaseAnnotation(iface.SourceAnnotation, iface.TypeArgAnnotations);
    }

    /// <summary>
    /// The base list is a type POSITION, and #1737's contract is that every type position records
    /// its spelling as a reference to the symbol it names — that is what "find all references" and
    /// rename read.
    ///
    /// <para>Inheritance is resolved in NAME RESOLUTION, one pass before any
    /// <see cref="SemanticInfo"/> exists, so the base annotation never reached the annotation seam:
    /// <c>class Sub(C)</c> recorded ZERO references to <c>C</c> while every other position recorded
    /// one. The annotation node survives on the reference record
    /// (<see cref="BaseTypeReference.SourceAnnotation"/>), so the seam can be reached from here,
    /// where it exists.</para>
    ///
    /// <para>Only a base the resolver already BOUND is resolved. An unbound one carries name
    /// resolution's own "Base type 'X' not found" already, and resolving it again would say the same
    /// thing twice, in two wordings, at two columns — the reference records exist only for bases
    /// that bound, so that gate is structural rather than a name comparison.</para>
    /// </summary>
    private void RecordBaseListReferences(TypeSymbol typeSymbol)
    {
        var baseRef = SemanticBinding.GetBaseTypeReference(typeSymbol) ?? typeSymbol.BaseTypeRef;
        if (baseRef?.SourceAnnotation is { } baseAnnotation)
            RecordBaseListReference(baseAnnotation, baseRef.Definition);

        foreach (var iface in SemanticBinding.GetInterfaces(typeSymbol) ?? (IReadOnlyList<InterfaceReference>)typeSymbol.Interfaces)
        {
            if (iface.SourceAnnotation is { } interfaceAnnotation)
                RecordBaseListReference(interfaceAnnotation, iface.Definition);
        }
    }

    /// <summary>
    /// Records a base-list spelling as the type NAME RESOLUTION bound it, the one base the hierarchy
    /// walks. A plain Sharpy-declared base is recorded from the bound definition itself, never
    /// re-resolved: the checker's scope at the class is not the scope a base expression is evaluated
    /// in (the enclosing body BEFORE the class binds, then the module — CPython's rule), so a
    /// re-resolution named a nested class itself or a later sibling where name resolution named the
    /// module's class, and the emitter wrote that other base (`class C : C`, CS0146; plan-775c50).
    /// The emitter spells the recorded type (<c>TypeSyntaxMapper.MapType</c> reads it first).
    /// </summary>
    private void RecordBaseListReference(TypeAnnotation annotation, TypeSymbol? bound)
    {
        // Already through the seam — the PEP-696 fill above resolves the COMPLETED spelling first,
        // and that resolve recorded the reference. Resolving again would count one spelling twice.
        if (_semanticInfo.GetTypeAnnotation(annotation) != null)
            return;

        if (bound is { ClrType: null, IsGeneric: false } && annotation.TypeArguments.Length == 0
            && bound.TypeKind is TypeKind.Class or TypeKind.Interface)
        {
            _semanticInfo.SetTypeAnnotation(
                annotation, new UserDefinedType { Name = bound.Name, Symbol = bound }, bound);
            return;
        }

        _typeResolver.ResolveEvaluatedType(annotation, AnnotationPosition.Value);
    }

    private void RecordCompletedBaseAnnotation(TypeAnnotation? source, ImmutableArray<TypeAnnotation> completed)
    {
        // A reference whose arguments are exactly what the source spells needs nothing recorded —
        // the emitter's own annotation walk already produces it.
        if (source == null || completed.Length <= source.TypeArguments.Length)
            return;

        if (_semanticInfo.GetTypeAnnotation(source) != null)
            return;

        var resolved = _typeResolver.ResolveEvaluatedType(source with { TypeArguments = completed }, AnnotationPosition.Value);
        if (resolved is not UnknownType)
            _semanticInfo.SetTypeAnnotation(source, resolved, boundSymbol: null); // cache update — recursive call recorded
    }

    /// <summary>
    /// Whether NameResolver DECLARED <paramref name="alias"/> in <paramref name="host"/>'s body — it is
    /// the declaration of one of the host's <see cref="TypeSymbol.NestedTypeAliases"/>. An alias the
    /// member seam REFUSED (a second meaning of a name, P21g D2, #2360) is not re-registered in the
    /// checker's type scope: registering it there put the refused alias beside the nested type of the
    /// same name, whose re-registration then threw (SPY0909 "Symbol 'A' is already defined"), and made
    /// a field declared BEFORE the alias report a second SPY0204 at the earlier line.
    /// </summary>
    private static bool IsDeclaredTypeBodyAlias(TypeSymbol host, TypeAlias alias)
        => host.NestedTypeAliases.Any(declared => declared.IsDeclaredAt(alias));

    private void CheckClass(ClassDef classDef)
    {
        _logger.LogDebug($"Type checking class: {classDef.Name}");

        // The symbol declared FOR this definition — never a builtin's or an enclosing type's (#2250).
        var classSymbol = LookupTypeDefinitionSymbol(classDef, classDef.Name);
        if (classSymbol == null)
        {
            SkipUndeclaredTypeDefinition();
            return;
        }

        // Enter class scope
        _symbolTable.EnterScope($"class:{classDef.Name}");

        ValidateTypeParameterDefaultOrdering(classDef.TypeParameters);

        // Register type parameters in the scope so they can be resolved in field/method types
        foreach (var typeParam in classDef.TypeParameters)
        {
            var typeParamSymbol = new TypeParameterSymbol
            {
                Name = typeParam.Name,
                Kind = SymbolKind.TypeParameter,
                DeclaringType = classSymbol,
                Constraints = typeParam.Constraints,
                Variance = typeParam.Variance,
                DeclarationLine = typeParam.LineStart,
                DeclarationColumn = typeParam.ColumnStart,
                NameDeclarationLine = typeParam.LineStart,
                NameDeclarationColumn = typeParam.ColumnStart
            };
            _symbolTable.Define(typeParamSymbol);
        }

        // Re-register class-scoped type aliases in this scope
        // (aliases are first registered during NameResolver Pass 1, but that scope is destroyed;
        // we re-register here so they're visible during type checking)
        foreach (var statement in classDef.Body)
        {
            if (statement is TypeAlias typeAlias && IsDeclaredTypeBodyAlias(classSymbol, typeAlias))
            {
                RegisterScopedTypeAlias(typeAlias, typeBodyHost: classSymbol);
            }
        }

        // Re-register nested type symbols in this scope
        foreach (var nestedType in classSymbol.NestedTypes)
        {
            _symbolTable.Define(nestedType);
        }

        // Set current class for method type checking (used for self parameter typing and Self
        // type resolution). This must precede EVERY annotation resolution below — field types,
        // property types, event types and the method-signature pre-pass all resolve `Self`
        // against this context, and each annotation's result is cached the first time it is
        // resolved, so a later assignment cannot repair it (#1285).
        var previousClass = _currentClass;
        _currentClass = classSymbol;
        var previousTypeBody = _currentTypeBody;
        _currentTypeBody = classDef.Body;
        _typeResolver.SetCurrentTypeContext(classSymbol);

        RecordCompletedBaseAnnotations(classSymbol);
        RecordBaseListReferences(classSymbol);

        // Detect bracket attributes that are source generators
        DetectGeneratorAttributes(classDef);

        // The declared members before any member is checked — field types, then the @dataclass
        // members, property, event and method signature types (forward references between methods
        // see resolved return types) — once: the module's pre-pass resolved them before any body of
        // the module (plan-777361 D2).
        ResolveDeclaredMembers(classDef, classSymbol, previousClass);

        // Check all members
        foreach (var statement in classDef.Body)
        {
            CheckStatement(statement);
        }

        // Restore previous class
        _currentClass = previousClass;
        _currentTypeBody = previousTypeBody;
        _typeResolver.SetCurrentTypeContext(previousClass);
        // Access validation is handled by AccessValidator in the validation pipeline

        _symbolTable.ExitScope();

        RecordForwardingConstructors(classSymbol);
        RecordSelfInterfaceBridges(classSymbol);
    }

    /// <summary>
    /// Materializes the constructor forwarders a class with no <c>__init__</c> inherits, with the base
    /// clause's written type arguments substituted into every parameter (#1408).
    /// </summary>
    /// <remarks>
    /// <para>
    /// C# does not inherit constructors, so <c>class IntList(List[int])</c> needs one forwarder per
    /// base constructor. The ancestor's <see cref="TypeSymbol.Constructors"/> are built once from the
    /// OPEN definition and shared by every instantiation, so copying them verbatim put the base's own
    /// <c>T</c> into a class that has no <c>T</c> — <c>public IntList(Sharpy.List&lt;T&gt;)</c>,
    /// CS0246/CS1503 behind SPY0908 (#1408). The substitution therefore belongs per derived class, and
    /// per CLAUDE.md Rule 2 it is decided here and read verbatim by the emitter.
    /// </para>
    /// <para>
    /// The class's own type parameters map to themselves, so <c>class MyList[T](List[int])</c> pins
    /// <c>int</c> while <c>class MyList[T](List[T])</c> keeps <c>T</c> — which is the derived class's
    /// <c>T</c>, in scope at the forwarder.
    /// </para>
    /// <para>
    /// Nothing is recorded when the chain cannot be read; the base then stays UNKNOWN rather than
    /// being guessed from arity (#1287 Design Decision 2), and the emitter keeps its existing walk.
    /// </para>
    /// </remarks>
    private void RecordForwardingConstructors(TypeSymbol classSymbol)
    {
        // A class that declares its own __init__ suppresses forwarding entirely.
        if (classSymbol.Constructors.Count > 0)
            return;

        var ownTypeArguments = classSymbol.TypeParameters
            .Select(tp => (SemanticType)new TypeParameterType { Name = tp.Name })
            .ToList();

        var forwarded = GenericInstantiationWalker.FindSubstitutedConstructors(
            classSymbol, ownTypeArguments, SemanticBinding, _typeResolver);
        if (forwarded == null)
            return;

        SemanticBinding.SetForwardingConstructors(classSymbol, forwarded.Value.Constructors);
    }

    /// <summary>
    /// Materializes the explicit-interface bridges a class must emit so its <c>Self</c>-annotated
    /// interface members bind (#1342), fully resolved through the walker's interface channel:
    /// each implemented interface at its composed base-clause arguments, each Self-mentioning member's
    /// signature with top-level <c>Self</c> resolved to that interface instantiation and the
    /// interface's own type parameters substituted, and the implementing member found by walking the
    /// class's base chain (shape 3). A member with a NESTED <c>Self</c> (<c>list[Self]</c>) is left
    /// unbridged — SPY0497 refuses it (shape 2). The emitter reads these verbatim (Rule 2 pattern a).
    /// </summary>
    private void RecordSelfInterfaceBridges(TypeSymbol classSymbol)
    {
        if (classSymbol.TypeKind != TypeKind.Class)
            return;

        var ownTypeArguments = classSymbol.TypeParameters
            .Select(tp => (SemanticType)new TypeParameterType { Name = tp.Name })
            .ToList();

        var specs = new List<SelfInterfaceBridgeSpec>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var iface in GenericInstantiationWalker.EnumerateImplementedInterfaces(
            classSymbol, ownTypeArguments, SemanticBinding, _typeResolver))
        {
            var interfaceDef = iface.Definition;
            var interfaceType = InstantiatedInterfaceType(interfaceDef, iface.TypeArguments);

            // interface type-parameter name -> the argument the base clause composed for it.
            var typeParamMap = new Dictionary<string, SemanticType>(StringComparer.Ordinal);
            for (int i = 0; i < interfaceDef.TypeParameters.Count && i < iface.TypeArguments.Count; i++)
                typeParamMap[interfaceDef.TypeParameters[i].Name] = iface.TypeArguments[i];

            SemanticType ResolveBridgeType(SemanticType t) =>
                t is SelfType ? interfaceType : TypeSubstitution.Apply(t, typeParamMap);

            foreach (var method in interfaceDef.Methods)
            {
                var ifaceParams = method.Parameters.Where(p => p.Name != PythonNames.Self).ToList();

                var hasTopLevelSelf = method.ReturnType is SelfType
                    || ifaceParams.Any(p => p.Type is SelfType);
                var hasNestedSelf = SelfTypeAnalysis.ContainsNestedSelf(method.ReturnType)
                    || ifaceParams.Any(p => SelfTypeAnalysis.ContainsNestedSelf(p.Type));

                // No Self at all → C# binds the implementation directly, no bridge. Nested Self →
                // SPY0497 refuses it (shape 2); bridging it would be unsound.
                if (!hasTopLevelSelf || hasNestedSelf)
                    continue;

                var impl = FindImplementingMethod(classSymbol, method.Name, ifaceParams.Count);
                if (impl == null)
                    continue;

                var key = $"{interfaceType.GetDisplayName()}|{method.Name}|{ifaceParams.Count}";
                if (!seen.Add(key))
                    continue;

                var implParams = impl.Parameters.Where(p => p.Name != PythonNames.Self).ToList();

                // A Self-returning implementation that is INHERITED returns the ancestor's own type
                // in C#, which the interface is not assignable from — the forwarded result then needs
                // an explicit cast to the interface (sound: the runtime object is the derived type).
                var returnCast = method.ReturnType is SelfType
                    && impl.ReturnType is { } implReturn
                    && !IsAssignable(implReturn, interfaceType)
                    ? interfaceType
                    : null;

                var bridgeParams = new List<ParameterSymbol>(ifaceParams.Count);
                var casts = new Dictionary<string, SemanticType>(StringComparer.Ordinal);
                for (int i = 0; i < ifaceParams.Count; i++)
                {
                    var ip = ifaceParams[i];
                    bridgeParams.Add(ip with { Type = ResolveBridgeType(ip.Type) });

                    // C# is invariant on parameters, so the only sound bridge-vs-implementation
                    // difference is a `Self` parameter: the bridge takes the interface, the
                    // implementation the class — downcast the forwarded argument.
                    if (ip.Type is SelfType && i < implParams.Count)
                        casts[ip.Name] = implParams[i].Type;
                }

                specs.Add(new SelfInterfaceBridgeSpec
                {
                    InterfaceType = interfaceType,
                    MethodName = method.Name,
                    ReturnType = method.ReturnType is null ? null : ResolveBridgeType(method.ReturnType),
                    ReturnCast = returnCast,
                    Parameters = bridgeParams,
                    ParameterCasts = casts
                });
            }
        }

        if (specs.Count > 0)
            SemanticBinding.SetSelfInterfaceBridges(classSymbol, specs);
    }

    /// <summary>The <see cref="SemanticType"/> form of an interface instantiation.</summary>
    private static SemanticType InstantiatedInterfaceType(
        TypeSymbol definition, IReadOnlyList<SemanticType> typeArguments)
        => typeArguments.Count > 0
            ? new GenericType
            {
                Name = definition.Name,
                TypeArguments = typeArguments.ToList(),
                GenericDefinition = definition
            }
            : new UserDefinedType { Name = definition.Name, Symbol = definition };

    /// <summary>
    /// The method implementing an interface member, found on the class itself or, when inherited,
    /// down its base chain (#1342 shape 3). Matched by name and non-self parameter count.
    /// </summary>
    private FunctionSymbol? FindImplementingMethod(
        TypeSymbol classSymbol, string methodName, int nonSelfParamCount)
    {
        FunctionSymbol? Match(TypeSymbol t) => t.Methods.FirstOrDefault(m =>
            m.Name == methodName
            && m.Parameters.Count(p => p.Name != PythonNames.Self) == nonSelfParamCount);

        var own = Match(classSymbol);
        if (own != null)
            return own;

        var ownTypeArguments = classSymbol.TypeParameters
            .Select(tp => (SemanticType)new TypeParameterType { Name = tp.Name })
            .ToList();
        foreach (var ancestor in GenericInstantiationWalker.EnumerateBaseChain(
            classSymbol, ownTypeArguments, SemanticBinding, _typeResolver))
        {
            var inherited = Match(ancestor.Definition);
            if (inherited != null)
                return inherited;
        }

        return null;
    }

    private void CheckStruct(StructDef structDef)
    {
        _logger.LogDebug($"Type checking struct: {structDef.Name}");

        // The symbol declared FOR this definition — never a builtin's or an enclosing type's (#2250).
        var structSymbol = LookupTypeDefinitionSymbol(structDef, structDef.Name);
        if (structSymbol == null)
        {
            SkipUndeclaredTypeDefinition();
            return;
        }

        // Enter struct scope
        _symbolTable.EnterScope($"struct:{structDef.Name}");

        ValidateTypeParameterDefaultOrdering(structDef.TypeParameters);

        // Register type parameters in the scope so they can be resolved in field/method types
        foreach (var typeParam in structDef.TypeParameters)
        {
            var typeParamSymbol = new TypeParameterSymbol
            {
                Name = typeParam.Name,
                Kind = SymbolKind.TypeParameter,
                DeclaringType = structSymbol,
                Constraints = typeParam.Constraints,
                Variance = typeParam.Variance,
                DeclarationLine = typeParam.LineStart,
                DeclarationColumn = typeParam.ColumnStart,
                NameDeclarationLine = typeParam.LineStart,
                NameDeclarationColumn = typeParam.ColumnStart
            };
            _symbolTable.Define(typeParamSymbol);
        }

        // Re-register struct-scoped type aliases in this scope
        foreach (var statement in structDef.Body)
        {
            if (statement is TypeAlias typeAlias && IsDeclaredTypeBodyAlias(structSymbol, typeAlias))
            {
                RegisterScopedTypeAlias(typeAlias, typeBodyHost: structSymbol);
            }
        }

        // Re-register nested type symbols in this scope
        foreach (var nestedType in structSymbol.NestedTypes)
        {
            _symbolTable.Define(nestedType);
        }

        // Set current struct before any annotation resolution — same cached-resolution
        // discipline as the class path (#1285).
        var previousClass = _currentClass;
        _currentClass = structSymbol;
        var previousTypeBody = _currentTypeBody;
        _currentTypeBody = structDef.Body;
        _typeResolver.SetCurrentTypeContext(structSymbol);

        RecordCompletedBaseAnnotations(structSymbol);
        RecordBaseListReferences(structSymbol);

        // Detect bracket attributes that are source generators
        DetectGeneratorAttributes(structDef);

        // The declared members before any member is checked, once (plan-777361 D2; see CheckClass).
        ResolveDeclaredMembers(structDef, structSymbol, previousClass);

        // Check all members
        foreach (var statement in structDef.Body)
        {
            CheckStatement(statement);
        }

        // Restore previous class
        _currentClass = previousClass;
        _currentTypeBody = previousTypeBody;
        _typeResolver.SetCurrentTypeContext(previousClass);
        // Access validation is handled by AccessValidator in the validation pipeline

        _symbolTable.ExitScope();
    }

    private void CheckInterface(InterfaceDef interfaceDef)
    {
        _logger.LogDebug($"Type checking interface: {interfaceDef.Name}");

        // The symbol declared FOR this definition — never a builtin's or an enclosing type's (#2250).
        var interfaceSymbol = LookupTypeDefinitionSymbol(interfaceDef, interfaceDef.Name);
        if (interfaceSymbol == null)
        {
            SkipUndeclaredTypeDefinition();
            return;
        }

        // Enter interface scope to resolve type parameters
        _symbolTable.EnterScope($"interface:{interfaceDef.Name}");

        ValidateTypeParameterDefaultOrdering(interfaceDef.TypeParameters);

        // Register type parameters in the scope so they can be resolved in method signatures
        foreach (var typeParam in interfaceDef.TypeParameters)
        {
            var typeParamSymbol = new TypeParameterSymbol
            {
                Name = typeParam.Name,
                Kind = SymbolKind.TypeParameter,
                DeclaringType = interfaceSymbol,
                Constraints = typeParam.Constraints,
                Variance = typeParam.Variance,
                DeclarationLine = typeParam.LineStart,
                DeclarationColumn = typeParam.ColumnStart,
                NameDeclarationLine = typeParam.LineStart,
                NameDeclarationColumn = typeParam.ColumnStart
            };
            _symbolTable.Define(typeParamSymbol);
        }

        // Re-register interface-scoped type aliases in this scope, exactly as the class and struct
        // paths do (the NameResolver scope is destroyed between passes). Without this a nested alias
        // used bare inside the interface — `type Id = int` then `-> Id` — was SPY0202 (#1729, n09b).
        foreach (var statement in interfaceDef.Body)
        {
            if (statement is TypeAlias typeAlias && IsDeclaredTypeBodyAlias(interfaceSymbol, typeAlias))
            {
                RegisterScopedTypeAlias(typeAlias, typeBodyHost: interfaceSymbol);
            }
        }

        // Re-register nested type symbols in this scope
        foreach (var nestedType in interfaceSymbol.NestedTypes)
        {
            _symbolTable.Define(nestedType);
        }

        // Set _currentClass/Self context BEFORE signature, property and event resolution so
        // `Self` in an abstract interface method resolves to the interface instead of drawing
        // SPY0384 — whose own message names interfaces as a legal context (#1285). Annotation
        // resolutions are cached, so the context has to be right on this first pass.
        var previousClass = _currentClass;
        _currentClass = interfaceSymbol;
        var previousTypeBody = _currentTypeBody;
        _currentTypeBody = interfaceDef.Body;
        _typeResolver.SetCurrentTypeContext(interfaceSymbol);

        RecordCompletedBaseAnnotations(interfaceSymbol);
        RecordBaseListReferences(interfaceSymbol);

        // Resolve method parameter types and return types
        // Interface methods are registered in NameResolver but with Unknown types
        // We need to resolve them here using the TypeResolver
        foreach (var statement in interfaceDef.Body)
        {
            if (statement is FunctionDef method)
            {
                // Find the corresponding method symbol in the interface
                var methodIndex = interfaceSymbol.Methods.FindIndex(m => m.Name == method.Name);
                if (methodIndex >= 0)
                {
                    var methodSymbol = interfaceSymbol.Methods[methodIndex];

                    // Register method-level type parameters in a temporary scope so the
                    // TypeResolver can resolve annotations like T -> TypeParameterType(T).
                    // Without this, bare T references produce SPY0202 (undefined type) because
                    // the interface scope only has the interface's own type parameters.
                    bool hasMethodTypeParams = method.TypeParameters.Length > 0;
                    if (hasMethodTypeParams)
                    {
                        _symbolTable.EnterScope($"interface-method:{interfaceDef.Name}.{method.Name}");
                        foreach (var typeParam in method.TypeParameters)
                        {
                            var typeParamSymbol = new TypeParameterSymbol
                            {
                                Name = typeParam.Name,
                                Kind = SymbolKind.TypeParameter,
                                // Method-level type parameters are declared by the method, not
                                // the enclosing interface; mirror ResolveFunctionSignatureInto /
                                // CheckFunction, which both use null here.
                                DeclaringType = null,
                                Constraints = typeParam.Constraints,
                                Variance = typeParam.Variance,
                                DeclarationLine = typeParam.LineStart,
                                DeclarationColumn = typeParam.ColumnStart,
                                NameDeclarationLine = typeParam.LineStart,
                                NameDeclarationColumn = typeParam.ColumnStart
                            };
                            _symbolTable.Define(typeParamSymbol);
                        }
                    }

                    // Mirror ResolveFunctionSignatureInto's static-context computation so a
                    // static interface method using `Self` still draws SPY0385 rather than
                    // silently resolving now that the type context is set (#1285).
                    bool isStaticMethod =
                        method.Decorators.Any(d => d.Name == DecoratorNames.Static) ||
                        method.Parameters.Length == 0 ||
                        method.Parameters[0].Name != PythonNames.Self;
                    _typeResolver.SetIsStaticContext(isStaticMethod);

                    // Resolve return type
                    var returnType = _typeResolver.ResolveTypeAnnotation(method.ReturnType, AnnotationPosition.Return);
                    if (returnType == SemanticType.Unknown && method.ReturnType == null)
                    {
                        returnType = SemanticType.Void;
                    }

                    // Resolve parameter types
                    var updatedParameters = new List<ParameterSymbol>();
                    for (int i = 0; i < method.Parameters.Length; i++)
                    {
                        var param = method.Parameters[i];
                        var paramType = _typeResolver.ResolveTypeAnnotation(param.Type, AnnotationPosition.Value);

                        // Special handling for 'self' parameter
                        if (i == 0 && param.Name == PythonNames.Self)
                        {
                            paramType = new UserDefinedType { Name = interfaceSymbol.Name, Symbol = interfaceSymbol };
                        }
                        else if (param.Type == null && param.Name != PythonNames.Self)
                        {
                            AddError($"Interface method parameter '{param.Name}' requires a type annotation",
                                param.LineStart, param.ColumnStart, code: DiagnosticCodes.Semantic.MissingTypeAnnotation,
                                span: param.Span);
                        }

                        updatedParameters.Add(new ParameterSymbol
                        {
                            Name = param.Name,
                            IsNameBacktickEscaped = param.IsNameBacktickEscaped,
                            Type = paramType,
                            HasDefault = param.DefaultValue != null,
                            DefaultValue = param.DefaultValue,
                            IsVariadic = param.IsVariadic,
                            IsPositionalOnly = param.Kind == Parser.Ast.ParameterKind.PositionalOnly,
                            IsKeywordOnly = param.Kind == Parser.Ast.ParameterKind.KeywordOnly,
                            Modifier = param.Modifier
                        });
                    }

                    _typeResolver.SetIsStaticContext(false);

                    // Update the method symbol with resolved types
                    interfaceSymbol.Methods[methodIndex] = methodSymbol with
                    {
                        ReturnType = returnType,
                        Parameters = updatedParameters
                    };

                    if (hasMethodTypeParams)
                    {
                        _symbolTable.ExitScope();
                    }
                }
            }
        }

        // The declared members before any member is checked — const and field types, property and event
        // types — once: the module's pre-pass resolved them before any body of the module, a nested type's
        // included (plan-777361 D2, T5b's H3; see CheckClass).
        ResolveDeclaredMembers(interfaceDef, interfaceSymbol, previousClass);

        // Type-check default method bodies (methods with real implementations).
        // _currentClass / the Self context were established above, before signature resolution.
        foreach (var statement in interfaceDef.Body)
        {
            if (statement is FunctionDef method && !IsAbstractBody(method))
            {
                CheckFunction(method);
            }
            else if (statement is PropertyDef propDef)
            {
                // Default property implementations; abstract/body-less
                // declarations are skipped inside CheckClassProperty (#849)
                CheckClassProperty(propDef);
            }
            else if (statement is VariableDeclaration { IsConst: true })
            {
                // Through the statement walk, as a class body's members are: a const its first read
                // already checked (plan-777361 D2) is checked once.
                CheckStatement(statement);
            }
            else if (statement.UnwrapDecorated().TryGetNestedDeclaration(out var nested)
                && nested.Kind != NestedDeclarationKind.Alias)
            {
                // A nested type declaration in an interface body is type-checked exactly like any
                // other host's — CheckClass/CheckStruct reach it through a whole-body CheckStatement
                // loop, but this loop enumerates only method/property/const members, so a nested
                // union's case fields (populated by CheckUnion) were never filled: its emitted case
                // had no constructor/fields (CS1729) and its pattern head saw 0 fields (SPY0367), so a
                // data-case union nested in an interface did not run (#1895, #1729). Routed through the
                // one nested-declaration classifier (Design Decision 4). Alias is excluded: an
                // interface-nested alias is already registered in scope above (n09b), and
                // CheckStatement's TypeAlias arm re-runs RegisterScopedTypeAlias — including it would
                // double-register.
                CheckStatement(statement);
            }
        }

        _currentClass = previousClass;
        _currentTypeBody = previousTypeBody;
        _typeResolver.SetCurrentTypeContext(previousClass);

        _symbolTable.ExitScope();
    }

    private void CheckEnum(EnumDef enumDef)
    {
        _logger.LogDebug($"Type checking enum: {enumDef.Name}");

        // The symbol declared FOR this definition, as every other type definition's checker requires
        // (#2250): an enum outside a declaring position (SPY0708, DeclarationPositionValidator) or a
        // duplicate (SPY0204, NameResolver) owns none, and its member values are not checked against a
        // scope that is not the enum's.
        if (LookupTypeDefinitionSymbol(enumDef, enumDef.Name) == null)
        {
            SkipUndeclaredTypeDefinition();
            return;
        }

        // Type-check enum member values so their types are stored in SemanticInfo
        // for downstream validation by EnumRulesValidator
        foreach (var member in enumDef.Members)
        {
            if (member.Value != null)
            {
                CheckExpression(member.Value);
            }
        }
    }

    private void CheckUnion(UnionDef unionDef)
    {
        _logger.LogDebug($"Type checking union: {unionDef.Name}");

        // The symbol declared FOR this definition — never a builtin's or an enclosing type's (#2250).
        var unionSymbol = LookupTypeDefinitionSymbol(unionDef, unionDef.Name);
        if (unionSymbol == null)
        {
            SkipUndeclaredTypeDefinition();
            return;
        }

        // Enter a scope for type parameter resolution
        _symbolTable.EnterScope($"union:{unionDef.Name}");

        try
        {
            // Register type parameters in the scope
            foreach (var typeParam in unionDef.TypeParameters)
            {
                var typeParamSymbol = new TypeParameterSymbol
                {
                    Name = typeParam.Name,
                    Kind = SymbolKind.TypeParameter,
                    DeclaringType = unionSymbol,
                    Constraints = typeParam.Constraints,
                    Variance = typeParam.Variance,
                    DeclarationLine = typeParam.LineStart,
                    DeclarationColumn = typeParam.ColumnStart,
                    NameDeclarationLine = typeParam.LineStart,
                    NameDeclarationColumn = typeParam.ColumnStart
                };
                _symbolTable.Define(typeParamSymbol);
            }

            // Type-check union body methods. Set the current type context so 'self'
            // and Self resolve to the union type (mirrors CheckClass).
            var previousClass = _currentClass;
            _currentClass = unionSymbol;
            var previousTypeBody = _currentTypeBody;
            _currentTypeBody = unionDef.Body;
            _typeResolver.SetCurrentTypeContext(unionSymbol);

            // Its case fields and method signatures, once (plan-777361 D2): the case fields in the
            // context around the union, as before.
            ResolveDeclaredMembers(unionDef, unionSymbol, previousClass);

            foreach (var statement in unionDef.Body)
            {
                CheckStatement(statement);
            }

            _currentClass = previousClass;
            _currentTypeBody = previousTypeBody;
            _typeResolver.SetCurrentTypeContext(previousClass);
        }
        finally
        {
            _symbolTable.ExitScope();
        }
    }

    /// <summary>
    /// A union's case fields, resolved in the context around the union (<paramref name="outer"/>), as
    /// CheckUnion has always resolved them. A case over a held name (an earlier case, a type
    /// parameter) was refused by the member seam (SPY0204, P21h D6) and is not a case of the union.
    /// </summary>
    private void ResolveUnionCaseFields(UnionDef unionDef, TypeSymbol unionSymbol, TypeSymbol? outer)
    {
        var previousClass = _currentClass;
        var previousTypeContext = _typeResolver.CurrentTypeContext;
        _currentClass = outer;
        _typeResolver.SetCurrentTypeContext(outer);
        try
        {
            for (int i = 0; i < unionDef.Cases.Length; i++)
            {
                var caseDef = unionDef.Cases[i];

                // Reject case names that collide with the union type name itself,
                // which would produce a C# nested class with the same name as its enclosing class
                if (caseDef.Name == unionDef.Name)
                {
                    AddError($"Union case '{caseDef.Name}' cannot have the same name as its enclosing union '{unionDef.Name}'",
                        caseDef.LineStart, caseDef.ColumnStart,
                        code: DiagnosticCodes.Semantic.UnionCaseNameConflict, span: caseDef.Span);
                    continue;
                }

                // Get the case symbol declared FOR this case — never an earlier case of the name
                var caseSymbol = unionSymbol.UnionCases.FirstOrDefault(
                    c => c.Name == caseDef.Name && c.DeclarationSpan == caseDef.Span);
                if (caseSymbol == null)
                    continue;

                // Resolve field types
                foreach (var field in caseDef.Fields)
                {
                    var resolvedType = _typeResolver.ResolveTypeAnnotation(field.Type, AnnotationPosition.Value);
                    caseSymbol.Fields.Add(new VariableSymbol
                    {
                        Name = field.Name,
                        Kind = SymbolKind.Variable,
                        Type = resolvedType,
                        DeclarationLine = field.LineStart,
                        DeclarationColumn = field.ColumnStart,
                        NameDeclarationLine = field.LineStart,
                        NameDeclarationColumn = field.ColumnStart
                    });
                }
            }
        }
        finally
        {
            _currentClass = previousClass;
            _typeResolver.SetCurrentTypeContext(previousTypeContext);
        }
    }

    private void CheckDelegate(DelegateDef delegateDef)
    {
        _logger.LogDebug($"Type checking delegate: {delegateDef.Name}");

        // The symbol declared FOR this definition — never a builtin's or an enclosing type's (#2250).
        var delegateSymbol = LookupTypeDefinitionSymbol(delegateDef, delegateDef.Name);
        if (delegateSymbol == null)
        {
            SkipUndeclaredTypeDefinition();
            return;
        }

        _symbolTable.EnterScope($"delegate:{delegateDef.Name}");

        try
        {
            // Register type parameters in the scope so they can be resolved
            foreach (var typeParam in delegateDef.TypeParameters)
            {
                var typeParamSymbol = new TypeParameterSymbol
                {
                    Name = typeParam.Name,
                    Kind = SymbolKind.TypeParameter,
                    DeclaringType = delegateSymbol,
                    Constraints = typeParam.Constraints,
                    Variance = typeParam.Variance,
                    DeclarationLine = typeParam.LineStart,
                    DeclarationColumn = typeParam.ColumnStart,
                    NameDeclarationLine = typeParam.LineStart,
                    NameDeclarationColumn = typeParam.ColumnStart
                };
                _symbolTable.Define(typeParamSymbol);
            }

            // Find the synthetic Invoke method
            var invokeSymbol = delegateSymbol.Methods.FirstOrDefault(m => m.Name == "Invoke");
            if (invokeSymbol == null)
                return;

            // Resolve parameter types
            var updatedParameters = new List<ParameterSymbol>();
            for (int i = 0; i < delegateDef.Parameters.Length; i++)
            {
                var param = delegateDef.Parameters[i];
                var paramType = _typeResolver.ResolveTypeAnnotation(param.Type, AnnotationPosition.Value);

                if (param.Type == null)
                {
                    AddError($"Delegate parameter '{param.Name}' requires a type annotation",
                        param.LineStart, param.ColumnStart, code: DiagnosticCodes.Semantic.MissingTypeAnnotation,
                        span: param.Span);
                }

                updatedParameters.Add(new ParameterSymbol
                {
                    Name = param.Name,
                    IsNameBacktickEscaped = param.IsNameBacktickEscaped,
                    Type = paramType,
                    HasDefault = param.DefaultValue != null,
                    DefaultValue = param.DefaultValue,
                    IsVariadic = param.IsVariadic,
                    IsPositionalOnly = param.Kind == Parser.Ast.ParameterKind.PositionalOnly,
                    IsKeywordOnly = param.Kind == Parser.Ast.ParameterKind.KeywordOnly,
                    Modifier = param.Modifier
                });
            }

            // Resolve return type
            var returnType = _typeResolver.ResolveTypeAnnotation(delegateDef.ReturnType, AnnotationPosition.Return);
            if (returnType == SemanticType.Unknown && delegateDef.ReturnType == null)
            {
                returnType = SemanticType.Void;
            }

            // Update the Invoke method symbol with resolved types
            var invokeIndex = delegateSymbol.Methods.IndexOf(invokeSymbol);
            delegateSymbol.Methods[invokeIndex] = invokeSymbol with
            {
                Parameters = updatedParameters,
                ReturnType = returnType
            };
        }
        finally
        {
            _symbolTable.ExitScope();
        }
    }

    /// <summary>
    /// Resolves event types from their type annotations in the AST.
    /// For auto-events, resolves the delegate type annotation and verifies it's a delegate type.
    /// For function-style events, resolves the handler parameter type and validates add/remove consistency.
    /// Must be called after field type resolution and before member checking.
    /// </summary>
    private void ResolveEventTypes(TypeSymbol typeSymbol, System.Collections.Immutable.ImmutableArray<Statement> body)
    {
        for (int i = 0; i < typeSymbol.Events.Count; i++)
        {
            var eventSymbol = typeSymbol.Events[i];
            if (eventSymbol.Type is UnknownType)
            {
                // Find all EventDefs for this event (may have separate add/remove)
                var eventDefs = body
                    .OfType<EventDef>()
                    .Where(e => e.Name == eventSymbol.Name)
                    .ToList();

                var eventDef = eventDefs.FirstOrDefault();
                if (eventDef != null)
                {
                    SemanticType resolvedType;
                    if (eventDef.IsFunctionStyle)
                    {
                        // For function-style events, the handler type comes from the handler parameter
                        // (second parameter after self, or first parameter for static events)
                        var handlerParam = eventDef.Parameters
                            .FirstOrDefault(p => !string.Equals(p.Name, PythonNames.Self, StringComparison.OrdinalIgnoreCase));
                        if (handlerParam?.Type != null)
                        {
                            resolvedType = _typeResolver.ResolveTypeAnnotation(handlerParam.Type, AnnotationPosition.Value);
                        }
                        else
                        {
                            resolvedType = SemanticType.Unknown;
                        }

                        // Validate handler parameter type consistency between add/remove accessors (#262)
                        if (eventDefs.Count > 1)
                        {
                            var addDef = eventDefs.FirstOrDefault(e => e.Accessor == Parser.Ast.EventAccessor.Add);
                            var removeDef = eventDefs.FirstOrDefault(e => e.Accessor == Parser.Ast.EventAccessor.Remove);
                            if (addDef != null && removeDef != null)
                            {
                                var addHandlerParam = addDef.Parameters
                                    .FirstOrDefault(p => !string.Equals(p.Name, PythonNames.Self, StringComparison.OrdinalIgnoreCase));
                                var removeHandlerParam = removeDef.Parameters
                                    .FirstOrDefault(p => !string.Equals(p.Name, PythonNames.Self, StringComparison.OrdinalIgnoreCase));

                                if (addHandlerParam?.Type != null && removeHandlerParam?.Type != null)
                                {
                                    var addType = _typeResolver.ResolveTypeAnnotation(addHandlerParam.Type, AnnotationPosition.Value);
                                    var removeType = _typeResolver.ResolveTypeAnnotation(removeHandlerParam.Type, AnnotationPosition.Value);

                                    if (!addType.Equals(removeType))
                                    {
                                        AddError(
                                            $"Event '{eventDef.Name}' add/remove accessors have mismatched handler types: add expects '{addType.GetDisplayName()}', remove expects '{removeType.GetDisplayName()}'",
                                            removeDef.LineStart, removeDef.ColumnStart,
                                            DiagnosticCodes.Semantic.EventAccessorParamMismatch,
                                            removeDef.Span);
                                    }
                                }
                            }
                        }
                    }
                    else
                    {
                        // Auto-event: type comes from type annotation
                        resolvedType = _typeResolver.ResolveTypeAnnotation(eventDef.Type, AnnotationPosition.Value);
                    }

                    if (resolvedType != SemanticType.Unknown)
                    {
                        // Verify the resolved type is a delegate type
                        if (resolvedType is UserDefinedType udt && udt.Symbol?.TypeKind == TypeKind.Delegate)
                        {
                            typeSymbol.Events[i] = eventSymbol with { Type = resolvedType };
                        }
                        else if (resolvedType is GenericType gt)
                        {
                            if (gt.GenericDefinition?.TypeKind == TypeKind.Delegate)
                            {
                                typeSymbol.Events[i] = eventSymbol with { Type = resolvedType };
                            }
                            else
                            {
                                AddError(
                                    $"Event '{eventDef.Name}' type '{resolvedType.GetDisplayName()}' is not a delegate type",
                                    eventDef.LineStart, eventDef.ColumnStart,
                                    DiagnosticCodes.Semantic.EventTypeNotDelegate,
                                    eventDef.Span);
                            }
                        }
                        else
                        {
                            AddError(
                                $"Event '{eventDef.Name}' type '{resolvedType.GetDisplayName()}' is not a delegate type",
                                eventDef.LineStart, eventDef.ColumnStart,
                                DiagnosticCodes.Semantic.EventTypeNotDelegate,
                                eventDef.Span);
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// The type a property/event accessor parameter binds as, and whether that binding is error
    /// recovery. A VARIADIC accessor parameter is refused at declaration (SPY0496, #1406) because a
    /// C# accessor has no <c>params T[]</c> backing — the array-wrap #1292 applies to ordinary
    /// parameters (<c>RegisterFunctionParameters</c>) cannot apply here. Rather than binding it as
    /// its ELEMENT type — which made <c>*values: int</c> bind as <c>int</c> and drew a true-but-stale
    /// SPY0320 cascade against the already-refused program (#1462) — or as a bare, illegible
    /// <c>Unknown</c>, it binds through error recovery: <see cref="SemanticType.Unknown"/> with
    /// <c>IsErrorRecovery</c> set on the symbol, so references read "refused at declaration, not
    /// type-checked further" for a stated reason instead of being silently masked. (Owner ruling,
    /// remediation round 2026-08-13: error-recovery binding; the #1292 wrap rejected because wrapping
    /// would type-check and then emit a length call against a single value — an ICE replacing a clean
    /// refusal; bare Unknown rejected as illegible masking.)
    /// </summary>
    private (SemanticType Type, bool IsErrorRecovery) ResolveAccessorParameterBinding(Parameter param)
    {
        if (param.IsVariadic)
            return (SemanticType.Unknown, IsErrorRecovery: true);

        return (_typeResolver.ResolveTypeAnnotation(param.Type, AnnotationPosition.Value), IsErrorRecovery: false);
    }

    /// <summary>
    /// Type-checks an event declaration.
    /// For auto-events, type resolution is handled by ResolveEventTypes().
    /// For function-style events, checks the accessor body.
    /// </summary>
    private void CheckEvent(EventDef eventDef)
    {
        if (!eventDef.IsFunctionStyle)
        {
            // Auto-events are fully handled by ResolveEventTypes()
            return;
        }

        // Function-style events: enter accessor scope and register parameters
        _symbolTable.EnterScope($"event:{eventDef.Name}:{eventDef.Accessor}");

        // Register parameters in scope (self, handler)
        for (int i = 0; i < eventDef.Parameters.Length; i++)
        {
            var param = eventDef.Parameters[i];
            SemanticType paramType;
            bool paramIsErrorRecovery = false;

            // Special handling for 'self' parameter
            if (i == 0 && param.Name == PythonNames.Self && _currentClass != null)
            {
                paramType = new UserDefinedType { Name = _currentClass.Name, Symbol = _currentClass };
            }
            else
            {
                (paramType, paramIsErrorRecovery) = ResolveAccessorParameterBinding(param);
            }

            var paramSymbol = new VariableSymbol
            {
                Name = param.Name,
                Kind = SymbolKind.Parameter,
                Type = paramType,
                IsParameter = true,
                IsErrorRecovery = paramIsErrorRecovery,
                IsNameBacktickEscaped = param.IsNameBacktickEscaped,
                DeclarationLine = param.LineStart,
                DeclarationColumn = param.ColumnStart,
                NameDeclarationLine = param.NameLineStart,
                NameDeclarationColumn = param.NameColumnStart,
                NameDeclarationColumnEnd = param.NameColumnEnd
            };
            _symbolTable.Define(paramSymbol);
            _semanticInfo.SetParameterSymbol(param, paramSymbol);
            SemanticBinding.SetVariableType(paramSymbol, paramType);
        }

        // An add/remove accessor body returns nothing, exactly like a setter's. Stating that is not
        // cosmetic: `_currentFunctionReturnType != null` is the gate CheckFunction uses to decide a
        // FunctionDef is NESTED and must be registered in the enclosing scope (:140). Both property
        // accessor paths set it before walking their bodies and this one did not, so a nested `def`
        // inside an event accessor was never defined and calling it drew SPY0200 "Undefined
        // identifier" — the check existing for the property shape and missing for its event
        // sibling. Found by the rewrite × scope-shadowing sweep's eventAddAccessor::nestedDefParam
        // cell (#1500's instrument), which could not otherwise reach the emitter it was measuring.
        var previousFunctionReturnType = _currentFunctionReturnType;
        _currentFunctionReturnType = SemanticType.Void;

        // Type-check the accessor body. The `event:` scope is function-like, so the class-scope
        // rule (#1786, R-Y) applies through the walk without anything being set here.
        foreach (var stmt in eventDef.Body)
        {
            CheckStatement(stmt);
        }

        _currentFunctionReturnType = previousFunctionReturnType;

        _symbolTable.ExitScope();
    }

    /// <summary>
    /// Resolves a setter's or init accessor's return annotation in a RETURN position, so it is
    /// recorded (<c>None</c> → void) for PropertyValidator's rule 9, which refuses anything but
    /// <c>None</c> there (SPY0496). It is the accessor's return and never the property's type —
    /// <see cref="StatementExtensions.DeclaredTypeAnnotation(PropertyDef)"/> is (#2370, R-JD).
    /// Resolved for body-less (abstract, interface) accessors too, which no body check reaches.
    /// </summary>
    private void ResolveWriteAccessorReturnAnnotation(PropertyDef propDef)
    {
        if (propDef.IsFunctionStyle && propDef.ReturnType != null
            && propDef.Accessor is PropertyAccessor.Set or PropertyAccessor.Init)
        {
            _typeResolver.ResolveTypeAnnotation(propDef.ReturnType, AnnotationPosition.Return);
        }
    }

    /// <summary>
    /// Type-checks a module-level property declaration (#844).
    /// Resolves the property type onto the VariableSymbol registered by
    /// NameResolver.ResolveModulePropertyDeclaration, then checks the accessor
    /// body (function-style) or the default value (auto-property).
    /// Class/struct/interface properties are handled via ResolvePropertyTypes
    /// and CheckClassProperty instead.
    /// </summary>
    private void CheckModuleProperty(PropertyDef propDef)
    {
        _logger.LogDebug($"Type checking module-level property: {propDef.Name}");

        bool isSetter = propDef.Accessor == PropertyAccessor.Set;

        ResolveWriteAccessorReturnAnnotation(propDef);

        // The property's type comes from its declaring annotation — the auto-property's type, a
        // getter's return, a setter's value parameter — the one syntax fact the class arm and the
        // emitter read too (#2370, R-JD). A getter's return annotation IS the property's type — a
        // value position (#2004). An unannotated slot is Unknown (an auto-property then infers
        // from its initializer below).
        var declaredAnnotation = propDef.DeclaredTypeAnnotation();
        SemanticType propertyType = declaredAnnotation != null
            ? _typeResolver.ResolveTypeAnnotation(declaredAnnotation, AnnotationPosition.Value)
            : SemanticType.Unknown;

        // Auto-property: check the default value against the declared type,
        // inferring the type from the initializer when no annotation is given
        // (mirrors CheckVariableDeclaration).
        if (!propDef.IsFunctionStyle && propDef.DefaultValue != null)
        {
            SemanticType defaultType;
            using (EnterStore(StorePosition.PropertyDefault, propertyType, propDef.DefaultValue))
                defaultType = CheckExpression(propDef.DefaultValue);

            if (propertyType is UnknownType)
            {
                propertyType = NativeCollectionForm(defaultType);
                if (propDef.Type != null)
                {
                    _semanticInfo.SetTypeAnnotation(propDef.Type, propertyType, boundSymbol: null); // inferred
                }
            }
            else
            {
                CheckStore(StorePosition.PropertyDefault, propDef.DefaultValue, defaultType, propertyType,
                    propDef, propDef.DefaultValue.Span);
            }
        }

        // Update the symbol registered by NameResolver (pass 1). Getter and
        // setter declarations share one merged symbol; the first accessor to
        // resolve sets the type, subsequent accessors must agree with it.
        if (_symbolTable.Lookup(propDef.Name) is VariableSymbol { IsModuleProperty: true } propSymbol)
        {
            var currentType = GetVariableType(propSymbol);
            if (currentType is UnknownType)
            {
                propSymbol.Type = propertyType;
                SemanticBinding.SetVariableType(propSymbol, propertyType);
            }
            else if (propertyType is not UnknownType
                && (!IsAssignable(propertyType, currentType) || !IsAssignable(currentType, propertyType)))
            {
                AddError(
                    $"Property '{propDef.Name}' accessor type '{propertyType.GetDisplayName()}' does not match previously declared type '{currentType.GetDisplayName()}'",
                    propDef.LineStart, propDef.ColumnStart,
                    code: DiagnosticCodes.Semantic.TypeMismatch,
                    span: propDef.Span);
            }

            // R-QI (plan-777361 D7): a module auto-property with no initializer is SPY0620.
            if (!propDef.IsFunctionStyle)
                RefuseModulePropertyWithoutInitializer(propDef, propSymbol, GetVariableType(propSymbol));
        }

        if (!propDef.IsFunctionStyle)
            return;

        // Module-level properties are implicitly static; reject 'self'
        foreach (var param in propDef.Parameters)
        {
            if (param.Name == "self")
            {
                AddError(
                    "Module-level properties cannot have a 'self' parameter (they are implicitly static)",
                    param.LineStart, param.ColumnStart,
                    code: DiagnosticCodes.Semantic.InvalidSelfUsage,
                    span: param.Span);
                return;
            }
        }

        // Function-style: type-check the accessor body like a function body
        _symbolTable.EnterScope($"property:{propDef.Name}:{propDef.Accessor}");

        // Isolate control-flow narrowing from the enclosing scope (see CheckFunction)
        using var _ = _narrowingContext.EnterIsolatedScope();

        // Register accessor parameters in scope (the setter value parameter;
        // module-level properties have no self)
        foreach (var param in propDef.Parameters)
        {
            var (paramType, paramIsErrorRecovery) = ResolveAccessorParameterBinding(param);
            var paramSymbol = new VariableSymbol
            {
                Name = param.Name,
                Kind = SymbolKind.Parameter,
                Type = paramType,
                IsParameter = true,
                IsErrorRecovery = paramIsErrorRecovery,
                IsNameBacktickEscaped = param.IsNameBacktickEscaped,
                DeclarationLine = param.LineStart,
                DeclarationColumn = param.ColumnStart,
                NameDeclarationLine = param.NameLineStart,
                NameDeclarationColumn = param.NameColumnStart,
                NameDeclarationColumnEnd = param.NameColumnEnd
            };
            _symbolTable.Define(paramSymbol);
            _semanticInfo.SetParameterSymbol(param, paramSymbol);
            SemanticBinding.SetVariableType(paramSymbol, paramType);
        }

        // Getter bodies must return the property type; setter bodies return nothing
        var previousFunctionReturnType = _currentFunctionReturnType;
        _currentFunctionReturnType = isSetter ? SemanticType.Void : propertyType;

        var previousMethodName = _currentMethodName;
        var previousControlFlowDepth = _controlFlowDepth;
        var previousIsGenerator = _currentFunctionIsGenerator;
        var previousIsAsync = _currentFunctionIsAsync;
        _currentMethodName = propDef.Name;
        _controlFlowDepth = 0;
        _currentFunctionIsGenerator = false;
        _currentFunctionIsAsync = false;

        var previousFlow = _narrowingFlow;
        var previousFacts = _currentFacts;
        _narrowingFlow = ComputeNarrowingFlow(propDef.Body);
        _currentFacts = System.Array.Empty<Analysis.ControlFlow.NarrowingFact>();

        foreach (var stmt in propDef.Body)
        {
            CheckStatement(stmt);
        }

        _narrowingFlow = previousFlow;
        _currentFacts = previousFacts;
        _currentMethodName = previousMethodName;
        _controlFlowDepth = previousControlFlowDepth;
        _currentFunctionIsGenerator = previousIsGenerator;
        _currentFunctionIsAsync = previousIsAsync;
        _currentFunctionReturnType = previousFunctionReturnType;

        _symbolTable.ExitScope();
    }

    /// <summary>
    /// Type-checks a class/struct/interface property declaration (#849).
    /// The declared property type is resolved by ResolvePropertyTypes; this
    /// method checks the default value (auto-property) or the accessor body
    /// (function-style), registering 'self' and accessor parameters like a
    /// method body. Abstract/body-less declarations are skipped.
    /// </summary>
    private void CheckClassProperty(PropertyDef propDef)
    {
        if (_currentClass == null)
            return;

        _logger.LogDebug($"Type checking property: {_currentClass.Name}.{propDef.Name}");

        // Setter and init accessor bodies return nothing; getters return the property type
        bool isSetter = propDef.Accessor == PropertyAccessor.Set
            || propDef.Accessor == PropertyAccessor.Init;

        ResolveWriteAccessorReturnAnnotation(propDef);

        // The declared property type was resolved by ResolvePropertyTypes
        var propSymbol = _currentClass.FindProperty(propDef.Name, propDef.ExplicitInterface);
        var propertyType = propSymbol?.Type ?? SemanticType.Unknown;

        // Fallback: re-resolve from this accessor's declaring annotation if the merged symbol type
        // is still unknown (e.g. resolution from another accessor failed). A setter's return
        // annotation is never that annotation (#2370, R-JD).
        if (propertyType is UnknownType && propDef.DeclaredTypeAnnotation() is { } declaredAnnotation)
            propertyType = _typeResolver.ResolveTypeAnnotation(declaredAnnotation, AnnotationPosition.Value);

        // Auto-property: check the default value against the declared type
        if (!propDef.IsFunctionStyle)
        {
            if (propDef.DefaultValue != null)
            {
                // Checked under the CLASS scope (no initializer: scope), so the reader is the ONLY
                // fact that classifies a bare sibling read in the default (P21h D8): a C# property
                // initializer in every host, instance or @static by the declaration.
                SemanticType defaultType;
                using (ScopedValue.Push(ref _initializerOwner, PropertyDefaultReader(propDef)))
                using (EnterStore(StorePosition.PropertyDefault, propertyType, propDef.DefaultValue))
                    defaultType = CheckExpression(propDef.DefaultValue);

                if (propertyType is not UnknownType)
                {
                    CheckStore(StorePosition.PropertyDefault, propDef.DefaultValue, defaultType, propertyType,
                        propDef, propDef.DefaultValue.Span);
                }
            }

            if (!propDef.Observers.IsEmpty)
                CheckPropertyObservers(propDef, propertyType, propSymbol);

            // R-QI (plan-777361 D7): a @static auto-property with no initializer is SPY0620.
            RefuseStaticPropertyWithoutInitializer(propDef, propSymbol, propertyType);

            return;
        }

        // Skip abstract properties and body-less declarations (single ellipsis
        // or pass) — there is no body to check
        bool isAbstractBody = propDef.Body.Length == 0 || AstHelper.IsAbstractStubBody(propDef.Body);
        if ((propSymbol?.IsAbstract ?? false) || isAbstractBody)
            return;

        // Function-style: type-check the accessor body like a method body
        _symbolTable.EnterScope($"property:{propDef.Name}:{propDef.Accessor}");

        // Isolate control-flow narrowing from the enclosing scope (see CheckFunction)
        using var _ = _narrowingContext.EnterIsolatedScope();

        // Register accessor parameters in scope. 'self' (first parameter on
        // instance properties) is typed as the current class; static properties
        // have no self parameter, so none is registered.
        for (int i = 0; i < propDef.Parameters.Length; i++)
        {
            var param = propDef.Parameters[i];
            SemanticType paramType;
            bool paramIsErrorRecovery = false;
            if (i == 0 && param.Name == PythonNames.Self)
            {
                paramType = new UserDefinedType { Name = _currentClass.Name, Symbol = _currentClass };
            }
            else
            {
                (paramType, paramIsErrorRecovery) = ResolveAccessorParameterBinding(param);
            }

            var paramSymbol = new VariableSymbol
            {
                Name = param.Name,
                Kind = SymbolKind.Parameter,
                Type = paramType,
                IsParameter = true,
                IsErrorRecovery = paramIsErrorRecovery,
                IsNameBacktickEscaped = param.IsNameBacktickEscaped,
                DeclarationLine = param.LineStart,
                DeclarationColumn = param.ColumnStart,
                NameDeclarationLine = param.NameLineStart,
                NameDeclarationColumn = param.NameColumnStart,
                NameDeclarationColumnEnd = param.NameColumnEnd
            };
            _symbolTable.Define(paramSymbol);
            _semanticInfo.SetParameterSymbol(param, paramSymbol);
            SemanticBinding.SetVariableType(paramSymbol, paramType);
        }

        // Getter bodies must return the property type; setter bodies return nothing
        var previousFunctionReturnType = _currentFunctionReturnType;
        _currentFunctionReturnType = isSetter ? SemanticType.Void : propertyType;

        var previousMethodName = _currentMethodName;
        var previousControlFlowDepth = _controlFlowDepth;
        var previousIsGenerator = _currentFunctionIsGenerator;
        var previousIsAsync = _currentFunctionIsAsync;
        var previousMethodIsOverride = _currentMethodIsOverride;
        var previousMethodIsDunder = _currentMethodIsDunder;
        _currentMethodName = propDef.Name;
        _controlFlowDepth = 0;
        _currentFunctionIsGenerator = false;
        _currentFunctionIsAsync = false;
        _currentMethodIsOverride = propDef.Decorators.Any(d => d.Name == DecoratorNames.Override);
        _currentMethodIsDunder = false;

        var previousFlow = _narrowingFlow;
        var previousFacts = _currentFacts;
        _narrowingFlow = ComputeNarrowingFlow(propDef.Body);
        _currentFacts = System.Array.Empty<Analysis.ControlFlow.NarrowingFact>();

        foreach (var stmt in propDef.Body)
        {
            CheckStatement(stmt);
        }

        _narrowingFlow = previousFlow;
        _currentFacts = previousFacts;
        _currentMethodName = previousMethodName;
        _controlFlowDepth = previousControlFlowDepth;
        _currentFunctionIsGenerator = previousIsGenerator;
        _currentFunctionIsAsync = previousIsAsync;
        _currentMethodIsOverride = previousMethodIsOverride;
        _currentMethodIsDunder = previousMethodIsDunder;
        _currentFunctionReturnType = previousFunctionReturnType;

        _symbolTable.ExitScope();
    }

    /// <summary>
    /// Type-checks the <c>before_set</c>/<c>after_set</c> observer bodies of an auto-property
    /// (#416). Each observer runs in its own scope with <c>self</c> bound to the current class
    /// (for instance properties) and the observer parameter bound to the property type — the
    /// incoming value for <c>before_set</c>, the previous value for <c>after_set</c>. Observer
    /// bodies return nothing, like a setter.
    /// </summary>
    private void CheckPropertyObservers(PropertyDef propDef, SemanticType propertyType, PropertySymbol? propSymbol)
    {
        if (_currentClass == null)
            return;

        bool isStatic = propSymbol?.IsStatic ?? false;

        foreach (var observer in propDef.Observers)
        {
            _symbolTable.EnterScope($"observer:{propDef.Name}:{observer.Kind}");
            using var isolatedNarrowing = _narrowingContext.EnterIsolatedScope();

            // Instance auto-properties expose `self`; static ones do not.
            if (!isStatic)
            {
                var selfType = new UserDefinedType { Name = _currentClass.Name, Symbol = _currentClass };
                var selfSymbol = new VariableSymbol
                {
                    Name = PythonNames.Self,
                    Kind = SymbolKind.Parameter,
                    Type = selfType,
                    IsParameter = true,
                    DeclarationLine = propDef.LineStart,
                    DeclarationColumn = propDef.ColumnStart,
                    NameDeclarationLine = propDef.LineStart,
                    NameDeclarationColumn = propDef.ColumnStart
                };
                _symbolTable.Define(selfSymbol);
                SemanticBinding.SetVariableType(selfSymbol, selfType);
            }

            // The observer parameter carries the property type (before_set: incoming value;
            // after_set: previous value).
            var paramType = propertyType is UnknownType ? SemanticType.Unknown : propertyType;
            var paramSymbol = new VariableSymbol
            {
                Name = observer.ParamName,
                Kind = SymbolKind.Parameter,
                Type = paramType,
                IsParameter = true,
                DeclarationLine = observer.ParamNameLine,
                DeclarationColumn = observer.ParamNameColumn,
                NameDeclarationLine = observer.ParamNameLine,
                NameDeclarationColumn = observer.ParamNameColumn
            };
            _symbolTable.Define(paramSymbol);
            SemanticBinding.SetVariableType(paramSymbol, paramType);

            var previousFunctionReturnType = _currentFunctionReturnType;
            var previousMethodName = _currentMethodName;
            var previousControlFlowDepth = _controlFlowDepth;
            var previousIsGenerator = _currentFunctionIsGenerator;
            var previousIsAsync = _currentFunctionIsAsync;
            var previousMethodIsOverride = _currentMethodIsOverride;
            var previousMethodIsDunder = _currentMethodIsDunder;
            _currentFunctionReturnType = SemanticType.Void;
            _currentMethodName = propDef.Name;
            _controlFlowDepth = 0;
            _currentFunctionIsGenerator = false;
            _currentFunctionIsAsync = false;
            _currentMethodIsOverride = false;
            _currentMethodIsDunder = false;

            var previousFlow = _narrowingFlow;
            var previousFacts = _currentFacts;
            _narrowingFlow = ComputeNarrowingFlow(observer.Body);
            _currentFacts = System.Array.Empty<Analysis.ControlFlow.NarrowingFact>();

            foreach (var stmt in observer.Body)
            {
                CheckStatement(stmt);
            }

            _narrowingFlow = previousFlow;
            _currentFacts = previousFacts;
            _currentFunctionReturnType = previousFunctionReturnType;
            _currentMethodName = previousMethodName;
            _controlFlowDepth = previousControlFlowDepth;
            _currentFunctionIsGenerator = previousIsGenerator;
            _currentFunctionIsAsync = previousIsAsync;
            _currentMethodIsOverride = previousMethodIsOverride;
            _currentMethodIsDunder = previousMethodIsDunder;

            _symbolTable.ExitScope();
        }
    }

    /// <summary>
    /// Resolves property types from their type annotations in the AST.
    /// Must be called after field type resolution and before member checking.
    /// For mixed auto+custom properties, also synthesizes a backing field.
    /// </summary>
    private void ResolvePropertyTypes(TypeSymbol typeSymbol, System.Collections.Immutable.ImmutableArray<Statement> body)
    {
        for (int i = 0; i < typeSymbol.Properties.Count; i++)
        {
            var propSymbol = typeSymbol.Properties[i];
            if (propSymbol.Type is UnknownType)
            {
                // The declaring annotation across every accessor of the name — the getter's or the
                // auto-property's first, then a setter's value parameter — so the accessors' written
                // order does not decide the type, and a setter's `-> None` is never the type
                // (#2370, R-JD; it was taken from whichever PropertyDef came first, and a setter's
                // return annotation stood in for the property's type).
                var declaredAnnotation = body
                    .OfType<PropertyDef>()
                    .Where(p => p.MemberKey() == (propSymbol.Name, propSymbol.ExplicitInterface))
                    .DeclaredTypeAnnotation();

                if (declaredAnnotation != null)
                {
                    var resolvedType = _typeResolver.ResolveTypeAnnotation(declaredAnnotation, AnnotationPosition.Value);
                    if (resolvedType != SemanticType.Unknown)
                    {
                        typeSymbol.Properties[i] = propSymbol with { Type = resolvedType };
                    }
                }
            }
        }

        // Synthesize backing fields for mixed auto+custom properties.
        // Group PropertyDefs by member key (R-JH, #2390). If a group has both auto and function-style
        // defs, the auto-property generates a private backing field (_name) so that custom
        // accessor bodies can reference self._name.
        var propGroups = body.OfType<PropertyDef>().GroupBy(p => p.MemberKey());
        foreach (var group in propGroups)
        {
            var autoProp = group.FirstOrDefault(p => !p.IsFunctionStyle);
            var hasFunctionStyle = group.Any(p => p.IsFunctionStyle);

            if (autoProp != null && hasFunctionStyle)
            {
                var backingFieldName = "_" + autoProp.Name;
                // Only add if not already declared
                if (!typeSymbol.Fields.Any(f => f.Name == backingFieldName))
                {
                    var propType = autoProp.Type != null
                        ? _typeResolver.ResolveTypeAnnotation(autoProp.Type, AnnotationPosition.Value)
                        : SemanticType.Unknown;

                    var backingField = new VariableSymbol
                    {
                        Name = backingFieldName,
                        Kind = SymbolKind.Variable,
                        Type = propType,
                        AccessLevel = AccessLevel.Private,
                        DeclaringFilePath = _currentFilePath,
                        NameDeclarationLine = autoProp.NameLineStart,
                        NameDeclarationColumn = autoProp.NameColumnStart,
                        NameDeclarationColumnEnd = autoProp.NameColumnEnd,
                    };
                    SemanticBinding.SetVariableType(backingField, propType);
                    typeSymbol.Fields.Add(backingField);
                    _symbolTable.Define(backingField);
                }
            }
        }
    }

    /// <summary>
    /// Check if a function body is abstract (single ellipsis or pass statement).
    /// </summary>
    private static bool IsAbstractBody(FunctionDef func)
    {
        return AstHelper.IsAbstractStubBody(func.Body);
    }

    private static bool ContainsYield(System.Collections.Immutable.ImmutableArray<Statement> statements)
        => StatementWalker.Any(statements, stmt => stmt is YieldStatement);

    /// <summary>
    /// A method's bracket-attribute arguments, each type-checked as an expression in the scope the method is declared
    /// in, its type's body (plan-777361 D8, #2432): so the class-body rule (D3, D4) decides a bare name there, a
    /// qualified one binds as it does anywhere, and the constant position judges what the checker bound. The emitter
    /// then prints the argument by the ordinary read route (<see cref="SemanticInfo.IsCheckedAttributeArgument"/>).
    /// A source generator's attribute takes run-time values and is no constant position. Attributes anywhere else, and
    /// a union's, are #2779's (out of plan-777361 by the owner's ruling 22): they stay unchecked.
    /// </summary>
    private void CheckMemberAttributeArguments(FunctionDef method)
    {
        if (_currentClass is not { TypeKind: TypeKind.Class or TypeKind.Struct or TypeKind.Interface }
            || SymbolTable.ClassifyScope(_symbolTable.CurrentScope.Name) != SymbolTable.ScopeKind.TypeBody)
            return;

        var previousOwner = _initializerOwner;
        _initializerOwner = AttributeArgumentReader(method);
        try
        {
            foreach (var decorator in method.Decorators)
            {
                if (!decorator.IsBracketAttribute || _symbolTable.LookupType(decorator.Name) is { IsSourceGenerator: true })
                    continue;
                foreach (var argument in decorator.Arguments)
                    CheckAttributeArgument(argument);
                foreach (var keywordArgument in decorator.KeywordArguments)
                    CheckAttributeArgument(keywordArgument.Value);
            }
        }
        finally
        {
            _initializerOwner = previousOwner;
        }
    }

    private void CheckAttributeArgument(Expression argument)
    {
        CheckExpression(argument);

        // A member access the checker bound no member to keeps the attribute printer's own spelling: a .NET enum's member
        // written snake_case (`StringComparison.ordinal`, decorators.md) is mangled there, and the ordinary read route
        // does not spell it (CS0117 in a function body too, a defect of its own).
        if (AstHelper.UnwrapParenthesized(argument) is MemberAccess member
            && ConstEligibility.ResolvesToCompileTimeMember(member, _semanticInfo, SemanticBinding) == null)
            return;
        _semanticInfo.MarkCheckedAttributeArgument(argument);
    }

    private void DetectGeneratorAttributes(Statement declaration)
    {
        var decorators = declaration switch
        {
            ClassDef cd => cd.Decorators,
            FunctionDef fd => fd.Decorators,
            StructDef sd => sd.Decorators,
            _ => System.Collections.Immutable.ImmutableArray<Decorator>.Empty
        };

        foreach (var decorator in decorators)
        {
            if (!decorator.IsBracketAttribute)
                continue;

            var symbol = _symbolTable.Lookup(decorator.Name) as TypeSymbol;
            if (symbol is { IsSourceGenerator: true })
            {
                _semanticInfo.AddGeneratorBinding(declaration, symbol, decorator);
            }
        }
    }

    private void ValidateTypeParameterDefaultOrdering(System.Collections.Immutable.ImmutableArray<TypeParameterDef> typeParams)
    {
        bool seenDefault = false;
        string? firstDefaultName = null;

        for (int i = 0; i < typeParams.Length; i++)
        {
            var tp = typeParams[i];
            if (tp.DefaultType != null)
            {
                seenDefault = true;
                firstDefaultName ??= tp.Name;

                // The reference rule is checked BEFORE resolution: a default that names a parameter
                // it cannot see has no resolvable type, so resolving it would stack "type 'T' not
                // found" underneath the SPY0347 that names the actual rule.
                if (!ValidateTypeParameterDefaultReferences(typeParams, i))
                    continue;

                ValidateTypeParameterDefaultConstraints(typeParams, i);
            }
            else if (seenDefault)
            {
                AddError(
                    $"Type parameter '{tp.Name}' without a default follows type parameter '{firstDefaultName}' which has a default",
                    tp.LineStart, tp.ColumnStart,
                    code: DiagnosticCodes.Semantic.TypeParameterDefaultOrdering,
                    span: tp.Span);
            }
        }
    }

    /// <summary>
    /// SPY0347: a type-parameter default may name only the parameters declared before it in the same
    /// list (PEP 696), which is also what the Sharpy spec's <c>class Container[K, V = list[K]]</c>
    /// example depends on. Returns false when it reported.
    ///
    /// <para>This runs at the DECLARATION on purpose. Defaults are resolved where a short type
    /// argument vector is filled, i.e. at the use site, so before #1245 both
    /// <c>class Bad[K = V, V = int]</c> and the self-referential <c>class Bad[K = K]</c> compiled in
    /// total silence whenever the declaration was never used with a short vector — and the valid
    /// <c>class Dup[K, V = K]</c> failed SPY0202 at whatever line happened to use it. Checking the
    /// declaration is what makes the answer a property of the declaration rather than of its
    /// callers.</para>
    ///
    /// <para>An enclosing declaration's parameter (<c>class Outer[T]</c> then
    /// <c>def make[U, W = T]</c>) is refused under the same code. It is in scope everywhere else in
    /// that signature, but a default is read when the declaration is instantiated, where the
    /// enclosing binding is not part of this parameter list — PEP 696 excludes it for the same
    /// reason.</para>
    /// </summary>
    private bool ValidateTypeParameterDefaultReferences(
        System.Collections.Immutable.ImmutableArray<TypeParameterDef> typeParams, int index)
    {
        var typeParam = typeParams[index];
        if (typeParam.DefaultType == null)
            return true;

        var visible = new HashSet<string>(
            typeParams.Take(index).Select(tp => tp.Name), StringComparer.Ordinal);
        var declaredHere = new HashSet<string>(
            typeParams.Select(tp => tp.Name), StringComparer.Ordinal);

        foreach (var reference in EnumerateAnnotationNames(typeParam.DefaultType))
        {
            if (visible.Contains(reference.Name))
                continue;

            string reason;
            if (reference.Name == typeParam.Name)
            {
                reason = $"'{typeParam.Name}' cannot be its own default";
            }
            else if (declaredHere.Contains(reference.Name))
            {
                reason = $"'{reference.Name}' is declared after '{typeParam.Name}'";
            }
            else if (_symbolTable.Lookup(reference.Name) is TypeParameterSymbol)
            {
                reason = $"'{reference.Name}' belongs to an enclosing declaration";
            }
            else
            {
                continue; // an ordinary type name — not this rule's business
            }

            AddError(
                $"The default for type parameter '{typeParam.Name}' may reference only type parameters declared before it: {reason}",
                reference.LineStart, reference.ColumnStart,
                code: DiagnosticCodes.Semantic.TypeParameterDefaultForwardReference,
                span: reference.Span);
            return false;
        }

        return true;
    }

    /// <summary>
    /// Every name a type annotation mentions, itself first and then its type arguments, so a nested
    /// default like <c>V = list[K]</c> is inspected as thoroughly as the bare <c>V = K</c>.
    /// </summary>
    private static IEnumerable<TypeAnnotation> EnumerateAnnotationNames(TypeAnnotation annotation)
    {
        yield return annotation;
        foreach (var typeArg in annotation.TypeArguments)
        {
            foreach (var nested in EnumerateAnnotationNames(typeArg))
                yield return nested;
        }
    }

    private void ValidateTypeParameterDefaultConstraints(
        System.Collections.Immutable.ImmutableArray<TypeParameterDef> typeParams, int index)
    {
        var typeParam = typeParams[index];
        if (typeParam.DefaultType == null)
            return;

        // Resolved here, at the DECLARATION, and reporting — this is the one place a default's own
        // names are diagnosed. Resolution otherwise happens where a short type-argument vector is
        // filled, i.e. at the use site, so `class Dup[K, V = NoSuchType]` was accepted in silence
        // until someone wrote `Dup[str]`, and then reported at THAT line, once per reference
        // (#1245). Running unconditionally (not just when constraints exist) is what moves the
        // report to the declaration; the use-site calls pass reportDiagnostics: false.
        //
        // The preceding parameters are in scope, so `V: str = K` sees K as the type parameter it is
        // and the constraint check below reads K's own constraints rather than failing to find it.
        var defaultType = _typeResolver.ResolveTypeParameterDefault(
            typeParams, index, System.Array.Empty<SemanticType>(), reportDiagnostics: true);
        if (defaultType is UnknownType || typeParam.Constraints.IsEmpty)
            return;

        // A default that IS an earlier type parameter carries no type of its own to test — what has
        // to hold is PEP 696's bound rule: the referenced parameter's constraints must satisfy the
        // defaulting parameter's. `class Dup[K: str, V: str = K]` is fine, `class Dup[K, V: str = K]`
        // is not, because nothing forces K to be a str (#1245).
        var defaultConstraints = defaultType is TypeParameterType earlier
            ? earlier.Constraints
            : System.Collections.Immutable.ImmutableArray<Parser.Ast.ConstraintClause>.Empty;

        foreach (var constraint in typeParam.Constraints)
        {
            switch (constraint)
            {
                case Parser.Ast.ClassConstraint when defaultType is TypeParameterType:
                    if (!defaultConstraints.Any(c => c is Parser.Ast.ClassConstraint))
                    {
                        AddError(
                            $"Default type parameter '{defaultType.GetDisplayName()}' for type parameter '{typeParam.Name}' is not constrained to a reference type (class)",
                            typeParam.DefaultType.LineStart, typeParam.DefaultType.ColumnStart,
                            code: DiagnosticCodes.Semantic.TypeParameterDefaultViolatesConstraint,
                            span: typeParam.DefaultType.Span);
                    }
                    break;

                case Parser.Ast.ClassConstraint when defaultType.IsValueType:
                    AddError(
                        $"Default type '{defaultType.GetDisplayName()}' for type parameter '{typeParam.Name}' is a value type, but constraint requires a reference type (class)",
                        typeParam.DefaultType.LineStart, typeParam.DefaultType.ColumnStart,
                        code: DiagnosticCodes.Semantic.TypeParameterDefaultViolatesConstraint,
                        span: typeParam.DefaultType.Span);
                    break;

                case Parser.Ast.StructConstraint when defaultType is TypeParameterType:
                    if (!defaultConstraints.Any(c => c is Parser.Ast.StructConstraint))
                    {
                        AddError(
                            $"Default type parameter '{defaultType.GetDisplayName()}' for type parameter '{typeParam.Name}' is not constrained to a value type (struct)",
                            typeParam.DefaultType.LineStart, typeParam.DefaultType.ColumnStart,
                            code: DiagnosticCodes.Semantic.TypeParameterDefaultViolatesConstraint,
                            span: typeParam.DefaultType.Span);
                    }
                    break;

                case Parser.Ast.StructConstraint when !defaultType.IsValueType:
                    AddError(
                        $"Default type '{defaultType.GetDisplayName()}' for type parameter '{typeParam.Name}' is a reference type, but constraint requires a value type (struct)",
                        typeParam.DefaultType.LineStart, typeParam.DefaultType.ColumnStart,
                        code: DiagnosticCodes.Semantic.TypeParameterDefaultViolatesConstraint,
                        span: typeParam.DefaultType.Span);
                    break;

                case Parser.Ast.TypeConstraint tc:
                    var constraintType = _typeResolver.ResolveTypeAnnotation(tc.Type, AnnotationPosition.Value);
                    if (constraintType is UnknownType)
                        break;

                    var satisfied = defaultType is TypeParameterType
                        ? defaultConstraints.OfType<Parser.Ast.TypeConstraint>().Any(earlierConstraint =>
                            _typeResolver.ResolveTypeAnnotation(earlierConstraint.Type, AnnotationPosition.Value)
                                is { } earlierType and not UnknownType
                            && IsAssignable(earlierType, constraintType))
                        : IsAssignable(defaultType, constraintType);

                    if (!satisfied)
                    {
                        AddError(
                            $"Default type '{defaultType.GetDisplayName()}' for type parameter '{typeParam.Name}' does not satisfy constraint '{constraintType.GetDisplayName()}'",
                            typeParam.DefaultType.LineStart, typeParam.DefaultType.ColumnStart,
                            code: DiagnosticCodes.Semantic.TypeParameterDefaultViolatesConstraint,
                            span: typeParam.DefaultType.Span);
                    }
                    break;
            }
        }
    }

}
