using System.Globalization;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Discovery;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Shared;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;
using static Sharpy.Compiler.CodeGen.EmittedTreePrecedence;

namespace Sharpy.Compiler.CodeGen;

/// <summary>
/// RoslynEmitter partial class: Expression generation dispatch and small utilities.
/// Sub-partials: Operators, Literals, Access
/// </summary>
internal partial class RoslynEmitter
{
    private ExpressionSyntax GenerateExpression(Sharpy.Compiler.Parser.Ast.Expression expr)
        => GenerateExpressionWithFacts(expr, deferReceiverUnwrap: false, out _);

    /// <summary>
    /// <see cref="GenerateExpression(Sharpy.Compiler.Parser.Ast.Expression)"/> leaving the node's recorded
    /// receiver unwrap to the caller where it can (see <see cref="GenerateExpressionWithFacts"/>): a
    /// comparison chain's middle operand (P93 D3).
    /// </summary>
    private ExpressionSyntax GenerateExpressionDeferringReceiverUnwrap(
        Sharpy.Compiler.Parser.Ast.Expression expr, out ReceiverUnwrapKind? deferredUnwrap)
        => GenerateExpressionWithFacts(expr, deferReceiverUnwrap: true, out deferredUnwrap);

    /// <summary>
    /// The generation every expression goes through, optionally leaving the
    /// node's recorded receiver unwrap (#1792) to the caller. A node read once is unwrapped here; a
    /// comparison chain's middle operand is generated once and read by TWO links, and its unwrap belongs
    /// to the one read that is a protocol route's receiver (the container of a membership link) — the
    /// other link reads the value as its binary twin does, wrapped (P93 D3). With
    /// <paramref name="deferReceiverUnwrap"/> the unwrap is returned in <paramref name="deferredUnwrap"/>
    /// instead of applied, unless a later fact on the node (char or sequence materialization, a slot
    /// cast) must see the unwrapped value first, in which case it is applied here as always and
    /// <paramref name="deferredUnwrap"/> is null.
    /// </summary>
    private ExpressionSyntax GenerateExpressionWithFacts(
        Sharpy.Compiler.Parser.Ast.Expression expr, bool deferReceiverUnwrap, out ReceiverUnwrapKind? deferredUnwrap)
    {
        deferredUnwrap = null;

        // Re-entry tripwire (#1334). Null in production — one null check, no state, no allocation.
        // Installed only by a test-side ICodeEmitterFactory, which is what makes double generation
        // a structural property rather than something each shape has to be tested for.
        _generationRecorder?.OnGenerate(expr);

        var generated = GenerateExpressionCore(expr);

        // Integer constant cast (#2344, R-IC): the TypeChecker converted this int64-typed constant by
        // value to a type C# converts a `long` constant to only when told — `(uint)4294967295L`.
        // Absent for every other expression, so the default path is byte-identical.
        var constantCast = _context.SemanticInfo?.GetIntegerConstantCast(expr);
        if (constantCast != null)
            generated = EmittedTreePrecedence.Cast(_typeMapper.MapSemanticType(constantCast), generated);

        // Receiver unwrap (#1792): the TypeChecker accepted this expression as a protocol route's
        // receiver through the loose `T | None` view, and its payload is a C# value type — so the
        // value in hand is a `Nullable<T>` and the route's lowering (indexer, ItemN, Contains,
        // GetEnumerator) needs the payload. Applied FIRST, before the two materializations below,
        // because those describe the payload's own shape, not the wrapper's. Absent for every
        // reference payload and every bare receiver, so the default path is byte-identical.
        //
        // Char materialization (#1291): the TypeChecker decided this expression yields a char-based CLR
        // value where its own semantic type says Sharpy `str`, and named the conversion. Applied before
        // the sequence wrap below, so a value needing both is converted first and then wrapped — the
        // order the two facts were decided in.
        //
        // Sequence materialization (#1251): the TypeChecker decided this expression yields a CLR
        // sequence where its own semantic type says Sharpy collection, and named the collection to
        // build. Applied here, at the one choke point every expression passes through, so no position
        // can be reached that forgot to apply it. Absent for every expression whose emitted type
        // already matches its semantic type, which is all of them except CLR-sequence values — so the
        // default path is byte-identical.
        //
        // Argument slot cast (#1721): the TypeChecker bound this argument to a `T | None` slot of
        // an OVERLOADED callee and recorded the slot. Roslyn admits `T → Optional<T>` implicitly
        // (Sharpy.Core's conversion operator) where strict Optional does not, so without the cast
        // the C# binder sees a tie the selection already broke (CS0121 behind SPY0908). The None
        // operand of a CLR-reference `== None` carries the same fact (#2238): `x == (T?)null`. Applied
        // last: the value is converted and materialized first, then cast to its slot.
        var receiverUnwrap = _context.SemanticInfo?.GetReceiverUnwrap(expr);
        var charKind = _context.SemanticInfo?.GetCharMaterialization(expr);
        var materializationTarget = _context.SemanticInfo?.GetSequenceMaterialization(expr);
        var slotCast = _context.SemanticInfo?.GetArgumentSlotCast(expr);

        if (receiverUnwrap != null)
        {
            // A deferred unwrap is applied by the caller after this method returns, so it is deferred
            // only when no later fact needs the unwrapped value first.
            if (deferReceiverUnwrap && charKind == null && materializationTarget == null && slotCast == null)
                deferredUnwrap = receiverUnwrap.Kind;
            else
                generated = ApplyReceiverUnwrap(generated, receiverUnwrap.Kind);
        }

        if (charKind != null)
            generated = MaterializeChar(generated, charKind.Value);

        if (materializationTarget != null)
            generated = MaterializeSequence(generated, materializationTarget);

        return slotCast != null
            ? EmittedTreePrecedence.Cast(_typeMapper.MapSemanticType(slotCast), generated)
            : generated;
    }

    /// <summary>
    /// Applies the unwrap the TypeChecker recorded for a protocol-route receiver (#1792). One arm per
    /// <see cref="ReceiverUnwrapKind"/>; the emitter decides nothing — which receivers carry an
    /// unwrap, and which kind, was decided by <c>TypeChecker.ProtocolReceiver</c>.
    /// </summary>
    private static ExpressionSyntax ApplyReceiverUnwrap(ExpressionSyntax value, ReceiverUnwrapKind kind)
    {
        return kind switch
        {
            ReceiverUnwrapKind.NullableValue =>
                EmittedTreePrecedence.Member(value, nameof(Nullable<int>.Value)),
            _ => throw new InvalidOperationException(
                $"Unhandled {nameof(ReceiverUnwrapKind)} '{kind}' — every kind recorded by "
                + "TypeChecker.ProtocolReceiver needs an emitter arm here (#1792).")
        };
    }

    /// <summary>
    /// Wraps a CLR sequence in the Sharpy collection the TypeChecker recorded for it:
    /// <c>xs</c> -> <c>new Sharpy.List&lt;string&gt;(xs)</c>. The type name comes from
    /// <see cref="TypeSyntaxMapper"/>, the single authority for <c>list[T]</c> -> <c>Sharpy.List&lt;T&gt;</c>,
    /// so this cannot spell a collection type differently from anywhere else in the emitter.
    /// </summary>
    private ExpressionSyntax MaterializeSequence(ExpressionSyntax value, SemanticType targetCollection)
    {
        return ObjectCreationExpression(_typeMapper.MapSemanticType(targetCollection))
            .WithArgumentList(ArgumentList(SingletonSeparatedList(Argument(value))));
    }

    /// <summary>
    /// Converts a char-based CLR value into the Sharpy <c>str</c> the TypeChecker typed it as: a scalar
    /// becomes <c>.ToString()</c>, a <c>char[]</c> becomes a <c>string[]</c> of one-character strings
    /// (#1291), and an <c>IEnumerable&lt;char&gt;</c> becomes an <c>IEnumerable&lt;string&gt;</c> of
    /// them (#1401). The emitter decides nothing here — which expressions carry a conversion, and
    /// which of the three it is, was decided by the seam that read the reflected signature.
    /// </summary>
    /// <remarks>
    /// The array and sequence forms are <c>Array.ConvertAll&lt;char, string&gt;(xs, char.ToString)</c>
    /// and <c>Enumerable.Select&lt;char, string&gt;(xs, char.ToString)</c> — a method group rather
    /// than a lambda, so the emitted form introduces no parameter name that could collide with a
    /// Sharpy local in scope, and the explicit type arguments leave no inference to a <c>ToString</c>
    /// overload set. The sequence form stays lazy; the copy, when one is wanted, is #1251's wrap
    /// applied on top of it by the caller.
    /// </remarks>
    private static ExpressionSyntax MaterializeChar(ExpressionSyntax value, CharMaterializationKind kind)
    {
        if (kind == CharMaterializationKind.Scalar)
        {
            return InvocationExpression(
                MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    value,
                    IdentifierName(nameof(object.ToString))))
                .WithArgumentList(ArgumentList());
        }

        if (kind == CharMaterializationKind.Literal)
        {
            // The call seam that read the reflected `char` parameter already proved this argument is
            // a ONE-character string literal (#1402), so the conversion is a re-spelling of a value
            // already in hand: `"a"` -> `'a'`. Nothing is decided here — a literal of any other
            // length, and every non-literal, is refused at the call and never carries this fact, so
            // the guard below is a shape assertion rather than a second decision. Asserting loudly:
            // passing `value` through unconverted would hand Roslyn a string for a char slot, i.e.
            // CS1503 behind SPY0908 — the exact shape this fact exists to prevent.
            if ((value as LiteralExpressionSyntax)?.Token.ValueText is { Length: 1 } text)
                return LiteralExpression(SyntaxKind.CharacterLiteralExpression, Literal(text[0]));

            throw new InvalidOperationException(
                "CharMaterializationKind.Literal on a node that is not a one-character string "
                + "literal — the #1402 call-seam gate only records this fact for "
                + "StringLiteral { Value.Length: 1 }, so semantic analysis and emission disagree "
                + "about this node's shape");
        }

        if (kind == CharMaterializationKind.Sequence)
        {
            return InvocationExpression(
                MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    MakeGlobalQualifiedName(nameof(System), nameof(System.Linq), nameof(System.Linq.Enumerable)),
                    GenericName(Identifier(nameof(System.Linq.Enumerable.Select)))
                        .WithTypeArgumentList(TypeArgumentList(SeparatedList<TypeSyntax>(new TypeSyntax[]
                        {
                            PredefinedType(Token(SyntaxKind.CharKeyword)),
                            PredefinedType(Token(SyntaxKind.StringKeyword))
                        })))))
                .WithArgumentList(ArgumentList(SeparatedList(new[]
                {
                    Argument(value),
                    Argument(MemberAccessExpression(
                        SyntaxKind.SimpleMemberAccessExpression,
                        PredefinedType(Token(SyntaxKind.CharKeyword)),
                        IdentifierName(nameof(char.ToString))))
                })));
        }

        var convertAll = MemberAccessExpression(
            SyntaxKind.SimpleMemberAccessExpression,
            MakeGlobalQualifiedName(nameof(System), nameof(System.Array)),
            GenericName(Identifier(nameof(System.Array.ConvertAll)))
                .WithTypeArgumentList(TypeArgumentList(SeparatedList<TypeSyntax>(new TypeSyntax[]
                {
                    PredefinedType(Token(SyntaxKind.CharKeyword)),
                    PredefinedType(Token(SyntaxKind.StringKeyword))
                }))));

        return InvocationExpression(convertAll)
            .WithArgumentList(ArgumentList(SeparatedList(new[]
            {
                Argument(value),
                Argument(MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    PredefinedType(Token(SyntaxKind.CharKeyword)),
                    IdentifierName(nameof(char.ToString))))
            })));
    }

    private ExpressionSyntax GenerateExpressionCore(Sharpy.Compiler.Parser.Ast.Expression expr)
    {
        // E3 const-folding (opt_const_fold, #640): an operation the pass reduced emits as its literal
        // value. FoldedConstants is empty unless the pass ran for this file, so the default
        // (flag-off) path is byte-identical.
        if (_context.Ir.FoldedConstants.TryGetValue(expr, out var foldedConstant))
            return EmitFoldedConstant(foldedConstant);

        return expr switch
        {
            // Literals
            IntegerLiteral intLit => GenerateIntegerLiteral(intLit),
            FloatLiteral floatLit => GenerateFloatLiteral(floatLit),
            StringLiteral strLit => GenerateStringLiteral(strLit),
            BytesLiteralExpression bytesLit => GenerateBytesLiteral(bytesLit),
            BooleanLiteral boolLit => LiteralExpression(boolLit.Value ? SyntaxKind.TrueLiteralExpression : SyntaxKind.FalseLiteralExpression),
            NoneLiteral noneLiteral => GenerateNoneLiteral(noneLiteral),
            EllipsisLiteral => GenerateEllipsisLiteral(),

            // Collections
            ListLiteral listLit => GenerateListLiteral(listLit),
            DictLiteral dictLit => GenerateDictLiteral(dictLit),
            SetLiteral setLit => GenerateSetLiteral(setLit),
            TupleLiteral tupleLit => GenerateTupleLiteral(tupleLit),

            // Comprehensions
            GeneratorExpression genExpr => GenerateGeneratorExpression(genExpr),
            ListComprehension listComp => GenerateListComprehension(listComp),
            SetComprehension setComp => GenerateSetComprehension(setComp),
            DictComprehension dictComp => GenerateDictComprehension(dictComp),
            DictSpreadComprehension dictSpreadComp => GenerateDictSpreadComprehension(dictSpreadComp),

            // Primary expressions
            // Handle 'self' -> 'this' conversion for instance methods
            // When _selfReplacementIdentifier is set (inlined operator body), map to that instead
            Identifier name when string.Equals(name.Name, PythonNames.Self, StringComparison.OrdinalIgnoreCase) =>
                GenerateSelfReceiver(),
            // In an `async def` body a use other than a plain read or store names the backing field (plan-775c50 D6).
            Identifier name => GenerateWithAsyncEnsure(name, () => GenerateIdentifierExpression(name)),
            SuperExpression => BaseExpression(),  // super() -> base
            MemberAccess memberAccess => GenerateWithAsyncEnsure(memberAccess, () => GenerateMemberAccess(memberAccess)),
            IndexAccess indexAccess => GenerateIndexAccess(indexAccess),
            SliceAccess sliceAccess => GenerateSliceAccess(sliceAccess),
            MultiAxisAccess multiAxis => GenerateMultiAxisAccess(multiAxis),
            // Handle None() -> Optional<T>.None
            FunctionCall call when call.Function is NoneLiteral
                && call.Arguments.Length == 0
                && GetExpressionSemanticType(call) is OptionalType optNone
                => GenerateOptionalNone(optNone),
            // Handle Some/Ok/Err -> Optional/Result factory calls (tagged union constructors)
            FunctionCall call when IsTaggedUnionConstructorCall(call) => GenerateTaggedUnionConstructor(call),
            // An `out` operand on a Guarded value commits when the call returns (plan-775c50 D4).
            FunctionCall call => GenerateCallWithOutCommits(call, () => GenerateCall(call)),

            // Operators
            UnaryOp unaryOp => GenerateUnaryOp(unaryOp),
            BinaryOp binOp => GenerateBinaryOp(binOp),
            ComparisonChain chain => GenerateComparisonChain(chain),

            // Advanced expressions
            ConditionalExpression cond => GenerateConditionalExpression(cond),
            LambdaExpression lambda => GenerateLambdaExpression(lambda),
            TypeCoercion coercion => GenerateTypeCoercion(coercion),
            TypeCheck check => GenerateTypeCheck(check),
            Parenthesized paren => ParenthesizedExpression(GenerateExpression(paren.Expression)),

            // F-strings and T-strings
            FStringLiteral fstring => GenerateFString(fstring),
            TStringLiteral tstring => GenerateTString(tstring),

            // Try/Maybe expressions
            TryExpression tryExpr => GenerateTryExpression(tryExpr),
            MaybeExpression maybeExpr => GenerateMaybeExpression(maybeExpr),

            // Await expression
            Parser.Ast.AwaitExpression awaitExpr => GenerateAwaitExpression(awaitExpr),

            // Walrus operator
            WalrusExpression walrus => GenerateWalrusExpression(walrus),

            // Early-return ? operator
            QuestionMarkExpression qm => GenerateQuestionMarkExpression(qm),

            // Match expression
            MatchExpression matchExpr => GenerateMatchExpression(matchExpr),

            // Spread/star — normally handled by collection literal and assignment codegen.
            // If reached here, emit a diagnostic — this is an unsupported context.
            SpreadElement spread => EmitNotImplementedExpression(
                "Spread expression (*) is not supported in this context",
                DiagnosticCodes.CodeGen.UnsupportedExpressionType,
                spread.LineStart, spread.ColumnStart),
            StarExpression star => EmitNotImplementedExpression(
                "Star expression (*) is not supported in this context",
                DiagnosticCodes.CodeGen.UnsupportedExpressionType,
                star.LineStart, star.ColumnStart),

            // ModifiedArgument — handled at call-site level in GeneratePositionalArguments.
            // If reached here (standalone context), just emit the inner expression.
            ModifiedArgument modArg => GenerateExpression(modArg.Argument),

            _ => EmitNotImplementedExpression(
                $"Unsupported expression type in code generation: '{expr.GetType().Name}'",
                DiagnosticCodes.CodeGen.UnsupportedExpressionType, expr.LineStart, expr.ColumnStart)
        };
    }

    /// <summary>
    /// Generates a bare <c>None</c> literal as a C# <c>null</c> literal. Under strict Optional
    /// (R-G #1720), bare None into T? is refused at the semantic level (SPY0604), so this only
    /// fires for nullable (T | None) destinations.
    /// </summary>
    private ExpressionSyntax GenerateNoneLiteral(NoneLiteral noneLiteral)
    {
        return LiteralExpression(SyntaxKind.NullLiteralExpression);
    }

    /// <summary>
    /// Generates an identifier expression, with Optional narrowing support.
    /// When a variable has been narrowed from Optional&lt;T&gt; to T (via an is-not-None check),
    /// emits identifier.Unwrap() to extract the underlying value. <paramref name="applyNarrowing"/>
    /// false gives the name's own spelling, with no narrowed read applied (plan-775c50 D6).
    /// </summary>
    private ExpressionSyntax GenerateIdentifierExpression(Identifier name, bool applyNarrowing = true)
    {
        // An admitted class-body sibling read outside a method (P21h D8, R-JJ): the checker recorded
        // the member's C# name, and C# resolves it by that simple name in the initializer or default
        // it sits in — the shape a const read already emits (`public int B = K;`). There is no local
        // behind it to look up.
        if (_context.SemanticInfo?.GetClassBodySiblingRead(name) is { } siblingRead)
            return EscapedIdentifierName(siblingRead.MemberCSharpName);

        // In an accessor body, the accessor's named incoming value is a MAPPING onto the C# name
        // that carries it, not a declaration — an event handler parameter and a property setter's
        // value parameter both become C#'s implicit `value`, and an observer's parameter becomes
        // `value` or the captured old-value local. Nothing declares the Sharpy spelling, so a
        // reference that reaches the slot lookup below emits an undeclared name (CS0103 behind
        // SPY0908 — #1405). One branch for all three shapes; see AccessorParamRewrite.
        // The match is by spelling, and that is now sound because the rewrite is SCOPED: every
        // binder that re-binds the name suspends it (SuspendAccessorParamRewriteIfShadowed), so a
        // spelling that reaches here can only be the accessor's own value (#1500 — before that
        // guard a shadowing lambda parameter was rewritten too: CPython 106, Sharpy 300, silent).
        // Symbol identity cannot serve here: assigning to the accessor's value makes the checker
        // define a FRESH VariableSymbol for the name (TypeChecker.Statements.cs:178-195), so reads
        // after a rebinding assignment resolve to a symbol that is not the accessor's parameter and
        // yet must still map onto the same slot. The binder, not the symbol, is what shadowing is a
        // property of. Write positions consult AccessorParamSlotName for the same mapping.
        if (_accessorParamRewrite is { } rewrite
            && string.Equals(name.Name, rewrite.Source, StringComparison.Ordinal))
        {
            return IdentifierName(rewrite.Target);
        }

        // A runtime-checked read (#1839): the local may be unset when a suppression-capable `with`
        // swallowed a body exception before its assignment, so the bare read is wrapped in
        // Builtins.CheckedLocal(flag, value, "name") — an UnboundLocalError at runtime, not a default.
        if (_context.SemanticInfo?.IsRuntimeCheckedRead(name) == true
            && RuntimeAssignedFlagFor(name) is { } runtimeCheckedFlag)
        {
            var readName = GetMangledVariableName(name, isNewDeclaration: false);
            return InvocationExpression(
                MakeGlobalQualifiedName("Sharpy", "Builtins", "CheckedLocal"))
                .WithArgumentList(ArgumentList(SeparatedList(new[]
                {
                    Argument(IdentifierName(runtimeCheckedFlag)),
                    Argument(EscapedIdentifierName(readName)),
                    Argument(LiteralExpression(SyntaxKind.StringLiteralExpression, Literal(name.Name))),
                })));
        }

        // A builtin type name the TypeChecker pinned to a concrete signature (#1182). The recorded
        // fact decides the shape and supplies the types; nothing is re-derived here.
        if (_context.SemanticInfo?.GetConstructorReferenceLowering(name) is { } constructorReference)
            return GenerateConstructorReference(name.IsNameBacktickEscaped, constructorReference);

        // #1638: a builtin function name used as a value. The recorded fact carries the selected
        // overload's parameter types so we generate a typed lambda instead of a bare method group —
        // method groups break on struct boxing, generic inference, CS0121 ambiguity, and params elision.
        if (_context.SemanticInfo?.GetCallableReferenceLowering(name) is { } callableRef)
            return GenerateCallableReferenceLambda(callableRef);

        // Builtin function references (e.g., key=len, map(int, items)) need full qualification.
        // Shadowing check: if the semantic analysis resolved this identifier to a VariableSymbol,
        // it's a local variable shadowing the builtin — skip the builtin emission path.
        var resolvedSymbol = _context.SemanticInfo?.GetIdentifierSymbol(name);

        // Inline CLR namespace identifier (e.g., `System` resolved by semantic analysis
        // to a synthetic .NET ModuleSymbol). Emit the namespace name verbatim so chained
        // access produces valid C# (e.g., `System`.Console.WriteLine → System.Console.WriteLine).
        // Bypasses GetMangledVariableName which would otherwise camel-case it to "system".
        if (resolvedSymbol is ModuleSymbol { IsNetModule: true, NetNamespaceName: { } netNamespaceName })
        {
            return IdentifierName(netNamespaceName);
        }

        // A user-module identifier (`lib` in `import lib` / `import lib as l`, used as the receiver
        // of `lib.member`). Emitted as the fully qualified module class (global::[ProjectNamespace.]Lib)
        // so member access resolves without the deleted `using lib = <Ns>.Lib;` alias directive
        // (#1683). CLR/stdlib module aliases are kept, so this arm is scoped to user modules.
        if (resolvedSymbol is ModuleSymbol { IsNetModule: false })
        {
            return BuildModuleAccessExpression(new List<string> { name.Name });
        }

        if (resolvedSymbol is not VariableSymbol)
        {
            var symbol = _context.LookupSymbol(name.Name);
            if (symbol is FunctionSymbol fs && GetCodeGenInfo(fs) == null
                && _context.IsBuiltinFunction(name.Name))
            {
                return MakeGlobalQualifiedName("Sharpy", "Builtins",
                    NameCasing.ResolveMethod(name.Name, name.IsNameBacktickEscaped));
            }

            // Type-name builtin function references (e.g., map(int, items) → Builtins.Int)
            // C# method group conversion handles overload selection automatically.
            // Skip when the identifier is marked as a type reference — in receiver
            // position (int.max_value), the CLR type name is emitted, not a callable (#1686).
            if (symbol is TypeSymbol && _context.IsBuiltinFunction(name.Name)
                && _context.SemanticInfo?.IsTypeReference(name) != true)
            {
                return MakeGlobalQualifiedName("Sharpy", "Builtins",
                    NameCasing.ResolveMethod(name.Name, name.IsNameBacktickEscaped));
            }

            // Every CLR-backed TypeSymbol in expression position is emitted global::-qualified
            // from the reflected type so no `using` set can make it ambiguous (#1765). Named by
            // the ONE CLR-naming transform, not by StripArity alone: the two disagree on a nested
            // type (`Outer`1+Inner` keeps its `+` under StripArity).
            {
                var ts = (resolvedSymbol as TypeSymbol) ?? (symbol as TypeSymbol);
                if (ts?.ClrType != null)
                {
                    return TypeSyntaxMapper.GlobalClrTypeNameSyntax(ts.ClrType);
                }

                // A Sharpy-declared type used as a value/receiver (the `Registry` in
                // `Registry.Level.HIGH`, a bare imported class in a pattern, a same-file class named
                // from a sibling test class). Emitted through the same qualified path a type
                // annotation/construction uses — cross-file/module types via their defining module,
                // same-file types via the module shape — so no `using static` / self-import directive
                // is needed to resolve it (#1683). BuildQualifiedTypeAccess is the single seam.
                if (ts != null && !name.IsNameBacktickEscaped && !_context.IsBuiltinFunction(name.Name))
                {
                    return BuildQualifiedTypeAccess(ts, name.Name);
                }
            }
        }

        // Prefer the node-keyed symbol when it has CodeGenInfo (locals/parameters after #1560,
        // plus module-level symbols). The node-keyed path sees locals that LookupSymbol cannot
        // after scope collapse. Fall back to GetMangledVariableName for symbols whose CodeGenInfo
        // is keyed on a different instance (e.g., module-level vars where the TypeChecker recorded
        // a distinct VariableSymbol for the reference).
        // Use GetCSharpNameForSymbol which handles _forceModuleLevelFields and all resolution
        // overrides. Prefer the node-keyed resolved symbol (survives scope collapse for locals),
        // fall back to name-based GetMangledVariableName for unresolved identifiers.
        var mangledName = resolvedSymbol != null
            ? GetCSharpNameForSymbol(resolvedSymbol)
            : GetMangledVariableName(name.Name, isNewDeclaration: false, name.IsNameBacktickEscaped);
        if (_parameterNameOverrides != null
            && _parameterNameOverrides.TryGetValue(mangledName, out var overrideName))
            mangledName = overrideName;
        ExpressionSyntax expr;
        if (_context.SemanticInfo?.ModuleAccessCrossesClassMember(name) == true)
        {
            // #1786: a bare name in a type body that binds to a module variable shadowed by a
            // same-named class member — the checker decided it denotes the module variable. The
            // members class that OWNS the binding spells it, for every outer-binding kind: this
            // module's variable or a from-imported one, through the one containment authority the
            // uncrossed read below uses (plan-777361 D4, R-Y). Spelled from this module's class,
            // `from string import digits` read past a same-named member was CS0117 behind SPY0908.
            expr = (resolvedSymbol != null ? QualifyModuleMember(resolvedSymbol, EscapedIdentifierName(mangledName)) : null)
                ?? ModuleQualified(mangledName);
        }
        else
        {
            // Every module-level member (function/variable/const, own module or imported) is emitted
            // fully qualified so no `using` set can shadow it or collide with a same-named namespace
            // (#1683). A local, parameter, class member or type keeps its bare spelling.
            expr = (resolvedSymbol != null ? QualifyModuleMember(resolvedSymbol, EscapedIdentifierName(mangledName)) : null)
                ?? EscapedIdentifierName(mangledName);
        }

        // Apply the narrowed-read accessor the TypeChecker recorded for this identifier node, if any
        // (Optional → .Unwrap(), value-nullable → .Value, reference-nullable → !, isinstance → cast).
        return applyNarrowing ? ApplyNarrowedReadLowering(name, expr) : expr;
    }

    /// <summary>
    /// <c>global::Ns.&lt;X&gt;.Name</c> — a module-level member reached from inside a type body, where
    /// a bare name would bind to the type's own member instead. <c>global::</c>-rooted through the
    /// members class (#2039, F9): a type is a sibling of <c>&lt;X&gt;</c>, so a bare <c>Thing</c> in its
    /// body would bind the module NAMESPACE, not the members class. Emitted only where semantic analysis recorded
    /// <c>SetModuleAccessCrossesClassMember</c>: the checker decided which binding the name has
    /// (#1786, R-Y — Python resolves a bare name in a method body to the module, skipping the
    /// class body), and this prints that decision. Unqualified, the emitted C# silently read the
    /// class field: <c>v: int = 99</c> at module level with <c>class C: v: int = 1</c> printed
    /// <c>1</c> where python3 prints <c>99</c>, and the mistyped twin was CS0029 behind SPY0908.
    /// </summary>
    private ExpressionSyntax ModuleQualified(string csharpName)
        => MemberAccessExpression(
            SyntaxKind.SimpleMemberAccessExpression,
            MakeGlobalQualifiedName(CurrentModuleShape.MembersClassPath),
            EscapedIdentifierName(csharpName));

    /// <summary>
    /// The <c>global::</c>-rooted namespace segments of the C# module class that OWNS
    /// <paramref name="symbol"/>, when it is a module-level member (function/variable/const/property)
    /// — from-imported (recorded by <c>RegisterFromImportMembers</c>) OR same-module (owned by THIS
    /// module's class) — or <c>null</c> when it is not a module-level member (a local, parameter,
    /// class member or type). Every module-level member reference is qualified, imported or not
    /// (#1683 ruling: universal, no collision detection). The single containment authority.
    /// <para>Same-module is the materialized fact <c>{ IsModuleLevel: true, ImportKind: None }</c>
    /// (CodeGenInfoComputer sets <c>IsModuleLevel</c> for every module-level kind — the one switch
    /// where kind totality lives), never a list of declaration kinds: a two-kind name list left a
    /// module property bare, CS0103 inside a type body (#2386). The import map is consulted FIRST
    /// and that order is load-bearing: in a project build an unaliased from-import binds the
    /// declaring module's own symbol, whose record in the project binding is the DECLARING module's
    /// (<c>IsModuleLevel: true, ImportKind: None</c> — the per-file merge keeps the first record per
    /// symbol, and the declaring module is checked first), so the fact alone would claim it for
    /// this module.</para>
    /// </summary>
    private string[]? ModuleMemberContainerSegments(Symbol symbol)
    {
        if (_importedMemberContainers.TryGetValue(symbol, out var imported))
            return imported;

        // A rebinding of an imported variable IS that variable: the chain member a store under the
        // function's `global` declaration leaves in the function scope answers every later read of the
        // name there (N6, plan-074752 D2 and Q3; the checker's DeclarationGoverning), and it was
        // declared as the import — its chain root, which the checker recorded on its CodeGenInfo (an
        // import's, which it shares; plan-4f7aad D5: the emitter reads the root, never walks the
        // chain). The root's members class owns it, as it owns the import; spelled bare, a read
        // after a declared plain, walrus or tuple store over `from string import digits` was CS0103
        // behind SPY0908 (plan-074752 D5).
        var info = GetCodeGenInfo(symbol);
        if (info is { ImportKind: not ImportKind.None, BindingChainRoot: { } root }
            && _importedMemberContainers.TryGetValue(root, out imported))
        {
            return imported;
        }

        if (info is { IsModuleLevel: true, ImportKind: ImportKind.None })
            return OwnModuleContainerSegments();

        return null;
    }

    /// <summary>
    /// The namespace segments of THIS module's members class: the module namespace
    /// (<see cref="ModuleShape.NamespaceParts"/>) followed by <c>&lt;X&gt;</c> (#2039).
    /// </summary>
    private string[] OwnModuleContainerSegments() => CurrentModuleShape.MembersClassPath;

    /// <summary>
    /// A module-level member reference (function/variable/const/property, own module or imported),
    /// emitted fully qualified as <c>global::[Namespace.]ModuleClass.Member</c> so no bare member name
    /// is written and the <c>using static</c> directive's namespace collision (CS0118) never triggers
    /// (#1683). Returns <c>null</c> when <paramref name="symbol"/> is not a module-level member, so the
    /// caller keeps the bare spelling. The single member-qualification seam: the identifier read arm
    /// and every callee arm route through it (the plain call, the generic call and every pipe target,
    /// plan-074752 D7). <paramref name="member"/> is the member's simple name — a generic method name
    /// (<c>Ident&lt;int&gt;</c>) rides behind the container exactly as a plain one does.
    /// </summary>
    private ExpressionSyntax? QualifyModuleMember(Symbol symbol, SimpleNameSyntax member)
    {
        var segs = ModuleMemberContainerSegments(symbol);
        if (segs == null)
            return null;
        return MemberAccessExpression(
            SyntaxKind.SimpleMemberAccessExpression,
            MakeGlobalQualifiedName(segs),
            member);
    }

    /// <summary>
    /// The C# method name of a function callee written as the bare identifier
    /// <paramref name="spelled"/>: the name its declaration is emitted with (the bound symbol's
    /// materialized <c>CodeGenInfo.CSharpName</c> — the source module's own name for an aliased
    /// from-import, <c>MainFunc</c> for a non-entry <c>main</c>), else the spelling cased as a method,
    /// a CLR function's reflected name first. The one place a callee's function name is spelled; every
    /// callee arm reads it and puts the result behind <see cref="QualifyModuleMember"/> (plan-074752
    /// D7, #2151: spelled bare, the generic call and every pipe target named nothing from a type body,
    /// where the members class <c>&lt;X&gt;</c> holds the function, nor for any import — CS0103).
    /// </summary>
    private static string ModuleFunctionCSharpName(CodeGenInfo? bound, string? clrMethodName, Identifier spelled)
        => bound?.CSharpName
            ?? NameCasing.ResolveMethod(spelled.Name, spelled.IsNameBacktickEscaped, clrMethodName);

    /// <summary>
    /// <see cref="ModuleFunctionCSharpName"/> as the simple name a callee arm qualifies, with the
    /// type arguments the call writes (<c>f[int](3)</c> → <c>F&lt;long&gt;</c>).
    /// </summary>
    private static SimpleNameSyntax ModuleFunctionMember(
        CodeGenInfo? bound, string? clrMethodName, Identifier spelled, IReadOnlyList<TypeSyntax>? typeArguments = null)
    {
        var csharpName = ModuleFunctionCSharpName(bound, clrMethodName, spelled);
        return typeArguments is { Count: > 0 }
            ? GenericName(EscapedIdentifierName(csharpName).Identifier)
                .WithTypeArgumentList(TypeArgumentList(SeparatedList(typeArguments)))
            : EscapedIdentifierName(csharpName);
    }

    /// <summary>
    /// The store-target twin of the read arm above: the C# spelling of a bare-name STORE target
    /// (plain, augmented, <c>??=</c>, walrus, tuple or star element, a loop target). The ONE store
    /// spelling (plan-074752 D5, "Qualify everywhere"): a store the function's <c>global</c>
    /// declaration sends to a module binding names the binding semantic analysis recorded on
    /// <paramref name="node"/> (<see cref="TargetBinding.Writes"/>; the assignment's or element's
    /// target identifier, the walrus expression — the node the checker keyed), and that binding is
    /// spelled through <see cref="QualifyModuleMember"/>, as the read arm spells it, in every host:
    /// a plain function's body, a method's, an accessor's, a nested def's. The members class that
    /// owns the binding is named, this module's or, for a declared import (Q3), the source module's
    /// — whose Guarded <c>N__set</c> (<see cref="GuardedMember"/>) or public accessor is then the
    /// store, as the qualified <c>lib.x = v</c> spells it. A <c>nonlocal</c> store's binding is an
    /// enclosing function's local, which <see cref="QualifyModuleMember"/> does not answer: its
    /// spelling is unchanged. Spelled bare from a type body, the store was CS0103 behind SPY0908
    /// (<c>Total__set</c>, #2151); a declared import's from any body (<c>Digits</c>).
    /// <para>Else the module-shadow crossing (#1786): qualified iff the checker recorded
    /// <c>SetModuleAccessCrossesClassMember</c> on the node, so a store to a module variable shadowed
    /// by a same-named class member lands on the module variable, as the read does.</para>
    /// </summary>
    private ExpressionSyntax StoreTargetName(Expression node, string mangledName)
    {
        if (_context.SemanticInfo?.GetTargetBinding(node)?.Writes is { } written
            && QualifyModuleMember(written, EscapedIdentifierName(GetCSharpNameForSymbol(written))) is { } qualified)
        {
            return qualified;
        }

        return _context.SemanticInfo?.ModuleAccessCrossesClassMember(node) == true
            ? ModuleQualified(mangledName)
            : EscapedIdentifierName(mangledName);
    }

    /// <summary>
    /// Emits a builtin constructor reference that semantic analysis pinned to a concrete signature
    /// (#1182). A pure application of the recorded fact: the family selects the shape, the pinned
    /// signature supplies the types.
    ///
    /// <para>The conversion families emit the <c>Sharpy.Builtins.X</c> method group, so C#'s own
    /// method-group conversion binds the overload against the pinned delegate type. The collection
    /// families have no such overload set, so they emit a constructor lambda:
    /// <c>() =&gt; new Dict&lt;string, int&gt;()</c> for the empty constructor, and
    /// <c>xs =&gt; new List&lt;int&gt;(xs)</c> for the copy constructor.</para>
    /// </summary>
    private ExpressionSyntax GenerateConstructorReference(
        bool isBacktickEscaped, ConstructorReferenceLowering lowering)
    {
        if (lowering.Family == ConstructorReferenceFamily.Conversion)
        {
            return MakeGlobalQualifiedName("Sharpy", "Builtins",
                NameCasing.ResolveMethod(lowering.Name, isBacktickEscaped));
        }

        var constructed = _typeMapper.MapSemanticType(lowering.ConstructedType);

        // One generated parameter per constructor parameter, forwarded positionally. The arity was
        // hardcoded to 0 and 1 before #1211 — and a ParameterCount >= 2 fell into the arity-1 branch
        // and emitted a ONE-parameter lambda, latent wrong output that was unreachable only because
        // CollectionSignatureSatisfies refuses arity >= 2. User classes routinely take two or more,
        // so the arm is general now and the guard is what will be relaxed.
        var sourceNames = new string[lowering.ParameterCount];
        for (int i = 0; i < sourceNames.Length; i++)
            sourceNames[i] = $"__ctor_source_{_tempVarCounter++}";

        var construction = ObjectCreationExpression(constructed).WithArgumentList(
            ArgumentList(SeparatedList(
                sourceNames.Select(n => Argument(EscapedIdentifierName(n))))));

        // Arity 1 keeps the SimpleLambdaExpression form deliberately: a uniform parenthesized lambda
        // would emit `(x) => …` where every existing emission is `x => …` — semantically identical,
        // but it would move the snapshot for no reason.
        if (sourceNames.Length == 1)
        {
            return SimpleLambdaExpression(
                Parameter(EscapedIdentifier(sourceNames[0])), construction);
        }

        return ParenthesizedLambdaExpression(
            ParameterList(SeparatedList(
                sourceNames.Select(n => Parameter(EscapedIdentifier(n))))),
            construction);
    }

    /// <summary>
    /// Generates an eta-expanded lambda for a builtin function reference (#1638). The lambda
    /// forwards positional arguments to the fully qualified method, e.g.
    /// <c>(__callable_p_0) =&gt; global::Sharpy.Builtins.Len(__callable_p_0)</c>.
    /// A lambda is accepted everywhere a method group was, so this is regression-free.
    /// Parameters are untyped — C# infers from the target delegate at the call site.
    /// </summary>
    private ExpressionSyntax GenerateCallableReferenceLambda(CallableReferenceLowering lowering)
    {
        var paramNames = new string[lowering.ParameterTypes.Count];
        for (int i = 0; i < paramNames.Length; i++)
            paramNames[i] = $"__callable_p_{_tempVarCounter++}";

        var callee = MakeGlobalQualifiedName(lowering.QualifiedName.Split('.'));
        var invocation = InvocationExpression(callee)
            .WithArgumentList(ArgumentList(SeparatedList(
                paramNames.Select(n => Argument(EscapedIdentifierName(n))))));

        if (paramNames.Length == 0)
        {
            return ParenthesizedLambdaExpression(ParameterList(), invocation);
        }

        if (paramNames.Length == 1)
        {
            return SimpleLambdaExpression(
                Parameter(EscapedIdentifier(paramNames[0])), invocation);
        }

        return ParenthesizedLambdaExpression(
            ParameterList(SeparatedList(
                paramNames.Select(n => Parameter(EscapedIdentifier(n))))),
            invocation);
    }

    /// <summary>
    /// Applies the narrowed-read accessor the TypeChecker materialized for <paramref name="node"/>
    /// (#1081). The emitter is a pure applier here: it switches on the recorded
    /// <see cref="NarrowedReadKind"/> and never re-derives narrowing flow. Returns
    /// <paramref name="expr"/> unchanged when the node carries no lowering — unnarrowed reads and
    /// match-arm bindings (whose C# pattern binding already carries the narrowed type).
    /// </summary>
    private ExpressionSyntax ApplyNarrowedReadLowering(Expression node, ExpressionSyntax expr)
    {
        var lowering = _context.SemanticInfo?.GetNarrowedReadLowering(node);
        if (lowering == null)
            return expr;

        switch (lowering.Kind)
        {
            case NarrowedReadKind.NullableValue:
                // Value-type nullable (int?, bool?, etc.) → .Value
                return MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    expr,
                    IdentifierName("Value"));

            case NarrowedReadKind.NullForgiving:
                // Reference-type nullable (string?, MyClass?, etc.) → !
                // C# only auto-narrows locals after null checks, not fields.
                return Postfix(SyntaxKind.SuppressNullableWarningExpression, expr);

            case NarrowedReadKind.UnwrapOptional:
                // Optional<T> → .Unwrap()
                return InvocationExpression(
                    MemberAccessExpression(
                        SyntaxKind.SimpleMemberAccessExpression,
                        expr,
                        IdentifierName(ProtocolConstants.Unwrap)))
                    .WithArgumentList(ArgumentList());

            case NarrowedReadKind.Cast:
                {
                    // isinstance narrowing → parenthesized cast ((Dog)animal) so member access works.
                    // The cast target is the closed type the type test recorded — a reified
                    // `list[int]` narrows to `Sharpy.List<int>`, not a non-generic interface (#1619).
                    // Invariant: CastTarget is non-null whenever Kind == Cast — every TypeChecker
                    // construction site passes the narrowed type alongside the kind.
                    var castType = _typeMapper.MapSemanticType(lowering.CastTarget!);
                    // The narrowing proved the value inhabits the cast target on every path reaching
                    // this read — which also proves it is non-null. Assert that to C#'s nullable flow
                    // with `!` so unboxing casts over nullable receivers (e.g. `(long)obj` where obj
                    // is object?) compile warning-clean (CS8605).
                    return ParenthesizedExpression(Cast(
                        castType,
                        Postfix(SyntaxKind.SuppressNullableWarningExpression, expr)));
                }

            default:
                return expr;
        }
    }

    private ExpressionSyntax GenerateIntegerLiteral(IntegerLiteral literal)
    {
        var text = literal.Value.Replace("_", "", StringComparison.Ordinal);

        // The semantic phase typed this literal by suffix + magnitude (#1314, #1320);
        // read its decision and emit the matching C# literal form.
        var semanticType = _context.SemanticInfo?.GetExpressionType(literal);
        if (semanticType is BuiltinType bt)
        {
            try
            {
                var ulongVal = ParseIntegerText(text);
                if (bt.ClrType == typeof(int))
                    return LiteralExpression(SyntaxKind.NumericLiteralExpression, Literal((int)ulongVal));
                if (bt.ClrType == typeof(long))
                    return LiteralExpression(SyntaxKind.NumericLiteralExpression, Literal((long)ulongVal));
                if (bt.ClrType == typeof(uint))
                    return LiteralExpression(SyntaxKind.NumericLiteralExpression, Literal((uint)ulongVal));
                if (bt.ClrType == typeof(ulong))
                    return LiteralExpression(SyntaxKind.NumericLiteralExpression, Literal(ulongVal));
                return GenerateIntegerLiteralFallback(literal, text);
            }
            catch (OverflowException)
            {
                return GenerateIntegerLiteralFallback(literal, text);
            }
        }

        return GenerateIntegerLiteralFallback(literal, text);
    }

    private static ulong ParseIntegerText(string text)
    {
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            return ulong.Parse(text[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        if (text.StartsWith("0o", StringComparison.OrdinalIgnoreCase))
            return Convert.ToUInt64(text[2..], 8);
        if (text.StartsWith("0b", StringComparison.OrdinalIgnoreCase))
            return Convert.ToUInt64(text[2..], 2);
        return ulong.Parse(text, CultureInfo.InvariantCulture);
    }

    private ExpressionSyntax GenerateIntegerLiteralFallback(IntegerLiteral literal, string text)
    {
        long value;
        try
        {
            if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                value = long.Parse(text[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            else if (text.StartsWith("0o", StringComparison.OrdinalIgnoreCase))
                value = Convert.ToInt64(text[2..], 8);
            else if (text.StartsWith("0b", StringComparison.OrdinalIgnoreCase))
                value = Convert.ToInt64(text[2..], 2);
            else
                value = long.Parse(text, CultureInfo.InvariantCulture);
        }
        catch (OverflowException)
        {
            // A tripwire: the checker refuses an out-of-range literal first (SPY0210).
            _context.AddError(
                $"Integer literal '{literal.Value}' is too large for a 64-bit integer",
                DiagnosticCodes.CodeGen.EmitError, literal.LineStart, literal.ColumnStart);
            return LiteralExpression(SyntaxKind.NumericLiteralExpression, Literal(0));
        }

        if (literal.Suffix != null)
        {
            if (literal.Suffix.Equals("l", StringComparison.OrdinalIgnoreCase))
                return LiteralExpression(SyntaxKind.NumericLiteralExpression, Literal(value));
            if (literal.Suffix.Equals("ul", StringComparison.OrdinalIgnoreCase)
                || literal.Suffix.Equals("lu", StringComparison.OrdinalIgnoreCase))
                return LiteralExpression(SyntaxKind.NumericLiteralExpression, Literal((ulong)value));
            if (literal.Suffix.Equals("u", StringComparison.OrdinalIgnoreCase))
                return LiteralExpression(SyntaxKind.NumericLiteralExpression, Literal((uint)value));
        }

        if (value >= int.MinValue && value <= int.MaxValue)
            return LiteralExpression(SyntaxKind.NumericLiteralExpression, Literal((int)value));
        else
            return LiteralExpression(SyntaxKind.NumericLiteralExpression, Literal(value));
    }

    /// <summary>
    /// Parses the digits of a decimal literal. ONE parse for BOTH decimal arms of
    /// <see cref="GenerateFloatLiteral"/> — the hand-written <c>m</c> suffix and the unsuffixed
    /// literal the store seam re-typed to <c>decimal</c> (#1688) — so a form one arm accepts can
    /// never be a form the other rejects.
    ///
    /// <para><see cref="NumberStyles.Float"/> is the load-bearing part. Both arms called
    /// <c>decimal.Parse(value, CultureInfo.InvariantCulture)</c>, whose implied style is
    /// <see cref="NumberStyles.Number"/> — which does NOT include
    /// <see cref="NumberStyles.AllowExponent"/>. Every exponent form therefore threw
    /// <see cref="FormatException"/> out of code generation and surfaced as an SPY0909 internal
    /// error: <c>d: decimal = 1.5e2</c> crashed the compiler even though the checker admitted it.
    /// <c>double.Parse</c> never had the bug because its implied style is
    /// <c>Float | AllowThousands</c>, which is why only the decimal arms were affected.</para>
    ///
    /// <para>A failure here is a COMPILER BUG, not user error: the checker has already admitted the
    /// literal and refused the out-of-range ones (<c>1e40</c> is SPY0220 before code generation).
    /// So the failure is named and loud rather than an escaping parse exception.</para>
    /// </summary>
    private static decimal ParseDecimalLiteral(FloatLiteral literal)
    {
        if (decimal.TryParse(
                literal.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        throw new InvalidOperationException(
            $"The decimal literal '{literal.Value}' at line {literal.LineStart}, column "
            + $"{literal.ColumnStart} could not be parsed as a decimal. Semantic analysis admits a "
            + "literal into a decimal slot only after checking its range, so reaching code "
            + "generation with an unparsable one is a compiler bug — the literal's accepted forms "
            + "and this parse have diverged.");
    }

    private ExpressionSyntax GenerateFloatLiteral(FloatLiteral literal)
    {
        var value = double.Parse(literal.Value, CultureInfo.InvariantCulture);

        if (literal.Suffix != null)
        {
            var text = literal.Value + literal.Suffix;
            if (literal.Suffix.Equals("f", StringComparison.OrdinalIgnoreCase))
                return LiteralExpression(SyntaxKind.NumericLiteralExpression,
                    Literal(text, (float)value));
            if (literal.Suffix.Equals("d", StringComparison.OrdinalIgnoreCase))
                return LiteralExpression(SyntaxKind.NumericLiteralExpression,
                    Literal(text, value));
            if (literal.Suffix.Equals("m", StringComparison.OrdinalIgnoreCase))
                return LiteralExpression(SyntaxKind.NumericLiteralExpression,
                    Literal(text, ParseDecimalLiteral(literal)));
        }

        // An unsuffixed literal is float64 unless the semantic phase narrowed it — which it does for
        // `x: float32 = 0.1` (#1301). Emitting the double form there is CS0664, so the suffix has to
        // follow the recorded decision rather than the written text.
        switch (TypeSyntaxMapper.RealLiteralSuffix(_context.SemanticInfo?.GetExpressionType(literal)))
        {
            case "f":
                {
                    var float32Text = literal.Value.Contains('.', StringComparison.Ordinal)
                        || literal.Value.Contains('e', StringComparison.Ordinal)
                        || literal.Value.Contains('E', StringComparison.Ordinal)
                        ? literal.Value + "f"
                        : literal.Value + ".0f";
                    return LiteralExpression(SyntaxKind.NumericLiteralExpression,
                        Literal(float32Text, (float)value));
                }

            case "m":
                {
                    var decimalText = literal.Value.Contains('.', StringComparison.Ordinal)
                        || literal.Value.Contains('e', StringComparison.Ordinal)
                        || literal.Value.Contains('E', StringComparison.Ordinal)
                        ? literal.Value + "m"
                        : literal.Value + ".0m";
                    return LiteralExpression(SyntaxKind.NumericLiteralExpression,
                        Literal(decimalText, ParseDecimalLiteral(literal)));
                }
        }

        // Append 'd' suffix to force Roslyn to preserve double literal semantics.
        // Without it, Roslyn may normalize whole-number doubles (e.g., 5.0 -> 5).
        var literalText = literal.Value.Contains('.', StringComparison.Ordinal) || literal.Value.Contains('e', StringComparison.Ordinal)
            || literal.Value.Contains('E', StringComparison.Ordinal)
            ? literal.Value + "d"
            : literal.Value + ".0d";
        return LiteralExpression(SyntaxKind.NumericLiteralExpression,
            Literal(literalText, value));
    }

    private ExpressionSyntax GenerateStringLiteral(StringLiteral literal)
    {
        return LiteralExpression(SyntaxKind.StringLiteralExpression, Literal(literal.Value));
    }

    private ExpressionSyntax GenerateBytesLiteral(BytesLiteralExpression literal)
    {
        // Convert each character to a byte literal: b"hello" -> new Sharpy.Bytes(new byte[] { 104, 101, 108, 108, 111 })
        var byteValues = literal.Value.Select(c =>
            LiteralExpression(SyntaxKind.NumericLiteralExpression, Literal((byte)c)));

        var byteArrayInit = ArrayCreationExpression(
            ArrayType(PredefinedType(Token(SyntaxKind.ByteKeyword)))
                .WithRankSpecifiers(SingletonList(
                    ArrayRankSpecifier(SingletonSeparatedList<ExpressionSyntax>(
                        OmittedArraySizeExpression())))))
            .WithInitializer(
                InitializerExpression(
                    SyntaxKind.ArrayInitializerExpression,
                    SeparatedList<ExpressionSyntax>(byteValues)));

        return ObjectCreationExpression(ParseQualifiedTypeName(CSharpTypeNames.SharpyBytes))
            .WithArgumentList(ArgumentList(SingletonSeparatedList(Argument(byteArrayInit))));
    }

    /// <summary>
    /// Gets the semantic type of an expression from SemanticInfo, if available.
    /// </summary>
    private SemanticType? GetExpressionSemanticType(Sharpy.Compiler.Parser.Ast.Expression expr)
    {
        return _context.SemanticInfo?.GetExpressionType(expr);
    }

    /// <summary>
    /// Emits a const-folded value (E3 <c>opt_const_fold</c>, #640) as a C# literal. Integers are boxed
    /// as <c>long</c> and narrowed to <c>int</c> unless the folded type is <c>long</c> (mirroring the
    /// <c>**</c> fold in the power case); doubles and booleans emit directly.
    /// </summary>
    private static ExpressionSyntax EmitFoldedConstant(Lowering.IrConstant constant) => constant.Value switch
    {
        bool b => LiteralExpression(b ? SyntaxKind.TrueLiteralExpression : SyntaxKind.FalseLiteralExpression),
        double d => LiteralExpression(SyntaxKind.NumericLiteralExpression, DoubleLiteralToken(d)),
        ulong u => LiteralExpression(SyntaxKind.NumericLiteralExpression, Literal(u)),
        long l when constant.Type == SemanticType.Long =>
            LiteralExpression(SyntaxKind.NumericLiteralExpression, Literal(l)),

        // The int-literal arm. It prints a C# `int`, so it is correct only for a recorded type an
        // int literal represents exactly: int32 and the narrower widths a constant int converts to
        // implicitly (ECMA-334 §10.2.11), plus uint32 for a non-negative in-range value. Two folds
        // must NEVER arrive here and did silently before this guard (#1700):
        //   * a uint64-typed value boxed as `long` — the folder boxes ULong results as `ulong`
        //     (LoweringPass.cs:242), so a `long` box under a ULong type means the fold lost the
        //     type and `(int)l` would truncate it;
        //   * any value outside int range under a non-int64 type — `(int)l` wraps unchecked and
        //     the emitted program silently computes a different number.
        // Both are mis-typed folds, which is a compiler bug, so they are loud here rather than
        // wrong at runtime. A null recorded type keeps the old behavior (error recovery).
        long l when constant.Type != SemanticType.ULong && l is >= int.MinValue and <= int.MaxValue =>
            LiteralExpression(SyntaxKind.NumericLiteralExpression, Literal((int)l)),
        long l => throw new System.InvalidOperationException(
            $"A folded constant of type '{constant.Type?.GetDisplayName() ?? "<null>"}' and value "
            + $"{l} reached EmitFoldedConstant's int-literal arm, which prints a C# 'int'. A "
            + "uint64-typed fold must be boxed as 'ulong' by the folder, and no other non-int64 "
            + "type may carry a value outside int range. This is a compiler bug in the constant "
            + "folder, not a case for truncating the value."),

        _ => throw new System.InvalidOperationException(
            $"Unexpected folded constant value kind: {constant.Value?.GetType().Name ?? "null"}"),
    };

    /// <summary>
    /// Builds a numeric-literal token for a folded <c>double</c> whose text is unambiguously a
    /// floating-point literal — appending <c>.0</c> when the round-trip text has no <c>.</c>/exponent —
    /// so a whole-valued fold like <c>3.0</c> emits as <c>3.0</c>, not the <c>int</c>-typed <c>3</c>
    /// (which could bind a different overload). The token value stays the exact <see cref="double"/>.
    /// </summary>
    private static Microsoft.CodeAnalysis.SyntaxToken DoubleLiteralToken(double d)
    {
        var text = d.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        if (text.IndexOfAny(new[] { '.', 'e', 'E' }) < 0)
            text += ".0";
        return Literal(text, d);
    }

    /// <summary>
    /// Generates the desugaring for the postfix <c>?</c> early-return operator.
    ///
    /// <para><b>For <c>Result&lt;T, E&gt;</c>:</b></para>
    /// <code>
    /// var __qm_N = expr;
    /// if (__qm_N.IsErr) return Result&lt;RetOk, RetErr&gt;.Err(__qm_N.UnwrapErr());
    /// // expression value → __qm_N.Unwrap()
    /// </code>
    ///
    /// <para><b>For <c>Optional&lt;T&gt;</c>:</b></para>
    /// <code>
    /// var __qm_N = expr;
    /// if (__qm_N.IsNone) return Optional&lt;RetT&gt;.None;
    /// // expression value → __qm_N.Unwrap()
    /// </code>
    ///
    /// The temp declaration and if-check are hoisted via <see cref="HoistEvaluation"/>
    /// so they appear before the containing statement (same mechanism as walrus operator).
    /// </summary>
    private ExpressionSyntax GenerateQuestionMarkExpression(QuestionMarkExpression qm)
    {
        // Generate the operand expression (may itself contain nested ? operators,
        // which will hoist their own statements first — depth-first recursion)
        var operandExpr = GenerateExpression(qm.Operand);

        // Get the operand's semantic type
        var operandType = GetExpressionSemanticType(qm.Operand);

        // Generate unique temp variable name
        var tempName = $"__qm_{_tempVarCounter++}";

        // Hoist: var __qm_N = operandExpr;
        HoistEvaluation(
            LocalDeclarationStatement(
                VariableDeclaration(IdentifierName("var"))
                    .WithVariables(SingletonSeparatedList(
                        VariableDeclarator(Identifier(tempName))
                            .WithInitializer(EqualsValueClause(operandExpr))))));

        if (operandType is ResultType resultType)
        {
            // Get the enclosing function's return type (must be ResultType — validated by semantic analysis)
            var returnResultType = _currentReturnType as ResultType;

            var retOkTypeSyntax = _typeMapper.MapSemanticType(returnResultType!.OkType);
            var retErrTypeSyntax = _typeMapper.MapSemanticType(returnResultType.ErrorType);

            // Result<RetOk, RetErr>
            var resultGenericName = GenericName("Result")
                .WithTypeArgumentList(TypeArgumentList(
                    SeparatedList<TypeSyntax>(new[] { retOkTypeSyntax, retErrTypeSyntax })));

            // __qm_N.UnwrapErr()
            var unwrapErrCall = InvocationExpression(
                MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    IdentifierName(tempName),
                    IdentifierName("UnwrapErr")));

            // Result<RetOk, RetErr>.Err(__qm_N.UnwrapErr())
            var errFactory = InvocationExpression(
                MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    resultGenericName,
                    IdentifierName("Err")))
                .WithArgumentList(ArgumentList(SingletonSeparatedList(Argument(unwrapErrCall))));

            // Hoist: if (__qm_N.IsErr) return Result<RetOk, RetErr>.Err(__qm_N.UnwrapErr());
            HoistEvaluation(
                IfStatement(
                    MemberAccessExpression(
                        SyntaxKind.SimpleMemberAccessExpression,
                        IdentifierName(tempName),
                        IdentifierName("IsErr")),
                    ReturnStatement(errFactory)));
        }
        else if (operandType is OptionalType)
        {
            // Get the enclosing function's return type (must be OptionalType — validated by semantic analysis)
            var returnOptionalType = _currentReturnType as OptionalType;

            var retUnderlyingTypeSyntax = _typeMapper.MapSemanticType(returnOptionalType!.UnderlyingType);

            // Optional<RetT>
            var optionalGenericName = GenericName("Optional")
                .WithTypeArgumentList(TypeArgumentList(
                    SingletonSeparatedList<TypeSyntax>(retUnderlyingTypeSyntax)));

            // Optional<RetT>.None
            var noneAccess = MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression,
                optionalGenericName,
                IdentifierName("None"));

            // Hoist: if (__qm_N.IsNone) return Optional<RetT>.None;
            HoistEvaluation(
                IfStatement(
                    MemberAccessExpression(
                        SyntaxKind.SimpleMemberAccessExpression,
                        IdentifierName(tempName),
                        IdentifierName("IsNone")),
                    ReturnStatement(noneAccess)));
        }

        // Expression value: __qm_N.Unwrap()
        return InvocationExpression(
            MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression,
                IdentifierName(tempName),
                IdentifierName("Unwrap")));
    }

    /// <summary>
    /// Returns true if the type represents <c>object</c> (System.Object).
    /// Uses name-based comparison because SemanticType.Object is a UserDefinedType
    /// and may not be reference-equal to discovery-loaded instances.
    /// </summary>
    private static bool IsObjectType(SemanticType? type) =>
        type != null && type.IsObjectLike;

    /// <summary>
    /// Extracts the element type from an iterable semantic type.
    /// E.g., GenericType("list", [int]) → int; GenericType("IEnumerable", [string]) → string.
    /// Returns null if the element type cannot be determined.
    /// </summary>
    private static SemanticType? ExtractElementType(SemanticType? type)
    {
        if (type is GenericType gt && gt.TypeArguments.Count >= 1
            && gt.TypeArguments[0] is not UnknownType)
        {
            return gt.TypeArguments[0];
        }
        return null;
    }

    /// <summary>
    /// Tries to infer the element type for a collection constructor call like <c>list(d.keys())</c>
    /// by examining the argument's AST structure. When the semantic type of the argument is
    /// unknown (e.g., property access on discovery-loaded types), this extracts the element type
    /// from the receiver's generic type arguments (#555).
    /// </summary>
    private SemanticType? TryInferElementTypeFromArg(Parser.Ast.Expression arg)
    {
        // First try the direct semantic type (skip if it resolved to object — too generic)
        var directType = ExtractElementType(GetExpressionSemanticType(arg));
        if (directType != null && !IsObjectType(directType))
            return directType;

        // For list(inner) / set(inner) wrapping, recurse on the inner argument
        if (arg is FunctionCall { Function: Identifier wrapperId } wrapperCall
            && wrapperCall.Arguments.Length == 1
            && wrapperId.Name is BuiltinNames.List or BuiltinNames.Set)
        {
            return TryInferElementTypeFromArg(wrapperCall.Arguments[0]);
        }

        // For d.keys() / d.values() on a dict-like type, extract from the receiver's generic args
        if (arg is FunctionCall { Function: MemberAccess ma })
        {
            var receiverType = GetExpressionSemanticType(ma.Object);
            if (receiverType is GenericType receiverGeneric && receiverGeneric.TypeArguments.Count >= 2)
            {
                return ma.Member switch
                {
                    "keys" => receiverGeneric.TypeArguments[0] is not UnknownType
                        ? receiverGeneric.TypeArguments[0] : null,
                    "values" => receiverGeneric.TypeArguments[1] is not UnknownType
                        ? receiverGeneric.TypeArguments[1] : null,
                    _ => null
                };
            }
        }

        return null;
    }

    /// <summary>
    /// Wraps an expression used in a truthiness context with the conversion the semantic checker
    /// recorded (#1558). Reads the <see cref="TruthinessLowering"/> tag — never re-derives from type.
    /// </summary>
    private ExpressionSyntax WrapTruthinessIfNeeded(ExpressionSyntax expr, Parser.Ast.Expression astExpr)
    {
        var lowering = _context.SemanticInfo?.GetTruthinessLowering(astExpr);
        if (lowering == null)
            return expr;

        return lowering.Value switch
        {
            TruthinessLowering.NativeBool => expr,
            TruthinessLowering.IntNotZero => BinaryExpression(SyntaxKind.NotEqualsExpression,
                Operand(expr, SyntaxKind.NotEqualsExpression, OperandSlot.Left),
                LiteralExpression(SyntaxKind.NumericLiteralExpression, Literal(0))),
            TruthinessLowering.FloatNotZero => BinaryExpression(SyntaxKind.NotEqualsExpression,
                Operand(expr, SyntaxKind.NotEqualsExpression, OperandSlot.Left),
                LiteralExpression(SyntaxKind.NumericLiteralExpression, Literal(0.0))),
            TruthinessLowering.LongNotZero => BinaryExpression(SyntaxKind.NotEqualsExpression,
                Operand(expr, SyntaxKind.NotEqualsExpression, OperandSlot.Left),
                LiteralExpression(SyntaxKind.NumericLiteralExpression, Literal(0L))),
            TruthinessLowering.StringNotEmpty => BinaryExpression(SyntaxKind.GreaterThanExpression,
                MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                    Operand(expr, SyntaxKind.SimpleMemberAccessExpression, OperandSlot.Receiver),
                    IdentifierName("Length")),
                LiteralExpression(SyntaxKind.NumericLiteralExpression, Literal(0))),
            TruthinessLowering.BytesNotEmpty or TruthinessLowering.CollectionNotEmpty
                or TruthinessLowering.SizedNotEmpty =>
                BinaryExpression(SyntaxKind.GreaterThanExpression,
                    MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                        ParenthesizedExpression(CastExpression(
                            MakeGlobalQualifiedName("Sharpy", "ISized"),
                            Operand(expr, SyntaxKind.CastExpression, OperandSlot.CastOperand))),
                        IdentifierName("Count")),
                    LiteralExpression(SyntaxKind.NumericLiteralExpression, Literal(0))),
            TruthinessLowering.OptionalIsSome => MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression,
                Operand(expr, SyntaxKind.SimpleMemberAccessExpression, OperandSlot.Receiver),
                IdentifierName("IsSome")),
            // The null PATTERN, never `!= null` (#2224): `if x:` on a `T | None` must not run the
            // operator != synthesized from T's `__eq__` (it threw on None, and a permissive `__eq__`
            // made a live value falsy).
            TruthinessLowering.NullableNotNull => IsPattern(expr,
                UnaryPattern(Token(SyntaxKind.NotKeyword),
                    ConstantPattern(LiteralExpression(SyntaxKind.NullLiteralExpression)))),
            TruthinessLowering.BoolConvertible => MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression,
                Operand(expr, SyntaxKind.SimpleMemberAccessExpression, OperandSlot.Receiver),
                IdentifierName("IsTrue")),
            TruthinessLowering.AlwaysFalse => LiteralExpression(SyntaxKind.FalseLiteralExpression),
            // Already distributed by GenerateConditionalExpression, which reads the same fact at
            // generation time — re-emitting here would generate the whole ternary a second time.
            TruthinessLowering.Distributed => expr,
            _ => expr
        };
    }

    /// <summary>
    /// Emits a conditional expression whose truthiness distributes per branch (R-K, #1743).
    /// Each branch has its own <see cref="TruthinessLowering"/> fact recorded by the checker;
    /// the emitter wraps each branch individually instead of wrapping the whole ternary.
    /// </summary>
    private ExpressionSyntax WrapDistributedTruthiness(ConditionalExpression condExpr)
    {
        var test = WrapTruthinessIfNeeded(GenerateExpression(condExpr.Test), condExpr.Test);
        return Conditional(test, WrapDistributedBranch(condExpr.ThenValue),
            WrapDistributedBranch(condExpr.ElseValue));
    }

    /// <summary>
    /// One branch of a distributed truthiness test. A branch that DISTRIBUTES in turn (a nested
    /// conditional in the same truthiness position) is emitted from its own branches, so it must
    /// not be generated here first: the generated form would be discarded and the node generated
    /// TWICE in one statement, which <c>GenerateExpressionReentryTests</c> counts as a re-entry
    /// (#1334 — it counts generations, not emitted occurrences, because a generator with a side
    /// effect makes the two indistinguishable).
    /// </summary>
    private ExpressionSyntax WrapDistributedBranch(Parser.Ast.Expression branch)
        => WrapTruthinessIfNeeded(
            ApplyConditionalBranchNarrowing(branch, GenerateExpression(branch)), branch);

    /// <summary>
    /// Checks if a function call is a tagged union constructor (Some, Ok, Err)
    /// by checking the expression's semantic type from SemanticInfo.
    /// </summary>
    private bool IsTaggedUnionConstructorCall(FunctionCall call)
    {
        if (call.Function is not Identifier id)
            return false;

        if (id.Name is not ("Some" or "Ok" or "Err"))
            return false;

        var exprType = GetExpressionSemanticType(call);
        return exprType is OptionalType or ResultType;
    }

    private ExpressionSyntax GenerateAwaitExpression(Parser.Ast.AwaitExpression awaitExpr)
    {
        var operand = GenerateExpression(awaitExpr.Operand);
        return Await(operand);
    }
}
