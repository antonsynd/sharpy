using System.IO;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Discovery;
using Sharpy.Compiler.Lowering;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Shared;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;
using static Sharpy.Compiler.CodeGen.EmittedTreePrecedence;

namespace Sharpy.Compiler.CodeGen;

/// <summary>
/// RoslynEmitter partial class: Function calls, member access, index/slice access,
/// module paths, generic builtins
/// </summary>
internal partial class RoslynEmitter
{
    private ExpressionSyntax GenerateCall(FunctionCall call)
    {
        // Handle functools.partial(f, ...) — compatibility shim that emits an equivalent lambda.
        // The spec is recorded by the TypeChecker; the emitter reads it instead of
        // re-classifying via FunctoolsPartialHelper (#1520).
        if (_context.SemanticInfo?.GetFunctoolsPartialSpec(call) is { } partialSpec)
        {
            return GenerateFunctoolsPartialCall(call, partialSpec);
        }

        if (_context.SemanticInfo?.GetCallableObjectDispatch(call) is { } callableDispatch)
        {
            var objExpr = GenerateExpression(call.Function);
            var invokeAccess = MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression,
                objExpr,
                IdentifierName(callableDispatch.InvokeMethodName));
            // The resolved __call__ symbol drives the SAME argument generator every other call arm
            // uses, so keyword arguments become named arguments and a reordered (`*args` /
            // keyword-only) C# signature is respected. Emitting only the positional list dropped
            // every keyword argument on the floor — CS7036 behind SPY0908 (#1672).
            var callableTarget = _context.SemanticInfo?.GetCallTarget(call);
            var args = GenerateReorderedCallArguments(call, callableTarget);
            return InvocationExpression(invokeAccess, ArgumentList(SeparatedList(args)));
        }

        // A parenthesized callee — (foo)(5), (p.method)(5), (identity[int])(5) — wraps the inner
        // expression in Parenthesized. The semantic phase already pinned the call target through the
        // wrapper (CheckExpression recurses through Parenthesized), so unwrap once here and dispatch
        // every callee-shape arm below on this unwrapped `callee`. Without the unwrap a parenthesized
        // plain-identifier or member-access callee misses every proper arm and falls to the delegate
        // fall-through, emitting (Foo)(5) — which C# re-parses as a cast (CS0246 → SPY0908). Purely
        // structural — no type or lowering decision (#1138 for the generic arms, #1147 for the rest).
        var callee = call.Function;
        while (callee is Parenthesized parenCallee)
            callee = parenCallee.Expression;

        // The binding the checker recorded for the written bare callee (D5), read only for that node:
        // the rewrites below synthesize an Identifier the checker never saw.
        var writtenCallee = callee;
        var writtenCalleeBinding = _context.SemanticInfo?.GetCalleeBinding(call);

        // A generic reference — callee[T, ...] — lowers off the single GenericReference fact the
        // semantic phase materialized on the callee node: Box[int](42), identity[int](42),
        // json.loads[int](text), difflib.SequenceMatcher[str](...), recv.convert[int](x),
        // Outer.Inner[int](42). The resolver already decided the callee kind, its target symbol and
        // its type arguments, so this reads the kind and applies the matching emission body — no
        // per-kind try-cascade and no symbol re-inspection (#1143, #1164, Critical Rule 2 pattern
        // (b)). Every generic-reference shape now arrives as a fact; a callee[T, ...] without one is
        // ordinary value indexing and belongs to the arms below. The fact is keyed on the IndexAccess
        // the TypeChecker saw, which is the unwrapped `callee` above (#1147).
        if (callee is IndexAccess genericReferenceAccess
            && _context.SemanticInfo?.GetGenericReference(genericReferenceAccess) is { } genericReference)
        {
            var result = GenerateGenericReferenceCall(genericReferenceAccess, genericReference, call);
            if (result != null)
                return result;
        }

        // `builtins.dict()` is the BARE `dict()`, spelled so no local binding can capture it. The
        // TypeChecker resolved it against the registry and recorded CalleeRouting.Builtin; applying
        // that fact means emitting the bare spelling's emission, so the callee becomes the bare name
        // and the arm below reads the registry instead of the collapsed scope. Without this the
        // qualified syntax survived into C# as `Sharpy.Builtins.Dict()`, which names no method
        // (#1322).
        var isBuiltinsQualified = callee is MemberAccess { IsNullConditional: false }
            && _context.SemanticInfo?.GetCalleeRouting(call) == CalleeRouting.Builtin;
        if (isBuiltinsQualified && callee is MemberAccess builtinsQualified)
        {
            var resolvedName = _context.SemanticInfo?.GetCalleeAliasTargetName(call)
                ?? builtinsQualified.Member;
            callee = new Identifier
            {
                Name = resolvedName,
                LineStart = builtinsQualified.LineStart,
                ColumnStart = builtinsQualified.ColumnStart,
                LineEnd = builtinsQualified.LineEnd,
                ColumnEnd = builtinsQualified.ColumnEnd,
                Span = builtinsQualified.Span
            };
        }
        // Type alias transparency (#1527, #1587): an alias callee routed to Builtin needs
        // its name rewritten to the TARGET's name so the emitter's name-keyed paths find it.
        // Also applies after the builtins-qualified rewrite above: `lib.Handle("42")` where
        // Handle aliases int becomes Identifier("Handle") which then needs rewriting to "int".
        if (_context.SemanticInfo?.GetCalleeRouting(call) == CalleeRouting.Builtin
            && callee is Identifier aliasId)
        {
            // The alias the checker bound for the callee (D5): a function-scoped alias is invisible
            // to the collapsed-scope lookup, which answers only for a callee the checker recorded
            // no binding on.
            var aliasSymbol = ((ReferenceEquals(aliasId, writtenCallee) ? writtenCalleeBinding : null)
                ?? _context.LookupSymbol(aliasId.Name)) as TypeAliasSymbol;
            if (aliasSymbol?.TypeAnnotation != null)
            {
                callee = new Identifier
                {
                    Name = aliasSymbol.TypeAnnotation.Name,
                    LineStart = aliasId.LineStart,
                    ColumnStart = aliasId.ColumnStart,
                    LineEnd = aliasId.LineEnd,
                    ColumnEnd = aliasId.ColumnEnd,
                    Span = aliasId.Span
                };
            }
        }

        if (callee is Identifier funcName)
        {
            // The TypeChecker records whether this call targets a builtin or a user symbol
            // while scopes are live. At codegen time scopes are collapsed (only the global scope
            // is visible), so the emitter's own lookup would see the global-seeded builtin even
            // when a local variable shadows it. Read the semantic fact first (#1326).
            var calleeRouting = _context.SemanticInfo?.GetCalleeRouting(call);

            bool isBuiltinFunc;
            if (calleeRouting == CalleeRouting.UserSymbol)
            {
                isBuiltinFunc = false;
            }
            else
            {
                isBuiltinFunc = _context.IsBuiltinFunction(funcName.Name)
                                && !funcName.IsNameBacktickEscaped;
            }

            // The symbol the checker bound for this callee while scopes were live (plan-777361 D5:
            // a bare callee dispatches on the symbol the scope walk bound, whatever an outer
            // binding of the name is). The collapsed-scope lookup sees only module-level names, so
            // reading it first called the module's `x` for a local, parameter or loop variable
            // `x` (CS1955 behind SPY0908, or the outer function's value). It answers only for a
            // callee the checker recorded no binding on. A class-body sibling with no symbol of
            // its own (a property) is bound too, by its recorded read, which emits it.
            var symbol = (ReferenceEquals(funcName, writtenCallee) ? writtenCalleeBinding : null)
                ?? (_context.SemanticInfo?.GetClassBodySiblingRead(funcName) != null
                    ? null
                    : _context.LookupSymbol(funcName.Name));
            if (symbol != null && funcName.IsNameBacktickEscaped != symbol.IsNameBacktickEscaped)
                symbol = null;

            // A bare call the checker resolved to a class-body sibling method (P21h D8; plan-777361
            // D3): the recorded fact and the node-keyed symbol name the member, which outranks the
            // module function or builtin a scope lookup by name would find.
            if (_context.SemanticInfo?.GetClassBodySiblingRead(funcName) != null
                && _context.SemanticInfo.GetIdentifierSymbol(funcName) is FunctionSymbol siblingMethod)
            {
                symbol = siblingMethod;
                isBuiltinFunc = false;
            }

            // `from builtins import len as blen` binds the alias's SPELLING to the registry's own
            // symbol. Every arm below is keyed by the callee's NAME — the generic-builtin list, the
            // str-len special case, the mangled Builtins.<Name> call — so become the builtin's
            // spelling here rather than teaching each of them about aliases. This is the same
            // rewrite the builtins-qualified arm above performs, for the same reason: the semantic
            // phase already decided what this call targets, and the emitter applies that decision
            // (#1383). The span is untouched, so diagnostics still point at what the user wrote.
            if (symbol?.BuiltinAliasOf is { } aliasedBuiltin)
            {
                funcName = funcName with { Name = aliasedBuiltin.Name };
                isBuiltinFunc = calleeRouting != CalleeRouting.UserSymbol
                                && !funcName.IsNameBacktickEscaped;
            }

            // The one thing the qualified spelling changes is WHERE the symbol comes from: the
            // registry, never the scope. Everything after this is bare's own derivation, unchanged,
            // so the two spellings emit the same C# for the same name — including the split that
            // makes `str(5)` the conversion function while `dict()` constructs. Being immune to
            // shadowing is the whole point of writing `builtins.`, so the shadow adjustments below
            // are skipped for it (#1322).
            if (isBuiltinsQualified)
            {
                symbol = (Symbol?)_context.SymbolTable.BuiltinRegistry.GetType(funcName.Name)
                    ?? _context.SymbolTable.BuiltinRegistry.GetFunction(funcName.Name);
            }
            // When the TypeChecker says a user binding shadows the builtin, the scope-collapsed
            // lookup answer (the global-seeded builtin) is wrong — null it so the emitter does
            // not treat the call as a type instantiation or constructor (#1326).
            if (calleeRouting == CalleeRouting.UserSymbol && symbol != null
                && _context.SymbolTable.BuiltinRegistry.IsBuiltinSymbol(symbol))
                symbol = null;
            if (!isBuiltinsQualified && isBuiltinFunc && symbol != null
                && !_context.SymbolTable.BuiltinRegistry.IsBuiltinSymbol(symbol))
                isBuiltinFunc = false;
            if (!isBuiltinsQualified && isBuiltinFunc && !funcName.IsNameBacktickEscaped
                && symbol is FunctionSymbol fs2
                && GetCodeGenInfo(fs2) is { } cgi && !cgi.IsModuleLevel)
                isBuiltinFunc = false;

            // Handle direct calls to asyncio functions (from asyncio import gather, sleep)
            if (symbol is FunctionSymbol { OriginalModule: Shared.SyntheticModuleNames.Asyncio })
            {
                return GenerateAsyncioCall(funcName.Name, call);
            }

            // isinstance(expr, T) → expr is T, against the type the semantic phase decided the
            // operand denotes. Must intercept BEFORE argument evaluation because the second argument
            // names a type, not a value.
            //
            // WHAT THE OPERAND DENOTES IS NOT DECIDED HERE (Critical Rule 2). This arm used to read
            // the operand expression's shape and map it by name — `MapType(new TypeAnnotation { Name
            // = typeId.Name })` — which is how a bare generic became the unspellable `Box<T>`
            // (CS0305 → SPY0908, #1207) and a tuple of type names became a tuple of method groups
            // (CS1503, #1213). The TypeChecker's type-operand classifier now resolves the operand
            // once and rejects at semantic time every shape that has no single closed type, so an
            // un-lowerable operand never arrives here and this arm only applies what it was given.
            // An operand with no recorded lowering is not a type test at all (a shadowed
            // `isinstance`, a `System.Type` value) and falls through to the ordinary call below.
            if (funcName.Name == BuiltinFunctionNames.IsInstance
                && call.Arguments.Length == 2
                && TypeTestTypeSyntax(call.Arguments[1]) is { } typeTest)
            {
                var value = GenerateExpression(call.Arguments[0]);
                return Binary(SyntaxKind.IsExpression, value, typeTest);
            }

            // Check if this is a type instantiation (calling a class or struct constructor)
            // We use the symbol table which is populated during semantic analysis.
            // This handles both local type definitions and imported types.
            // NOTE: Builtin functions are NOT type instantiations (e.g., int(x) is a conversion function)
            var isTypeInstantiation = !isBuiltinFunc &&
                                      symbol is TypeSymbol typeSymbol &&
                                      (typeSymbol.TypeKind == Semantic.TypeKind.Class ||
                                       typeSymbol.TypeKind == Semantic.TypeKind.Struct);

            // Resolve the callee FunctionSymbol for argument reordering.
            // For type instantiations, look up the constructor from the TypeSymbol.
            // Fall back to the semantic-info call target for CLR types whose constructors
            // are not populated by CachedModuleDiscovery.
            FunctionSymbol? directCallTarget = symbol as FunctionSymbol;
            if (directCallTarget == null && symbol is TypeSymbol callTypeSymbol)
            {
                directCallTarget = ResolveConstructorForCall(callTypeSymbol, call)
                    ?? _context.SemanticInfo?.GetCallTarget(call);
            }
            // Decided BEFORE the generic argument generation: this lowering builds its own
            // argument list from the same AST nodes, so generating them here first produced every
            // argument and the key expression twice and discarded one set. GenerateExpression is
            // not pure — it can push into the enclosing sink, which is flushed unconditionally
            // — so a speculative generation is a duplicated side effect waiting for the right
            // argument (#1228's rule, found live by the re-entry tripwire, #1334).
            if (isBuiltinFunc)
            {
                // Variadic value form of min()/max() with key= → route to the iterable+key
                // overload to avoid CS1744 from the params-overload's missing key slot (#1012).
                var minMaxValueFormWithKey = TryGenerateMinMaxValueFormWithKey(call, funcName);
                if (minMaxValueFormWithKey != null)
                    return minMaxValueFormWithKey;
            }

            var allArgs = GenerateReorderedCallArguments(call, directCallTarget);

            if (isBuiltinFunc)
            {
                // Generic builtins need explicit type arguments
                if (funcName.Name is BuiltinNames.Reversed or BuiltinNames.Sorted)
                {
                    return GenerateGenericBuiltinCall(funcName.Name, call, allArgs);
                }

                // iter(s) on strings → StringHelpers.Iterate(s), which yields one-character STRINGS.
                // Sharpy.Builtins.Iter<T>(IEnumerable<T>) would bind T = char on a CLR string and
                // hand back an Iterator<char>, disagreeing with the Iterator[str] the checker
                // records for this call — the CS0266-behind-SPY0908 shape the StringHelpers.Reversed
                // remarks describe. Mirrors the reversed(s) arm below (#1468).
                if (funcName.Name == BuiltinNames.Iter && call.Arguments.Length == 1
                    && GetExpressionSemanticType(call.Arguments[0]) == SemanticType.Str)
                {
                    return InvocationExpression(
                        MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                            MakeGlobalQualifiedName("Sharpy", "StringHelpers"),
                            IdentifierName("Iterate")))
                        .AddArgumentListArguments(Argument(allArgs[0].Expression));
                }

                // len(s) on strings → s.Length (string doesn't implement ISized)
                if (funcName.Name == "len" && call.Arguments.Length == 1
                    && GetExpressionSemanticType(call.Arguments[0]) == SemanticType.Str)
                {
                    return Member(allArgs[0].Expression, "Length");
                }

                // Use explicit AliasQualifiedName to handle all expression contexts (f-strings, etc.)
                //
                // The CLR method name comes from the RECORDED call target (the overload the checker
                // selected, whose ClrMethodName is the reflected `Builtins.<Method>`), and only falls
                // back to PascalCasing the spelling when nothing was recorded. PascalCasing the
                // spelling turned `uint8(x)` into `Builtins.Uint8` (the method is `UInt8`) and
                // `int32(x)`/`int64(x)`/`float64(x)` into methods that do not exist (`Int`, `Long`,
                // `Float`) — CS0117 behind SPY0908 for six widths and all six C# alias spellings
                // (#1637). Which conversion a spelling denotes is a fact of the CLR type, decided
                // once in semantic analysis; the emitter reads it (repo rule 2).
                var recordedBuiltinTarget = _context.SemanticInfo?.GetCallTarget(call);
                var csharpMethodName = NameCasing.ResolveMethod(funcName.Name,
                    funcName.IsNameBacktickEscaped, GetClrMethodName(recordedBuiltinTarget));
                var inferredTypeArgs = _context.SemanticInfo?.GetInferredTypeArguments(call);
                if (inferredTypeArgs is { Count: > 0 })
                {
                    var qualifiedBase = MakeGlobalQualifiedName("Sharpy", "Builtins");
                    var typeArgSyntax = inferredTypeArgs
                        .Select(t => _typeMapper.MapSemanticType(t)).ToArray();
                    var genericMethod = GenericName(csharpMethodName)
                        .WithTypeArgumentList(TypeArgumentList(
                            SeparatedList(typeArgSyntax)));
                    return InvocationExpression(
                        MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                            qualifiedBase, genericMethod))
                        .WithArgumentList(ArgumentList(SeparatedList(allArgs)));
                }
                var builtinName = MakeGlobalQualifiedName("Sharpy", "Builtins", csharpMethodName);
                return InvocationExpression(builtinName)
                    .WithArgumentList(ArgumentList(SeparatedList(allArgs)));
            }

            if (isTypeInstantiation && symbol is TypeSymbol typeSymbolForName)
            {
                // For type instantiation, use fully qualified name if type is from another file.
                // For aliased imports (e.g., "from helper import Config as Cfg"), resolve the
                // original type name so we generate "Helper.Config", not "Helper.Cfg".
                var originalTypeName = GetCodeGenInfo(typeSymbolForName)?.OriginalImportName ?? funcName.Name;
                var name = GetFullyQualifiedTypeName(typeSymbolForName, originalTypeName);
                // GetFullyQualifiedTypeName returns the BARE name for a same-file type; qualify it
                // through the module shape so a construction from a sibling class (a test/fixture
                // class) resolves without a `using static` self-import (#1683).
                if (!name.Contains('.', StringComparison.Ordinal)
                    && _typeMapper.QualifySameFileTypeName(typeSymbolForName, name) is { } qualifiedSameFile)
                {
                    name = qualifiedSameFile;
                }

                // Generic instantiation resolves the name through CSharpTypeNames (builtin
                // collections: set → Sharpy.Set); for a user type it uses the SAME fully-qualified
                // name as the non-generic path, so an imported generic type constructed bare
                // (`Slot(1, "a")` from `from genlib import Slot`) emits
                // global::Sharpy.Test.Genlib.Slot<int, string> and no longer leans on a `using static`
                // (#1683) — the qualified name subsumes the old bare PascalCase for same-file types.
                var genericBaseName = ClrTypeBridge.SpecialCases.TryGetWrapperCollectionName(funcName.Name)
                    ?? name;

                var exprType = _context.SemanticInfo?.GetExpressionType(call);

                // dict(a=1, b=2): the keyword NAMES are the keys, so this is the
                // collection-initializer form of the equivalent dict literal, not a C#
                // named-argument call. Passing them through the argument list is CS1739 (#1220).
                // The dict[str, V] this reads was resolved by the TypeChecker.
                if (call.KeywordArguments.Length > 0 && call.Arguments.Length == 0
                    && exprType is GenericType { Name: BuiltinNames.Dict } keywordDictType
                    && keywordDictType.TypeArguments.Count == 2
                    && keywordDictType.TypeArguments.All(t => t is not UnknownType))
                {
                    return GenerateKeywordDictConstruction(call, keywordDictType);
                }

                var hasResolvedGenericArgs = exprType is GenericType resolvedGeneric
                    && resolvedGeneric.TypeArguments.Count > 0
                    && resolvedGeneric.TypeArguments.All(t => t is not UnknownType);
                if (hasResolvedGenericArgs)
                {
                    // DefaultDict: wrap type-reference arguments in factory lambdas.
                    // DefaultDict(list) → new DefaultDict<string, List<int>>(() => new List<int>())
                    var genericExprType = (GenericType)exprType!;
                    if (string.Equals(funcName.Name, BuiltinNames.DefaultDict, StringComparison.OrdinalIgnoreCase)
                        && genericExprType.TypeArguments.Count >= 2
                        && call.Arguments.Length >= 1)
                    {
                        var valueTypeSyntax = _typeMapper.MapSemanticType(genericExprType.TypeArguments[1]);
                        allArgs = WrapDefaultDictFactoryArgs(call, allArgs, valueTypeSyntax);
                    }
                }
                else if (_context.SemanticInfo?.GetInferredTypeArguments(call) is not { Count: > 0 })
                {
                    // For builtin collection types, use the fully-qualified Sharpy.X name.
                    // If we reached here, neither the expression type nor inference supplied
                    // generic args. Try to infer element type from the constructor argument:
                    // list(d.keys()) → new Sharpy.List<string>(d.Keys) when d.keys() is IEnumerable<string>
                    var collectionName = ClrTypeBridge.SpecialCases.TryGetWrapperCollectionName(funcName.Name);
                    if (collectionName != null)
                    {
                        var needsGlobalQualification = !string.IsNullOrEmpty(_context.ProjectNamespace)
                            && collectionName.Contains('.', StringComparison.Ordinal);
                        if (call.Arguments.Length == 1)
                        {
                            var elementType = TryInferElementTypeFromArg(call.Arguments[0]);
                            if (elementType != null)
                            {
                                var elementTypeSyntax = _typeMapper.MapSemanticType(elementType);
                                var genericTypeSyntax = TypeSyntaxMapper.QualifiedGenericName(
                                    collectionName, needsGlobalQualification, elementTypeSyntax);
                                return ObjectCreationExpression(genericTypeSyntax)
                                    .WithArgumentList(ArgumentList(SeparatedList(allArgs)));
                            }
                        }
                        NameSyntax collectionTypeSyntax = needsGlobalQualification
                            ? MakeGlobalQualifiedName(collectionName.Split('.'))
                            : ParseQualifiedName(collectionName);
                        return ObjectCreationExpression(collectionTypeSyntax)
                            .WithArgumentList(ArgumentList(SeparatedList(allArgs)));
                    }
                }

                return GenerateTypeInstantiation(call, name, allArgs, genericBaseName);
            }

            // Regular function call — check if this is a local variable/parameter (callable)
            // before falling back to PascalCase for module-level functions.
            // The slot must belong to THIS spelling, exactly as the read path in
            // GetMangledVariableName requires: the slot key collapses case, so a call to the module
            // function `Zed` found the slot of a local or parameter `zed` and emitted `zed()` on an
            // int — CS0149, surfacing as SPY0908 (#1276).
            // Try the scope-resolved symbol first, then the node-keyed identifier symbol
            // from SemanticInfo (which sees local variables that LookupSymbol cannot after
            // scopes are collapsed).
            var resolvedCalleeSymbol = symbol
                ?? _context.SemanticInfo?.GetIdentifierSymbol(funcName);
            var codeGenInfo = resolvedCalleeSymbol != null ? GetCodeGenInfo(resolvedCalleeSymbol) : null;
            string? funcCSharpName;
            if (codeGenInfo is { IsModuleLevel: false } && resolvedCalleeSymbol is VariableSymbol)
            {
                funcCSharpName = codeGenInfo.GetVersionedCSharpName();
            }
            else if (codeGenInfo?.CSharpName != null)
            {
                funcCSharpName = codeGenInfo.CSharpName;
            }
            else if (resolvedCalleeSymbol is FunctionSymbol)
            {
                funcCSharpName = ModuleFunctionCSharpName(codeGenInfo, GetClrMethodName(resolvedCalleeSymbol), funcName);
            }
            else
            {
                // No scope-visible symbol and no CodeGenInfo — the callee is a local variable
                // (parameter, lambda, partial) whose scope was collapsed. Route through
                // GenerateExpression so the node-keyed identifier symbol resolves correctly.
                funcCSharpName = null;
            }

            // If the callee is a narrowed Optional delegate (e.g., `if cb is not None: cb(x)`),
            // or no symbol was found (local variable/parameter in a collapsed scope), generate
            // through GenerateExpression so the node-keyed symbol resolves correctly.
            // A module-level function (own module or imported) is emitted fully qualified as
            // global::[Namespace.]ModuleClass.Func so no `using` set can shadow it or collide with a
            // same-named namespace (#1683) — the callee twin of the identifier read arm. Null for a
            // local/parameter/class-member callee, which keeps its bare spelling.
            ExpressionSyntax calleeExpr;
            if (funcCSharpName == null || _context.SemanticInfo?.GetNarrowedReadLowering(callee) != null)
            {
                calleeExpr = GenerateExpression(callee);
            }
            else if (resolvedCalleeSymbol is FunctionSymbol { IsGeneric: true }
                     && _context.SemanticInfo?.GetInferredTypeArguments(call) is { Count: > 0 } inferredFnTypeArgs
                     && inferredFnTypeArgs.All(t => t is not UnknownType))
            {
                // The binding the checker inferred IS the call's binding (#1797): written out, so
                // Roslyn binds `F<sbyte>(xs, 7)` exactly as the checker did rather than re-inferring
                // T from (List<sbyte>, int) and failing (CS0411) where the checker's constant
                // conversion admitted the literal. The same materialized fact the builtin arm above
                // already writes; a vector inference left open is not written (Roslyn's own
                // inference stays the fallback there, as before).
                // funcCSharpName is a bare function name, so QualifiedGenericName yields a
                // GenericName (a SimpleNameSyntax) that can ride behind the module container.
                var genericName = (SimpleNameSyntax)TypeSyntaxMapper.QualifiedGenericName(funcCSharpName,
                    inferredFnTypeArgs.Select(t => _typeMapper.MapSemanticType(t)).ToArray());
                calleeExpr = QualifyModuleMember(resolvedCalleeSymbol, genericName) ?? genericName;
            }
            else
            {
                calleeExpr = (resolvedCalleeSymbol != null
                        ? QualifyModuleMember(resolvedCalleeSymbol, EscapedIdentifierName(funcCSharpName))
                        : null)
                    ?? ParseQualifiedName(funcCSharpName);
            }
            return InvocationExpression(calleeExpr)
                .WithArgumentList(ArgumentList(SeparatedList(allArgs)));
        }

        // Handle method calls on objects: obj.method() or ClassName.static_method()
        if (callee is MemberAccess memberAccess)
        {
            // Check for asyncio module calls: asyncio.gather() → Task.WhenAll(), asyncio.sleep() → Task.Delay()
            if (memberAccess.Object is Identifier asyncioId && asyncioId.Name == Shared.SyntheticModuleNames.Asyncio)
            {
                var asyncioSym = _context.LookupSymbol(asyncioId.Name);
                if (asyncioSym is ModuleSymbol)
                {
                    return GenerateAsyncioCall(memberAccess.Member, call);
                }
            }

            // Check for union case construction: Shape.Circle(5.0) → new Shape.Circle(5.0), and the
            // nested spelling Outer.Shape.Circle(5.0) where the union is itself a nested type (#1729).
            // The union symbol is resolved from the access object whether it is a bare name or a
            // nested member access; its emitted containment chain comes from the same
            // BuildNestedTypeName the nested-type construction arm below uses, so a nested union's
            // full chain (Outer.Shape) and a module-level union's bare name (Shape) both fall out.
            {
                // #1674/#1907: the MATERIALIZED fact first. CheckUnionCaseConstruction records the
                // union it resolved for this call whatever the callee's spelling, so the
                // module-qualified `lib.U.A(...)` takes the same lowering as the bare `U.A(...)` it
                // used to diverge from (a plain invocation, CS1955 behind SPY0908). The shape
                // derivation below stays as the fallback for calls the checker did not record —
                // error-recovered ones, and any route that reaches codegen without that arm.
                var unionTypeSym = _context.SemanticInfo?.GetUnionCaseConstruction(call)?.UnionSymbol
                    ?? ResolveUnionFromAccessObject(memberAccess.Object);
                if (unionTypeSym is { TypeKind: Semantic.TypeKind.Union })
                {
                    var caseCSharpName = NameCasing.ResolveType(memberAccess.Member, isBacktickEscaped: memberAccess.IsMemberBacktickEscaped);

                    // For generic unions, include type arguments on the union segment:
                    // Option<int>.Some(42) (BuildNestedTypeName carries them on the innermost part).
                    NameSyntax unionNameSyntax;
                    if (unionTypeSym.IsGeneric)
                    {
                        var exprType = _context.SemanticInfo?.GetExpressionType(call);
                        if (exprType is GenericType resolvedGeneric && resolvedGeneric.TypeArguments.Count > 0
                            && resolvedGeneric.TypeArguments.All(t => t is not UnknownType))
                        {
                            var typeArgsSyntax = resolvedGeneric.TypeArguments
                                .Select(t => _typeMapper.MapSemanticType(t))
                                .ToArray();
                            unionNameSyntax = BuildNestedTypeName(unionTypeSym, typeArgsSyntax);
                        }
                        else
                        {
                            unionNameSyntax = BuildNestedTypeName(unionTypeSym);
                        }
                    }
                    else
                    {
                        unionNameSyntax = BuildNestedTypeName(unionTypeSym);
                    }

                    var qualifiedCaseName = QualifiedName(unionNameSyntax, IdentifierName(caseCSharpName));

                    var caseCallTarget = _context.SemanticInfo?.GetCallTarget(call);
                    var caseAllArgs = GenerateReorderedCallArguments(call, caseCallTarget);

                    return ObjectCreationExpression(qualifiedCaseName)
                        .WithArgumentList(ArgumentList(SeparatedList(caseAllArgs)));
                }
            }

            // Check for nested type construction: Outer.Inner(42) → new Outer.Inner(42)
            // Also handles multi-level: Outer.Middle.Inner(42)
            // Module-qualified: lib.Registry.Entry(9) → new Lib.Registry.Entry(9) (#1523)
            {
                var nestedSym = ResolveNestedTypeFromAccess(memberAccess);
                if (nestedSym != null && (nestedSym.TypeKind == Semantic.TypeKind.Class ||
                                          nestedSym.TypeKind == Semantic.TypeKind.Struct))
                {
                    var typeArgsSyntax = ResolvedConstructionTypeArguments(call);
                    NameSyntax qualifiedName;

                    // For nested types from other modules, use TypeSyntaxMapper to emit
                    // the full module-qualified declaring chain (#1523, mirrors #1435).
                    if (!string.IsNullOrEmpty(nestedSym.DefiningModule)
                        || (!string.IsNullOrEmpty(nestedSym.DefiningFilePath)
                            && !string.Equals(nestedSym.DefiningFilePath, _context.SourceFilePath, StringComparison.OrdinalIgnoreCase)))
                    {
                        var mappedType = _typeMapper.MapSemanticType(
                            new Semantic.UserDefinedType { Name = nestedSym.Name, Symbol = nestedSym });
                        if (typeArgsSyntax is { Length: > 0 } && mappedType is NameSyntax baseName)
                        {
                            qualifiedName = baseName;
                        }
                        else if (mappedType is NameSyntax nameSyntax)
                        {
                            qualifiedName = nameSyntax;
                        }
                        else
                        {
                            qualifiedName = BuildNestedTypeName(nestedSym, typeArgsSyntax);
                        }
                    }
                    else
                    {
                        qualifiedName = BuildNestedTypeName(nestedSym, typeArgsSyntax);
                    }

                    var nestedCallTarget = ResolveConstructorForCall(nestedSym, call);
                    var nestedAllArgs = GenerateReorderedCallArguments(call, nestedCallTarget);

                    return ObjectCreationExpression(qualifiedName)
                        .WithArgumentList(ArgumentList(SeparatedList(nestedAllArgs)));
                }
            }

            // Check for module-qualified constructor call: fractions.Fraction(1, 2) →
            // new global::...Fraction(1, 2). Resolve the member through the module-export
            // machinery; if it is an exported class/struct TypeSymbol, emit object creation
            // (routing through the shared instantiation helper for generic-arg handling).
            {
                var moduleType = TryResolveModuleExportedType(memberAccess);
                if (moduleType is { } mt
                    && (mt.Symbol.TypeKind == Semantic.TypeKind.Class
                        || mt.Symbol.TypeKind == Semantic.TypeKind.Struct))
                {
                    var ctorTarget = ResolveConstructorForCall(mt.Symbol, call)
                        ?? _context.SemanticInfo?.GetCallTarget(call);
                    var ctorArgs = GenerateReorderedCallArguments(call, ctorTarget);
                    var baseName = GetFullyQualifiedTypeName(mt.Symbol, mt.OriginalName);
                    return GenerateTypeInstantiation(call, baseName, ctorArgs);
                }
            }

            // Handle static method calls on primitive types: int.parse(s), float.parse(s),
            // bytes.fromhex(s). The TypeChecker records these via SetMemberAccessResolution;
            // the emitter reads the recorded fact only (Rule 2) — there is deliberately no
            // name-based fallback, because a missing resolution means the call was never
            // semantically checked and must not be silently forwarded to Roslyn (#1347).
            var staticResolution = _context.SemanticInfo?.GetMemberAccessResolution(memberAccess);
            if (staticResolution is { } sr && sr.Member is FunctionSymbol { IsStatic: true } staticMethod)
            {
                var staticCallTarget = GetPrimitiveStaticCallTarget(sr.Owner.Name, staticMethod.Name);
                if (staticCallTarget != null)
                {
                    var staticArgs = call.Arguments.Select(a => Argument(GenerateExpression(a))).ToArray();
                    return InvocationExpression(ParseQualifiedName(staticCallTarget))
                        .WithArgumentList(ArgumentList(SeparatedList(staticArgs)));
                }
            }

            // A nested type CONSTRUCTED through a generic reference: G[int].Inner() → new G<int>.Inner().
            // The declaring segment carries the type arguments (the nested type declares none), so it is
            // spelled from the recorded denoted type — not BuildNestedTypeName, which would emit the open
            // `G.Inner` (CS0305). The type-denoting classifier recorded the denoted type on the receiver
            // (#1817).
            if (memberAccess.Object is IndexAccess denotedNestedReceiver
                && _context.SemanticInfo?.GetDenotedType(denotedNestedReceiver) is Semantic.GenericType denotedNestedOwner
                && denotedNestedOwner.GenericDefinition is { } denotedNestedDef
                && denotedNestedDef.NestedTypes.FirstOrDefault(n => n.Name == memberAccess.Member) is { } denotedNestedType
                && denotedNestedType.TypeKind is Semantic.TypeKind.Class or Semantic.TypeKind.Struct
                && _typeMapper.MapSemanticType(denotedNestedOwner) is NameSyntax denotedOwnerName)
            {
                var nestedTypeName = QualifiedName(denotedOwnerName,
                    IdentifierName(NameCasing.ResolveType(denotedNestedType.Name, denotedNestedType.IsNameBacktickEscaped)));
                var denotedNestedCtor = ResolveConstructorForCall(denotedNestedType, call);
                var denotedNestedArgs = GenerateReorderedCallArguments(call, denotedNestedCtor);
                return ObjectCreationExpression(nestedTypeName)
                    .WithArgumentList(ArgumentList(SeparatedList(denotedNestedArgs)));
            }

            // Narrowed Optional delegate field invocation: self._cb(msg) after
            // `if self._cb is not None`. The callee is a delegate-typed field, not a
            // method — generate through GenerateMemberAccess so the recorded narrowing accessor
            // (.Unwrap()/!) is applied to the callee, then invoke the resulting delegate.
            if (_context.SemanticInfo?.GetNarrowedReadLowering(memberAccess) != null
                && GetExpressionSemanticType(memberAccess) is Semantic.FunctionType)
            {
                var delegateCallee = GenerateMemberAccess(memberAccess);
                var delegateArgs = GenerateReorderedCallArguments(call, funcSymbol: null);
                return InvocationExpression(ParenthesizedExpression(delegateCallee))
                    .WithArgumentList(ArgumentList(SeparatedList(delegateArgs)));
            }

            // super().__op__(args) — an operator dunder — lowers to a CAST-based operator
            // application (#1740): ((Base)receiver) op args. C# operator resolution is static, so
            // the cast alone selects Base's own operator with no virtual dispatch and no `base`
            // keyword — `base` is never legal as a bare operand (CS0175), which is exactly what
            // GenerateExpression(SuperExpression) below would hand to a Binary/Prefix operand.
            // Valid in every host (instance or the static operator an inlined dunder body becomes),
            // because GenerateSelfReceiver already resolves to the right identifier in either case.
            //
            // Gated on DunderMapping's own binary/unary coverage, not merely the presence of the
            // recorded fact (#1905): the checker's SuperOperatorApplication tag also covers
            // __eq__/__matmul__/__implicit__/__explicit__, which are NOT real C# operator overloads
            // (they are ordinary — sometimes virtual — instance methods, or conversions with no
            // args to apply). A cast does not bypass virtual dispatch for an ordinary method call,
            // so applying it to __eq__'s `Equals` override would turn `base.Equals(x)` into
            // `((Base)this).Equals(x)` — still virtual-dispatching back to the override that made
            // the call, i.e. infinite recursion. Those dunders fall through to the unchanged
            // SuperExpression -> base route below, which is already correct for them.
            var superOperatorLowering = OperatorLoweringOf(call);
            var isSuperOperatorApplication = memberAccess.Object is SuperExpression
                && superOperatorLowering.Kind == OperatorLoweringKind.SuperOperatorApplication
                && (DunderMapping.TryGetBinaryExpressionKind(memberAccess.Member) != null
                    || DunderMapping.TryGetUnaryExpressionKind(memberAccess.Member) != null);

            // A static method reached through a CONSTRUCTED generic reference: Comparer[int].create(cmp)
            // → global::...Comparer<int>.Create(cmp). The receiver is spelled from the recorded denoted
            // type (a CLOSED generic), never GenerateExpression on the IndexAccess, which would emit an
            // element access on the open type (CS0305). This subsumes the former AST re-derivation arm —
            // one authority, the classifier's denoted type (#1817).
            var obj = isSuperOperatorApplication
                ? Cast(_typeMapper.MapSemanticType(superOperatorLowering.NarrowTo!), GenerateSelfReceiver())
                : _context.SemanticInfo?.GetDenotedType(memberAccess.Object) is { } denotedCallReceiver
                    ? _typeMapper.MapSemanticType(denotedCallReceiver)
                    : GenerateExpression(memberAccess.Object);

            // Cross-dunder calls: transform operator dunders to C# operator expressions.
            // e.g., self.__lt__(other) → this < other, self.__neg__() → -this
            // This must happen BEFORE regular method name resolution so that operator dunders
            // emit operators instead of method calls. Unknown dunders are now compile errors (SPY0414).
            if (DunderMapping.IsDunderMethod(memberAccess.Member))
            {
                var binaryKind = DunderMapping.TryGetBinaryExpressionKind(memberAccess.Member);
                if (binaryKind != null && call.Arguments.Length == 1)
                {
                    var arg = GenerateExpression(call.Arguments[0]);
                    return Binary(binaryKind.Value, obj, arg);
                }

                var unaryKind = DunderMapping.TryGetUnaryExpressionKind(memberAccess.Member);
                if (unaryKind != null && call.Arguments.Length == 0)
                {
                    return Prefix(unaryKind.Value, obj);
                }
            }

            // Apply name mangling to method name
            // First check for dunder methods, then Python list method mappings (append -> Add, etc.)
            // For discovery-loaded CLR methods, prefer the original CLR name (preserves acronym casing).
            var resolvedMethodSymbol = (Symbol?)_context.SemanticInfo?.GetCallTarget(call)
                ?? _context.SemanticInfo?.GetMemberAccessResolution(memberAccess)?.Member;
            var resolvedClrMethodName = GetClrMethodName(resolvedMethodSymbol)
                ?? GetIrResolvedClrMemberName(memberAccess);
            // The word-boundary table (setdefault/popitem, #1069) applies only to the builtin
            // collections it was written for. A discovered type may deliberately spell a method to
            // reverse-mangle cleanly — OrderedDict's one-capital `Popitem` demangles to `popitem`,
            // so `od.popitem()` resolves; forcing the table's `PopItem` there would reference a
            // nonexistent member (CS1061). Gate the table on a builtin-collection receiver.
            var receiverType = GetExpressionSemanticType(memberAccess.Object);
            var isBuiltinCollectionReceiver =
                receiverType is GenericType { Name: BuiltinNames.List or BuiltinNames.Dict or BuiltinNames.Set };
            // A module-level function called through its module (`util.main()`) is spelled by its
            // one materialized name — the name its declaration reads (#2065: a non-entry `main` is
            // MainFunc).
            var moduleFunctionName = resolvedMethodSymbol is FunctionSymbol
                && GetCodeGenInfo(resolvedMethodSymbol) is { IsModuleLevel: true, CSharpName: { } declaredName }
                    ? declaredName
                    : null;
            var methodName = moduleFunctionName
                ?? DunderMapping.ResolveCSharpName(memberAccess.Member)
                ?? (isBuiltinCollectionReceiver ? NameMangler.GetCollectionMethodMapping(memberAccess.Member) : null)
                ?? NameCasing.ResolveMethod(memberAccess.Member, memberAccess.IsMemberBacktickEscaped, resolvedClrMethodName);

            // CLR property access: if the member is a property (not a method) on a
            // discovery-loaded type and the call has no arguments, emit property access
            // without invocation parens. E.g., Python d.keys() → C# d.Keys (not d.Keys()).
            // The decision is recorded in SemanticInfo by the TypeChecker (#1519).
            if (_context.SemanticInfo?.IsClrPropertyCall(call) == true)
            {
                return MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    obj,
                    IdentifierName(methodName));
            }

            // Guard: super().__init__() outside constructor context would produce base.Constructor()
            // which is invalid C#. This should have been handled in GenerateConstructor.
            if (methodName == "Constructor" && memberAccess.Object is SuperExpression)
            {
                return EmitNotImplementedExpression(
                    "super().__init__() must be in __init__ method body to be converted to base constructor call",
                    DiagnosticCodes.CodeGen.UnsupportedFeature, call.LineStart, call.ColumnStart);
            }

            // Generate arguments (reorder for C# compliance if needed).
            // The semantic-info-resolved symbol (from overload resolution during type checking)
            // is the correct overload for this call site. No emitter-side re-resolution (#1519).
            var methodCallTarget = resolvedMethodSymbol as FunctionSymbol;
            var allArgs = GenerateReorderedCallArguments(call, methodCallTarget);

            // Handle null conditional method calls: obj?.Method(args)
            if (memberAccess.IsNullConditional)
            {
                return GenerateNullConditionalMethodCall(obj, memberAccess, methodName, allArgs, call);
            }

            // Interface default method promotion: if the method is a default method
            // on an interface (not overridden by the class), call through an interface cast.
            // In C#, default interface methods can only be called through interface-typed refs.
            // The decision is recorded in SemanticInfo by the TypeChecker (#1519).
            var defaultMethodInterface = _context.SemanticInfo?.GetDefaultInterfaceDispatch(call);
            if (defaultMethodInterface != null)
            {
                var castExpr = ParenthesizedExpression(
                    Cast(IdentifierName(defaultMethodInterface), obj));
                var castMethodAccess = MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    castExpr,
                    IdentifierName(methodName));
                return InvocationExpression(castMethodAccess)
                    .WithArgumentList(ArgumentList(SeparatedList(allArgs)));
            }

            // Static-extension dispatch (#1071, #1072, #1085): the TypeChecker tagged this call to emit
            // as global::Ext.Method(receiver, args...) so an instance-style call can't silently bind a
            // shadowing BCL method (C# prefers instance methods over extensions). The receiver becomes
            // the extension's first argument, ahead of the reordered call arguments.
            var staticDispatch = GetIrStaticExtensionDispatch(memberAccess);
            if (staticDispatch != null)
            {
                var extensionType = MakeGlobalQualifiedName(staticDispatch.ExtensionTypeName.Split('.'));
                var staticMethodAccess = MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    extensionType,
                    IdentifierName(staticDispatch.MethodName));
                var staticArgs = new[] { Argument(obj) }.Concat(allArgs);
                return InvocationExpression(staticMethodAccess)
                    .WithArgumentList(ArgumentList(SeparatedList(staticArgs)));
            }

            // A member reachable only through an explicitly-implemented interface takes the same
            // receiver cast on a CALL that the property-style access takes below (#1572): the fact is
            // keyed on the member-access node, whichever expression consumes it.
            var callInterfaceCast = _context.SemanticInfo?.GetInterfaceCastLowering(memberAccess);
            if (callInterfaceCast != null)
                obj = ParenthesizedExpression(CastExpression(MakeInterfaceCastTypeName(callInterfaceCast), obj));

            // Generate: obj.Method(args)
            var methodAccess = MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression,
                obj,
                IdentifierName(methodName));

            return InvocationExpression(methodAccess)
                .WithArgumentList(ArgumentList(SeparatedList(allArgs)));
        }

        // Fallback: arbitrary expression as call target — dispatch on the top-level-unwrapped callee.
        // Handles: get_handler()("arg"), callbacks[0]("arg"), (lambda x: x)(42), chained calls, etc.
        var callTarget = GenerateExpression(callee);

        // Lambdas need explicit delegate cast for invocation in C#: ((Func<int, int>)(x => x * 2))(21)
        // The lambda may be bare or wrapped in a Parenthesized AST node → ParenthesizedExpressionSyntax
        var innerExprForCheck = callTarget;
        if (innerExprForCheck is ParenthesizedExpressionSyntax parenSyntax)
            innerExprForCheck = parenSyntax.Expression;

        if (innerExprForCheck is SimpleLambdaExpressionSyntax or ParenthesizedLambdaExpressionSyntax)
        {
            // Get the type of the lambda from semantic info. `callee` is already unwrapped of any
            // Parenthesized wrappers, so the semantic fact keyed on the inner lambda node is reachable.
            var lambdaType = _context.SemanticInfo?.GetExpressionType(callee);
            if (lambdaType is Semantic.FunctionType ft && !ft.HasUnresolvedTypes())
            {
                var delegateType = _typeMapper.MapSemanticType(ft);
                // Parenthesize the lambda before casting to prevent C# parser ambiguity:
                // (Func<int,int>)x => x*2 is parsed as cast-of-x, not cast-of-lambda.
                // ((Func<int,int>)(x => x*2)) is correct.
                callTarget = ParenthesizedExpression(
                    CastExpression(delegateType, ParenthesizedExpression(innerExprForCheck)));
            }
            else
            {
                // Bare lambda without type annotations — C# requires an explicit delegate type
                // for lambda invocation, so this produces CS0149 at the C# level.
                callTarget = ParenthesizedExpression(innerExprForCheck);
            }
        }

        var fallbackCallTarget = _context.SemanticInfo?.GetCallTarget(call);
        var fallbackAllArgs = GenerateReorderedCallArguments(call, fallbackCallTarget);

        return InvocationExpression(callTarget)
            .WithArgumentList(ArgumentList(SeparatedList(fallbackAllArgs)));
    }

    /// <summary>
    /// Lowers a called generic reference — <c>callee[T, ...](args)</c> — by the
    /// <see cref="GenericReferenceKind"/> the semantic phase resolved, dispatching to the emission
    /// body for that kind. Which kind this is and which symbol it targets were decided by the
    /// GenericReferenceResolver and are read here from the materialized
    /// <see cref="GenericReference"/>; the bodies only build syntax, mapping the written type
    /// arguments through the shared type mapper exactly as an annotation position does (#1143).
    /// <para>Returns null when the reference's target does not denote something constructible or
    /// callable in this position (e.g. a module-exported generic type that is neither a class nor a
    /// struct), leaving the caller's remaining callee arms to run.</para>
    /// </summary>
    private ExpressionSyntax? GenerateGenericReferenceCall(
        IndexAccess indexAccess, GenericReference reference, FunctionCall call)
    {
        switch (reference.Kind)
        {
            case GenericReferenceKind.ArrayTypeRef:
                return GenerateArrayConstruction(reference, call);

            case GenericReferenceKind.TupleTypeRef:
                return GenerateTupleConversion(call);

            case GenericReferenceKind.GenericTypeRef:
                return indexAccess.Object is Identifier typeName
                       && reference.TargetSymbol is TypeSymbol genericTypeSymbol
                    ? GenerateGenericTypeInstantiation(indexAccess, reference, typeName, genericTypeSymbol, call)
                    : null;

            case GenericReferenceKind.NestedTypeRef:
                return indexAccess.Object is MemberAccess nestedTypeAccess
                       && reference.TargetSymbol is TypeSymbol nestedTypeSymbol
                    ? GenerateNestedGenericInstantiation(indexAccess, reference, nestedTypeSymbol, call)
                    : null;

            case GenericReferenceKind.Builtin:
            case GenericReferenceKind.UserFunction:
                return indexAccess.Object is Identifier funcName
                       && reference.TargetSymbol is FunctionSymbol genericFuncSymbol
                    ? GenerateGenericFunctionInvocation(
                        indexAccess, reference, funcName, genericFuncSymbol,
                        isBuiltin: reference.Kind == GenericReferenceKind.Builtin, call)
                    : null;

            case GenericReferenceKind.ModuleFunction:
                return indexAccess.Object is MemberAccess moduleFuncAccess
                       && reference.TargetSymbol is FunctionSymbol moduleFuncSymbol
                    ? GenerateModuleGenericFunctionCall(indexAccess, reference, moduleFuncAccess, moduleFuncSymbol, call)
                    : null;

            case GenericReferenceKind.ModuleType:
                return indexAccess.Object is MemberAccess moduleTypeAccess
                       && reference.TargetSymbol is TypeSymbol moduleTypeSymbol
                    ? GenerateModuleGenericTypeInstantiation(indexAccess, reference, moduleTypeAccess, moduleTypeSymbol, call)
                    : null;

            case GenericReferenceKind.InstanceMethod:
            case GenericReferenceKind.BclInstanceMethod:
                return indexAccess.Object is MemberAccess methodAccess
                       && reference.TargetSymbol is FunctionSymbol methodSymbol
                    ? GenerateInstanceGenericMethodCall(indexAccess, reference, methodAccess, methodSymbol, call)
                    : null;

            case GenericReferenceKind.BclExtensionMethod:
                return indexAccess.Object is MemberAccess extensionAccess
                       && reference.ClrMemberName is { } extensionClrName
                       && reference.LoweredTypeArgs is { Count: > 0 } extensionTypeArgs
                    ? GenerateBclExtensionMethodCall(
                        extensionAccess, extensionClrName, extensionTypeArgs, call)
                    : null;

            default:
                return null;
        }
    }

    /// <summary>
    /// The C# type-argument list for a generic reference — type OR function. The written arguments
    /// map through <see cref="TypeSyntaxMapper.MapTypeArgumentsFromExpression"/>, the same authority
    /// an annotation position uses, so a nested <c>list[int]</c> argument resolves identically in
    /// both. Any trailing arguments the resolver filled from PEP-696 type-parameter defaults have no
    /// written form at all (<c>Pair[int]</c> declaring <c>Pair[K, V = str]</c> emits
    /// <c>Pair&lt;int, string&gt;</c>), so they are taken from the materialized
    /// <see cref="GenericReference.TypeArgs"/> — the vector semantic analysis completed (#1192).
    ///
    /// <para>The function-shaped emissions mapped the written index alone until #1219, which is why
    /// the checker's default fill was invisible to them: it completed the vector in place and on the
    /// recorded fact, and the emitter re-derived from the AST instead of applying it. Reading the
    /// materialized vector here is the repo-rule-2 shape — the emitter applies, it does not
    /// re-derive.</para>
    /// </summary>
    private TypeSyntax[] MapTypeReferenceTypeArguments(IndexAccess indexAccess, GenericReference reference)
    {
        // The checker RESOLVED the written type arguments (reference.TypeArgs); when every one is
        // closed, that resolution is the vector to emit — the same authority every other type
        // position reads — rather than a re-derivation from the written spelling, which renders
        // `f[LiteralString](…)` as `F<LiteralString>` (CS0246 behind SPY0908) where the resolved
        // type maps to `string` (#1797, callee-kind axis). The spelling path stays for a vector
        // the checker left open or unresolved.
        if (reference.TypeArgs.Count > 0 && reference.TypeArgs.All(t => t is not UnknownType))
            return reference.TypeArgs.Select(t => _typeMapper.MapSemanticType(t)).ToArray();

        var written = _typeMapper.MapTypeArgumentsFromExpression(indexAccess.Index);
        if (reference.TypeArgs.Count <= written.Length)
            return written;

        var completed = new TypeSyntax[reference.TypeArgs.Count];
        Array.Copy(written, completed, written.Length);
        for (int i = written.Length; i < reference.TypeArgs.Count; i++)
            completed[i] = _typeMapper.MapSemanticType(reference.TypeArgs[i]);
        return completed;
    }

    /// <summary>
    /// Array construction: <c>array[T](size)</c> → <c>new T[size]</c>. The array constructor takes
    /// exactly one argument (the size), which semantic analysis enforces; a differently shaped call
    /// falls through to the general call path rather than emitting an array creation.
    /// <para>The element type is the one the checker resolved (the reference's single type
    /// argument, which the resolver records only when the written argument resolves), never a
    /// re-derivation from the written spelling: <c>array[()](2)</c> spelled from the AST emitted
    /// <c>new object[2]</c> and <c>array[tuple[()]](3)</c> <c>new ValueTuple&lt;&gt;[3]</c> (CS7003) while
    /// the checker typed both as arrays of the zero-arity tuple (#2003, #1967).</para>
    /// </summary>
    private ExpressionSyntax? GenerateArrayConstruction(GenericReference reference, FunctionCall call)
    {
        if (call.Arguments.Length != 1)
            return null;

        var elementType = _typeMapper.MapSemanticType(reference.TypeArgs[0]);
        var sizeExpr = GenerateExpression(call.Arguments[0]);
        return ArrayCreationExpression(
            ArrayType(elementType)
                .AddRankSpecifiers(
                    ArrayRankSpecifier(
                        SingletonSeparatedList<ExpressionSyntax>(sizeExpr))));
    }

    /// <summary>
    /// Tuple conversion: <c>tuple[int, str](t)</c> → <c>((ValueTuple&lt;int, string&gt;)(t))</c>
    /// (#1200). A tuple's arity is part of its type, so the semantic phase resolved this to a
    /// conversion whose argument is already assignable to the written tuple type — the value needs no
    /// rebuilding, and emitting a <c>ValueTuple</c> constructor around it produced CS7036 (one tuple
    /// argument where the constructor wants one argument per member). The cast is what makes the C#
    /// type equal the type the checker gave the expression when the two differ element-wise
    /// (<c>tuple[float, str]((1, "a"))</c>), the same way an annotated <c>x: float = 1</c> emits a
    /// real double; C# tuple conversions apply element-wise, so it is a no-op when they match. A
    /// differently shaped call cannot reach here: the checker rejects any arity but one.
    /// </summary>
    private ExpressionSyntax? GenerateTupleConversion(FunctionCall call)
    {
        if (call.Arguments.Length != 1)
            return null;

        var argument = ParenthesizedExpression(GenerateExpression(call.Arguments[0]));
        return GetExpressionSemanticType(call) is Semantic.TupleType tupleTarget
            ? ParenthesizedExpression(CastExpression(_typeMapper.MapSemanticType(tupleTarget), argument))
            : argument;
    }

    /// <summary>
    /// Generic type instantiation through a bare type name: <c>Box[int](42)</c> →
    /// <c>new Box&lt;int&gt;(42)</c>.
    /// </summary>
    private ExpressionSyntax GenerateGenericTypeInstantiation(
        IndexAccess indexAccess, GenericReference reference, Identifier typeName,
        TypeSymbol genericTypeSymbol, FunctionCall call)
    {
        var typeArgsSyntax = MapTypeReferenceTypeArguments(indexAccess, reference);

        // Resolve the C# name through the single naming seam so this construction position agrees
        // with the annotation position: a wrapper collection (list/dict/set) stays Sharpy.List; an
        // imported/cross-file type is fully qualified (an imported raw-BCL List[int]() emits
        // System.Collections.Generic.List<int>, not the bare List<int> that collided with
        // Sharpy.List → CS0104); a current-file user type keeps its short name (#1139).
        var csharpGenericTypeName = _typeMapper.GetTypeNameForReference(typeName.Name, typeName.IsNameBacktickEscaped);
        var genericTypeSyntax = TypeSyntaxMapper.QualifiedGenericName(csharpGenericTypeName, typeArgsSyntax);

        // Generate arguments (reorder for C# compliance if needed)
        var genericTypeCallTarget = ResolveConstructorForCall(genericTypeSymbol, call);
        var allArgs = GenerateReorderedCallArguments(call, genericTypeCallTarget);

        // DefaultDict: wrap type-reference arguments in factory lambdas.
        // defaultdict[str, list[int]](list) → new DefaultDict<string, List<long>>(() => new List<long>())
        // The DefaultDict constructor takes Func<TValue>, not a type reference.
        if (string.Equals(typeName.Name, BuiltinNames.DefaultDict, StringComparison.OrdinalIgnoreCase)
            && call.Arguments.Length >= 1
            && typeArgsSyntax.Length >= 2)
        {
            allArgs = WrapDefaultDictFactoryArgs(call, allArgs, typeArgsSyntax[1]);
        }

        return ObjectCreationExpression(genericTypeSyntax)
            .WithArgumentList(ArgumentList(SeparatedList(allArgs)));
    }

    /// <summary>
    /// Generic function call through a bare name: <c>identity[int](42)</c> →
    /// <c>Identity&lt;int&gt;(42)</c>, or, for a registry builtin,
    /// <c>global::Sharpy.Builtins.Map&lt;int, int&gt;(...)</c>. Whether the callee is a genuine
    /// builtin or a user function shadowing a builtin name (<c>def map[T]</c>, #1003) is the
    /// resolver's <see cref="GenericReferenceKind"/> decision, passed in as
    /// <paramref name="isBuiltin"/>.
    /// </summary>
    private ExpressionSyntax GenerateGenericFunctionInvocation(
        IndexAccess indexAccess, GenericReference reference, Identifier funcName,
        FunctionSymbol genericFuncSymbol, bool isBuiltin, FunctionCall call)
    {
        var typeArgsSyntax = MapTypeReferenceTypeArguments(indexAccess, reference);

        // Generate arguments (reorder for C# compliance if needed)
        var allArgs = GenerateReorderedCallArguments(call, genericFuncSymbol);

        if (isBuiltin)
        {
            var genericFuncSyntax = GenericName(
                    NameCasing.ResolveMethod(funcName.Name, funcName.IsNameBacktickEscaped, GetClrMethodName(genericFuncSymbol)))
                .WithTypeArgumentList(TypeArgumentList(SeparatedList(typeArgsSyntax)));
            var qualifiedBase = MakeGlobalQualifiedName("Sharpy", "Builtins");
            return InvocationExpression(
                MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, qualifiedBase, genericFuncSyntax))
                .WithArgumentList(ArgumentList(SeparatedList(allArgs)));
        }

        // A user function is the plain call's callee with its type arguments written: named by the
        // one callee-name helper, behind the members class that owns it (#2151, plan-074752 D7).
        // Bare, `ident[int](3)` named nothing from a type body or for any from-import (CS0103).
        var callee = ModuleFunctionMember(
            GetCodeGenInfo(genericFuncSymbol), GetClrMethodName(genericFuncSymbol), funcName, typeArgsSyntax);
        return InvocationExpression(QualifyModuleMember(genericFuncSymbol, callee) ?? callee)
            .WithArgumentList(ArgumentList(SeparatedList(allArgs)));
    }

    /// <summary>
    /// Nested generic type instantiation: <c>Outer.Inner[int](42)</c> →
    /// <c>new Outer.Inner&lt;int&gt;(42)</c>. <paramref name="nestedTypeSymbol"/> is the nested type the
    /// resolver bound (<see cref="GenericReferenceKind.NestedTypeRef"/>, #1164), so no symbol-table
    /// walk happens here: the whole qualified name is spelled from that symbol's declaring-type
    /// chain by <see cref="BuildNestedTypeName"/>, the same builder the no-type-argument spelling
    /// uses (#1217).
    /// <para>Note the innermost segment's source changed with that unification: it is now the
    /// SYMBOL's name rather than <c>memberAccess.Member</c>'s source spelling. They agree for
    /// ordinary names, and for a backtick-escaped one the symbol is the CORRECT source — see
    /// <see cref="BuildNestedTypeName"/>, which explains why the old verbatim spelling was
    /// CS0426.</para>
    /// </summary>
    private ExpressionSyntax GenerateNestedGenericInstantiation(
        IndexAccess indexAccess, GenericReference reference,
        TypeSymbol nestedTypeSymbol, FunctionCall call)
    {
        var typeArgsSyntax = MapTypeReferenceTypeArguments(indexAccess, reference);
        var qualifiedGenericName = BuildNestedTypeName(nestedTypeSymbol, typeArgsSyntax);

        var constructorTarget = ResolveConstructorForCall(nestedTypeSymbol, call);
        var allArgs = GenerateReorderedCallArguments(call, constructorTarget);

        return ObjectCreationExpression(qualifiedGenericName)
            .WithArgumentList(ArgumentList(SeparatedList(allArgs)));
    }

    /// <summary>
    /// Generic function call on an imported module: <c>json.loads[int](text)</c> →
    /// <c>Json.Loads&lt;int&gt;(text)</c>. <paramref name="funcSymbol"/> is the exported function the
    /// resolver bound the member to, so no export table is re-scanned here (#1143).
    /// </summary>
    private ExpressionSyntax GenerateModuleGenericFunctionCall(
        IndexAccess indexAccess, GenericReference reference, MemberAccess memberAccess,
        FunctionSymbol funcSymbol, FunctionCall call)
    {
        var typeArgsSyntax = MapTypeReferenceTypeArguments(indexAccess, reference);
        var genericMethodName = GenericName(
                NameCasing.ResolveMethod(memberAccess.Member, memberAccess.IsMemberBacktickEscaped, GetClrMethodName(funcSymbol)))
            .WithTypeArgumentList(TypeArgumentList(SeparatedList(typeArgsSyntax)));

        var moduleExpr = GenerateExpression(memberAccess.Object);
        var qualifiedCall = MemberAccessExpression(
            SyntaxKind.SimpleMemberAccessExpression, moduleExpr, genericMethodName);

        var allArgs = GenerateReorderedCallArguments(call, funcSymbol);
        return InvocationExpression(qualifiedCall)
            .WithArgumentList(ArgumentList(SeparatedList(allArgs)));
    }

    /// <summary>
    /// Emits an instance generic-method call with explicit type arguments:
    /// <c>recv.convert[int](x)</c> → <c>recv.Convert&lt;int&gt;(x)</c> (#1133), including the raw-BCL
    /// receivers the reflection path resolves (#1136). <paramref name="methodSymbol"/> is the method
    /// the resolver bound, so this is a pure translator: it threads the receiver through a
    /// <see cref="MemberAccessExpression"/> + <see cref="GenericName"/>.
    /// </summary>
    private ExpressionSyntax GenerateInstanceGenericMethodCall(
        IndexAccess indexAccess, GenericReference reference, MemberAccess memberAccess,
        FunctionSymbol methodSymbol, FunctionCall call)
    {
        var typeArgsSyntax = MapTypeReferenceTypeArguments(indexAccess, reference);
        var genericMethodName = GenericName(
                NameCasing.ResolveMethod(memberAccess.Member, memberAccess.IsMemberBacktickEscaped, GetClrMethodName(methodSymbol)))
            .WithTypeArgumentList(TypeArgumentList(SeparatedList(typeArgsSyntax)));

        var receiverExpr = GenerateExpression(memberAccess.Object);
        var qualifiedCall = MemberAccessExpression(
            SyntaxKind.SimpleMemberAccessExpression, receiverExpr, genericMethodName);

        var allArgs = GenerateReorderedCallArguments(call, methodSymbol);
        return InvocationExpression(qualifiedCall)
            .WithArgumentList(ArgumentList(SeparatedList(allArgs)));
    }

    /// <summary>
    /// Emits an extension-method call with explicit type arguments in instance-call syntax:
    /// <c>lst.select[str](f)</c> → <c>lst.Select&lt;int, string&gt;(f)</c> (#1163). Both the CLR method
    /// name and the COMPLETE type-argument vector come from the fact — the receiver-inferred arguments
    /// are not written in the source and cannot be mapped from the index expression, which is why this
    /// kind carries <see cref="GenericReference.LoweredTypeArgs"/>. C# binds the call to
    /// <c>System.Linq.Enumerable</c> because <c>using System.Linq;</c> is always emitted, the same way
    /// the no-type-args spelling <c>lst.first()</c> binds.
    /// </summary>
    private ExpressionSyntax GenerateBclExtensionMethodCall(
        MemberAccess memberAccess, string clrMethodName,
        IReadOnlyList<Semantic.SemanticType> loweredTypeArgs, FunctionCall call)
    {
        var typeArgsSyntax = loweredTypeArgs.Select(_typeMapper.MapSemanticType).ToArray();
        var genericMethodName = GenericName(clrMethodName)
            .WithTypeArgumentList(TypeArgumentList(SeparatedList(typeArgsSyntax)));

        var receiverExpr = GenerateExpression(memberAccess.Object);
        var qualifiedCall = MemberAccessExpression(
            SyntaxKind.SimpleMemberAccessExpression, receiverExpr, genericMethodName);

        // An extension method has no discovered FunctionSymbol, so there is no parameter list to
        // reorder against; the arguments are emitted in source order.
        var allArgs = GenerateReorderedCallArguments(call, funcSymbol: null);
        return InvocationExpression(qualifiedCall)
            .WithArgumentList(ArgumentList(SeparatedList(allArgs)));
    }

    /// <summary>
    /// Handles generic instantiation of a module-qualified type:
    /// <c>difflib.SequenceMatcher[str](None, a, b)</c> →
    /// <c>new global::...SequenceMatcher&lt;string&gt;(None, a, b)</c>.
    /// <paramref name="typeSymbol"/> is the exported type the resolver bound the member to.
    /// Returns null for an exported generic type that is not constructible (neither class nor
    /// struct), leaving the call on the general path.
    /// </summary>
    private ExpressionSyntax? GenerateModuleGenericTypeInstantiation(
        IndexAccess indexAccess, GenericReference reference, MemberAccess memberAccess,
        TypeSymbol typeSymbol, FunctionCall call)
    {
        if (typeSymbol.TypeKind != Semantic.TypeKind.Class
            && typeSymbol.TypeKind != Semantic.TypeKind.Struct)
        {
            return null;
        }

        var typeArgsSyntax = MapTypeReferenceTypeArguments(indexAccess, reference);
        var baseName = GetFullyQualifiedTypeName(typeSymbol, memberAccess.Member);
        var (dottedName, globalQualified) = NormalizeTypeName(baseName);
        var genericTypeSyntax = TypeSyntaxMapper.QualifiedGenericName(
            dottedName, globalQualified, typeArgsSyntax);

        var ctorTarget = ResolveConstructorForCall(typeSymbol, call);
        var allArgs = GenerateReorderedCallArguments(call, ctorTarget);
        return ObjectCreationExpression(genericTypeSyntax)
            .WithArgumentList(ArgumentList(SeparatedList(allArgs)));
    }

    /// <summary>
    /// Emits an <c>ObjectCreationExpression</c> for a constructor call, supplying explicit
    /// generic type arguments when the resolved type is generic (C# has no generic constructor
    /// inference). Shared by the identifier-callee and module-qualified member-access
    /// constructor paths.
    /// <paramref name="baseCSharpName"/> is the C# type name WITHOUT type arguments (possibly
    /// <c>global::</c>-prefixed and/or dotted), as produced by <see cref="GetFullyQualifiedTypeName"/>.
    /// <paramref name="genericBaseName"/>, when supplied, overrides the type name used for
    /// generic instantiation (the identifier path resolves builtin collections through
    /// <see cref="CSharpTypeNames"/>, e.g. <c>set</c> → <c>Sharpy.Set</c>).
    /// </summary>
    private ExpressionSyntax GenerateTypeInstantiation(
        FunctionCall call, string baseCSharpName, ArgumentSyntax[] allArgs, string? genericBaseName = null)
    {
        // Explicit generic type arguments from the resolved expression type
        // (e.g., a generic type called without an explicit subscript: set(), Cell(42)).
        var exprType = _context.SemanticInfo?.GetExpressionType(call);
        if (exprType is GenericType resolvedGeneric && resolvedGeneric.TypeArguments.Count > 0
            && resolvedGeneric.TypeArguments.All(t => t is not UnknownType))
        {
            // NOTE: list("abc") used to be special-cased here (#1067), emitting ListFromStr
            // directly. The iterable-projection ring now records StrToList for every `str` in a
            // builtin iterable position — `list` among them — and the argument arrives already
            // projected, so the ordinary constructor path below emits
            // new Sharpy.List<string>(Builtins.ListFromStr("abc")). Keeping the old arm as well
            // double-projected it into ListFromStr(ListFromStr(s)) (CS1503, #1209).

            var typeArgsSyntax = resolvedGeneric.TypeArguments
                .Select(t => _typeMapper.MapSemanticType(t))
                .ToArray();
            var (genericName, genericGlobal) = NormalizeTypeName(genericBaseName ?? baseCSharpName);
            return ObjectCreationExpression(
                    TypeSyntaxMapper.QualifiedGenericName(genericName, genericGlobal, typeArgsSyntax))
                .WithArgumentList(ArgumentList(SeparatedList(allArgs)));
        }

        // Fallback: inferred type arguments from generic constructor inference.
        // C# does not support generic constructor inference, so we must always emit
        // explicit type arguments: Cell(42) -> new Cell<int>(42)
        if (ResolvedConstructionTypeArguments(call) is { } typeArgsFromInference)
        {
            var (genericName, genericGlobal) = NormalizeTypeName(genericBaseName ?? baseCSharpName);
            return ObjectCreationExpression(
                    TypeSyntaxMapper.QualifiedGenericName(genericName, genericGlobal, typeArgsFromInference))
                .WithArgumentList(ArgumentList(SeparatedList(allArgs)));
        }

        // Non-generic construction.
        var (dottedName, globalQualified) = NormalizeTypeName(baseCSharpName);
        NameSyntax typeSyntax = globalQualified
            ? MakeGlobalQualifiedName(dottedName.Split('.'))
            : ParseQualifiedName(dottedName);
        return ObjectCreationExpression(typeSyntax)
            .WithArgumentList(ArgumentList(SeparatedList(allArgs)));
    }

    /// <summary>
    /// The type-argument vector a constructor call must spell, or null when the construction needs
    /// none. C# has no generic constructor inference, so <c>Box(5)</c> and <c>Outer.Inner(5)</c> alike
    /// have to emit what semantic analysis resolved: the call's own <see cref="GenericType"/>
    /// expression type when it carries a complete one, else the inferred-type-arguments fact (#1193).
    /// </summary>
    private TypeSyntax[]? ResolvedConstructionTypeArguments(FunctionCall call)
    {
        if (_context.SemanticInfo?.GetExpressionType(call) is GenericType resolvedGeneric
            && resolvedGeneric.TypeArguments.Count > 0
            && resolvedGeneric.TypeArguments.All(t => t is not UnknownType))
        {
            return resolvedGeneric.TypeArguments.Select(t => _typeMapper.MapSemanticType(t)).ToArray();
        }

        var inferredTypeArgs = _context.SemanticInfo?.GetInferredTypeArguments(call);
        return inferredTypeArgs is { Count: > 0 }
            ? inferredTypeArgs.Select(t => _typeMapper.MapSemanticType(t)).ToArray()
            : null;
    }

    /// <summary>
    /// Splits a C# type name (as produced by <see cref="GetFullyQualifiedTypeName"/>) into its
    /// dotted form and a flag indicating whether it must be <c>global::</c>-qualified. A name
    /// already carrying a <c>global::</c> prefix is stripped and flagged; otherwise it is flagged
    /// when a project namespace is active and the name is dotted (to avoid namespace prepending).
    /// </summary>
    private (string Dotted, bool GlobalQualified) NormalizeTypeName(string baseCSharpName)
    {
        if (baseCSharpName.StartsWith("global::", StringComparison.Ordinal))
            return (baseCSharpName["global::".Length..], true);

        var globalQualified = !string.IsNullOrEmpty(_context.ProjectNamespace)
            && baseCSharpName.Contains('.', StringComparison.Ordinal);
        return (baseCSharpName, globalQualified);
    }

    /// <summary>
    /// Builds a <see cref="NameSyntax"/> from a fully-qualified C# type name (as produced by
    /// <see cref="GetFullyQualifiedTypeName"/>), preserving <c>global::</c> qualification.
    /// </summary>
    private NameSyntax BuildTypeNameFromFqn(string fqn)
    {
        var (dotted, globalQualified) = NormalizeTypeName(fqn);
        return globalQualified
            ? MakeGlobalQualifiedName(dotted.Split('.'))
            : ParseQualifiedName(dotted);
    }

    /// <summary>
    /// Renders the type the checker recorded for a type operand (an <c>isinstance</c> argument, a
    /// class pattern, a cast target, an <c>except</c> type) as the C# type the test names, or
    /// <c>null</c> when none was recorded — each caller keeps its own fallback or throw. Pure
    /// translation of a decision already made: the recorded closed type supplies the name (#1207,
    /// #1213, #1619). The emitter's only read of the type-test table (#2443).
    /// </summary>
    private TypeSyntax? TypeTestTypeSyntax(Node operand)
        => _context.SemanticInfo?.GetTypeTestType(operand) is { } testType
            ? MapTypeTestTypeName(testType, _context.SemanticInfo.IsTypeTestBareSpellingShadowed(operand))
            : null;

    /// <summary>
    /// Renders a decided test type as C# type syntax. A user/CLR type reaches its name through the
    /// construction position — the same position the module-qualified arm used before classification
    /// (#903) and the one <c>TypeSyntaxMapper</c> documents for isinstance and except clauses. Going
    /// through <c>MapSemanticType</c> instead would take the reference position and re-qualify
    /// non-generic CLR types differently (#1139).
    /// <para>
    /// The construction position spells a same-file top-level type by its short name. Where the
    /// checker recorded that the short name is shadowed at this site (<paramref name="bareSpellingShadowed"/>:
    /// the operand's binding yielded past a same-named nested type of an enclosing type, which C#
    /// finds first), it is qualified through the module shape, as a construction is (#1683): the
    /// emitted test names the type the checker bound (P78 review F7). Everywhere else the short
    /// spelling is kept.
    /// </para>
    /// </summary>
    private TypeSyntax MapTypeTestTypeName(SemanticType testType, bool bareSpellingShadowed)
    {
        if (testType is not UserDefinedType { Symbol: { } typeSymbol } userDefined)
            return _typeMapper.MapSemanticType(testType);

        var name = GetFullyQualifiedTypeName(typeSymbol, userDefined.Name);
        if (bareSpellingShadowed
            && !name.Contains('.', StringComparison.Ordinal)
            && _typeMapper.QualifySameFileTypeName(typeSymbol, name) is { } qualifiedSameFile)
        {
            name = qualifiedSameFile;
        }

        return BuildTypeNameFromFqn(name);
    }

    /// <summary>
    /// Resolves a member access of the form <c>module.TypeName</c> (or nested
    /// <c>module.sub.TypeName</c>) to its exported <see cref="TypeSymbol"/>, applying the
    /// PascalCase fallback for .NET modules. Returns the symbol and the export key used to
    /// resolve it (for fully-qualified name generation), or null when the member access does
    /// not denote a module-exported type.
    /// </summary>
    private (TypeSymbol Symbol, string OriginalName)? TryResolveModuleExportedType(MemberAccess memberAccess)
    {
        var moduleSymbol = ResolveModuleFromExpression(memberAccess.Object);
        if (moduleSymbol == null)
            return null;

        var memberName = memberAccess.Member;
        if (!moduleSymbol.Exports.ContainsKey(memberName) && moduleSymbol.IsNetModule)
        {
            var pascalName = NameCasing.ResolveType(memberName, isBacktickEscaped: memberAccess.IsMemberBacktickEscaped);
            if (moduleSymbol.Exports.ContainsKey(pascalName))
                memberName = pascalName;
        }

        if (moduleSymbol.Exports.TryGetValue(memberName, out var exported)
            && exported is TypeSymbol typeSymbol)
        {
            return (typeSymbol, memberName);
        }

        return null;
    }

    /// <summary>
    /// Resolves an expression to a <see cref="ModuleSymbol"/>: a bare identifier referencing an
    /// imported module, or a nested module member access (e.g., <c>email.message</c>).
    /// Returns null when the expression does not denote a module.
    /// </summary>
    private ModuleSymbol? ResolveModuleFromExpression(Expression expr)
    {
        if (expr is Identifier id)
            return _context.LookupSymbol(id.Name) as ModuleSymbol;

        if (expr is MemberAccess ma)
        {
            var parent = ResolveModuleFromExpression(ma.Object);
            if (parent != null && parent.Exports.TryGetValue(ma.Member, out var sym)
                && sym is ModuleSymbol nested)
            {
                return nested;
            }
        }

        return null;
    }

    /// <summary>
    /// For DefaultDict construction, wraps type-reference arguments in factory lambdas.
    /// <c>defaultdict[str, list[int]](list)</c> becomes
    /// <c>new DefaultDict&lt;string, List&lt;long&gt;&gt;(() =&gt; new List&lt;long&gt;())</c>
    /// because the DefaultDict constructor takes <c>Func&lt;TValue&gt;</c>, not a type reference.
    /// </summary>
    private ArgumentSyntax[] WrapDefaultDictFactoryArgs(
        FunctionCall call, ArgumentSyntax[] allArgs, TypeSyntax valueTypeSyntax)
    {
        if (allArgs.Length == 0 || call.Arguments.Length == 0)
            return allArgs;

        // Whether the first argument is a type name used as a callable factory — Python's
        // defaultdict(list) convention — was decided during type checking and materialized on the
        // argument node (MarkTypeFactoryArguments): the name may resolve as a TypeSymbol, as a builtin
        // collection function, or only through the wrapper-collection special cases, and choosing
        // among those is a semantic decision, not a translation (#1175, Critical Rule 2).
        var firstArg = call.Arguments[0];
        if (_context.SemanticInfo?.IsTypeFactoryArgument(firstArg) != true)
            return allArgs;

        // Generate factory lambda: () => new ValueType()
        var factoryBody = ObjectCreationExpression(valueTypeSyntax)
            .WithArgumentList(ArgumentList());
        var factoryLambda = ParenthesizedLambdaExpression(
            ParameterList(), factoryBody);

        // Replace the first argument with the factory lambda
        var result = new ArgumentSyntax[allArgs.Length];
        result[0] = Argument(factoryLambda);
        for (int i = 1; i < allArgs.Length; i++)
            result[i] = allArgs[i];

        return result;
    }

    /// <summary>
    /// Builds both arms of the ternary a null-conditional access on an <c>Optional&lt;T&gt;</c>
    /// receiver lowers to (<c>?.</c> does not work on structs). ONE seam for the method-call and the
    /// member/property lowerings, so a new <c>?.</c> shape cannot pick a different rule (#1747).
    ///
    /// <para>The question each arm has to answer is whether the inner result is ALREADY an
    /// <c>Optional&lt;T&gt;</c> — a member declared <c>T?</c>, which the checker's flatten rule leaves
    /// unwrapped — or a bare <c>T</c> the checker wrapped to give the <c>?.</c> expression its
    /// Optional type. The recorded type of the access node is <c>Optional&lt;T&gt;</c> in BOTH cases,
    /// so it cannot discriminate them: <c>o?.get_inner()?.label</c> and <c>o?.get_inner()?.value</c>
    /// differ only in the member's own type, which no node carries. Reading it here would mean the
    /// emitter re-resolving the member (repo rule 2). The checker therefore decides once and records
    /// <c>SetNullConditionalOptionalWrap</c> exactly when it ADDS the layer; the emitter constructs
    /// the Optional when the fact is present and leaves the branch alone when it is not.</para>
    ///
    /// <para>Without the wrap the true branch is a bare <c>T</c> against an
    /// <c>Optional&lt;T&gt;</c> false branch, which only compiles through
    /// <c>Optional&lt;T&gt;</c>'s implicit operator — the dependency strict Optional retires and
    /// <c>EmittedOptionalConstructionConformanceTests</c> guards (#1720).</para>
    ///
    /// <para>The last arm is error recovery: when the access node has no resolved Optional type at
    /// all (a CLR-discovered member the checker typed <c>Unknown</c>), both branches are built from
    /// the RECEIVER's Optional type so the ternary at least has one type.</para>
    /// </summary>
    private (ExpressionSyntax WhenTrue, ExpressionSyntax WhenFalse) GenerateNullConditionalOptionalBranches(
        Expression accessNode, ExpressionSyntax innerResult, SemanticType? resultType,
        OptionalType receiverOptionalType)
    {
        if (_context.SemanticInfo?.GetNullConditionalOptionalWrap(accessNode) is { } wrappedAs)
            return (WrapInOptionalSome(innerResult, wrappedAs), GenerateOptionalNone(wrappedAs));

        if (resultType is OptionalType alreadyOptional)
            return (innerResult, GenerateOptionalNone(alreadyOptional));

        return (WrapInOptionalSome(innerResult, receiverOptionalType),
            GenerateOptionalNone(receiverOptionalType));
    }

    /// <summary>
    /// Handle null conditional method calls: obj?.Method(args).
    /// For Optional&lt;T&gt;, lowers to a ternary since ?. doesn't work on structs.
    /// For nullable reference types, uses ConditionalAccessExpression.
    /// </summary>
    private ExpressionSyntax GenerateNullConditionalMethodCall(
        ExpressionSyntax obj, MemberAccess memberAccess, string methodName,
        ArgumentSyntax[] allArgs, FunctionCall call)
    {
        // For Optional<T>: lower to ternary since ?.  doesn't work on structs
        if (GetExpressionSemanticType(memberAccess.Object) is OptionalType objOptType)
        {
            // Ensure obj is only evaluated once for complex expressions
            var (safeObj, capture) = EnsureSingleEvaluation(obj, memberAccess.Object);
            // safeObj.IsSome ? safeObj.Unwrap().Method(args) : Optional<T>.None
            var methodCall = InvocationExpression(
                MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                    InvocationExpression(Member(safeObj, ProtocolConstants.Unwrap))
                        .WithArgumentList(ArgumentList()),
                    IdentifierName(methodName)))
                .WithArgumentList(ArgumentList(SeparatedList(allArgs)));

            ExpressionSyntax cond = MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                ParenthesizedExpression(safeObj), IdentifierName("IsSome"));
            if (capture != null)
                cond = Binary(SyntaxKind.LogicalAndExpression, capture, cond);

            var (trueBranch, falseExpr) = GenerateNullConditionalOptionalBranches(
                call, methodCall, GetExpressionSemanticType(call), objOptType);
            return Conditional(cond, trueBranch, falseExpr);
        }

        // Generate: obj?.Method(args)
        // Uses ConditionalAccessExpression with MemberBindingExpression for the method
        // followed by InvocationExpression for the call
        var memberBinding = MemberBindingExpression(IdentifierName(methodName));
        var invocation = InvocationExpression(memberBinding)
            .WithArgumentList(ArgumentList(SeparatedList(allArgs)));

        return ConditionalAccess(obj, invocation);
    }

    /// <summary>
    /// Generate a call to a generic builtin function (reversed, sorted) with explicit type arguments.
    /// These builtins exist in Sharpy.Core as generic methods but are filtered out by OverloadIndexBuilder.
    /// </summary>
    private ExpressionSyntax GenerateGenericBuiltinCall(string name, FunctionCall call, ArgumentSyntax[] allArgs)
    {
        var csharpName = NameCasing.ResolveMethod(name, isBacktickEscaped: false);

        // Infer the element type argument (T in Sorted<T>/Reversed<T>). Read the semantic layer's
        // already-resolved answer first: sorted() resolves to list[T] and reversed() to
        // Iterator[T], so the call's resolved return type carries the correct element type at
        // TypeArguments[0]. TypeChecker computed it via InferIterableElementType, which correctly
        // picks the VALUE type for dict views (values()), the (K, V) tuple for items(), the KEY for
        // keys(), etc. The emitter must not re-infer this: reading gt.TypeArguments[0] off the
        // *argument* type picks the KEY for DictValuesView<K, V> (#1068 — an emitter-purity residue).
        TypeSyntax? typeArg = null;
        if (call.Arguments.Length > 0)
        {
            SemanticType? elemType = null;

            var callType = _context.SemanticInfo?.GetExpressionType(call);
            if (callType is GenericType callGeneric
                && callGeneric.TypeArguments.Count > 0
                && callGeneric.TypeArguments[0] is not UnknownType
                && !IsObjectType(callGeneric.TypeArguments[0]))
            {
                elemType = callGeneric.TypeArguments[0];
            }

            // Fallback for error recovery, when the call's return type was not resolved: infer the
            // element type from the argument's AST structure (#555, e.g. sorted(list(d.keys()))).
            if (elemType == null || IsObjectType(elemType))
            {
                var inferred = TryInferElementTypeFromArg(call.Arguments[0]);
                if (inferred != null)
                    elemType = inferred;
            }

            if (elemType != null && !IsObjectType(elemType))
                typeArg = _typeMapper.MapSemanticType(elemType);
        }

        // Final fallback: if typeArg is still null or object, try to extract element type from
        // the already-generated argument syntax. E.g., new Sharpy.List<string>(...) → string.
        if (typeArg == null || typeArg.ToString() == "object")
        {
            if (allArgs.Length > 0
                && allArgs[0].Expression is ObjectCreationExpressionSyntax objCreation
                && objCreation.Type is QualifiedNameSyntax { Right: GenericNameSyntax gns }
                && gns.TypeArgumentList.Arguments.Count > 0)
            {
                typeArg = gns.TypeArgumentList.Arguments[0];
            }
        }

        // For reversed(s) on strings, emit StringHelpers.Reversed(s) to yield single-char strings
        if (name == BuiltinNames.Reversed && call.Arguments.Length > 0
            && GetExpressionSemanticType(call.Arguments[0]) == SemanticType.Str)
        {
            return InvocationExpression(
                MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                    MakeGlobalQualifiedName("Sharpy", "StringHelpers"),
                    IdentifierName("Reversed")))
                .AddArgumentListArguments(Argument(allArgs[0].Expression));
        }

        // For reversed(): if the argument type has __reversed__, cast to IReverseEnumerable<T>
        // to disambiguate C# overload resolution between Reversed<T>(IEnumerable<T>) and
        // Reversed<T>(IReverseEnumerable<T>).
        //
        // This is a fact about the GENERATED code, not about Sharpy's type system. A class with both
        // __iter__ and __reversed__ implements both interfaces, they are unrelated, so neither
        // conversion is better and C# reports CS0121. #1242 predicted the cast would become removable
        // once IReverseEnumerable<T> stopped degrading to `object` in the CLR-to-semantic mapping;
        // that prediction was wrong, and it was checked rather than assumed — deleting this block with
        // the mapping fixed still gives CS0121 (behind SPY0908) on builtins/reversed_user_class_both.
        // No mapping change can affect C# overload resolution, so the cast stays.
        if (name == BuiltinNames.Reversed && typeArg != null && call.Arguments.Length > 0)
        {
            var argType2 = GetExpressionSemanticType(call.Arguments[0]);
            if (argType2 is UserDefinedType udt && udt.Symbol is TypeSymbol argTypeSymbol
                && argTypeSymbol.ProtocolMethods.ContainsKey("__reversed__"))
            {
                // Cast argument to IReverseEnumerable<T> to select the correct overload
                var iReverseType = QualifiedName(
                    AliasQualifiedName(IdentifierName(Token(SyntaxKind.GlobalKeyword)),
                        IdentifierName("Sharpy")),
                    GenericName("IReverseEnumerable")
                        .WithTypeArgumentList(TypeArgumentList(SingletonSeparatedList(typeArg))));
                var castExpr = Cast(iReverseType, allArgs[0].Expression);
                allArgs[0] = Argument(castExpr);
            }
        }

        // When sorted() has a key= argument, omit explicit type args so C# infers both T and TKey.
        // sorted(data, reverse=True) without key= should still emit Sorted<T>(...).
        var hasKeyArg = name == BuiltinNames.Sorted
            && allArgs.Any(a => a.NameColon?.Name.Identifier.Text == "key");
        if (hasKeyArg)
            typeArg = null;

        // Build: global::Sharpy.Builtins.Reversed<T>(args)
        var qualifiedBase = MakeGlobalQualifiedName("Sharpy", "Builtins");
        SimpleNameSyntax methodName = typeArg != null
            ? GenericName(csharpName).WithTypeArgumentList(
                TypeArgumentList(SingletonSeparatedList(typeArg)))
            : IdentifierName(csharpName);

        return InvocationExpression(
            MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, qualifiedBase, methodName))
            .WithArgumentList(ArgumentList(SeparatedList(allArgs)));
    }

    private ExpressionSyntax GenerateMemberAccess(MemberAccess memberAccess, bool applyNarrowing = true)
    {
        // A builtins-qualified constructor reference pinned by semantic analysis (`builtins.dict`,
        // #1382). The recorded lowering is the same fact the bare spelling records, keyed on this
        // node — so this applies it verbatim rather than deciding anything, and the two spellings
        // emit identically by construction. Must precede every member-access path below: those emit
        // `<qualifier>.<Member>`, which for the builtins module class is CS0117 ('Builtins' has no
        // 'Dict') — the SPY0908 this arm exists to prevent.
        if (_context.SemanticInfo?.GetConstructorReferenceLowering(memberAccess) is { } qualifiedConstructorReference)
            return GenerateConstructorReference(memberAccess.IsMemberBacktickEscaped, qualifiedConstructorReference);

        // A module-qualified type used as a value/type reference (e.g. the receiver
        // `http.HTTPStatus` of `http.HTTPStatus.OK`). The module alias points at the module
        // CLASS (using http = global::Sharpy.HttpModule), which has no such member, so emit the
        // fully-qualified type name (global::Sharpy.HTTPStatus) instead of `alias.Type` (#897).
        // This must precede TryExtractModulePath, which would otherwise treat the type segment
        // as a module-path element and emit the broken alias-qualified access.
        if (TryResolveModuleExportedType(memberAccess) is { } moduleTypeRef)
        {
            return BuildTypeNameFromFqn(
                GetFullyQualifiedTypeName(moduleTypeRef.Symbol, moduleTypeRef.OriginalName));
        }

        // Check for nested module access (e.g., lib.math.add -> Lib.Math.Add)
        // This must be checked before enum handling to ensure module paths take precedence
        if (TryExtractModulePath(memberAccess, out var modulePath))
        {
            return BuildModuleAccessExpression(modulePath);
        }

        // Check for enum member access (e.g., Color.RED -> Color.Red)
        if (memberAccess.Object is Identifier enumTypeIdentifier)
        {
            var symbol = _context.LookupSymbol(enumTypeIdentifier.Name);

            // If this is an enum type, handle member access specially
            if (symbol is TypeSymbol enumSymbol && enumSymbol.TypeKind == Semantic.TypeKind.Enum)
            {
                // Qualify enum type to avoid method name shadowing (e.g., vehicle_type() -> VehicleType()
                // collides with VehicleType enum). Cross-file types are already qualified by
                // GetFullyQualifiedTypeName; same-file types inside a class need module class qualification.
                ExpressionSyntax enumType = BuildQualifiedTypeAccess(enumSymbol, enumTypeIdentifier.Name);

                // The member's materialized spelling (#2037; a CLR enum's .NET name) — shared with the
                // pattern path so the two cannot spell the same member differently (#1284). A use-site
                // escape changes nothing: the declaration's flag governs.
                return MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    enumType,
                    EnumMemberIdentifier(enumSymbol, memberAccess.Member));
            }
        }

        // Check for static/const field access via type name (ClassName.FIELD) or via instance
        // (self.field, obj.field). The TypeChecker stores the resolved symbol in SemanticInfo
        // so the emitter doesn't re-resolve. For static fields accessed via instance, codegen
        // must rewrite to ClassName.Field because C# disallows instance access (CS0176).
        // The type a type-denoting receiver denotes, recorded by ClassifyTypeDenotingReceiver: a
        // constructed generic reference (`G[int]` → `G<int>`), or a type alias target. The emitter
        // spells the receiver of a static member from this recorded type (Rule 2), never from the AST
        // shape that made `G.K` an element access or `G.n` an open-generic reference (#1817).
        var denotedReceiver = _context.SemanticInfo?.GetDenotedType(memberAccess.Object);

        var resolution = _context.SemanticInfo?.GetMemberAccessResolution(memberAccess);
        VariableSymbol? chainSpelledMember = null;
        if (resolution is { } res && res.Member is VariableSymbol resolvedField)
        {
            // The owner is the recorded CLOSED denoted type when the receiver denotes one (`G<int>.K`);
            // otherwise the owner type's name — not the object identifier, which could be a variable
            // name (e.g., `a.count` → owner is Counter, not `a`).
            if (denotedReceiver != null)
                return GenerateStaticFieldAccessOnType(
                    _typeMapper.MapSemanticType(denotedReceiver), resolvedField, memberAccess.Member);

            var classSymbol = res.Owner;

            // A NESTED enum's member reached through its declaring chain (`H.C.x`, #2037): the
            // receiver keeps the spelling the chain itself generates (global::-rooted in value
            // position, as before the member was resolved); only the member reads its fact. The
            // receiver is generated once, below, with every other generated receiver.
            // A static of a type nested under a generic (`G[int].N.s`, plan-775c50): the checker
            // recorded that its receiver is spelled by its own chain (`G<int>.N`), the owner having
            // no closed carrier of its own (#1941).
            if ((classSymbol.TypeKind == Semantic.TypeKind.Enum && memberAccess.Object is MemberAccess)
                || _context.SemanticInfo?.IsChainSpelledStaticReceiver(memberAccess) == true)
                chainSpelledMember = resolvedField;
            else
                // An import alias's clone (`from lib import LC as CC`) is spelled by the declared name
                // its CodeGenInfo records (`Lib.LC`), as every other type position spells it.
                return GenerateStaticFieldAccess(
                    classSymbol, GetOriginalImportName(classSymbol) ?? classSymbol.Name, resolvedField, memberAccess.Member);
        }

        // A denoted receiver is spelled from its recorded type, never generated from the AST shape:
        // `G[int]` would emit an element access on the open generic (CS0305) and a type alias would
        // emit nothing (CS0103). GenerateIndexAccess is therefore unreachable for a denoted receiver.
        var obj = denotedReceiver != null
            ? _typeMapper.MapSemanticType(denotedReceiver)
            : GenerateExpression(memberAccess.Object);

        // `type(x).__name__`: the recorded python `__name__` read (#2035) — `PyFormat.PyDunderName(t)`
        // over the receiver generated once, above, at the single receiver site (#1739 operand order).
        // The fact is recorded only for a System.Type-typed receiver, which none of the arms above
        // (constructor reference, module path, enum type name, resolved static field) matches.
        if (_context.SemanticInfo?.IsPyDunderNameRead(memberAccess) == true)
        {
            return InvocationExpression(MakeGlobalQualifiedName("Sharpy", "PyFormat", "PyDunderName"))
                .WithArgumentList(ArgumentList(SingletonSeparatedList(Argument(obj))));
        }

        if (chainSpelledMember != null)
            return GenerateStaticFieldAccessOnType(obj, chainSpelledMember, memberAccess.Member);

        // .value / .name on an enum instance: the lowering the checker recorded (#2007).
        if (_context.SemanticInfo?.GetEnumMemberAccessLowering(memberAccess) is { } enumAccess)
        {
            switch (enumAccess.Kind)
            {
                // A string-backed enum is a class of singletons carrying both halves as properties,
                // so both reads are plain member accesses — `(int)` would not even compile (#1284).
                case EnumMemberAccessKind.StringName:
                case EnumMemberAccessKind.StringValue:
                    return MemberAccessExpression(
                        SyntaxKind.SimpleMemberAccessExpression,
                        obj,
                        IdentifierName(enumAccess.Kind == EnumMemberAccessKind.StringValue ? "Value" : "Name"));

                // enum_instance.value -> (int)enum_instance
                case EnumMemberAccessKind.IntValue:
                    return Cast(PredefinedType(Token(SyntaxKind.IntKeyword)), obj);

                // enum_instance.name -> global::Sharpy.Builtins.EnumName(enum_instance): the python
                // name channel str()/repr() read too, not the CLR member name (#2069).
                default:
                    return InvocationExpression(
                            MemberAccessExpression(
                                SyntaxKind.SimpleMemberAccessExpression,
                                MakeGlobalQualifiedName("Sharpy", "Builtins"),
                                IdentifierName("EnumName")))
                        .WithArgumentList(ArgumentList(SingletonSeparatedList(Argument(obj))));
            }
        }

        // Named tuple element access: keep element names as-is (no PascalCase)
        if (GetExpressionSemanticType(memberAccess.Object) is Semantic.TupleType namedTupleType
            && namedTupleType.IsNamed)
        {
            var names = namedTupleType.ElementNames!.Value;
            for (int i = 0; i < names.Length; i++)
            {
                if (names[i] == memberAccess.Member)
                {
                    return MemberAccessExpression(
                        SyntaxKind.SimpleMemberAccessExpression,
                        obj,
                        IdentifierName(memberAccess.Member));
                }
            }
        }

        // Apply name mangling to member names:
        // - Dunder methods use DunderMapping
        // - ALL_CAPS names (Python-style constants) use CONSTANT_CASE
        // - Other names use PascalCase, unless a resolved CLR property name was materialized
        //   (a verbatim CLR member such as socket's lowercase `type`, #1093), which wins.
        var mangledMemberName = DunderMapping.ResolveCSharpName(memberAccess.Member)
            ?? (NameFormDetector.IsConstantCaseName(memberAccess.Member)
                ? NameMangler.ToConstantCase(memberAccess.Member)
                : NameCasing.ResolveField(
                    memberAccess.Member,
                    isBacktickEscaped: memberAccess.IsMemberBacktickEscaped,
                    GetIrResolvedClrMemberName(memberAccess)));
        var member = EscapedIdentifierName(mangledMemberName);

        ExpressionSyntax result;

        if (memberAccess.IsNullConditional)
        {
            // For Optional<T>: lower to ternary since ?. doesn't work on structs
            if (GetExpressionSemanticType(memberAccess.Object) is OptionalType propObjOptType)
            {
                // Ensure obj is only evaluated once for complex expressions
                var (safeObj, capture) = EnsureSingleEvaluation(obj, memberAccess.Object);
                // safeObj.IsSome ? safeObj.Unwrap().Member : Optional<T>.None
                ExpressionSyntax cond = MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                    ParenthesizedExpression(safeObj), IdentifierName("IsSome"));
                if (capture != null)
                    cond = Binary(SyntaxKind.LogicalAndExpression, capture, cond);

                var trueExpr = (ExpressionSyntax)MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                    InvocationExpression(Member(safeObj, ProtocolConstants.Unwrap))
                        .WithArgumentList(ArgumentList()),
                    member);

                var (wrappedTrue, falseExpr) = GenerateNullConditionalOptionalBranches(
                    memberAccess, trueExpr, GetExpressionSemanticType(memberAccess), propObjOptType);
                result = Conditional(cond, wrappedTrue, falseExpr);
            }
            else
            {
                // obj?.member
                result = ConditionalAccess(obj,
                    MemberBindingExpression(member));
            }
        }
        else
        {
            // When the member is only accessible through an explicitly-implemented interface
            // (e.g. IList.IsFixedSize on List<T>), the TypeChecker recorded an InterfaceCastLowering.
            // Wrap the receiver in a cast so codegen emits ((InterfaceType)obj).Member (#1572).
            var interfaceCast = _context.SemanticInfo?.GetInterfaceCastLowering(memberAccess);
            if (interfaceCast != null)
            {
                obj = ParenthesizedExpression(CastExpression(MakeInterfaceCastTypeName(interfaceCast), obj));
            }

            // obj.member (or ((InterfaceType)obj).member when interface-cast lowering is active)
            result = MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression,
                obj,
                member);
        }

        // Apply the narrowed-read accessor the TypeChecker recorded for this member-access node, if
        // any: isinstance → parenthesized cast (((Dog)this.Animal)); self.field is not None →
        // .Unwrap()/.Value/! per the field's declared shape. Suppressed for assignment write targets
        // (applyNarrowing: false) — narrowing applies only to reads, and a narrowed LHS is not an lvalue.
        return applyNarrowing ? ApplyNarrowedReadLowering(memberAccess, result) : result;
    }

    /// <summary>
    /// Renders the cast target of an <see cref="InterfaceCastLowering"/> as a <c>global::</c>-qualified
    /// name. A generic interface closes its last segment with the materialized type arguments
    /// (<c>global::System.Collections.Generic.ICollection&lt;long&gt;</c>); a non-generic one is a plain
    /// qualified name (<c>global::System.Collections.IList</c>) (#1572).
    /// </summary>
    private NameSyntax MakeInterfaceCastTypeName(InterfaceCastLowering interfaceCast)
    {
        var parts = interfaceCast.InterfaceTypeName.Split('.');
        if (interfaceCast.TypeArguments.Count == 0)
        {
            return MakeGlobalQualifiedName(parts);
        }

        var typeArguments = TypeArgumentList(
            SeparatedList(interfaceCast.TypeArguments.Select(_typeMapper.MapSemanticType)));
        var last = GenericName(Identifier(parts[^1]), typeArguments);
        if (parts.Length == 1)
        {
            return AliasQualifiedName(IdentifierName(Token(SyntaxKind.GlobalKeyword)), last);
        }

        return QualifiedName(MakeGlobalQualifiedName(parts[..^1]), last);
    }

    /// <summary>
    /// Attempts to extract a module path from a member access chain.
    /// For example, lib.math.add becomes ["lib", "math", "add"].
    /// Returns true if the entire chain represents module access, false otherwise.
    /// </summary>
    private bool TryExtractModulePath(MemberAccess memberAccess, out List<string> modulePath)
    {
        modulePath = new List<string>();

        // Build the path by traversing the member access chain
        Expression current = memberAccess;
        while (current is MemberAccess ma)
        {
            // Add the member name to the front of the list
            modulePath.Insert(0, ma.Member);
            current = ma.Object;
        }

        // The base should be an identifier
        if (current is not Identifier identifier)
        {
            modulePath.Clear();
            return false;
        }

        // Add the base identifier to the front
        modulePath.Insert(0, identifier.Name);

        // Now check if this path represents module access
        // We need at least 2 parts (e.g., lib.math)
        if (modulePath.Count < 2)
        {
            modulePath.Clear();
            return false;
        }

        // Check if the base is a module symbol
        var baseSymbol = _context.LookupSymbol(modulePath[0]);
        if (baseSymbol is not ModuleSymbol)
        {
            modulePath.Clear();
            return false;
        }

        // Verify that the path exists in the module hierarchy
        var currentModule = (ModuleSymbol)baseSymbol;  // Safe cast - we already checked it's a ModuleSymbol
        for (int i = 1; i < modulePath.Count; i++)
        {
            var memberName = modulePath[i];

            // Check if this member exists in the current module's exports
            if (!currentModule.Exports.TryGetValue(memberName, out var exportedSymbol))
            {
                modulePath.Clear();
                return false;
            }

            // If this is not the last element, it should be a nested module
            if (i < modulePath.Count - 1)
            {
                if (exportedSymbol is not ModuleSymbol nestedModule)
                {
                    modulePath.Clear();
                    return false;
                }
                currentModule = nestedModule;
            }
            // The last element can be any symbol (function, variable, or module)
        }

        return true;
    }

    /// <summary>
    /// Builds a C# member access expression from a module path.
    /// For example, ["lib", "math", "add"] becomes Lib.Math.Add.
    /// Special handling for imported modules: if the base is an imported module with a using alias,
    /// use the alias directly. For example, ["config", "MAX_SIZE"] with "import config" becomes
    /// "config.MaxSize" (using the alias created by the using directive).
    /// </summary>
    private ExpressionSyntax BuildModuleAccessExpression(List<string> modulePath)
    {
        if (modulePath.Count == 0)
        {
            throw new ArgumentException("Module path cannot be empty", nameof(modulePath));
        }

        // Check if the base is an imported module symbol
        var baseSymbol = _context.LookupSymbol(modulePath[0]);
        if (baseSymbol is ModuleSymbol)
        {
            // For imported modules, we need to check if we have a using alias
            // For "import parent.child", the alias is "parent_child"
            // For accessing "parent.child.member", we use "parent_child.Member"

            // Find the longest module path prefix that matches an import
            // For example, if we have "import parent.child" and access "parent.child.child_func",
            // we want to find "parent.child" as the import and "child_func" as the member

            ModuleSymbol currentModule = (ModuleSymbol)baseSymbol;
            int modulePartCount = 1;

            // Try to traverse the module hierarchy to find how deep the imported module goes
            for (int i = 1; i < modulePath.Count; i++)
            {
                var memberName = modulePath[i];

                // Check if this is a nested module in the current module's exports
                if (currentModule.Exports.TryGetValue(memberName, out var exportedSymbol)
                    && exportedSymbol is ModuleSymbol nestedModule)
                {
                    currentModule = nestedModule;
                    modulePartCount++;
                }
                else
                {
                    // Not a nested module - this is a member access
                    break;
                }
            }

            // Build the import alias from the module path parts
            // Also escape C# keywords like "base" -> "@base"
            // For .NET namespace modules (e.g., system -> System), use the actual namespace name.
            // For sub-modules with a known C# class (e.g., numpy.random -> NumpyRandom),
            // use the fully qualified class name so np.random.seed(42) emits NumpyRandom.Seed(42).
            var moduleParts = modulePath.Take(modulePartCount);
            ExpressionSyntax moduleExpr;
            // Set for a user module: the members class its functions/variables are reached through.
            string? userMembersClass = null;
            if (currentModule.CSharpClassName != null)
            {
                var ns = currentModule.CSharpNamespace ?? "Sharpy";
                moduleExpr = MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    AliasQualifiedName(IdentifierName(Token(SyntaxKind.GlobalKeyword)), IdentifierName(ns)),
                    IdentifierName(currentModule.CSharpClassName));
            }
            else if (currentModule.NetNamespaceName != null)
            {
                moduleExpr = IdentifierName(currentModule.NetNamespaceName);
            }
            else
            {
                var resolvedModuleName = currentModule.CanonicalModuleName ?? string.Join(".", moduleParts);
                string? stdlibClassName = IsStdlibModule(resolvedModuleName)
                    ? _context.SemanticBinding.GetNetModuleCSharpClassName(resolvedModuleName)
                    : null;
                if (stdlibClassName != null)
                {
                    // A stdlib module whose resolved ModuleSymbol did not carry CSharpClassName (only
                    // the SemanticBinding mapping did) — qualify to its REAL emitted class,
                    // global::Sharpy.<ModuleClass>, identical to the `using x = global::Sharpy.XModule;`
                    // alias RHS. Deriving the namespace from the module name instead produced
                    // global::Re / global::Os.Path (CS0400), the #1683 P2.2b stdlib regression.
                    var ns = _context.SemanticBinding.GetNetModuleCSharpNamespace(resolvedModuleName);
                    var full = ConvertNetModuleToFullyQualified(resolvedModuleName, ns, stdlibClassName);
                    moduleExpr = MakeGlobalQualifiedName(full["global::".Length..].Split('.'));
                }
                else
                {
                    // A user module (no CLR class / namespace) is a C# NAMESPACE whose functions,
                    // variables and constants live in its members class <X> and whose types are
                    // declared beside <X> (#2039, F7). Spelled global::-rooted from the layout
                    // semantic analysis recorded on the imported ModuleSymbol (Decision 28 (e)), not
                    // from the `import` alias (`import utils as u` -> "u") nor CanonicalModuleName
                    // (which drops a subdir module's directory, #1683).
                    var (moduleNamespace, membersClass) = UserModuleLayout(currentModule, resolvedModuleName);
                    var moduleSegs = new List<string>();
                    if (!string.IsNullOrEmpty(_context.ProjectNamespace))
                        moduleSegs.AddRange(_context.ProjectNamespace!.Split('.'));
                    moduleSegs.AddRange(moduleNamespace);
                    moduleExpr = MakeGlobalQualifiedName(moduleSegs.ToArray());
                    userMembersClass = membersClass;
                }
            }

            // If the entire path is just the module (no member access), return it — a user module
            // as its members class, the class that stands for the module's members.
            if (modulePartCount == modulePath.Count)
            {
                return userMembersClass != null
                    ? MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, moduleExpr,
                        EscapedIdentifierName(userMembersClass))
                    : moduleExpr;
            }

            // Build member access: module.Member1.Member2...
            ExpressionSyntax expr = moduleExpr;
            for (int i = modulePartCount; i < modulePath.Count; i++)
            {
                var memberPart = modulePath[i];

                string mangledMemberName;
                currentModule.Exports.TryGetValue(memberPart, out var exportSymbol);
                if (currentModule.IsNetModule && exportSymbol is VariableSymbol vs)
                {
                    mangledMemberName = vs.ClrFieldName ?? memberPart;
                }
                else if (!currentModule.IsNetModule && DeclaredModuleMemberName(exportSymbol) is { } declaredName)
                {
                    // A user module's function, variable, const or property is spelled by its one
                    // materialized name, the name its declaration reads: `util.main()` names the
                    // non-entry MainFunc (#2065), and `lib.CAP_P` names the property's `CapP` — the
                    // casing rule below kept a SCREAMING_CASE name verbatim (CS0117, P21i F2) while
                    // the from-import spellings already read the declaration (#2386, D5).
                    mangledMemberName = declaredName;
                }
                else if (!currentModule.IsNetModule && i == modulePartCount && exportSymbol is TypeSymbol exportedType)
                {
                    // A user module's type is spelled as its declaration is.
                    mangledMemberName = NameCasing.ResolveType(exportedType.Name, exportedType.IsNameBacktickEscaped);
                }
                else if (NameFormDetector.IsConstantCaseName(memberPart))
                {
                    mangledMemberName = NameMangler.ToConstantCase(memberPart);
                }
                else
                {
                    mangledMemberName = NameCasing.ResolveMethod(memberPart, isBacktickEscaped: false, GetClrMethodName(exportSymbol));
                }

                // A user module's function/variable/constant lives in its members class; a type
                // is a sibling of that class in the module namespace (#2039).
                if (i == modulePartCount && userMembersClass != null && exportSymbol is not TypeSymbol)
                {
                    expr = MemberAccessExpression(
                        SyntaxKind.SimpleMemberAccessExpression, expr, EscapedIdentifierName(userMembersClass));
                }

                expr = MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    expr,
                    EscapedIdentifierName(mangledMemberName));
            }

            return expr;
        }

        // For multi-part module paths (e.g., lib.math.add) or other cases,
        // build the full qualified path (e.g., Lib.Math.Add)
        ExpressionSyntax currentExpr = IdentifierName(NameCasing.ResolveType(modulePath[0], isBacktickEscaped: false));

        // Chain the rest of the path
        for (int i = 1; i < modulePath.Count; i++)
        {
            // Use CONSTANT_CASE for ALL_CAPS names (Python-style constants)
            var memberPart = modulePath[i];
            var memberName = NameFormDetector.IsConstantCaseName(memberPart)
                ? NameMangler.ToConstantCase(memberPart)
                : NameCasing.ResolveMethod(memberPart, isBacktickEscaped: false);
            currentExpr = MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression,
                currentExpr,
                EscapedIdentifierName(memberName));
        }

        return currentExpr;
    }

    /// <summary>
    /// The materialized C# name of a user module's function, or of its module-level variable, const
    /// or property — the name the declaration is emitted with — or null when the export carries none
    /// (a type, a nested module, a member with no recorded name).
    /// </summary>
    private string? DeclaredModuleMemberName(Symbol? member) => member switch
    {
        FunctionSymbol => GetCodeGenInfo(member)?.CSharpName,
        VariableSymbol => GetCodeGenInfo(member) is { IsModuleLevel: true, CSharpName: { } name } ? name : null,
        _ => null,
    };

    /// <summary>
    /// The namespace segments (relative to the project namespace) and members class of a user module
    /// reached as a value (<c>import thing</c> / <c>thing.helper()</c>): the layout semantic analysis
    /// recorded on the imported <see cref="ModuleSymbol"/>'s CodeGenInfo (#2039, Decision 28 (e)). A
    /// module symbol with no recorded layout is an internal error: the emitter derives no layout (#2102).
    /// </summary>
    private (IReadOnlyList<string> Namespace, string MembersClass) UserModuleLayout(
        ModuleSymbol module, string resolvedModuleName)
    {
        if (GetCodeGenInfo(module) is { NamespaceSegments: { } segments, MembersClassName: { } members })
            return (segments, members);
        throw new InternalCompilerErrorException("RoslynEmitter",
            $"layout fact missing (#2102, Rule 2): no layout recorded on module symbol '{resolvedModuleName}' "
            + $"(hasCodeGenInfo={GetCodeGenInfo(module) != null}, filePath='{module.FilePath}', file='{_context.SourceFilePath}')");
    }

    /// <summary>
    /// The lowering-IR node of kind <typeparamref name="TIr"/> that <paramref name="ast"/> lowered to,
    /// or <c>null</c> (P82 #2443). An index miss reads as "not this kind": a unit context built over
    /// <c>IrCompilation.Empty</c> has no index, and keeps the absent-fact path a missing
    /// <c>SemanticInfo</c> entry used to give.
    /// <para>The index holds one node per key, so a tuple element an unpacking stores into a narrowed
    /// Optional target is keyed to its <see cref="IrOptionalWrappedElement"/>, and the element's own
    /// node — a walrus store (<c>p, q = (c := 45, 4)</c>), an index access, a folded constant — is that
    /// node's single child. A read of any other kind looks through to it, so the wrap hides no fact.</para>
    /// </summary>
    private TIr? IrNodeFor<TIr>(Node ast) where TIr : IrNode
    {
        if (!_context.Ir.Index.TryGetValue(ast, out var node))
            return null;
        if (node is TIr hit)
            return hit;
        return node is IrOptionalWrappedElement { Children: [TIr element] } ? element : null;
    }

    /// <summary>
    /// The operator lowering the lowering IR carries for <paramref name="ast"/> (P82 tranche 3,
    /// #2443, plan-92249e D3): the <see cref="IIrOperatorSite"/> at the key — an
    /// <see cref="IrOperatorExpression"/>, an <see cref="IrOperatorAssignment"/>, an
    /// <see cref="IrEqualityComparison"/> or an <see cref="IrOptionalStoreWrap"/> — looking through an
    /// <see cref="IrOptionalWrappedElement"/> to its single child as <see cref="IrNodeFor{TIr}"/> does.
    /// A key with no operator site reads <c>(Native, null)</c>: the convention of the recorded table
    /// the pass copies from (an absent entry is <see cref="OperatorLoweringKind.Native"/>), not a new
    /// default. The helper decides nothing; each caller switches on the kind it returns.
    /// </summary>
    private OperatorLowering OperatorLoweringOf(Node ast)
    {
        if (_context.Ir.Index.TryGetValue(ast, out var node)
            && (node as IIrOperatorSite
                ?? (node is IrOptionalWrappedElement { Children: [IIrOperatorSite element] } ? element : null)) is { } site)
        {
            return new OperatorLowering(site.Operator, site.NarrowTo);
        }

        return NativeOperatorLowering;
    }

    /// <summary>The <c>(Native, null)</c> answer of <see cref="OperatorLoweringOf"/> for a key with no operator site.</summary>
    private static readonly OperatorLowering NativeOperatorLowering = new(OperatorLoweringKind.Native);

    /// <summary>
    /// The lowering-IR node of kind <typeparamref name="TIr"/> for an AST shape the lowering pass
    /// lowers to that kind unconditionally (#2443): an <see cref="IndexAccess"/> to an
    /// <see cref="IrIndexAccess"/>, an <c>==</c>/<c>!=</c> <see cref="BinaryOp"/> to an
    /// <see cref="IrEqualityComparison"/>, a list/set/dict comprehension to an
    /// <see cref="IrLoweredLoop"/>, a generator expression to an <see cref="IrLoweredGenerator"/>.
    /// For those a miss is not "the fact is absent" but a node the walk never lowered, so it throws
    /// an internal compiler error (SPY0909) instead of falling back to a default.
    /// <para>The one context without lowering is a unit-test context built over
    /// <see cref="Lowering.IrCompilation.Empty"/> (no production path uses it: both
    /// <c>ProjectCompiler</c> code-generation paths pass the <c>LoweringPass</c> result); there the
    /// read stays optional and the caller's fallback applies.</para>
    /// </summary>
    private TIr? RequiredIrNodeFor<TIr>(Node ast) where TIr : IrNode
    {
        if (IrNodeFor<TIr>(ast) is { } hit)
            return hit;
        if (ReferenceEquals(_context.Ir, Lowering.IrCompilation.Empty))
            return null;

        var found = _context.Ir.Index.TryGetValue(ast, out var node) ? node.GetType().Name : "no index entry";
        throw new InternalCompilerErrorException("RoslynEmitter",
            $"lowering IR missing (#2443): {ast.GetType().Name} always lowers to {typeof(TIr).Name}, "
            + $"found {found} (file='{_context.SourceFilePath}')",
            ast);
    }

    /// <summary>
    /// Reads the index-access lowering strategy from the lowering IR (E2 #1056, migrates
    /// <c>_indexAccessLowerings</c>). The <see cref="IrIndexAccess"/> is required
    /// (<see cref="RequiredIrNodeFor{TIr}"/>); a <c>null</c> strategy on it is the default native
    /// element access.
    /// </summary>
    private IndexAccessLowering? GetIrIndexAccessLowering(IndexAccess indexAccess)
    {
        return RequiredIrNodeFor<IrIndexAccess>(indexAccess)?.Strategy;
    }

    /// <summary>
    /// Reads the static-extension dispatch decision for a method-call member access from the lowering
    /// IR (E2 #1056, migrates <c>_staticExtensionDispatches</c>). Returns <c>null</c> when the call
    /// should emit as an ordinary instance-method invocation.
    /// </summary>
    private StaticExtensionDispatch? GetIrStaticExtensionDispatch(MemberAccess memberAccess)
    {
        return IrNodeFor<IrMemberAccess>(memberAccess)?.ExtensionDispatch;
    }

    /// <summary>
    /// Reads the resolved CLR member name for a member access from the lowering IR (E2 #1056,
    /// migrates <c>_resolvedClrMemberNames</c>). Returns <c>null</c> when none was recorded (codegen
    /// then applies normal name mangling).
    /// </summary>
    private string? GetIrResolvedClrMemberName(MemberAccess memberAccess)
    {
        return IrNodeFor<IrMemberAccess>(memberAccess)?.ResolvedClrMemberName;
    }

    private ExpressionSyntax GenerateIndexAccess(IndexAccess indexAccess)
    {
        // The lowering strategy was materialized during semantic analysis; switch on the tag alone.
        var lowering = GetIrIndexAccessLowering(indexAccess) ?? IndexAccessLowering.Native;

        // Tuple positional indexing: t[0] -> t.Item1, t[1] -> t.Item2, etc.
        // C# ValueTuples don't support [] indexing, so we emit .ItemN member access.
        if (lowering == IndexAccessLowering.TupleItem
            && TryGetConstantIntIndex(indexAccess.Index, out var tupleIndex))
        {
            var obj = GenerateExpression(indexAccess.Object);
            return ApplyNarrowedReadLowering(indexAccess, MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression,
                obj,
                IdentifierName($"Item{tupleIndex + 1}")));
        }

        // Spread TupleLiteral index into separate arguments for params indexers (#956).
        // a[1, 2] parses as IndexAccess(TupleLiteral) — spread to a[1, 2] in C# for
        // types with params int[] indexers (e.g., NdArray), instead of a[(1, 2)].
        if (lowering == IndexAccessLowering.ParamsSpread && indexAccess.Index is TupleLiteral tuple)
        {
            // Receiver and the spread index elements are sibling operands of one subscript, so they
            // evaluate left-to-right: a hoist producer in a later element must not run before an
            // effectful receiver or earlier element (#1853).
            var spreadOperands = new List<Expression> { indexAccess.Object };
            spreadOperands.AddRange(tuple.Elements);
            var spreadGenerated = GenerateExpressionsInOrder(spreadOperands);
            var args = new List<ArgumentSyntax>();
            for (int i = 1; i < spreadGenerated.Length; i++)
                args.Add(Argument(spreadGenerated[i]));
            return ApplyNarrowedReadLowering(indexAccess, Element(spreadGenerated[0])
                .AddArgumentListArguments(args.ToArray()));
        }

        // Receiver and index are sibling operands of one subscript — order them left-to-right (#1853).
        var mainOperands = GenerateExpressionsInOrder(
            new Expression[] { indexAccess.Object, indexAccess.Index });
        var objExpr = mainOperands[0];
        var index = mainOperands[1];

        // Compose the container access with any narrowed-read accessor the TypeChecker recorded for
        // this index node (e.g. list[int?] → xs.GetItemUnchecked(0).Unwrap(); list[int | None] →
        // xs[0].Value): container access first, then the accessor (#1081).
        ExpressionSyntax indexResult = lowering switch
        {
            // String indexing: s[i] -> StringHelpers.GetItem(s, i) to return string, not char,
            // and to support negative indexing.
            IndexAccessLowering.String => InvocationExpression(
                    MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                        MakeGlobalQualifiedName("Sharpy", "StringHelpers"),
                        IdentifierName("GetItem")))
                .AddArgumentListArguments(Argument(objExpr), Argument(index)),

            // Array indexing: arr[i] -> ArrayHelpers.GetItem(arr, i) to support negative indexing.
            IndexAccessLowering.Array => InvocationExpression(
                    MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                        MakeGlobalQualifiedName("Sharpy", "ArrayHelpers"),
                        IdentifierName("GetItem")))
                .AddArgumentListArguments(Argument(objExpr), Argument(index)),

            // Provably non-negative list access: xs[i] -> xs.GetItemUnchecked(i), skipping the
            // negative-index Normalize the ordinary indexer runs (#1052). The TypeChecker proved
            // the index is >= 0; bounds are still enforced by GetItemUnchecked.
            IndexAccessLowering.NativeUnchecked => InvocationExpression(Member(objExpr, "GetItemUnchecked"))
                .AddArgumentListArguments(Argument(index)),

            _ => Element(objExpr)
                .AddArgumentListArguments(Argument(index))
        };

        return ApplyNarrowedReadLowering(indexAccess, indexResult);
    }

    /// <summary>
    /// Tries to extract a constant integer value from an expression.
    /// Delegates to <see cref="AstHelper.TryGetConstantIntIndex"/>.
    /// </summary>
    private static bool TryGetConstantIntIndex(Expression expr, out int value)
        => AstHelper.TryGetConstantIntIndex(expr, out value);

    private ExpressionSyntax GenerateSliceAccess(SliceAccess sliceAccess)
    {
        var lowering = _context.SemanticInfo?.GetSliceLowering(sliceAccess)
            ?? throw new InvalidOperationException(
                "No SliceLowering recorded for slice access — semantic analysis must classify " +
                "every receiver the emitter is asked to generate (#1608)");

        var obj = GenerateExpression(sliceAccess.Object);

        var result = lowering.Kind switch
        {
            // NdArray slicing is per-axis: a[1:4] → a.Slice(new SliceSpec((int?)1, (int?)4)).
            // Slice() requires one spec per dimension, so a single-axis slice of a higher-rank
            // array throws IndexError at runtime (unlike numpy, which pads the trailing axes).
            SliceLoweringKind.NdArray => InvocationExpression(Member(obj, "Slice"))
                .AddArgumentListArguments(Argument(
                    GenerateSliceSpec(sliceAccess.Start, sliceAccess.Stop, sliceAccess.Step))),

            // List/Array/Str/Bytes → Sharpy.Slice.GetSlice(obj, start, end, step)
            SliceLoweringKind.List or SliceLoweringKind.Array
                or SliceLoweringKind.Str or SliceLoweringKind.Bytes =>
                GenerateGetSliceCall(obj, sliceAccess),

            // #1610: user __getitem__(slice) → obj[new Slice(start, stop, step)]
            SliceLoweringKind.UserProtocol =>
                Element(obj)
                .AddArgumentListArguments(Argument(
                    GenerateNewSlice(sliceAccess.Start, sliceAccess.Stop, sliceAccess.Step))),

            // #1609: tuple constant-bound slicing → ValueTuple.Create(t.Item1, t.Item2, ...)
            SliceLoweringKind.Tuple => GenerateTupleSlice(obj, lowering),

            _ => throw new InvalidOperationException(
                $"Unhandled SliceLoweringKind '{lowering.Kind}' (#1608)"),
        };

        return result;
    }

    private ExpressionSyntax GenerateGetSliceCall(ExpressionSyntax obj, SliceAccess sliceAccess)
    {
        // The three bounds are sibling operands of one subscript, so they go through the shared
        // left-to-right ordering helper (#1849): a hoist producer in a later bound must not run
        // before an earlier bound's side effect.
        var bounds = GenerateOptionalExpressionsInOrder(
            sliceAccess.Start, sliceAccess.Stop, sliceAccess.Step);
        var start = bounds[0] ?? LiteralExpression(SyntaxKind.NullLiteralExpression);
        var end = bounds[1] ?? LiteralExpression(SyntaxKind.NullLiteralExpression);
        var step = bounds[2] ?? LiteralExpression(SyntaxKind.NullLiteralExpression);

        return InvocationExpression(
            MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                MakeGlobalQualifiedName("Sharpy", "Slice"),
                IdentifierName("GetSlice")))
            .AddArgumentListArguments(
                Argument(obj),
                Argument(start),
                Argument(end),
                Argument(step));
    }

    /// <summary>
    /// #1609: tuple constant-bound slicing — <c>t[1:3]</c> on <c>(int, str, float)</c> →
    /// <c>System.ValueTuple.Create(t.Item2, t.Item3)</c>.
    /// </summary>
    private ExpressionSyntax GenerateTupleSlice(ExpressionSyntax obj, SliceLowering lowering)
    {
        var indices = lowering.TupleElementIndices
            ?? throw new InvalidOperationException("Tuple slice lowering has no element indices");

        var args = indices.Select(i =>
            Argument(Member(obj, $"Item{i + 1}"))).ToArray();

        return InvocationExpression(
            MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                ValueTupleTypeAccess(),
                IdentifierName("Create")))
            .AddArgumentListArguments(args);
    }

    /// <summary>
    /// #1610: <c>new global::Sharpy.Slice(start, stop, step)</c> for user-protocol slicing.
    /// </summary>
    private ExpressionSyntax GenerateNewSlice(Expression? startExpr, Expression? stopExpr, Expression? stepExpr)
    {
        var nullableInt = NullableType(PredefinedType(Token(SyntaxKind.IntKeyword)));
        // Sibling operands of one subscript — see GenerateOptionalExpressionsInOrder (#1849).
        var bounds = GenerateOptionalExpressionsInOrder(startExpr, stopExpr, stepExpr);
        var start = bounds[0] != null
            ? (ExpressionSyntax)Cast(nullableInt, bounds[0]!)
            : LiteralExpression(SyntaxKind.NullLiteralExpression);
        var stop = bounds[1] != null
            ? (ExpressionSyntax)Cast(nullableInt, bounds[1]!)
            : LiteralExpression(SyntaxKind.NullLiteralExpression);
        var step = bounds[2] != null
            ? (ExpressionSyntax)Cast(nullableInt, bounds[2]!)
            : LiteralExpression(SyntaxKind.NullLiteralExpression);

        return ObjectCreationExpression(MakeGlobalQualifiedName("Sharpy", "Slice"))
            .AddArgumentListArguments(Argument(start), Argument(stop), Argument(step));
    }

    private ExpressionSyntax GenerateMultiAxisAccess(MultiAxisAccess multiAxis)
    {
        // The emitter reads the recorded per-dimension kinds and the access kind, never the AST's
        // IsSlice flags: semantic analysis classified the receiver (or refused it, in which case no
        // fact exists and codegen must not be reached). Absent fact → fail loud (#1621, D6).
        var lowering = _context.SemanticInfo?.GetMultiAxisAccessLowering(multiAxis)
            ?? throw new InvalidOperationException(
                "No MultiAxisAccessLowering recorded for multi-axis subscript — semantic analysis " +
                "must classify every receiver the emitter is asked to generate (#1621)");
        if (lowering.Dimensions.Length != multiAxis.Dimensions.Length)
        {
            throw new InvalidOperationException(
                $"MultiAxisAccessLowering records {lowering.Dimensions.Length} dimension kind(s) for a " +
                $"subscript with {multiAxis.Dimensions.Length} dimensions (#1621)");
        }

        // The receiver and every present dimension bound are sibling operands of one subscript, so
        // they evaluate left-to-right: a hoist producer in a later dimension must not run before an
        // earlier dimension's (or the receiver's) side effect (#1853). Collect them in source order —
        // receiver, then per dimension its index (index dim) or present start/stop/step (slice dim) —
        // route the whole list through the shared ordering helper once, then reassemble each axis from
        // the ordered pieces.
        var orderedOperands = new List<Expression> { multiAxis.Object };
        for (int i = 0; i < multiAxis.Dimensions.Length; i++)
        {
            var dim = multiAxis.Dimensions[i];
            if (lowering.Dimensions[i] == MultiAxisDimensionKind.Slice)
            {
                if (dim.Start != null)
                    orderedOperands.Add(dim.Start);
                if (dim.Stop != null)
                    orderedOperands.Add(dim.Stop);
                if (dim.Step != null)
                    orderedOperands.Add(dim.Step);
            }
            else
            {
                orderedOperands.Add(dim.Index!);
            }
        }
        var generated = GenerateExpressionsInOrder(orderedOperands);
        var obj = generated[0];
        var cursor = 1;

        switch (lowering.Kind)
        {
            case MultiAxisAccessKind.IndexSpread:
                {
                    // All indices: a[1, 2] → a[1, 2] (spread into params int[]). The parser emits a
                    // MultiAxisAccess only when some dimension is a slice (an all-index `a[1, 2]` is
                    // an IndexAccess with a tuple index), so this arm is reached only from a
                    // constructed AST today; it stays because the fact's kind set includes it (D6).
                    var args = new List<ArgumentSyntax>();
                    foreach (var _ in multiAxis.Dimensions)
                        args.Add(Argument(generated[cursor++]));
                    return ApplyNarrowedReadLowering(multiAxis,
                        Element(obj)
                            .AddArgumentListArguments(args.ToArray()));
                }
            case MultiAxisAccessKind.SliceCall:
                break;
            default:
                throw new InvalidOperationException($"Unknown MultiAxisAccessKind: {lowering.Kind}");
        }

        // Any slice: a[1:3, :] → a.Slice(new SliceSpec(1, 3), SliceSpec.All)
        var sliceArgs = new List<ArgumentSyntax>();
        for (int i = 0; i < multiAxis.Dimensions.Length; i++)
        {
            var dim = multiAxis.Dimensions[i];

            if (lowering.Dimensions[i] == MultiAxisDimensionKind.Slice)
            {
                var start = dim.Start != null ? generated[cursor++] : null;
                var stop = dim.Stop != null ? generated[cursor++] : null;
                var step = dim.Step != null ? generated[cursor++] : null;
                sliceArgs.Add(Argument(BuildSliceSpecSyntax(start, stop, step)));
            }
            else
            {
                sliceArgs.Add(Argument(
                    InvocationExpression(
                        MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                            MakeGlobalQualifiedName("Sharpy", "SliceSpec"),
                            IdentifierName("At")))
                    .AddArgumentListArguments(
                        Argument(generated[cursor++]))));
            }
        }

        return ApplyNarrowedReadLowering(multiAxis,
            InvocationExpression(Member(obj, "Slice"))
                .AddArgumentListArguments(sliceArgs.ToArray()));
    }

    /// <summary>
    /// Builds the <c>Sharpy.SliceSpec</c> value for one axis: <c>SliceSpec.All</c> when every
    /// bound is absent, otherwise <c>new SliceSpec((int?)start, (int?)stop[, (int?)step])</c>.
    /// Used by single-axis ndarray slices; multi-axis dimensions build their specs from
    /// pre-ordered bounds via <see cref="BuildSliceSpecSyntax"/> (#1608, #1853).
    /// </summary>
    private ExpressionSyntax GenerateSliceSpec(Expression? start, Expression? stop, Expression? step)
    {
        // Sibling operands of one axis — see GenerateOptionalExpressionsInOrder (#1849).
        var bounds = GenerateOptionalExpressionsInOrder(start, stop, step);
        return BuildSliceSpecSyntax(bounds[0], bounds[1], bounds[2]);
    }

    /// <summary>
    /// Assembles the <c>Sharpy.SliceSpec</c> value for one axis from ALREADY-GENERATED bound
    /// expressions (a <c>null</c> slot is an absent bound): <c>SliceSpec.All</c> when every bound is
    /// absent, otherwise <c>new SliceSpec((int?)start, (int?)stop[, (int?)step])</c>. Splitting the
    /// syntax build from the operand generation lets a multi-axis subscript order every dimension's
    /// bounds through the shared helper once, then reassemble each axis from the ordered pieces (#1853).
    /// </summary>
    private ExpressionSyntax BuildSliceSpecSyntax(
        ExpressionSyntax? start, ExpressionSyntax? stop, ExpressionSyntax? step)
    {
        if (start == null && stop == null && step == null)
        {
            return MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                MakeGlobalQualifiedName("Sharpy", "SliceSpec"),
                IdentifierName("All"));
        }

        var nullableInt = NullableType(PredefinedType(Token(SyntaxKind.IntKeyword)));
        var args = new List<ArgumentSyntax>();

        args.Add(Argument(start != null
            ? Cast(nullableInt, start)
            : LiteralExpression(SyntaxKind.NullLiteralExpression)));

        args.Add(Argument(stop != null
            ? Cast(nullableInt, stop)
            : LiteralExpression(SyntaxKind.NullLiteralExpression)));

        if (step != null)
        {
            args.Add(Argument(Cast(nullableInt, step)));
        }

        return ObjectCreationExpression(
                MakeGlobalQualifiedName("Sharpy", "SliceSpec"))
            .WithArgumentList(ArgumentList(SeparatedList(args)));
    }

    /// <summary>
    /// Resolves the union <see cref="TypeSymbol"/> named by a union-case access object — the
    /// <c>Shape</c> of <c>Shape.Circle(…)</c> (a bare name, resolved in the current scope) or the
    /// <c>Outer.Shape</c> of a nested union's <c>Outer.Shape.Circle(…)</c> (resolved through the
    /// nested-type chain, #1729). Returns <c>null</c> for anything that is not a type access, so the
    /// caller's <c>TypeKind == Union</c> guard decides whether the case-construction arm fires.
    /// </summary>
    private TypeSymbol? ResolveUnionFromAccessObject(Expression accessObject)
    {
        // Mirrors ResolveNestedTypeFromAccess's if-based shape: a bare name resolves in the current
        // scope, a member access resolves through the nested-type chain. Not a kind-dispatch site.
        if (accessObject is Identifier id)
        {
            return _context.LookupSymbol(id.Name) as TypeSymbol;
        }

        if (accessObject is MemberAccess nested)
        {
            return ResolveNestedTypeFromAccess(nested);
        }

        return null;
    }

    private TypeSymbol? ResolveNestedTypeFromAccess(MemberAccess memberAccess)
    {
        if (memberAccess.Object is Identifier outerTypeId)
        {
            var outerSym = _context.LookupSymbol(outerTypeId.Name);
            if (outerSym is TypeSymbol outerTypeSym)
            {
                return outerTypeSym.NestedTypes.FirstOrDefault(
                    n => n.Name == memberAccess.Member);
            }
        }

        if (memberAccess.Object is MemberAccess innerAccess)
        {
            var parentSym = ResolveNestedTypeFromAccess(innerAccess);
            if (parentSym != null)
            {
                return parentSym.NestedTypes.FirstOrDefault(
                    n => n.Name == memberAccess.Member);
            }

            // Module-qualified nested type: lib.Registry.Entry — the root is a module,
            // the next segment is a type in its exports, and the member is a nested type.
            if (innerAccess.Object is Identifier moduleId)
            {
                var moduleSym = _context.LookupSymbol(moduleId.Name);
                if (moduleSym is ModuleSymbol mod
                    && mod.Exports.TryGetValue(innerAccess.Member, out var exported)
                    && exported is TypeSymbol exportedType)
                {
                    return exportedType.NestedTypes.FirstOrDefault(
                        n => n.Name == memberAccess.Member);
                }
            }
        }

        return null;
    }

    /// <summary>
    /// The single builder for a nested type's qualified C# name: <c>Outer.Inner</c>, with type
    /// arguments on the innermost segment only — <c>Outer.Inner&lt;int&gt;</c>, never
    /// <c>Outer&lt;int&gt;.Inner</c>, since the nested type declares them and its enclosing types do
    /// not. Both construction spellings use it (#1217); the second builder it replaced joined
    /// segments into a string and round-tripped them through <c>ParseQualifiedName</c>.
    ///
    /// <para>Every segment is cased from the SYMBOL, deliberately. The replaced builder passed the
    /// source's <c>IsMemberBacktickEscaped</c> through for the innermost segment only, so a
    /// reference could disagree with its own declaration and fail CS0426. Casing from the symbol is
    /// what makes the reference agree with the declaration (#1217) — and the symbol carries the
    /// escape flag, so <c>class `data`</c> now declares and references <c>data</c> alike. Reading
    /// the flag from the symbol rather than the reference site is what keeps the two sides in
    /// agreement no matter how the reference happens to be spelled.</para>
    ///
    /// <para>The keyword escaping the issue reported as divergent was already identical in both
    /// builders: <c>NameMangler.Transform(x, NameContext.Type)</c> and
    /// <c>NameCasing.ResolveType(x, isBacktickEscaped: false)</c> both PascalCase and then escape,
    /// and PascalCasing a lowercase keyword (<c>class</c> → <c>Class</c>) removes the collision
    /// before escaping is consulted.</para>
    /// </summary>
    private NameSyntax BuildNestedTypeName(TypeSymbol nestedSym, TypeSyntax[]? typeArguments = null)
    {
        // The fully-qualified chain (cross-file/module types qualified via DefiningModule/
        // DefiningFilePath; same-file types keep their bare declaring chain), i.e. the SAME spelling a
        // type annotation uses. Before this a cross-module union/nested-type host was walked BARE
        // (Outer.Shape) and relied on the `using static <Ns>.<Module>` directive to resolve — deleting
        // that directive (#1683) turned it into CS0246. GetFullyQualifiedTypeName gives
        // global::Test.Lib.Outer.Shape (cross-module) while leaving a same-file/module-level union its
        // short name.
        var fqn = GetFullyQualifiedTypeName(nestedSym, nestedSym.Name);
        bool global = fqn.StartsWith("global::", StringComparison.Ordinal);
        if (global)
            fqn = fqn["global::".Length..];
        var parts = fqn.Split('.');

        // Only the innermost segment carries the type arguments — Outer.Inner<int>, never
        // Outer<int>.Inner: the nested type declares them, its enclosing types do not.
        SimpleNameSyntax Segment(int index) =>
            index == parts.Length - 1 && typeArguments is { Length: > 0 }
                ? GenericName(EscapedIdentifier(parts[index]))
                    .WithTypeArgumentList(TypeArgumentList(SeparatedList(typeArguments)))
                : EscapedIdentifierName(parts[index]);

        NameSyntax result = global
            ? AliasQualifiedName(IdentifierName(Token(SyntaxKind.GlobalKeyword)), Segment(0))
            : Segment(0);
        for (int i = 1; i < parts.Length; i++)
        {
            result = QualifiedName(result, (SimpleNameSyntax)Segment(i));
        }
        return result;
    }
}
