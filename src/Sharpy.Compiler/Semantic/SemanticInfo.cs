extern alias SharpyRT;

using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Services;
using Sharpy.Compiler.Shared;
using FormatOperandKind = SharpyRT::Sharpy.FormatOperandKind;

namespace Sharpy.Compiler.Semantic;

/// <summary>
/// Maps AST nodes to their semantic information.
/// Provides a way to annotate the AST without modifying it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Threading:</b> All mutable annotation fields use <see cref="ConcurrentDictionary{TKey,TValue}"/>
/// for thread safety, with <c>_symbolReferences</c> using a <see cref="ConcurrentBag{T}"/>
/// per symbol so concurrent writers can record references without locking. The
/// <c>_symbolTable</c> backing field and <c>CurrentFilePath</c> are intended to be set
/// once per instance during initialization and read concurrently afterward.
/// </para>
/// </remarks>
[NotThreadSafe(Reason = "All annotation dictionaries are concurrent, but _symbolTable/CurrentFilePath are set-once initialization fields. Treat the instance as read-mostly after type checking completes.")]
public class SemanticInfo : ISemanticQuery
{
    // Use ReferenceEqualityComparer because AST nodes are records with value-based equality,
    // but we need to distinguish between different instances (e.g., two super().__init__() calls
    // in different files should be cached separately even if they have the same structure)

    // Map expressions to their resolved types
    private readonly ConcurrentDictionary<Expression, SemanticType> _expressionTypes =
        new(ReferenceEqualityComparer.Instance);

    // Map identifiers to their symbols
    private readonly ConcurrentDictionary<Identifier, Symbol> _identifierSymbols =
        new(ReferenceEqualityComparer.Instance);

    // Map variable declarations to the symbol they bind, recorded where the checker binds it.
    // Distinct from _identifierSymbols, which is populated at *references*: a declaration nobody
    // reads has no identifier to key on, and before this table the only way to resolve one was a
    // name-and-position scan that could not see a function-local binding at all (#1222).
    private readonly ConcurrentDictionary<VariableDeclaration, Symbol> _declarationSymbols =
        new(ReferenceEqualityComparer.Instance);

    // Bare declarations (`x: int`, no initializer) that the definite-assignment analysis proved are
    // assigned on ALL paths before any read. The emitter adds `= default` so the C# compiler's own
    // DA is satisfied even when Sharpy's DA is strictly stronger (e.g. for-else, while-else) (#1656).
    private readonly ConcurrentDictionary<VariableDeclaration, byte> _definitelyAssignedBareLocals =
        new(ReferenceEqualityComparer.Instance);

    // Reads of a bare local that are assigned when suppression edges are ignored but not when they
    // are honoured (#1839, R-AI): the emitter lowers each to Builtins.CheckedLocal so an unset read
    // raises UnboundLocalError at runtime, instead of the read being refused (SPY0600).
    private readonly ConcurrentDictionary<Identifier, RuntimeCheckedRead> _runtimeCheckedReads =
        new(ReferenceEqualityComparer.Instance);

    // Bare-local symbols a suppression edge can leave unset (#1839): LocalNameAllocator reads this to
    // set CodeGenInfo.HasRuntimeAssignedFlag, so the emitter declares the assigned-flag and wraps
    // every store. Populated by DefiniteAssignmentValidator from the flagged declarations.
    private readonly ConcurrentDictionary<VariableSymbol, byte> _runtimeAssignedFlagLocals =
        new(ReferenceEqualityComparer.Instance);

    // Map function calls to resolved function symbols
    private readonly ConcurrentDictionary<FunctionCall, FunctionSymbol> _callTargets =
        new(ReferenceEqualityComparer.Instance);

    // Map type annotations to resolved semantic types
    private readonly ConcurrentDictionary<TypeAnnotation, SemanticType> _typeAnnotations =
        new(ReferenceEqualityComparer.Instance);

    // Map expressions to their narrowed types (for type narrowing after is not None / isinstance checks)
    // This captures the narrowed type at each specific usage of an identifier within a narrowing context
    private readonly ConcurrentDictionary<Expression, SemanticType> _narrowedExpressionTypes =
        new(ReferenceEqualityComparer.Instance);

    // Map narrowed read expressions (Identifier / MemberAccess / IndexAccess) to the exact accessor
    // codegen must apply at that read site (.Unwrap() / .Value / ! / cast). Recorded by the TypeChecker
    // per read node so the emitter is a dumb applier and never re-derives narrowing flow (#1081,
    // Critical Rule 2 pattern (b)). Match-arm reads never appear here — they narrow via redefined
    // symbols, so no accessor is needed.
    private readonly ConcurrentDictionary<Expression, NarrowedReadLowering> _narrowedReadLowerings =
        new(ReferenceEqualityComparer.Instance);

    // Map a PROTOCOL-ROUTE RECEIVER whose declared type is a loose `T | None` over a C# VALUE type to
    // the unwrap codegen must apply before the route's own lowering runs (#1792, Critical Rule 2
    // pattern (b)). The spec makes `T | None` dispatch like `T` at every protocol route, and for a
    // reference payload that is free - C# member access on a `string?`/`List<T>?` compiles. For a
    // STRUCT payload the emitted receiver is `Nullable<T>`, which has neither the indexer, the ItemN
    // fields, `Contains`, nor a `GetEnumerator`; handing it to the route's lowering is the
    // CS0021/CS1061/CS1503/CS1579/CS1929 family behind SPY0908. The unwrap is decided by the ONE
    // helper that computes the receiver view (TypeChecker.ProtocolReceiver) and applied at the ONE
    // expression choke point (RoslynEmitter.GenerateExpression), so a route cannot be added that
    // forgets it. Absent for every reference payload and every bare receiver, which is all of them
    // but these, so the default path is byte-identical.
    private readonly ConcurrentDictionary<Expression, ReceiverUnwrapLowering> _receiverUnwraps =
        new(ReferenceEqualityComparer.Instance);

    // Map a narrowed read (Identifier / MemberAccess / IndexAccess) that a store PASSED THROUGH as
    // its own declared wrapper (StoreVerdict.AcceptedNarrowedPassThrough, R-T) to that wrapper
    // type. Recording it removes the read's accessor and narrowed type — the emitter prints the
    // raw read — and lets the store site's second classification reach the same verdict.
    private readonly ConcurrentDictionary<Expression, SemanticType> _narrowedReadPassThroughs =
        new(ReferenceEqualityComparer.Instance);

    // Map expressions whose SEMANTIC type is a Sharpy collection but whose EMITTED type is the CLR
    // sequence the bridge mapped it from, to the Sharpy collection they must be materialized into
    // (#1251, Critical Rule 2 pattern (b)). A BCL extension call typed `list[str]` emits as
    // `IEnumerable<string>`; without the materialization the two disagree, and the disagreement is
    // not merely an ICE — `print(xs)` prints a LINQ iterator's type name and `xs.append(v)` binds
    // LINQ's pure Enumerable.Append and silently discards the result. The value recorded is the
    // target collection type; the emitter wraps the generated expression in its constructor and
    // decides nothing itself.
    private readonly ConcurrentDictionary<Expression, SemanticType> _sequenceMaterializations =
        new(ReferenceEqualityComparer.Instance);

    // Map expressions whose EMITTED C# type is char-based to the conversion that turns them into the
    // Sharpy `str` their semantic type says they are (#1291, Critical Rule 2 pattern (b)). Sharpy has
    // no char, so a reflected `char` is a one-character `str` at the surface; recording the conversion
    // on the PRODUCING expression means the value is a string from that point on, and every position
    // downstream — indexing, slicing, iteration, `list()`, an annotation, an argument — is ordinary
    // str handling with nothing further to know. Absent for every expression that never touched a CLR
    // char, which is all of them but these, so the default path is byte-identical.
    private readonly ConcurrentDictionary<Expression, CharMaterializationKind> _charMaterializations =
        new(ReferenceEqualityComparer.Instance);

    // Map a TYPE OPERAND node to the type it tests (a type fact, R-MX). Keyed on the operand node so
    // code generation and both narrowing resolvers read ONE decided type and none of them re-derives
    // what the operand's syntax denotes (#1207, #1213, Critical Rule 2 pattern (b)).
    //
    // The key is `Node`, not `Expression`, because a type operand is written two ways: as an
    // expression (`isinstance(x, T)`'s second argument, the same node an IsType narrowing fact
    // retains) and as a TypeAnnotation (`x is T`, `x as? T`, `case T():`, `except T:`). Both derive
    // from Node, so one channel serves all four sites (#1235) — see TypeAnnotation's remarks.
    //
    // Absent ⇒ the operand is not a classified type test: either the callee is a shadowed
    // `isinstance`, or the shape is one the classifier left to the ordinary runtime-call path.
    //
    // The type half only (R-MX; P82 tranche 3, #2443): the emitter maps TestType to syntax through
    // its one helper, TypeTestTypeSyntax. An `except (A, B) as e` alternation's Alternatives are a
    // lowering input: the lowering pass reads them (GetExceptAlternativesForIr) into
    // IrPlannedTry's IrAlternationCatch, and the emitter reads the IR, never this list.
    private readonly ConcurrentDictionary<Node, TypeTestType> _typeTestTypes =
        new(ReferenceEqualityComparer.Instance);

    // #1816: the loop a break/continue binds to. Keyed on the transfer node; recorded by
    // LoopTransferBindingValidator. The emitter reads TargetLoop to clear the correct loop-else flag,
    // and CrossesMatch to know a match sits between the transfer and its loop. Absent ⇒ the transfer
    // has no enclosing loop (ControlFlowValidator refuses it) or was never a break/continue.
    private readonly ConcurrentDictionary<Node, LoopTransferTarget> _loopTransferTargets =
        new(ReferenceEqualityComparer.Instance);

    // #1816: match statements a break crosses to reach its loop. A hosted match lowers to the
    // is-chain (not a C# switch) so a plain break escapes to the loop. Keyed on the MatchStatement;
    // present-and-true iff a break inside one of its arms targets a loop outside the match.
    private readonly ConcurrentDictionary<MatchStatement, bool> _matchHostsLoopTransfer =
        new(ReferenceEqualityComparer.Instance);

    // P13 D5: whether a match STATEMENT needs a synthesized unreachable `default: throw` for C#'s
    // definite-return analysis — it is semantically exhaustive (finite cases covered) but has no
    // wildcard/total arm. Computed once in the checker (was derived at emit time via
    // ExhaustivenessHelper, which Rule 2 forbids); the emitter reads this fact.
    private readonly ConcurrentDictionary<MatchStatement, bool> _matchNeedsUnreachableDefault =
        new(ReferenceEqualityComparer.Instance);

    // P13 D5: per match-EXPRESSION arm lowering fact, keyed on the arm's Pattern (a Node with a
    // position — MatchArm/MatchCase are records with value equality and no position, so two
    // structurally identical arms would collide as one key). OmitUnreachableDiscard marks a trailing
    // catch-all the emitted switch-expression lowering proves unreachable (CS8510).
    private readonly ConcurrentDictionary<Pattern, MatchArmLowering> _matchArmLowerings =
        new(ReferenceEqualityComparer.Instance);

    // Map generic function calls to their inferred type arguments
    // Used by codegen to emit explicit type arguments in generated C#
    private readonly ConcurrentDictionary<FunctionCall, List<SemanticType>> _inferredTypeArguments =
        new(ReferenceEqualityComparer.Instance);

    // Map member access expressions to their resolved symbols (type owner + member).
    // Used to communicate TypeChecker's resolution to codegen so it doesn't re-resolve.
    // Covers: ClassName.FIELD (static/const), ClassName.method (static), self.static_field.
    // ChainSpelled (plan-775c50): a static bound through a receiver naming a type nested under a
    // generic (`G[int].N.s`); its owner has no closed carrier of its own (#1941), so the emitter
    // spells the receiver as its own chain generates it (`G<int>.N`), never the owner's open name
    // (`G.N`, CS0305). A bare `N.s` inside `G[T]` is spelled `G.N` and is still CS0305 (#1941).
    private readonly ConcurrentDictionary<MemberAccess, (TypeSymbol Owner, Symbol Member, bool ChainSpelled)> _memberAccessResolutions =
        new(ReferenceEqualityComparer.Instance);

    // #2242 (P53 D6): which export a MODULE-qualified member access bound — `lib.build`,
    // `l.build` (an aliased import), `pkg.lib.build`, `lib.Widget`, a CLR sub-namespace or type
    // reached through a .NET module. The module (not a type) is the owner, which is why this is
    // its own table rather than a widening of _memberAccessResolutions. Recorded only where the
    // checker ACCEPTED the spelling, so it exists exactly when the binding does. Read by the LSP's
    // navigation handlers; emits nothing.
    private readonly ConcurrentDictionary<MemberAccess, (ModuleSymbol Module, Symbol Member)> _moduleMemberResolutions =
        new(ReferenceEqualityComparer.Instance);

    // #1519: default-interface dispatch — when a call dispatches to a default method on an
    // interface the class doesn't override, the emitter must cast through that interface.
    // Keyed on the FunctionCall node; value is the interface name (C# spelling, post-mangling).
    private readonly ConcurrentDictionary<FunctionCall, string> _defaultInterfaceDispatches =
        new(ReferenceEqualityComparer.Instance);

    // #1519: CLR-property-call lowering — when a zero-arg call's member resolves to a CLR
    // property with no same-named method, the emitter emits property access without parens (#555).
    private readonly ConcurrentDictionary<FunctionCall, bool> _clrPropertyCallLowerings =
        new(ReferenceEqualityComparer.Instance);

    // #1672: callable-object dispatch — when an obj(args) call resolves through __call__,
    // the emitter emits obj.Invoke(args) from this recorded lowering.
    private readonly ConcurrentDictionary<FunctionCall, CallableObjectDispatch> _callableObjectDispatches =
        new(ReferenceEqualityComparer.Instance);

    // #1520: functools.partial spec — the target symbol and fixed-arg metadata resolved during
    // type checking, so the emitter reads the spec instead of re-deriving the target (#1520).
    private readonly ConcurrentDictionary<FunctionCall, FunctoolsPartialSpec> _functoolsPartialSpecs =
        new(ReferenceEqualityComparer.Instance);

    // Track functions that contain yield statements (generators)
    //
    // TRANSPORT (E2 #1056): the CODEGEN routing consumers now read this fact from the lowering IR
    // (IrCompilation.IsGenerator); the emitter never reads this dict. Full plan-letter deletion
    // (Option B) would repoint the two pre-lowering validators (ControlFlowValidator,
    // GeneratorValidator) to the symbol-keyed FunctionSymbol.IsGenerator, but resolving
    // FunctionDef→FunctionSymbol for those raw class/struct/module-body FunctionDefs (incl. nested and
    // decorated defs) has no clean validator-side channel — the team lead's pre-authorized Option-A
    // fallback. So the dict is retained as the validators' + lowering pass's input; physical deletion
    // + its MergeFrom line are deferred to the guardrail-retirement step (lowering-ir.md §6.4).
    private readonly ConcurrentDictionary<FunctionDef, byte> _generatorFunctions = new(ReferenceEqualityComparer.Instance);

    // Track member access expressions that resolve to events (for codegen to emit +=/-= correctly)
    private readonly ConcurrentDictionary<Expression, byte> _eventAccessNodes = new(ReferenceEqualityComparer.Instance);

    // #1786 (R-Y): an identifier that BOUND a module-level variable after the scope walk crossed a
    // class/struct body declaring a member of the SAME name. The checker's answer is the module
    // variable (Python's answer too), but the emitter writes bare names and C# binds a bare name
    // inside a method to the field first, so an unqualified emission silently reads the field —
    // `v = 99` at module level with `class C: v = 1` printed 1 where Python prints 99, and the
    // typed twin was CS0029 behind SPY0908. Which name shadows which is a resolution fact the
    // emitter must not re-derive (Rule 2), so it is recorded here and codegen qualifies the access.
    private readonly ConcurrentDictionary<Expression, byte> _moduleAccessCrossingClassMembers =
        new(ReferenceEqualityComparer.Instance);

    // P21h D8 (R-JJ, #2384): a bare class-body read the checker ADMITTED in a position that is not a
    // method body — a field or property initializer, a const initializer, a parameter default — names
    // a sibling member C# resolves there by its simple name. The read has no local behind it, and a
    // property or method sibling has no VariableSymbol to carry a CodeGenInfo, so the member's C#
    // name is recorded here and the emitter writes it bare (Rule 2 pattern (b)).
    private readonly ConcurrentDictionary<Identifier, ClassBodySiblingRead> _classBodySiblingReads =
        new(ReferenceEqualityComparer.Instance);

    // Track expressions that denote a type rather than a value (e.g., a module-qualified
    // reference to an exported TypeSymbol). Used to accept such expressions for parameters
    // backed by CLR System.Type (e.g., assert_raises(zoneinfo.ZoneInfoNotFoundError)).
    private readonly ConcurrentDictionary<Expression, byte> _typeReferenceNodes = new(ReferenceEqualityComparer.Instance);

    // #1731: PEP 675 literal-derived string fact — bottom-up marker for expressions that are
    // compile-time literal strings (string literals, parenthesized literals, `str + str` where
    // both operands are literal-derived). The StoreConversion seam reads this to accept a `str`
    // into a `LiteralString` slot at every store position.
    private readonly ConcurrentDictionary<Expression, byte> _literalDerivedStrings = new(ReferenceEqualityComparer.Instance);

    // #2035: `type(x).__name__` — a `__name__` read on a class object (a CLR System.Type) — is
    // python's `__name__`, `Sharpy.PyFormat.PyDunderName(t)`, never the CLR `Type.Name` (`Int32`,
    // `List`1`). Recorded by the checker on the member access; the emitter lowers the node to
    // that call. System.Type is a CLR type Core cannot give a python member, so the rule is keyed
    // on its CLR identity (rung 3).
    private readonly ConcurrentDictionary<Expression, byte> _pyDunderNameReads = new(ReferenceEqualityComparer.Instance);

    // plan-14853b Decision 1 / #1698: a branch of a ConditionalExpression admitted into a narrow
    // integer slot by the §10.2.11 constant arm. C# gives `c ? 7 : 8` the natural type int, so
    // `sbyte b = c ? 7 : 8` is CS0266; the seam records the slot type per admitted branch and the
    // emitter wraps that branch in a cast. Node-keyed on the BRANCH expression (float32/decimal
    // branches need no entry — their literals are re-typed and print their own suffix).
    private readonly ConcurrentDictionary<Expression, SemanticType> _conditionalBranchNarrowing = new(ReferenceEqualityComparer.Instance);

    // #2344 (R-IC): an int64-typed integer constant converted by value to a type C# does not convert a
    // `long` constant to (anything but ulong, §10.2.11) — `x: uint32 = 4294967295`, `u32 + 4294967295`.
    // The emitter prints the int64 literal with its `L` suffix, so it casts the constant to the
    // recorded type. Node-keyed on the CONSTANT expression; recorded by the store seam and by the
    // operand rule (EffectiveOperandTypes).
    private readonly ConcurrentDictionary<Expression, SemanticType> _integerConstantCasts = new(ReferenceEqualityComparer.Instance);

    // #1721: an argument bound to a `T | None` slot of an OVERLOADED callee, and the slot. Sharpy's
    // strict Optional refuses a bare `T` at a `T?` slot, so `{int?, int | None}` selects the
    // nullable overload by construction; Roslyn admits `T → Optional<T>` implicitly (Sharpy.Core's
    // conversion operator) and would report CS0121 for the same call. The emitter casts the
    // argument to the recorded slot so the C# binder sees the selection the checker made. Recorded
    // at the one seam every overload route binds through (BindArgumentsToSelectedOverload);
    // node-keyed on the ARGUMENT expression. The None operand of a CLR-reference `== None` /
    // `!= None` is the same fact (#2238, cure A): an argument of op_Equality cast to its `T | None`
    // formal, `x == (T?)null`, so C# binds the same-type overload instead of reporting CS9342.
    private readonly ConcurrentDictionary<Expression, SemanticType> _argumentSlotCasts = new(ReferenceEqualityComparer.Instance);

    // P93 D2 (#2645): the type a membership NEEDLE is bound as — the first slot the store seam
    // admits it into, or its own `T | None` — node-keyed on the needle of an `in` / `not in`, binary
    // or chain link. Recorded only by TypeChecker.ClassifyMembership; absent for a container with no
    // slot (#2249) and a needle only the CLR call seam takes. Read by the emitter's needle-first bind.
    private readonly ConcurrentDictionary<Expression, SemanticType> _membershipNeedleBindings = new(ReferenceEqualityComparer.Instance);

    // plan-775c50 D6 (P77 T6): inside an `async def` body, a use of a Guarded module or `@static` value
    // that is neither a plain read nor a plain store — a ref / in / out operand, or the receiver root of
    // a member or element path that is stored to, passed by modifier, or a method call's receiver. The
    // value's accessor returns by reference (D4) and a reference cannot live across an `await`
    // (CS8178), so the emitter hoists the value's ensure (or, for an `out` operand, its arm pick) before
    // the enclosing statement and names the backing field at the use. Node-keyed on the use node (the
    // Identifier or MemberAccess that names the value); recorded by AsyncGuardedUseAnalyzer.
    private readonly ConcurrentDictionary<Expression, AsyncGuardedUse> _asyncGuardedUses = new(ReferenceEqualityComparer.Instance);

    // plan-775c50 D5 (P77 T5): per import statement (`import` and `from … import`), the Sharpy modules it
    // makes Python run, in Python's order, each with its layout and HasSweep — what an importer requires
    // at the import's position. Which modules run depends on the statement's spelling (`import a.b.c`
    // and `import a.b` both bind `a`), so the fact is per statement, never on the bound ModuleSymbol.
    private readonly ConcurrentDictionary<Statement, IReadOnlyList<ModuleLayout>> _importRequirements =
        new(ReferenceEqualityComparer.Instance);

    // #1747: a null-conditional access (`obj?.member`, `obj?.method()`) whose member/result type
    // is a bare T that the checker WRAPPED into Optional<T> (the "flatten" rule leaves an already
    // Optional member unwrapped). The recorded type of the node is Optional<T> in both cases, so
    // the emitter cannot tell them apart without re-deriving the member's own type (Rule 2); this
    // fact, keyed on the MemberAccess node, names the Optional the true branch must construct.
    private readonly ConcurrentDictionary<Expression, OptionalType> _nullConditionalOptionalWraps = new(ReferenceEqualityComparer.Instance);

    // Track arguments that name a type used as a zero-argument factory callable — Python's
    // defaultdict(list) convention, where the argument is a type name, not a value. Whether an
    // identifier denotes such a factory is a semantic question (it may resolve as a TypeSymbol, as a
    // builtin collection function, or through the wrapper-collection special cases), so the answer is
    // decided once here; codegen only wraps the marked argument in `() => new TValue()` (#1175).
    private readonly ConcurrentDictionary<Expression, byte> _typeFactoryArguments = new(ReferenceEqualityComparer.Instance);

    // Map an f-string interpolation OPERAND to the runtime conversion codegen must wrap it in
    // before interpolating. Present only when the default `$"{x}"` rendering — which is
    // x.ToString() — is not what Python prints for that operand's type. Today the only recorded
    // Per f-string / t-string hole expression: how the emitter renders it — str/repr/ascii of the
    // value, or PyFormat.Apply(value, spec) when the field carries a ':' spec (#1814, #1815). The
    // rendering is a semantic question (it needs the operand's resolved conversion and, for a static
    // spec, the operand's kind against the CPython grammar), so it is decided once here and codegen
    // applies it verbatim — Critical Rule 2 pattern (b). Supersedes the exception-only
    // InterpolationStrWrapping (#1480): every plain hole is now Str, so no per-type mark is needed.
    private readonly ConcurrentDictionary<Expression, InterpolationLowering> _interpolationLowerings =
        new(ReferenceEqualityComparer.Instance);

    // Per `.name`/`.value` read on an enum INSTANCE: which half of which enum shape it reads (#2007,
    // #2069). Decided by the TypeChecker where it types the access (it knows the receiver is an enum
    // instance, and whether the enum is string- or int-backed), applied verbatim by the emitter —
    // Critical Rule 2 pattern (b). Replaces the emitter's own `Member is "name" or "value"` compare
    // plus its IsEnumInstance re-derivation.
    private readonly ConcurrentDictionary<MemberAccess, EnumMemberAccessLowering> _enumMemberAccessLowerings =
        new(ReferenceEqualityComparer.Instance);

    // The bracket-attribute arguments the checker type-checked, in the scope their declaration stands in, and bound
    // (plan-777361 D8): the emitter prints such an argument by the ordinary read route, which reads what the checker
    // recorded for it. A member access the checker bound nothing to is not one.
    private readonly ConcurrentDictionary<Expression, bool> _checkedAttributeArguments =
        new(ReferenceEqualityComparer.Instance);

    // The module-as-namespace layout of a module the file names without a ModuleSymbol (#2039,
    // Decision 28 (e)): keyed on the file's own Module root (the module being emitted has no
    // ModuleSymbol) and on each FromImportStatement (its source module). Recorded by
    // CodeGenInfoComputer, read by the emitter — Critical Rule 2 pattern (b).
    private readonly ConcurrentDictionary<Node, ModuleLayout> _moduleLayouts =
        new(ReferenceEqualityComparer.Instance);

    // Per from-import statement: the names it BOUND in the importing file's module scope, each beside the
    // symbol the scope bound it to — for a star, the names ImportResolver.BindImportName returned true for
    // in ProjectCompiler Phase 4 (an empty list when none bound); for an explicit import, every name it
    // bound or merged into an existing binding of the same thing (a star of the same declaration). A
    // declaration of the file that spells a star-exported name keeps the name (the binder refuses the star
    // there), so it is absent here and the emitter does not qualify it through the star module (#2371).
    // Recorded on the unit in Phase 4, copied into the per-file info when Phase 5 creates it, rewritten to
    // the post-takeover set by CodeGenInfoComputer (a module variable of the file that takes an imported
    // name over is not the bound symbol, P21i D1, #2385 — for the explicit spelling too), read by the
    // emitter as names — Critical Rule 2 pattern (b).
    private readonly ConcurrentDictionary<FromImportStatement, IReadOnlyList<FromImportBoundName>> _fromImportBoundNames =
        new(ReferenceEqualityComparer.Instance);

    // Map patterns to their resolved union case type symbol AND the scrutinee union's substituted
    // type-argument vector. Used when a PositionalPattern/TypePattern/PropertyPattern/MemberAccessPattern
    // matches a union case. The vector is what the emitter needs to spell the closed case type
    // (Result<int, str>.Ok, not Result<T, E>.Ok) — kept beside the case symbol so the two cannot drift
    // (#1703, Decision 4). GetPatternUnionCase keeps returning the case symbol alone (18 consumers).
    private readonly ConcurrentDictionary<Pattern, PatternUnionCaseResolution> _patternUnionCases =
        new(ReferenceEqualityComparer.Instance);

    // Map a FunctionCall to the union case it CONSTRUCTS — the construction twin of
    // _patternUnionCases, recorded by CheckUnionCaseConstruction for every spelling that reaches it
    // (#1674, #1907). The emitter used to re-derive the union symbol from the callee's SHAPE
    // (ResolveUnionFromAccessObject: a bare name looked up in scope, or a nested-type chain), which
    // answered for `U.A(...)` and `Outer.U.A(...)` but not for the MODULE-qualified `lib.U.A(...)` —
    // whose access object's root is a ModuleSymbol, not a TypeSymbol. That spelling emitted a plain
    // invocation and reached Roslyn as CS1955 behind SPY0908, while the bare `from lib import U`
    // spelling of the SAME construction ran. One resolved fact, recorded where the checker already
    // decided it, so every spelling takes one lowering (Critical Rule 2 pattern (b)).
    private readonly ConcurrentDictionary<FunctionCall, UnionCaseConstruction> _unionCaseConstructions =
        new(ReferenceEqualityComparer.Instance);

    // Map MemberAccessPatterns to their resolved type symbol + the index of the type
    // segment in the Parts array. Recorded by CheckMemberAccessPattern so
    // GenerateMemberAccessValue reads the materialized fact (#1524, Rule 2).
    private readonly ConcurrentDictionary<MemberAccessPattern, (TypeSymbol TypeSymbol, int TypeIndex)> _patternMemberAccessResolutions =
        new(ReferenceEqualityComparer.Instance);

    // Map BindingPatterns to constant VariableSymbols when the identifier resolves
    // to a module-level Final/const variable (RFC 3535 — constants in match patterns)
    private readonly ConcurrentDictionary<Pattern, VariableSymbol> _patternConstants =
        new(ReferenceEqualityComparer.Instance);

    // Map TypePatterns to their fully-resolved SemanticType when the TypeChecker
    // computed a type that differs from a naive resolution of the AST type node
    // (e.g., unparameterized collection patterns like `case list()` against an
    // `object` scrutinee get default `object` type arguments filled in). CodeGen
    // prefers this over re-resolving the AST type node.
    private readonly ConcurrentDictionary<Pattern, SemanticType> _patternTypes =
        new(ReferenceEqualityComparer.Instance);

    // How much of the scrutinee's static type each class-pattern head (or `case None:` arm) covers
    // (P13 DD8). Null-aware: a payload head over `T | None` is PayloadTotal, not Total; `case None:`
    // over `T | None` is NoneArm. Absence = partial. Same MergeFrom slot as the former bool totality.
    private readonly ConcurrentDictionary<Pattern, PatternCoverage> _patternCoverage =
        new(ReferenceEqualityComparer.Instance);

    // Track expressions whose type was set to UnknownType due to a user error
    // (i.e., a diagnostic was already emitted for the node). This distinguishes
    // expected error-recovery Unknown types from unexpected ones (compiler bugs).
    private readonly ConcurrentDictionary<Expression, byte> _errorRecoveryNodes =
        new(ReferenceEqualityComparer.Instance);

    // Type annotations that resolved to UnknownType because the resolver already reported them
    // (#2075): the slot is annotated-but-unknown (error recovery), not unannotated, so nothing
    // downstream may diagnose it again as "cannot infer a type".
    private readonly ConcurrentDictionary<TypeAnnotation, byte> _errorRecoveryAnnotations =
        new(ReferenceEqualityComparer.Instance);

    // Map with-item context expressions to their context manager kind
    // (Disposable, DunderProtocol, or AsyncDisposable/AsyncDunderProtocol)
    //
    // TRANSPORT (E2 #1056): this fact now flows to codegen through the lowering IR
    // (IrWithItem carries Kind, ExitShape, ExitMethod); the emitter reads the IR, never this dict.
    // The dict is retained only as the lowering pass's input. Physical deletion + its MergeFrom line
    // are deferred to the guardrail-retirement step (lowering-ir.md §6.4, post-E2).
    private readonly ConcurrentDictionary<Expression, ContextManagerLowering> _contextManagerLowerings =
        new(ReferenceEqualityComparer.Instance);

    // Map with-item nodes to their 'as' variable symbols
    // Needed because the with-scope is exited after type checking, making SymbolTable lookup impossible
    private readonly ConcurrentDictionary<WithItem, VariableSymbol> _withItemSymbols =
        new(ReferenceEqualityComparer.Instance);

    // Map except-handler nodes to their 'as' variable symbols. The except scope is exited after type
    // checking, and a handler variable nothing reads is in no reference collection either, so this
    // is the only way back to the symbol from the declaration node (#1232). Mirrors
    // _withItemSymbols, whose 'as' variable has the same shape and the same problem.
    private readonly ConcurrentDictionary<ExceptHandler, VariableSymbol> _exceptHandlerSymbols =
        new(ReferenceEqualityComparer.Instance);

    // Map parameter nodes to the variable symbol the checker binds for them. The function scope is
    // exited after type checking, and `Parameter` is a standalone record rather than a Node — so
    // FindNodeAtPosition can never return one and a declaration cursor lands on the enclosing
    // FunctionDef instead. A parameter nothing references is in no reference collection either,
    // which leaves this as the only route from the declaration back to the symbol (#1359). Mirrors
    // _withItemSymbols/_exceptHandlerSymbols, which have the same shape and the same problem.
    private readonly ConcurrentDictionary<Parameter, VariableSymbol> _parameterSymbols =
        new(ReferenceEqualityComparer.Instance);

    // Map a walrus expression / an inline `out name: T` argument to the variable symbol it binds.
    // Both bind a name from an EXPRESSION position, so no Identifier node carries the symbol; the
    // emitter reads the symbol's CodeGenInfo for the spelling and the node's TargetBinding for
    // declaration-vs-assignment (#1560 R2/R3). Mirrors _parameterSymbols in shape and merge.
    private readonly ConcurrentDictionary<WalrusExpression, VariableSymbol> _walrusSymbols =
        new(ReferenceEqualityComparer.Instance);
    private readonly ConcurrentDictionary<ModifiedArgument, VariableSymbol> _inlineOutSymbols =
        new(ReferenceEqualityComparer.Instance);

    // Map each name of a `global` / `nonlocal` statement to the outer binding it declares (N6,
    // plan-074752 D5 / A8). A DeclaredName is not a Node and no Identifier carries the symbol, so
    // this is the only route from the declaration line back to the binding; the setter records the
    // name's extent as a reference too, so rename and references reach the declaration line.
    // Mirrors _parameterSymbols in shape and merge.
    private readonly ConcurrentDictionary<DeclaredName, Symbol> _declaredNameSymbols =
        new(ReferenceEqualityComparer.Instance);

    // Map each function or accessor body that declares a name `global` / `nonlocal` to the names
    // it declares and, for `global`, the module binding of each (N6, plan-4f7aad D1). Recorded by
    // the checker's pre-pass before ANY body is checked, so a consumer that runs ahead of the
    // declaring body (the narrowing flow of a reader, a call into the declaring function) has the
    // fact; keyed on the declaring FunctionDef / PropertyDef / EventDef / PropertyObserver (an
    // observer is no Node, hence `object`). _declaredNameSymbols is the per-name verdict at the
    // body's entry, for the LSP; this is the per-body record ahead of it.
    private readonly ConcurrentDictionary<object, N6BodyDeclarations> _n6BodyDeclarations =
        new(ReferenceEqualityComparer.Instance);

    // Map each rebinding to the binding it REPLACED in the same scope. A plain `x = ...` defines a
    // FRESH VariableSymbol (TypeChecker.CheckAssignment's simple-identifier branch) which
    // Scope.Define swaps in for the previous one, so each binding's reference collection holds only
    // the occurrences between it and the next rebinding — and a rename driven from any one of them
    // covers only that fragment (#1359).
    //
    // Only PLAIN REASSIGNMENT belongs here, because only plain reassignment is the same variable:
    // the emitter assigns to the same C# local and versions (x, x_1) solely on REDECLARATION
    // (`x: T = ...` twice), which is a genuinely different variable that must NOT rename along.
    // Loop targets never chain — both binding sites reuse an existing same-scope symbol instead of
    // defining a fresh one.
    private readonly ConcurrentDictionary<VariableSymbol, VariableSymbol> _rebindingPredecessors =
        new(ReferenceEqualityComparer.Instance);

    // Map function definitions to the symbol they declare, recorded where the checker resolves it.
    // Module-level functions are findable by other means; a *nested* def that nothing calls is not —
    // it is in no reference collection and not in module scope (#1232). Keyed per node so an
    // overload set stays distinguishable.
    private readonly ConcurrentDictionary<FunctionDef, FunctionSymbol> _functionDeclarationSymbols =
        new(ReferenceEqualityComparer.Instance);

    // Map binary-op expressions (==/!=) to the strategy codegen must use to emit them.
    // Only present when the strategy differs from the default native operator — e.g.
    // tuple equality and CLR types that implement Equals/IEquatable but define no
    // op_Equality must lower to an Equals call instead of a C# `==`. Keyed by node identity.
    //
    // TRANSPORT (E2 #1056): this fact now flows to codegen through the lowering IR
    // (IrEqualityComparison.Strategy); the emitter reads the IR, never this dict. The dict is
    // retained only as the lowering pass's input (the strategy is CLR-reflection-derived and cannot
    // be recomputed post-type-check). Physical deletion + its MergeFrom line are deferred to the
    // guardrail-retirement step (lowering-ir.md §6.4, post-E2).
    private readonly ConcurrentDictionary<Expression, BinaryOpLowering> _binaryOpLowerings =
        new(ReferenceEqualityComparer.Instance);

    // Map expressions in truthiness contexts (if, while, and/or/not, assert, ternary,
    // comprehension filter, match guard) to the lowering shape codegen must apply (#1558).
    // Keyed on the condition/operand expression; absent means no truthiness wrapping needed
    // (backward compat for positions not yet wired).
    private readonly ConcurrentDictionary<Expression, TruthinessLowering> _truthinessLowerings =
        new(ReferenceEqualityComparer.Instance);

    // Map index-access expressions to the strategy codegen must use to emit them. Only present when
    // the strategy differs from the default native element access (e.g. string/array helper calls,
    // params-indexer spreads, tuple .ItemN access). Keyed by node identity.
    //
    // TRANSPORT (E2 #1056): this fact now flows to codegen through the lowering IR
    // (IrIndexAccess.Strategy); the emitter reads the IR, never this dict. The dict is retained only
    // as the lowering pass's input — the NativeUnchecked strategy depends on transient TypeChecker
    // traversal state (_nonNegativeInductionVars / _listBackingKinds) that is gone by lowering
    // time, so it cannot be recomputed. Physical deletion + its MergeFrom line are deferred to the
    // guardrail-retirement step (lowering-ir.md §6.4, post-E2).
    private readonly ConcurrentDictionary<Expression, IndexAccessLowering> _indexAccessLowerings =
        new(ReferenceEqualityComparer.Instance);

    private readonly ConcurrentDictionary<Expression, MultiAxisAccessLowering> _multiAxisAccessLowerings =
        new(ReferenceEqualityComparer.Instance);

    // A lowering input (P82 tranche 3, #2443): the lowering pass copies each entry onto the
    // IIrOperatorSite at its key (IrOperatorExpression, IrOperatorAssignment, IrEqualityComparison,
    // IrOptionalStoreWrap); the emitter reads the IR, never this dict. Its other readers are
    // ConstEligibility and the checker's own read-modify-write of NarrowTo, both before any IR
    // exists. Deriving it in the pass and deleting it is tranche 4.
    private readonly ConcurrentDictionary<Node, OperatorLowering> _operatorLowerings =
        new(ReferenceEqualityComparer.Instance);

    private readonly ConcurrentDictionary<Expression, IterationLowering> _iterationLowerings =
        new(ReferenceEqualityComparer.Instance);

    // #1642: one record per ComparisonChain node carrying the lowering of EVERY link — the same
    // classification the binary form of `Operands[i] <op> Operands[i+1]` would record (ordering
    // kind + equality strategy). Keyed on the chain, not its operands: an operand can be a BinaryOp
    // with its own OperatorLowering tag.
    private readonly ConcurrentDictionary<Expression, ComparisonChainLowering> _comparisonChainLowerings =
        new(ReferenceEqualityComparer.Instance);

    // #1572: Map a member-access expression to an interface cast the emitter must wrap the receiver
    // in before accessing the member. Only present when the member is reachable exclusively through
    // an explicitly-implemented interface (e.g. IList.IsFixedSize on List<T>). The TypeChecker
    // discovers this via CLR reflection; the emitter reads the fact and emits
    // ((InterfaceType)receiver).MemberName (Critical Rule 2 pattern (b)).
    private readonly ConcurrentDictionary<Expression, InterfaceCastLowering> _interfaceCastLowerings =
        new(ReferenceEqualityComparer.Instance);

    private readonly ConcurrentDictionary<Node, TargetBinding> _targetBindings =
        new(ReferenceEqualityComparer.Instance);

    // Map a generic-reference index access (callee[T, ...]) to the normalized GenericReference fact the
    // GenericReferenceResolver produced: the callee kind, its target symbol / receiver type, the
    // resolved type arguments, and (for arity-selected builtins) the selected overload. This is the
    // single lowering face for generic references — the emitter switches on Kind alone rather than
    // re-deriving the callee shape per helper (Critical Rule 2 pattern (b); #1143). The parallel
    // GenericFunctionType / GenericType expression-type recording stays as the type-system face.
    // Map a member-access/index RECEIVER node that DENOTES a type to the type it denotes — the one
    // authority the emitter reads to spell the receiver of a static member (`G<int>`, the alias
    // target, `global::System.Environment.SpecialFolder`) instead of re-deriving it from the AST
    // shape (Critical Rule 2). Recorded by ClassifyTypeDenotingReceiver for the shapes the emitter's
    // recursion cannot spell — a constructed generic reference `G[int]` (would emit an element
    // access) and a type alias `A = G[int]` (never emitted). Absent for every other receiver, so the
    // default path is byte-identical (#1817, #1864).
    private readonly ConcurrentDictionary<Expression, SemanticType> _denotedTypes =
        new(ReferenceEqualityComparer.Instance);

    private readonly ConcurrentDictionary<Expression, GenericReference> _genericReferences =
        new(ReferenceEqualityComparer.Instance);

    // Map safe-cast expressions (value to T? / value as? T) to the shape codegen must emit. Only present
    // when the source and stripped target are both plain numeric primitives (int/long/float32/double) —
    // the TypeChecker classifies widening/identity vs narrowing here so the emitter never inspects the
    // operand types to pick a lowering (#1110, Critical Rule 2 pattern (b)). Absent ⇒ the default
    // type-pattern lowering (which is the only correct shape for object/reference/optional sources).
    private readonly ConcurrentDictionary<Expression, TypeCoercionLowering> _typeCoercionLowerings =
        new(ReferenceEqualityComparer.Instance);

    // Map a bare builtin type-constructor reference used as a value (int, str, dict, list) to the C#
    // shape codegen must emit for it and the signature the TypeChecker pinned it to — the conversion
    // families' Builtins.X method group, or the collection families' constructor lambda (#1182).
    // Present only where a signature was available (an annotated target, a declared return type, a
    // parameter): an unpinned reference is refused in semantic analysis (SPY0342, or SPY0346 for a
    // type with no construction at all) and never reaches codegen through this dictionary. The
    // emitter switches on the recorded Family and never inspects the builtin (Critical Rule 2
    // pattern (b)). Keyed by node identity.
    private readonly ConcurrentDictionary<Expression, ConstructorReferenceLowering> _constructorReferenceLowerings =
        new(ReferenceEqualityComparer.Instance);

    // #1638: Map a builtin or overloaded function name used as a value to the eta-expanded lambda
    // shape codegen must emit. The TypeChecker records the selected overload's parameter and return
    // types so the emitter generates `(T1 _p0, T2 _p1) => Sharpy.Builtins.X(_p0, _p1)` instead of
    // the bare method group `Sharpy.Builtins.X`, which breaks on struct boxing, generic inference,
    // CS0121 ambiguity, and optional/params elision. Keyed by node identity.
    private readonly ConcurrentDictionary<Expression, CallableReferenceLowering> _callableReferenceLowerings =
        new(ReferenceEqualityComparer.Instance);

    // Map builtin-call argument expressions sitting in an ITERABLE position to how that argument
    // binds there: the element type it iterates as, plus the projection codegen must apply before
    // passing it (sorted(x), list(x), max(x), zip(x, …), filter(f, x), ", ".join(x), …). Present only
    // for arguments the TypeChecker decided are acceptable as an iterable in that position, which is
    // also what makes them acceptable — one record carries both halves so acceptance can never drift
    // ahead of lowering (#1154, #1159, #1198, #1199). The emitter switches on the tag and never
    // re-inspects types (repo rule 2). Absent ⇒ not an iterable position, or a source the ring does
    // not accept there (e.g. `for k in d`, dict(d) copy, user-function params). Keyed by node
    // identity.
    private readonly ConcurrentDictionary<Expression, IterableArgumentProjection> _iterableProjections =
        new(ReferenceEqualityComparer.Instance);

    // Map member-access expressions on CLR-backed receivers to the original CLR method name
    // (e.g. is_os_platform -> IsOSPlatform), resolved by reflection during type checking so codegen
    // never reflects (#974). Only present when a directly-imported CLR method's acronym casing
    // must be preserved. Keyed by node identity.
    //
    // TRANSPORT (E2 #1056): this fact now flows to codegen through the lowering IR
    // (IrMemberAccess.ResolvedClrMemberName); the emitter reads the IR, never this dict. The dict is
    // retained only as the lowering pass's input (the name is resolved via CLR reflection and cannot
    // be recomputed post-type-check without reflecting in Lowering). Physical deletion + its MergeFrom
    // line are deferred to the guardrail-retirement step (lowering-ir.md §6.4, post-E2).
    private readonly ConcurrentDictionary<Expression, string> _resolvedClrMemberNames =
        new(ReferenceEqualityComparer.Instance);

    // Map method-call member-access expressions to a static-extension dispatch decision, so codegen
    // emits `global::Ext.Method(receiver, args...)` instead of the instance form `receiver.Method(args)`.
    // C# binds instance methods before extension methods, so an instance-style call to a str method
    // whose semantics live in Sharpy.StringExtensions silently binds a shadowing System.String BCL
    // method (e.g. Replace(old,new,count==0→StringComparison), Split→string[]). The TypeChecker makes
    // the dispatch decision here so the emitter never re-derives it. Keyed by node identity (#1071, #1072, #1085).
    //
    // TRANSPORT (E2 #1056): this fact now flows to codegen through the lowering IR
    // (IrMemberAccess.ExtensionDispatch); the emitter reads the IR, never this dict. The dict is
    // retained only as the lowering pass's input (the dispatch is resolved via the builtin registry /
    // str-method lookup and cannot be recomputed post-type-check). Physical deletion + its MergeFrom
    // line are deferred to the guardrail-retirement step (lowering-ir.md §6.4, post-E2).
    private readonly ConcurrentDictionary<Expression, StaticExtensionDispatch> _staticExtensionDispatches =
        new(ReferenceEqualityComparer.Instance);

    // Map function calls by Identifier callee to whether the call resolves to a builtin or a user
    // symbol, and to the symbol the scope walk bound for the callee. Recorded by the TypeChecker
    // while scopes are live so the emitter (scope-collapsed at codegen time) applies the routing and
    // the binding verbatim instead of re-deriving them from a lookup that can only see the global
    // builtin and the module's names (#1326; plan-777361 D5: a bare callee dispatches on the symbol
    // it bound, whatever an outer binding of the name is; Critical Rule 2 pattern (b)).
    private readonly ConcurrentDictionary<FunctionCall, CalleeFact> _calleeRoutings =
        new(ReferenceEqualityComparer.Instance);

    private readonly ConcurrentDictionary<FunctionCall, string> _calleeAliasTargetNames =
        new(ReferenceEqualityComparer.Instance);

    // Map declarations to their source generator bindings (bracket attributes that resolve to SourceGenerator subclasses)
    private readonly ConcurrentDictionary<Statement, List<GeneratorBinding>> _generatorBindings =
        new(ReferenceEqualityComparer.Instance);

    // Track statements that were produced by a source generator.
    // Value is the generator name (e.g., "GenerateEquals"). Used by LSP to display
    // "Generated by @[X]" on hover (Phase 7).
    private readonly ConcurrentDictionary<Statement, string> _generatedStatements =
        new(ReferenceEqualityComparer.Instance);

    // Map a bracket attribute (@[...]) decorator to the imported .NET namespace (C# spelling) that
    // brings its attribute type into scope, recorded by DecoratorValidator when the name resolves
    // ONLY through an imported namespace (not the bare name or an always-in-scope namespace).
    // UnusedImportValidator reads it so an import used solely by a bracket attribute counts as used
    // (#1429, Critical Rule 2 pattern (b)).
    private readonly ConcurrentDictionary<Decorator, string> _bracketAttributeResolvedNamespaces =
        new(ReferenceEqualityComparer.Instance);

    // Map valued return statements in void-returning functions to the lowering codegen must apply.
    // Recorded by the TypeChecker when the return operand types as VoidType inside a VoidType function
    // (return None → elide; return void_call() → evaluate-then-return). Absent ⇒ normal return path.
    // Keyed by node identity (#1514, Critical Rule 2 pattern (b)).
    private readonly ConcurrentDictionary<ReturnStatement, ReturnLowering> _returnLowerings =
        new(ReferenceEqualityComparer.Instance);

    private readonly ConcurrentDictionary<ExpressionStatement, StatementLowering> _statementLowerings =
        new(ReferenceEqualityComparer.Instance);

    private readonly ConcurrentDictionary<Expression, SliceLowering> _sliceLowerings =
        new(ReferenceEqualityComparer.Instance);

    // Track all reference locations for each symbol (for find-references and rename).
    // Key is Symbol (reference-equality), value is a thread-safe bag of references.
    // The FilePath may be null for the main file in single-file compilation.
    // THREADING: ConcurrentDictionary + ConcurrentBag allow lock-free concurrent writes
    // during type checking. Read order is unspecified, which is acceptable because
    // consumers (find-references / rename) sort or treat results as a set.
    private readonly ConcurrentDictionary<Symbol, ConcurrentBag<SymbolReference>> _symbolReferences = new();

    private SymbolTable? _symbolTable;
    private string? _currentFilePath;

    // Set by Freeze() (#2443). Volatile for the same reason as SemanticBinding's freeze flags:
    // per-file instances are written on worker threads and read back on the project thread.
    private volatile bool _frozen;

    /// <summary>
    /// The file path of the current compilation unit, used to tag symbol references.
    /// </summary>
    public string? CurrentFilePath
    {
        get => _currentFilePath;
        internal set
        {
            ThrowIfFrozen(nameof(CurrentFilePath), key: null);
            _currentFilePath = value;
        }
    }

    public void SetSymbolTable(SymbolTable symbolTable)
    {
        ThrowIfFrozen(nameof(_symbolTable), key: null);
        _symbolTable = symbolTable;
    }

    // === Phase gate (#2443) ===

    /// <summary>
    /// True once <see cref="Freeze"/> has been called; every write after that throws.
    /// </summary>
    public bool IsFrozen => _frozen;

    /// <summary>
    /// Closes this instance to writes (#2443, E2 contract item 3). After this call every setter,
    /// <c>Mark*</c>/<c>Record*</c>/<c>Clear*</c> mutator and <see cref="MergeFrom"/> into this
    /// instance throws <see cref="Diagnostics.PhaseViolationException"/>. The project compiler calls
    /// it on the merged project-level instance immediately before the lowering pass, after the last
    /// project-level writes (generator integration and the per-file layout carry-over), so every
    /// fact the lowering pass and code generation read is fixed before either runs. The symbol-keyed
    /// analogue is <see cref="SemanticBinding.FreezeVariableTypes"/>. A write that fires after the
    /// freeze is a phase finding to record on #2443, not a reason to move the freeze later.
    /// </summary>
    public void Freeze() => _frozen = true;

    private void ThrowIfFrozen(string tableName, object? key)
    {
        if (_frozen)
        {
            throw new Diagnostics.PhaseViolationException(
                $"write {tableName}", "semantic analysis (SemanticInfo frozen before lowering, #2443)",
                key == null ? null : DescribeKey(key, _currentFilePath));
        }
    }

    /// <summary>Guarded store: the one way a setter writes a side-table entry (#2443).</summary>
    private void Put<TKey, TValue>(
        ConcurrentDictionary<TKey, TValue> table, TKey key, TValue value,
        [CallerArgumentExpression(nameof(table))] string tableName = "")
        where TKey : notnull
    {
        ThrowIfFrozen(tableName, key);
        table[key] = value;
    }

    /// <summary>Guarded set-membership add for the <c>byte</c>-valued marker tables (#2443).</summary>
    private void Mark<TKey>(
        ConcurrentDictionary<TKey, byte> table, TKey key,
        [CallerArgumentExpression(nameof(table))] string tableName = "")
        where TKey : notnull
    {
        ThrowIfFrozen(tableName, key);
        table.TryAdd(key, 0);
    }

    /// <summary>Guarded removal (#2443).</summary>
    private void Forget<TKey, TValue>(
        ConcurrentDictionary<TKey, TValue> table, TKey key,
        [CallerArgumentExpression(nameof(table))] string tableName = "")
        where TKey : notnull
    {
        ThrowIfFrozen(tableName, key);
        table.TryRemove(key, out _);
    }

    /// <summary>
    /// A side-table key for a diagnostic message: an AST node by kind and source position, a symbol
    /// by kind and name, prefixed with the file it was recorded in when known.
    /// </summary>
    internal static string DescribeKey(object key, string? filePath)
    {
        var where = key switch
        {
            Node node => $"{node.GetType().Name} at {node.LineStart}:{node.ColumnStart}",
            Symbol symbol => $"{symbol.GetType().Name} '{symbol.Name}'",
            _ => key.ToString() ?? key.GetType().Name,
        };
        return filePath == null ? where : $"{filePath}: {where}";
    }

    public void SetExpressionType(Expression expr, SemanticType type)
    {
        Put(_expressionTypes, expr, type);
    }

    public SemanticType? GetExpressionType(Expression expr)
    {
        return _expressionTypes.TryGetValue(expr, out var type) ? type : null;
    }

    /// <summary>
    /// Forgets the recorded type of <paramref name="expr"/> so the next <c>CheckExpression</c>
    /// re-derives and re-records it. <c>CheckExpression</c> memoizes per node, so an argument first
    /// checked against an OPEN generic formal (recording <c>Optional[T]</c>) would otherwise keep
    /// that recording after inference closed the slot — and the emitter reads the recording
    /// (#1797, contract §4 "recorded ≠ applied"). The one caller is the post-inference re-check.
    /// </summary>
    public void ClearExpressionType(Expression expr)
    {
        Forget(_expressionTypes, expr);
    }

    public void SetIdentifierSymbol(Identifier id, Symbol symbol)
    {
        Put(_identifierSymbols, id, symbol);
        RecordReference(symbol, id);
    }

    public Symbol? GetIdentifierSymbol(Identifier id)
    {
        return _identifierSymbols.TryGetValue(id, out var symbol) ? symbol : null;
    }

    /// <summary>
    /// Records the symbol a variable declaration binds. Called where the checker creates or
    /// updates that symbol, so the binding is known whether or not anything reads the variable.
    /// </summary>
    public void SetDeclarationSymbol(VariableDeclaration declaration, Symbol symbol)
    {
        Put(_declarationSymbols, declaration, symbol);
    }

    /// <inheritdoc/>
    public Symbol? GetDeclarationSymbol(VariableDeclaration declaration)
    {
        return _declarationSymbols.TryGetValue(declaration, out var symbol) ? symbol : null;
    }

    public void RecordDefinitelyAssignedBareLocal(VariableDeclaration decl)
    {
        Mark(_definitelyAssignedBareLocals, decl);
    }

    public bool IsDefinitelyAssignedBareLocal(VariableDeclaration decl)
    {
        return _definitelyAssignedBareLocals.ContainsKey(decl);
    }

    /// <summary>Records that a bare-local read is runtime-checked (#1839).</summary>
    public void RecordRuntimeCheckedRead(Identifier read, VariableDeclaration declaration)
    {
        Put(_runtimeCheckedReads, read, new RuntimeCheckedRead(declaration));
    }

    /// <summary>True when this identifier read is one the emitter must guard with CheckedLocal (#1839).</summary>
    public bool IsRuntimeCheckedRead(Identifier read)
    {
        return _runtimeCheckedReads.ContainsKey(read);
    }

    /// <summary>Flags a bare-local symbol as needing a runtime assigned-flag (#1839).</summary>
    public void RecordRuntimeAssignedFlagLocal(VariableSymbol symbol)
    {
        Mark(_runtimeAssignedFlagLocals, symbol);
    }

    /// <summary>True when this local carries a runtime assigned-flag (#1839).</summary>
    public bool HasRuntimeAssignedFlagLocal(VariableSymbol symbol)
    {
        return _runtimeAssignedFlagLocals.ContainsKey(symbol);
    }

    // #1438: TypeChecker call-node resolution routes must record targets through
    // TypeChecker.RecordResolvedCallTarget (which also runs the deprecation check), not by
    // calling this directly — otherwise a new route silently skips @deprecated warnings.
    public void SetCallTarget(FunctionCall call, FunctionSymbol target)
    {
        Put(_callTargets, call, target);
    }

    public FunctionSymbol? GetCallTarget(FunctionCall call)
    {
        return _callTargets.TryGetValue(call, out var target) ? target : null;
    }

    public void SetDefaultInterfaceDispatch(FunctionCall call, string interfaceName)
    {
        Put(_defaultInterfaceDispatches, call, interfaceName);
    }

    public string? GetDefaultInterfaceDispatch(FunctionCall call)
    {
        return _defaultInterfaceDispatches.TryGetValue(call, out var name) ? name : null;
    }

    public void SetClrPropertyCallLowering(FunctionCall call)
    {
        Put(_clrPropertyCallLowerings, call, true);
    }

    public bool IsClrPropertyCall(FunctionCall call)
    {
        return _clrPropertyCallLowerings.TryGetValue(call, out _);
    }

    public void SetCallableObjectDispatch(FunctionCall call, CallableObjectDispatch dispatch)
    {
        Put(_callableObjectDispatches, call, dispatch);
    }

    public CallableObjectDispatch? GetCallableObjectDispatch(FunctionCall call)
    {
        return _callableObjectDispatches.TryGetValue(call, out var dispatch) ? dispatch : null;
    }

    public void SetFunctoolsPartialSpec(FunctionCall call, FunctoolsPartialSpec spec)
    {
        Put(_functoolsPartialSpecs, call, spec);
    }

    public FunctoolsPartialSpec? GetFunctoolsPartialSpec(FunctionCall call)
    {
        return _functoolsPartialSpecs.TryGetValue(call, out var spec) ? spec : null;
    }

    public void SetCalleeRouting(FunctionCall call, CalleeRouting routing)
    {
        // Guarded before the read of the call's other half: a setter call after the freeze is a
        // phase violation whatever the entry holds (#2443).
        ThrowIfFrozen(nameof(_calleeRoutings), call);
        Put(_calleeRoutings, call, CalleeFactOf(call) with { Routing = routing });
    }

    public CalleeRouting? GetCalleeRouting(FunctionCall call)
    {
        return _calleeRoutings.TryGetValue(call, out var fact) ? fact.Routing : null;
    }

    /// <summary>
    /// Records <paramref name="bound"/> as the symbol the scope walk bound for the bare callee of
    /// <paramref name="call"/> (D5): the binding, not the overload the call selects, which the
    /// callee identifier's own symbol is re-pointed at.
    /// </summary>
    public void SetCalleeBinding(FunctionCall call, Symbol bound)
    {
        ThrowIfFrozen(nameof(_calleeRoutings), call);
        Put(_calleeRoutings, call, CalleeFactOf(call) with { Binding = bound });
    }

    /// <summary>The symbol the scope walk bound for the bare callee of <paramref name="call"/>, or null
    /// when the checker recorded none.</summary>
    public Symbol? GetCalleeBinding(FunctionCall call)
    {
        return _calleeRoutings.TryGetValue(call, out var fact) ? fact.Binding : null;
    }

    private CalleeFact CalleeFactOf(FunctionCall call)
        => _calleeRoutings.TryGetValue(call, out var fact) ? fact : default;

    public void SetCalleeAliasTargetName(FunctionCall call, string targetName)
    {
        Put(_calleeAliasTargetNames, call, targetName);
    }

    public string? GetCalleeAliasTargetName(FunctionCall call)
    {
        return _calleeAliasTargetNames.TryGetValue(call, out var name) ? name : null;
    }

    /// <summary>
    /// Records the resolved type for a type annotation and, when <paramref name="boundSymbol"/> is
    /// non-null, records a reference to that symbol at the annotation's position. Every producer
    /// must answer "which symbol did this annotation bind?" — builtins, primitives, <c>Self</c>,
    /// <c>LiteralString</c>, <c>Template</c> and <c>auto</c> pass <c>null</c>; user-defined types,
    /// type aliases, type parameters and CLR imports pass the resolved symbol (#1737).
    /// </summary>
    /// <param name="cacheType">
    /// False while a SHARED annotation body is resolved — a generic type-alias body (<c>T</c> and
    /// <c>D</c> in <c>type Box[T] = dict[T, D]</c>) or a type-parameter default — where the resolved
    /// type belongs to ONE instantiation and caching it would hand that answer to the next.
    ///
    /// <para>The REFERENCE is recorded either way. Which type the body resolves to is
    /// instantiation-dependent; which symbol the spelling NAMES is not, and #1737's contract is
    /// about the spelling. Suppressing the cache used to suppress the reference with it, so
    /// <c>type Box[T] = dict[T, D]</c> recorded zero references to <c>D</c> while the non-generic
    /// <c>type Box = list[D]</c> recorded one.</para>
    /// </param>
    public void SetTypeAnnotation(
        TypeAnnotation annotation, SemanticType type, Symbol? boundSymbol, bool cacheType = true)
    {
        // Guarded up front: with cacheType false and no symbol this call writes nothing, but a
        // setter call after the freeze is still a phase violation (#2443).
        ThrowIfFrozen(nameof(_typeAnnotations), annotation);
        if (cacheType)
            Put(_typeAnnotations, annotation, type);

        if (boundSymbol != null)
            RecordReference(boundSymbol, annotation);
    }

    public SemanticType? GetTypeAnnotation(TypeAnnotation annotation)
    {
        return _typeAnnotations.TryGetValue(annotation, out var type) ? type : null;
    }

    /// <summary>
    /// Sets a narrowed type for an expression (typically an Identifier) within a narrowing context.
    /// Used for type narrowing after `is not None` or `isinstance()` checks.
    /// </summary>
    public void SetNarrowedType(Expression expr, SemanticType narrowedType)
    {
        Put(_narrowedExpressionTypes, expr, narrowedType);
    }

    /// <summary>
    /// Gets the narrowed type for an expression, if one was recorded.
    /// Returns null if the expression wasn't in a narrowing context.
    /// </summary>
    public SemanticType? GetNarrowedType(Expression expr)
    {
        return _narrowedExpressionTypes.TryGetValue(expr, out var type) ? type : null;
    }

    /// <summary>
    /// Records the accessor codegen must apply at a narrowed read site (the Identifier, MemberAccess,
    /// or IndexAccess node being read). The TypeChecker sets this alongside <see cref="SetNarrowedType"/>
    /// whenever a narrowing origin implies an accessor; the emitter reads it and applies the accessor
    /// verbatim (#1081).
    /// </summary>
    public void SetNarrowedReadLowering(Expression expr, NarrowedReadLowering lowering)
    {
        Put(_narrowedReadLowerings, expr, lowering);
    }

    /// <summary>
    /// Gets the accessor lowering recorded for a narrowed read site, or <c>null</c> when the read needs
    /// no accessor (e.g. a match-arm binding, or an unnarrowed read).
    /// </summary>
    public NarrowedReadLowering? GetNarrowedReadLowering(Expression expr)
    {
        return _narrowedReadLowerings.TryGetValue(expr, out var lowering) ? lowering : null;
    }

    /// <summary>
    /// Records that <paramref name="receiver"/> sits at a protocol route whose loose <c>T | None</c>
    /// wrapper must be unwrapped before the route's lowering runs (#1792). Set by
    /// <c>TypeChecker.ProtocolReceiver</c>, the single helper that computes the receiver view, so
    /// acceptance of the wrapper and the unwrap that makes it emittable are one decision.
    /// </summary>
    public void SetReceiverUnwrap(Expression receiver, ReceiverUnwrapLowering lowering)
    {
        Put(_receiverUnwraps, receiver, lowering);
    }

    /// <summary>
    /// The unwrap an expression must be wrapped in before a protocol route's lowering reads it, or
    /// <c>null</c> when the emitted receiver already has the payload's shape - which is every
    /// reference payload and every bare receiver.
    /// </summary>
    public ReceiverUnwrapLowering? GetReceiverUnwrap(Expression receiver)
    {
        return _receiverUnwraps.TryGetValue(receiver, out var lowering) ? lowering : null;
    }

    /// <summary>
    /// Records that a RemoveNone-narrowed <paramref name="read"/> was stored into a slot of its own
    /// declared wrapper type <paramref name="passedAs"/> and passes the wrapper through unchanged:
    /// its accessor lowering and narrowed type are removed so codegen prints the raw read.
    /// </summary>
    public void PassNarrowedReadThrough(Expression read, SemanticType passedAs)
    {
        Forget(_narrowedReadLowerings, read);
        Forget(_narrowedExpressionTypes, read);
        Put(_narrowedReadPassThroughs, read, passedAs);
    }

    /// <summary>The wrapper type a narrowed read was passed through as, or null.</summary>
    public SemanticType? GetNarrowedReadPassThrough(Expression read)
    {
        return _narrowedReadPassThroughs.TryGetValue(read, out var passedAs) ? passedAs : null;
    }

    /// <summary>
    /// Records that <paramref name="expr"/> produces a CLR sequence which must be materialized into
    /// <paramref name="targetCollection"/> — a Sharpy <c>list</c>/<c>set</c>/<c>dict</c> — before it can
    /// be used as the value its semantic type already claims it is (#1251). Copy semantics are
    /// deliberate and are exactly Python's <c>list(...)</c>.
    /// </summary>
    public void SetSequenceMaterialization(Expression expr, SemanticType targetCollection)
    {
        Put(_sequenceMaterializations, expr, targetCollection);
    }

    /// <summary>
    /// The Sharpy collection an expression must be materialized into, or <c>null</c> when its emitted
    /// type already matches its semantic type — which is every expression that did not come from a
    /// CLR sequence.
    /// </summary>
    public SemanticType? GetSequenceMaterialization(Expression expr)
    {
        return _sequenceMaterializations.TryGetValue(expr, out var target) ? target : null;
    }

    /// <summary>
    /// Records that <paramref name="expr"/> produces a value whose emitted C# type is char-based, and
    /// how it must be converted to the Sharpy <c>str</c> its semantic type already claims (#1291).
    /// Set by the TypeChecker at the seam that reads the reflected signature, so the conversion lands
    /// on the expression that produces the char rather than on each of the many positions that consume
    /// one.
    /// </summary>
    public void SetCharMaterialization(Expression expr, CharMaterializationKind kind)
    {
        Put(_charMaterializations, expr, kind);
    }

    /// <summary>
    /// Drops a recorded char-to-str conversion, because the value is handed straight back to a CLR
    /// <c>char</c> slot and the emitted form must stay the char it already is (#1402). The
    /// projection is recorded by the seam that PRODUCES the value, which cannot see where the value
    /// goes; the call seam that binds the argument is the one that knows, so it withdraws the
    /// conversion there rather than each producer guessing at its consumer.
    /// </summary>
    public void ClearCharMaterialization(Expression expr)
    {
        Forget(_charMaterializations, expr);
    }

    /// <summary>
    /// The char-to-str conversion an expression must be wrapped in, or <c>null</c> when its emitted
    /// type already matches its semantic type — which is every expression that did not come from a
    /// CLR char.
    /// </summary>
    public CharMaterializationKind? GetCharMaterialization(Expression expr)
    {
        return _charMaterializations.TryGetValue(expr, out var kind) ? kind : null;
    }

    /// <summary>
    /// Records the type a type operand tests — an <c>isinstance</c> argument or the
    /// <see cref="TypeAnnotation"/> of an <c>is</c>/<c>as?</c>/<c>as!</c>, a match class pattern or an
    /// <c>except</c> clause. Set by the TypeChecker's type-operand classifier, which is the single
    /// authority on what the operand denotes; code generation tests against
    /// <paramref name="testType"/> and the narrowing resolvers narrow to it, so the emitted test and
    /// the narrowed type agree by construction (#1207, #1213, #1235).
    /// </summary>
    /// <param name="typeOperand">The type operand node.</param>
    /// <param name="testType">The resolved closed type the operand denotes; for an <c>except</c>
    /// alternation, the common base the clause binds at.</param>
    /// <param name="alternatives">
    /// <c>except (A, B) as e</c> only: the individual exception types, in written order. C# has no
    /// multi-type catch, so the clause binds at <paramref name="testType"/> and discriminates with a
    /// filter over these: <c>catch (Base e) when (e is A || e is B)</c> (#1235). <c>null</c> for every
    /// other operand.
    /// </param>
    /// <param name="bareSpellingShadowed">See <see cref="TypeTestType.BareSpellingShadowed"/> (P78 review F7).</param>
    public void SetTypeTestType(
        Node typeOperand, SemanticType testType, IReadOnlyList<SemanticType>? alternatives = null,
        bool bareSpellingShadowed = false)
    {
        Put(_typeTestTypes, typeOperand, new TypeTestType(testType, alternatives, bareSpellingShadowed));
    }

    /// <summary>
    /// Whether the type recorded for <paramref name="typeOperand"/> must be spelled qualified at that
    /// operand, because its short spelling there names a nested type its binding yielded past
    /// (<see cref="TypeTestType.BareSpellingShadowed"/>, P78 review F7). False when nothing was recorded.
    /// </summary>
    public bool IsTypeTestBareSpellingShadowed(Node typeOperand)
        => _typeTestTypes.TryGetValue(typeOperand, out var recorded) && recorded.BareSpellingShadowed;

    /// <summary>
    /// Gets the type recorded for a type operand — the type it tests and the narrowing target (for an
    /// <c>except</c> alternation, the common base it binds at) — or <c>null</c> when the operand was
    /// not classified as one (shadowed <c>isinstance</c>, a synthesized node the checker never saw, or
    /// a shape the classifier leaves to the ordinary runtime-call path).
    /// </summary>
    public SemanticType? GetTypeTestType(Node typeOperand)
    {
        return _typeTestTypes.TryGetValue(typeOperand, out var recorded) ? recorded.TestType : null;
    }

    /// <summary>
    /// Gets the individual exception types of an <c>except (A, B) as e</c> alternation, in written
    /// order, or <c>null</c> when the operand is not one (#1235).
    /// </summary>
    /// <remarks>
    /// Lowering-input only (#2443): the lowering pass reads this to build the alternation catch;
    /// code generation reads the IR, never this accessor. Renamed with the <c>ForIr</c> suffix so
    /// nothing in <c>CodeGen/</c> can bind it.
    /// </remarks>
    public IReadOnlyList<SemanticType>? GetExceptAlternativesForIr(Node typeOperand)
    {
        return _typeTestTypes.TryGetValue(typeOperand, out var recorded) ? recorded.Alternatives : null;
    }

    /// <summary>
    /// Records the loop a break/continue binds to (#1816). Set by
    /// <see cref="Validation.LoopTransferBindingValidator"/>.
    /// </summary>
    public void SetLoopTransferTarget(Node transferNode, LoopTransferTarget target)
    {
        Put(_loopTransferTargets, transferNode, target);
    }

    /// <summary>
    /// Gets the loop a break/continue targets, or <c>null</c> when the transfer has no enclosing loop
    /// (ControlFlowValidator refuses it) or the node is not a break/continue.
    /// </summary>
    public LoopTransferTarget? GetLoopTransferTarget(Node transferNode)
    {
        return _loopTransferTargets.TryGetValue(transferNode, out var target) ? target : null;
    }

    /// <summary>
    /// Marks a match statement as hosting a loop transfer — a <c>break</c> inside one of its arms
    /// targets a loop outside the match (#1816). The emitter lowers such a match to the is-chain.
    /// </summary>
    public void SetMatchHostsLoopTransfer(MatchStatement match)
    {
        Put(_matchHostsLoopTransfer, match, true);
    }

    /// <summary>
    /// True iff a <c>break</c> inside one of this match's arms targets a loop outside the match.
    /// </summary>
    public bool GetMatchHostsLoopTransfer(MatchStatement match)
    {
        return _matchHostsLoopTransfer.TryGetValue(match, out var hosts) && hosts;
    }

    /// <summary>
    /// Records that a match statement needs a synthesized unreachable <c>default: throw</c> for C#'s
    /// definite-return analysis (P13 D5) — it is exhaustive over a finite type but has no wildcard.
    /// </summary>
    public void SetMatchNeedsUnreachableDefault(MatchStatement match)
    {
        Put(_matchNeedsUnreachableDefault, match, true);
    }

    /// <summary>True iff the emitter must add the unreachable default to this match statement.</summary>
    public bool GetMatchNeedsUnreachableDefault(MatchStatement match)
    {
        return _matchNeedsUnreachableDefault.TryGetValue(match, out var needs) && needs;
    }

    /// <summary>
    /// Records a per match-arm lowering fact keyed on the arm's <see cref="Pattern"/> (P13 D5).
    /// </summary>
    public void SetMatchArmLowering(Pattern armPattern, MatchArmLowering lowering)
    {
        Put(_matchArmLowerings, armPattern, lowering);
    }

    /// <summary>The lowering fact recorded for a match arm's pattern, or null if none.</summary>
    public MatchArmLowering? GetMatchArmLowering(Pattern armPattern)
    {
        return _matchArmLowerings.TryGetValue(armPattern, out var lowering) ? lowering : null;
    }

    /// <summary>
    /// Records the emission shape codegen must apply for a numeric safe cast (<c>value to T?</c> /
    /// <c>value as? T</c>). Set by the TypeChecker only when the numeric applicability guard holds; the
    /// emitter applies it verbatim and never re-derives the shape from operand types (#1110).
    /// </summary>
    public void SetTypeCoercionLowering(Expression coercion, TypeCoercionLowering lowering)
    {
        Put(_typeCoercionLowerings, coercion, lowering);
    }

    /// <summary>
    /// Gets the numeric safe-cast lowering recorded for a coercion, or <c>null</c> when none was recorded
    /// (the emitter then falls back to the default type-pattern lowering).
    /// </summary>
    public TypeCoercionLowering? GetTypeCoercionLowering(Expression coercion)
    {
        return _typeCoercionLowerings.TryGetValue(coercion, out var lowering) ? lowering : null;
    }

    /// <summary>
    /// Records the emission shape for a builtin constructor reference the TypeChecker pinned to a
    /// concrete signature (<c>g: (str) -&gt; int = int</c>). Set only where a signature was available;
    /// the emitter applies the recorded family verbatim and never inspects the builtin (#1182).
    /// </summary>
    public void SetConstructorReferenceLowering(Expression reference, ConstructorReferenceLowering lowering)
    {
        Put(_constructorReferenceLowerings, reference, lowering);
    }

    /// <summary>
    /// Gets the pinned-constructor-reference lowering for an expression, or <c>null</c> when the node
    /// is not a pinned builtin constructor reference.
    /// </summary>
    public ConstructorReferenceLowering? GetConstructorReferenceLowering(Expression reference)
    {
        return _constructorReferenceLowerings.TryGetValue(reference, out var lowering) ? lowering : null;
    }

    /// <summary>
    /// Records the eta-expanded lambda shape for a builtin or overloaded function name used as a
    /// value (#1638). The emitter reads this to generate a typed lambda instead of a bare method
    /// group (Critical Rule 2 pattern (b)).
    /// </summary>
    public void SetCallableReferenceLowering(Expression reference, CallableReferenceLowering lowering)
    {
        Put(_callableReferenceLowerings, reference, lowering);
    }

    /// <summary>
    /// Gets the callable-reference lowering for an expression, or <c>null</c> when the node is not
    /// a builtin/overloaded function name used as a value.
    /// </summary>
    public CallableReferenceLowering? GetCallableReferenceLowering(Expression reference)
    {
        return _callableReferenceLowerings.TryGetValue(reference, out var lowering) ? lowering : null;
    }

    /// <summary>
    /// Records how a builtin-call argument binds in an iterable position: its element type and the
    /// projection codegen must apply before passing it. The TypeChecker sets this at the one
    /// builtin-call recording choke point; the emitter reads it in its single argument-generation
    /// funnel and applies the projection verbatim (#1154, #1198).
    /// </summary>
    public void SetIterableProjection(Expression argument, IterableArgumentProjection projection)
    {
        Put(_iterableProjections, argument, projection);
    }

    /// <summary>
    /// Gets the iterable-argument binding recorded for a builtin-call argument, or <c>null</c> when
    /// the argument does not sit in an iterable position the ring accepts.
    /// </summary>
    public IterableArgumentProjection? GetIterableProjection(Expression argument)
    {
        return _iterableProjections.TryGetValue(argument, out var projection) ? projection : null;
    }

    /// <summary>
    /// Gets the effective type of an expression, considering type narrowing.
    /// Returns the narrowed type if one was recorded, otherwise returns the expression type.
    /// This is the primary method for LSP hover and other tooling that needs the "best known" type.
    /// </summary>
    /// <param name="expr">The expression to get the type for.</param>
    /// <returns>The narrowed type if available, otherwise the expression type, or null if unknown.</returns>
    public SemanticType? GetEffectiveType(Expression expr)
    {
        return GetNarrowedType(expr) ?? GetExpressionType(expr);
    }

    /// <summary>
    /// Sets the inferred type arguments for a generic function call.
    /// Used when calling a generic function without explicit type arguments (e.g., identity(42) -> T=int).
    /// </summary>
    public void SetInferredTypeArguments(FunctionCall call, List<SemanticType> typeArguments)
    {
        Put(_inferredTypeArguments, call, typeArguments);
    }

    /// <summary>
    /// Gets the inferred type arguments for a generic function call.
    /// Returns null if no type arguments were inferred (explicit call or non-generic function).
    /// </summary>
    public List<SemanticType>? GetInferredTypeArguments(FunctionCall call)
    {
        return _inferredTypeArguments.TryGetValue(call, out var types) ? types : null;
    }

    /// <summary>
    /// Records that a MemberAccess was resolved to a specific member symbol owned by a type.
    /// Used for static/const field access via type name (ClassName.FIELD) and
    /// static method access via type name (ClassName.method).
    /// Allows codegen to skip re-resolving the symbol table lookup.
    /// </summary>
    public void SetMemberAccessResolution(MemberAccess memberAccess, TypeSymbol owner, Symbol member,
        bool chainSpelledReceiver = false)
    {
        Put(_memberAccessResolutions, memberAccess, (owner, member, chainSpelledReceiver));
    }

    /// <summary>
    /// Gets the resolved member access symbol, if the TypeChecker recorded one.
    /// Returns null if this MemberAccess was not resolved via type name access.
    /// </summary>
    public (TypeSymbol Owner, Symbol Member)? GetMemberAccessResolution(MemberAccess memberAccess)
    {
        return _memberAccessResolutions.TryGetValue(memberAccess, out var resolution)
            ? (resolution.Owner, resolution.Member)
            : null;
    }

    /// <summary>Whether the bound static value's receiver is spelled by its own chain (plan-775c50).</summary>
    public bool IsChainSpelledStaticReceiver(MemberAccess memberAccess)
        => _memberAccessResolutions.TryGetValue(memberAccess, out var resolution) && resolution.ChainSpelled;

    /// <summary>
    /// Records that a module-qualified MemberAccess (<c>lib.build</c>, <c>l.build</c> after
    /// <c>import lib as l</c>, <c>pkg.lib.build</c>, <c>lib.Widget</c>) bound the export
    /// <paramref name="member"/> of <paramref name="module"/>. Written by the TypeChecker at each
    /// site that accepts a member of a module receiver (#2242).
    /// </summary>
    public void SetModuleMemberResolution(MemberAccess memberAccess, ModuleSymbol module, Symbol member)
    {
        Put(_moduleMemberResolutions, memberAccess, (module, member));
    }

    /// <inheritdoc cref="ISemanticQuery.GetModuleMemberResolution"/>
    public (ModuleSymbol Module, Symbol Member)? GetModuleMemberResolution(MemberAccess memberAccess)
    {
        return _moduleMemberResolutions.TryGetValue(memberAccess, out var resolution) ? resolution : null;
    }

    /// <summary>
    /// The symbol a use binds, as the checker recorded it: an identifier's bound symbol, or a member
    /// access's type-member resolution, else its module-member resolution. Null for any other
    /// expression and for an unresolved use. A reader over the tables above, never a lookup by spelling.
    /// </summary>
    public Symbol? GetBoundValueSymbol(Expression use) => use switch
    {
        Identifier id => GetIdentifierSymbol(id),
        MemberAccess ma => GetMemberAccessResolution(ma)?.Member ?? GetModuleMemberResolution(ma)?.Member,
        _ => null,
    };

    /// <summary>
    /// Records that a pattern was resolved to a specific union case type symbol, together with the
    /// scrutinee union's SUBSTITUTED type-argument vector (<paramref name="parentTypeArgs"/>): the
    /// closed <c>[int, str]</c> for a <c>Result[int, str]</c> scrutinee, the declaration's own
    /// <c>TypeParameterType</c>s inside the union's own method, or null for a non-generic union. The
    /// emitter reads the vector through <see cref="GetPatternUnionCaseTypeArguments"/> to spell the
    /// closed case type instead of re-deriving it from the scrutinee (#1703, Rule 2).
    /// </summary>
    public void SetPatternUnionCase(
        Pattern pattern, TypeSymbol caseSymbol, IReadOnlyList<SemanticType>? parentTypeArgs = null)
    {
        Put(_patternUnionCases, pattern, new PatternUnionCaseResolution(caseSymbol, parentTypeArgs));
    }

    /// <summary>
    /// Gets the resolved union case symbol for a pattern, if one was recorded.
    /// Returns null if the pattern was not resolved as a union case.
    /// </summary>
    public TypeSymbol? GetPatternUnionCase(Pattern pattern)
    {
        return _patternUnionCases.TryGetValue(pattern, out var resolution) ? resolution.CaseSymbol : null;
    }

    /// <summary>
    /// Gets the scrutinee union's substituted type-argument vector recorded alongside a pattern's
    /// union case (<see cref="SetPatternUnionCase"/>), or null when none was recorded or the union is
    /// non-generic. The sibling accessor to <see cref="GetPatternUnionCase"/> — added so recording the
    /// vector did not have to change that method's return shape and break its 18 consumers (Decision 4).
    /// </summary>
    public IReadOnlyList<SemanticType>? GetPatternUnionCaseTypeArguments(Pattern pattern)
    {
        return _patternUnionCases.TryGetValue(pattern, out var resolution) ? resolution.ParentTypeArgs : null;
    }

    /// <summary>
    /// Records that <paramref name="call"/> CONSTRUCTS a union case — the union it belongs to and
    /// the case itself, as the checker resolved them, whatever spelling the callee used
    /// (<c>U.A(…)</c>, <c>Outer.U.A(…)</c>, <c>lib.U.A(…)</c>). The emitter spells
    /// <c>new &lt;union&gt;.&lt;case&gt;(…)</c> from this fact instead of re-deriving the union from the
    /// callee's shape, which is what made the module-qualified spelling emit a plain invocation and
    /// reach Roslyn as CS1955 behind SPY0908 (#1674, #1907; Critical Rule 2 pattern (b)).
    /// </summary>
    public void SetUnionCaseConstruction(FunctionCall call, TypeSymbol unionSymbol, TypeSymbol caseSymbol)
    {
        Put(_unionCaseConstructions, call, new UnionCaseConstruction(unionSymbol, caseSymbol));
    }

    /// <summary>
    /// The union case construction recorded for <paramref name="call"/>, or null when the call is
    /// not one (<see cref="SetUnionCaseConstruction"/>).
    /// </summary>
    public UnionCaseConstruction? GetUnionCaseConstruction(FunctionCall call)
    {
        return _unionCaseConstructions.TryGetValue(call, out var resolution) ? resolution : null;
    }

    public void SetPatternMemberAccessResolution(MemberAccessPattern pattern, TypeSymbol typeSymbol, int typeIndex)
    {
        Put(_patternMemberAccessResolutions, pattern, (typeSymbol, typeIndex));
    }

    public (TypeSymbol TypeSymbol, int TypeIndex)? GetPatternMemberAccessResolution(MemberAccessPattern pattern)
    {
        return _patternMemberAccessResolutions.TryGetValue(pattern, out var resolution) ? resolution : null;
    }

    /// <summary>
    /// Records that a BindingPattern resolved to a module-level constant (RFC 3535).
    /// </summary>
    public void SetPatternConstantSymbol(Pattern pattern, VariableSymbol constantSymbol)
    {
        Put(_patternConstants, pattern, constantSymbol);
    }

    /// <summary>
    /// Gets the constant variable symbol for a pattern, if one was recorded.
    /// Returns null if the pattern is a normal capture binding.
    /// </summary>
    public VariableSymbol? GetPatternConstantSymbol(Pattern pattern)
    {
        return _patternConstants.TryGetValue(pattern, out var symbol) ? symbol : null;
    }

    /// <summary>
    /// Records the fully-resolved SemanticType the TypeChecker computed for a pattern.
    /// Used for type patterns where the resolved type differs from a naive resolution
    /// of the AST type node (e.g., default `object` type arguments filled in for
    /// unparameterized collection patterns).
    /// </summary>
    public void SetPatternType(Pattern pattern, SemanticType type)
    {
        Put(_patternTypes, pattern, type);
    }

    /// <summary>
    /// Gets the fully-resolved SemanticType recorded for a pattern, if one was recorded.
    /// Returns null if the TypeChecker did not record a specialized type.
    /// </summary>
    public SemanticType? GetPatternType(Pattern pattern)
    {
        return _patternTypes.TryGetValue(pattern, out var type) ? type : null;
    }

    public void SetPatternCoverage(Pattern pattern, PatternCoverage coverage)
    {
        Put(_patternCoverage, pattern, coverage);
    }

    public PatternCoverage? GetPatternCoverage(Pattern pattern)
    {
        return _patternCoverage.TryGetValue(pattern, out var coverage) ? coverage : null;
    }

    /// <summary>
    /// Marks an expression as having UnknownType due to error recovery.
    /// Call this when the type is set to UnknownType because a user-facing diagnostic
    /// was already emitted. This allows the invariant checker to distinguish expected
    /// Unknown types (error recovery) from unexpected ones (compiler bugs).
    /// </summary>
    public void MarkErrorRecovery(Expression expr)
    {
        Mark(_errorRecoveryNodes, expr);
    }

    /// <summary>
    /// Marks a type annotation whose resolution reported an error and produced UnknownType (#2075).
    /// </summary>
    public void MarkAnnotationErrorRecovery(TypeAnnotation annotation)
    {
        Mark(_errorRecoveryAnnotations, annotation);
    }

    /// <summary>
    /// Whether the annotation resolved to UnknownType as error recovery — already reported, so its
    /// slot must not be treated as unannotated (#2075).
    /// </summary>
    public bool IsAnnotationErrorRecovery(TypeAnnotation annotation)
    {
        return _errorRecoveryAnnotations.ContainsKey(annotation);
    }

    /// <summary>
    /// Returns true if the given expression was marked as error recovery,
    /// meaning its UnknownType is expected (a diagnostic was emitted).
    /// </summary>
    public bool IsErrorRecoveryType(Expression expr)
    {
        return _errorRecoveryNodes.ContainsKey(expr);
    }

    /// <summary>
    /// Marks a function as a generator (contains yield statements).
    /// </summary>
    public void MarkAsGenerator(FunctionDef funcDef) => Mark(_generatorFunctions, funcDef);

    /// <summary>
    /// Returns true if the function has been marked as a generator.
    /// </summary>
    public bool IsGenerator(FunctionDef funcDef) => _generatorFunctions.ContainsKey(funcDef);

    /// <summary>
    /// Marks an expression as an event access (for codegen to emit event += / -= correctly).
    /// </summary>
    public void MarkAsEventAccess(Expression expr) => Mark(_eventAccessNodes, expr);

    /// <summary>
    /// Returns true if the expression has been marked as an event access.
    /// </summary>
    public bool IsEventAccess(Expression expr) => _eventAccessNodes.ContainsKey(expr);

    /// <summary>
    /// Records that <paramref name="node"/> reaches a module-level variable that a class or struct
    /// body shadows with a same-named member (#1786, R-Y). Codegen must spell the access
    /// module-qualified: a bare name in the emitted method body binds the FIELD in C#.
    /// </summary>
    /// <param name="node">
    /// The identifier at a READ, the target identifier of a plain, augmented, <c>??=</c> or
    /// tuple-element STORE, or the <c>WalrusExpression</c> itself — a walrus has no target
    /// identifier node, so the store form that has no name node keys on the expression. Keyed by
    /// reference, so a read and a store of the same name are separate entries.
    /// </param>
    public void SetModuleAccessCrossesClassMember(Expression node)
        => Mark(_moduleAccessCrossingClassMembers, node);

    /// <summary>
    /// Whether <paramref name="node"/> reaches a module-level variable shadowed by a same-named
    /// class or struct member, so the emitted access must be module-qualified (#1786, R-Y).
    /// </summary>
    public bool ModuleAccessCrossesClassMember(Expression node)
        => _moduleAccessCrossingClassMembers.ContainsKey(node);

    /// <summary>
    /// Records that <paramref name="identifier"/> is an admitted bare read of a class-body sibling
    /// in a position that is not a method body (P21h D8, R-JJ): the emitter writes
    /// <see cref="ClassBodySiblingRead.MemberCSharpName"/> bare, as C# resolves it there.
    /// </summary>
    public void SetClassBodySiblingRead(Identifier identifier, ClassBodySiblingRead read)
        => Put(_classBodySiblingReads, identifier, read);

    /// <summary>
    /// The admitted class-body sibling <paramref name="identifier"/> reads, or null when it is not
    /// one (P21h D8).
    /// </summary>
    public ClassBodySiblingRead? GetClassBodySiblingRead(Identifier identifier)
        => _classBodySiblingReads.TryGetValue(identifier, out var read) ? read : null;

    /// <summary>
    /// Marks an expression as a compile-time literal-derived string (PEP 675 #1731).
    /// </summary>
    public void SetLiteralDerived(Expression expr) => Mark(_literalDerivedStrings, expr);

    /// <summary>
    /// Returns true if the expression was marked as a literal-derived string.
    /// </summary>
    public bool IsLiteralDerived(Expression expr) => _literalDerivedStrings.ContainsKey(expr);

    /// <summary>Marks a <c>__name__</c> read on a class object as python's <c>__name__</c> (#2035).</summary>
    public void MarkPyDunderNameRead(Expression memberAccess) => Mark(_pyDunderNameReads, memberAccess);

    /// <summary>Whether the member access is a <c>__name__</c> read on a class object (#2035).</summary>
    public bool IsPyDunderNameRead(Expression memberAccess) => _pyDunderNameReads.ContainsKey(memberAccess);

    /// <summary>
    /// Records that <paramref name="branch"/> (an arm of a conditional expression) was admitted into
    /// the narrow integer slot <paramref name="targetType"/> by the constant-conversion arm of the
    /// store seam; the emitter casts the arm to that type (plan-14853b Decision 1, #1698).
    /// </summary>
    public void SetConditionalBranchNarrowing(Expression branch, SemanticType targetType)
        => Put(_conditionalBranchNarrowing, branch, targetType);

    /// <summary>
    /// The narrow slot type recorded for a conditional-expression arm, or null when the arm needs no cast.
    /// </summary>
    /// <summary>
    /// Records that <paramref name="argument"/> was bound to the <c>T | None</c> slot
    /// <paramref name="slot"/> of an overloaded callee and must be emitted cast to it (#1721).
    /// </summary>
    public void SetArgumentSlotCast(Expression argument, SemanticType slot)
    {
        Put(_argumentSlotCasts, argument, slot);
    }

    /// <summary>
    /// The slot an argument to an overloaded callee must be cast to, or <c>null</c> for every
    /// argument whose emitted form already binds the selected overload.
    /// </summary>
    public SemanticType? GetArgumentSlotCast(Expression argument)
    {
        return _argumentSlotCasts.TryGetValue(argument, out var slot) ? slot : null;
    }

    /// <summary>
    /// Records the type the needle of an <c>in</c> / <c>not in</c> (a binary operator or a chain link)
    /// is bound as (P93 D2, #2645). Set only by <c>TypeChecker.ClassifyMembership</c>: the first
    /// membership slot the store seam (<c>IsArgumentAssignable</c>) takes the needle into, or the
    /// needle's own type when that is <c>T | None</c> — so a cast to the recorded type never unwraps.
    /// <paramref name="bindingType"/> null forgets the record: the fact is recorded — or forgotten — on
    /// every check, so a lambda body re-checked under other parameter types keeps no stale binding.
    /// </summary>
    public void SetMembershipNeedleBinding(Expression needle, SemanticType? bindingType)
    {
        if (bindingType == null)
            Forget(_membershipNeedleBindings, needle);
        else
            Put(_membershipNeedleBindings, needle, bindingType);
    }

    /// <summary>
    /// The type the membership needle <paramref name="needle"/> is bound as (P93 D2, #2645), or false
    /// when none is recorded.
    /// <para><b>Contract (the emitter's needle-first bind).</b> A recorded needle is evaluated BEFORE
    /// its container: where the emitted form reads the container first (<c>y.Contains(x)</c>, a LINQ
    /// <c>Enumerable.Contains&lt;E&gt;(y, x)</c>), the emitter binds the needle first through a cast
    /// to <paramref name="bindingType"/> — <c>((Slot)x) is var t &amp;&amp; y.Contains(t)</c>, negated
    /// whole for <c>not in</c> — and where the container hoists, hoists the needle ahead of it into a
    /// local of that type. The cast gives C# the type the argument position gave the needle (a tuple of
    /// narrower literals, a <c>None</c> arm, a lambda, a function name), and since the recorded type of a
    /// <c>T | None</c> needle is its own, the cast never unwraps one.</para>
    /// <para>No record — and the plain emission — for a container with no membership slot (#2249) and
    /// for a needle only the CLR call seam takes (<c>Point in RectangleF</c>, #2647): C# alone types
    /// that argument.</para>
    /// </summary>
    public bool TryGetMembershipNeedleBinding(
        Expression needle, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out SemanticType? bindingType)
    {
        return _membershipNeedleBindings.TryGetValue(needle, out bindingType);
    }

    /// <summary>
    /// Records that <paramref name="node"/>, inside an <c>async def</c> body, names the Guarded value
    /// <paramref name="value"/> by a use other than a plain read or a plain store (plan-775c50 D6), and
    /// the arm it takes. Set only by <c>AsyncGuardedUseAnalyzer</c>, after the storage facts are computed.
    /// </summary>
    public void SetAsyncGuardedUse(Expression node, Symbol value, AsyncGuardedUseKind kind)
    {
        Put(_asyncGuardedUses, node, new AsyncGuardedUse(node, value, kind));
    }

    /// <summary>
    /// The D6 fact recorded on <paramref name="node"/> (an Identifier or MemberAccess naming a Guarded
    /// value in an <c>async def</c> body), or null for every other node: a plain read, a plain store,
    /// a use outside an <c>async def</c> body, or a node naming no Guarded value.
    /// <para><b>Contract (the emitter).</b> For <see cref="AsyncGuardedUseKind.Ensure"/> the emitter
    /// hoists the value's ensure call before the enclosing statement and names the backing field at the
    /// node; for <see cref="AsyncGuardedUseKind.OutOperand"/> it picks the <c>out</c> arm before the
    /// statement. Recorded whether or not the statement holds an <c>await</c>.</para>
    /// </summary>
    public AsyncGuardedUse? GetAsyncGuardedUse(Expression node)
        => _asyncGuardedUses.TryGetValue(node, out var use) ? use : null;

    /// <summary>
    /// Records the modules the import statement <paramref name="importStatement"/> makes Python run
    /// (plan-775c50 D5). Set only by <c>CodeGenInfoComputer</c>, on every module-level <c>import</c> and
    /// <c>from … import</c>.
    /// </summary>
    public void SetImportRequirements(Statement importStatement, IReadOnlyList<ModuleLayout> modules)
    {
        Put(_importRequirements, importStatement, modules);
    }

    /// <summary>
    /// The Sharpy modules an <c>import</c> or <c>from … import</c> statement makes Python run, in
    /// Python's order, each once, as its <see cref="ModuleLayout"/> with <see cref="ModuleLayout.HasSweep"/>
    /// (plan-775c50 D5): <c>import a.b.c</c> → a, a.b, a.b.c; <c>import a.b as x</c> → a, a.b; several
    /// aliases → each chain in turn; <c>from a.b import n</c> → a, a.b, then a.b.n when n is a submodule and
    /// no export of a.b. A Sharpy module imported by reference (every regenerated Sharpy.Stdlib module, a
    /// referenced Sharpy library) is in the list by its discovered load entry (D10):
    /// <see cref="ModuleLayout.ClrMembersClass"/> set, no namespace segments. Empty for a statement whose
    /// modules are all .NET with no load entry, synthetic or unresolved; a
    /// namespace-only package (no <c>__init__.spy</c>) and the importing module itself stand for nothing.
    /// Null for any other statement, and for an import the checker did not reach.
    /// </summary>
    public IReadOnlyList<ModuleLayout>? GetImportRequirements(Statement importStatement)
        => _importRequirements.TryGetValue(importStatement, out var modules) ? modules : null;

    public SemanticType? GetConditionalBranchNarrowing(Expression branch)
        => _conditionalBranchNarrowing.TryGetValue(branch, out var t) ? t : null;

    /// <summary>
    /// Records (or, with null, forgets) the type an int64-typed integer constant converts to by value
    /// where C# needs the conversion spelled (#2344); the emitter casts the constant to it.
    /// </summary>
    public void SetIntegerConstantCast(Expression constant, SemanticType? targetType)
    {
        if (targetType == null)
            Forget(_integerConstantCasts, constant);
        else
            Put(_integerConstantCasts, constant, targetType);
    }

    /// <summary>The type an integer constant must be cast to, or null when C# converts it unaided.</summary>
    public SemanticType? GetIntegerConstantCast(Expression constant)
        => _integerConstantCasts.TryGetValue(constant, out var t) ? t : null;

    /// <summary>
    /// Records that the checker added an <c>Optional</c> layer to the null-conditional access
    /// <paramref name="access"/> (a <c>MemberAccess</c>, or the <c>FunctionCall</c> of a
    /// null-conditional method call) because the member's (or called method's) own type was a bare
    /// <c>T</c>; <paramref name="wrappedAs"/> is the resulting <c>Optional[T]</c> the emitter must
    /// construct in the true branch (<c>Optional&lt;T&gt;.Some(…)</c>) rather than relying on the
    /// C# implicit operator (#1747, #1720 R-G).
    /// </summary>
    public void SetNullConditionalOptionalWrap(Expression access, OptionalType wrappedAs)
        => Put(_nullConditionalOptionalWraps, access, wrappedAs);

    /// <summary>
    /// The Optional the checker wrapped a null-conditional access into, or null when the member was
    /// already Optional/nullable (no wrap — the "flatten" rule) or the access is not null-conditional.
    /// </summary>
    public OptionalType? GetNullConditionalOptionalWrap(Expression access)
        => _nullConditionalOptionalWraps.TryGetValue(access, out var t) ? t : null;

    /// <summary>
    /// Marks an expression as denoting a type reference (rather than a value), e.g., a
    /// module-qualified reference to an exported TypeSymbol.
    /// </summary>
    public void MarkTypeReference(Expression expr) => Mark(_typeReferenceNodes, expr);

    /// <summary>
    /// Returns true if the expression has been marked as a type reference.
    /// </summary>
    public bool IsTypeReference(Expression expr) => _typeReferenceNodes.ContainsKey(expr);

    /// <summary>
    /// The full names of the .NET types this file's generated C# can spell — named by an identifier,
    /// or carried anywhere inside a recorded expression, annotation or denoted type (a type argument
    /// the file never writes, <c>[make_foo()]</c> → <c>List&lt;Lib.Foo&gt;</c>, included) — each with
    /// its declaring types, since <c>global::A.B.C</c> binds <c>A.B</c> first. Read by the
    /// module-namespace shadow check (SPY0615, #2039) per file and, through the incremental cache,
    /// across the compilation. Generic names keep their arity suffix (<c>List`1</c>): C# never binds
    /// a namespace for a name written with type arguments, so those cannot be shadowed.
    /// </summary>
    internal SortedSet<string> ReferencedClrTypeNames()
    {
        var names = new SortedSet<string>(StringComparer.Ordinal);
        var visited = new HashSet<SemanticType>(ReferenceEqualityComparer.Instance);

        void AddClrType(Type? type)
        {
            // The keyword-spelled types (`long`, `string`, `object`, …) are never reached by name lookup.
            if (type == null || type.IsPrimitive || type == typeof(string) || type == typeof(object)
                || type == typeof(decimal) || type == typeof(void))
                return;
            for (var t = type; t != null; t = t.DeclaringType)
                names.Add((t.FullName ?? t.Name).Replace('+', '.'));
        }

        void Walk(SemanticType? type)
        {
            if (type == null || !visited.Add(type))
                return;
            AddClrType(type.ClrType);
            switch (type)
            {
                case GenericType generic:
                    AddClrType(generic.GenericDefinition?.ClrType);
                    generic.TypeArguments.ForEach(Walk);
                    break;
                case OptionalType optional:
                    Walk(optional.UnderlyingType);
                    break;
                case NullableType nullable:
                    Walk(nullable.UnderlyingType);
                    break;
                case ResultType result:
                    Walk(result.OkType);
                    Walk(result.ErrorType);
                    break;
                case FunctionType function:
                    function.ParameterTypes.ForEach(Walk);
                    Walk(function.ReturnType);
                    break;
                case TupleType tuple:
                    tuple.ElementTypes.ForEach(Walk);
                    break;
                case GenericFunctionType genericFunction:
                    genericFunction.TypeArguments.ForEach(Walk);
                    break;
                case ConstructorReferenceType constructorReference:
                    AddClrType(constructorReference.Symbol?.ClrType);
                    break;
                case UnionType union:
                    AddClrType(union.Symbol?.ClrType);
                    union.CaseTypes.ForEach(Walk);
                    break;
                case TaskType task:
                    Walk(task.ResultType);
                    break;
            }
        }

        foreach (var symbol in _identifierSymbols.Values)
        {
            if (symbol is TypeSymbol { ClrType: { } bare })
                AddClrType(bare);
        }

        foreach (var type in _expressionTypes.Values)
            Walk(type);
        foreach (var type in _typeAnnotations.Values)
            Walk(type);
        foreach (var type in _denotedTypes.Values)
            Walk(type);

        return names;
    }

    /// <summary>
    /// Marks a call argument as naming a type used as a zero-argument factory callable — the
    /// <c>defaultdict(list)</c> convention. Codegen wraps a marked argument in
    /// <c>() =&gt; new TValue()</c> rather than passing the name through (#1175).
    /// </summary>
    public void MarkTypeFactoryArgument(Expression expr) => Mark(_typeFactoryArguments, expr);

    /// <summary>
    /// Returns true if the argument names a type used as a zero-argument factory callable.
    /// </summary>
    public bool IsTypeFactoryArgument(Expression expr) => _typeFactoryArguments.ContainsKey(expr);

    /// <summary>
    /// Records how an f-string / t-string hole expression is rendered (#1814, #1815).
    /// </summary>
    public void SetInterpolationLowering(Expression expr, InterpolationLowering lowering) =>
        Put(_interpolationLowerings, expr, lowering);

    /// <summary>
    /// How an f-string / t-string hole expression is rendered, or null when the expression is not
    /// an interpolation hole.
    /// </summary>
    public InterpolationLowering? GetInterpolationLowering(Expression expr) =>
        _interpolationLowerings.TryGetValue(expr, out var lowering) ? lowering : null;

    /// <summary>Records how a <c>.name</c>/<c>.value</c> read on an enum instance lowers (#2007).</summary>
    public void SetEnumMemberAccessLowering(MemberAccess access, EnumMemberAccessLowering lowering) =>
        Put(_enumMemberAccessLowerings, access, lowering);

    /// <summary>
    /// How a <c>.name</c>/<c>.value</c> read on an enum instance lowers, or null when the member
    /// access is not one.
    /// </summary>
    public EnumMemberAccessLowering? GetEnumMemberAccessLowering(MemberAccess access) =>
        _enumMemberAccessLowerings.TryGetValue(access, out var lowering) ? lowering : null;

    /// <summary>Records that the checker type-checked a bracket-attribute argument in its declaration's scope (plan-777361 D8).</summary>
    public void MarkCheckedAttributeArgument(Expression argument) =>
        Put(_checkedAttributeArguments, argument, true);

    /// <summary>Whether the checker type-checked this bracket-attribute argument (plan-777361 D8).</summary>
    public bool IsCheckedAttributeArgument(Expression argument) => _checkedAttributeArguments.ContainsKey(argument);

    /// <summary>Records the module layout of <paramref name="node"/> — the own <see cref="Module"/> root, or a <see cref="FromImportStatement"/>'s source module (#2039).</summary>
    public void SetModuleLayout(Node node, ModuleLayout layout) =>
        Put(_moduleLayouts, node, layout);

    /// <summary>The recorded module layout of <paramref name="node"/>, or null (#2039).</summary>
    public ModuleLayout? GetModuleLayout(Node node) =>
        _moduleLayouts.TryGetValue(node, out var layout) ? layout : null;

    /// <summary>
    /// Records the names a from-import (star or explicit) bound in its file's module scope, each beside the
    /// symbol it bound (#2371, #2385) — an empty list when it bound none.
    /// </summary>
    public void SetFromImportBoundNames(FromImportStatement fromImport, IReadOnlyList<FromImportBoundName> boundNames) =>
        Put(_fromImportBoundNames, fromImport, boundNames);

    /// <summary>
    /// The (name, bound symbol) pairs a from-import (star or explicit) bound in its file's module scope, or
    /// null when nothing was recorded for it (#2385).
    /// </summary>
    public IReadOnlyList<FromImportBoundName>? GetFromImportBindings(FromImportStatement fromImport) =>
        _fromImportBoundNames.TryGetValue(fromImport, out var bindings) ? bindings : null;

    /// <summary>
    /// The names a from-import (star or explicit) bound in its file's module scope — a projection of
    /// <see cref="GetFromImportBindings"/> — or null when nothing was recorded for it (#2371); an
    /// absence the emitter treats as an internal error.
    /// </summary>
    public IReadOnlyList<string>? GetFromImportBoundNames(FromImportStatement fromImport) =>
        _fromImportBoundNames.TryGetValue(fromImport, out var bindings)
            ? bindings.Select(binding => binding.Name).ToList()
            : null;

    public void SetReturnLowering(ReturnStatement ret, ReturnLowering lowering) =>
        Put(_returnLowerings, ret, lowering);

    public ReturnLowering? GetReturnLowering(ReturnStatement ret) =>
        _returnLowerings.TryGetValue(ret, out var lowering) ? lowering : null;

    public void SetStatementLowering(ExpressionStatement stmt, StatementLowering lowering) =>
        Put(_statementLowerings, stmt, lowering);

    public StatementLowering? GetStatementLowering(ExpressionStatement stmt) =>
        _statementLowerings.TryGetValue(stmt, out var lowering) ? lowering : null;

    public void SetSliceLowering(Expression expr, SliceLowering lowering) =>
        Put(_sliceLowerings, expr, lowering);

    public SliceLowering? GetSliceLowering(Expression expr) =>
        _sliceLowerings.TryGetValue(expr, out var lowering) ? lowering : null;

    public void AddGeneratorBinding(Statement declaration, TypeSymbol generatorType, Decorator trigger)
    {
        ThrowIfFrozen(nameof(_generatorBindings), declaration);
        var binding = new GeneratorBinding(generatorType, trigger);
        _generatorBindings.AddOrUpdate(
            declaration,
            _ => new List<GeneratorBinding> { binding },
            (_, list) => { list.Add(binding); return list; });
    }

    public IReadOnlyList<GeneratorBinding> GetGeneratorBindings(Statement declaration)
    {
        return _generatorBindings.TryGetValue(declaration, out var bindings)
            ? bindings
            : Array.Empty<GeneratorBinding>();
    }

    public IEnumerable<(Statement Declaration, IReadOnlyList<GeneratorBinding> Bindings)> GetAllGeneratorBindings()
    {
        foreach (var kvp in _generatorBindings)
            yield return (kvp.Key, kvp.Value);
    }

    /// <summary>
    /// Marks a statement as having been produced by a source generator.
    /// Used by LSP to display "Generated by @[X]" on hover.
    /// </summary>
    /// <param name="statement">The generated statement.</param>
    /// <param name="generatorName">The name of the generator that produced it.</param>
    public void MarkAsGenerated(Statement statement, string generatorName)
    {
        Put(_generatedStatements, statement, generatorName);
    }

    /// <summary>
    /// Returns true if the given statement was produced by a source generator.
    /// </summary>
    public bool IsGenerated(Statement statement) => _generatedStatements.ContainsKey(statement);

    /// <summary>
    /// Gets the name of the generator that produced the given statement, or null if
    /// the statement was not produced by a generator.
    /// </summary>
    public string? GetGeneratorName(Statement statement)
    {
        return _generatedStatements.TryGetValue(statement, out var name) ? name : null;
    }

    /// <summary>
    /// Records that a bracket-attribute decorator's type resolves through the imported .NET
    /// namespace <paramref name="clrNamespace"/> (its C# spelling), so the import that brings that
    /// namespace into scope counts as used (#1429).
    /// </summary>
    public void SetBracketAttributeResolvedNamespace(Decorator decorator, string clrNamespace)
    {
        Put(_bracketAttributeResolvedNamespaces, decorator, clrNamespace);
    }

    /// <summary>
    /// The imported .NET namespace (C# spelling) a bracket-attribute decorator resolves through, or
    /// null when it resolves without an import (bare name / always-in-scope) or was not recorded.
    /// </summary>
    public string? GetBracketAttributeResolvedNamespace(Decorator decorator)
    {
        return _bracketAttributeResolvedNamespaces.TryGetValue(decorator, out var ns) ? ns : null;
    }

    /// <summary>
    /// Every imported .NET namespace a bracket attribute in this file resolves through. Read by
    /// UnusedImportValidator to count imports used solely by bracket attributes (#1429).
    /// </summary>
    public IEnumerable<string> GetAllBracketAttributeResolvedNamespaces()
        => _bracketAttributeResolvedNamespaces.Values;

    /// <summary>
    /// Returns true if any expression type in the semantic info is UnknownType.
    /// Used by tests to verify the invariant: if no semantic errors, no types should be unknown.
    /// </summary>
    public bool HasUnknownExpressionTypes()
    {
        return _expressionTypes.Values.Any(t => t is UnknownType);
    }

    /// <summary>
    /// Returns expressions that have UnknownType but are NOT in the error recovery set.
    /// These represent potential compiler bugs where type inference failed silently.
    /// </summary>
    public IReadOnlyList<Expression> GetUnexpectedUnknownExpressions()
    {
        return _expressionTypes
            .Where(kvp => kvp.Value is UnknownType && !_errorRecoveryNodes.ContainsKey(kvp.Key))
            .Select(kvp => kvp.Key)
            .ToList();
    }

    /// <summary>
    /// Returns the total number of expression types recorded.
    /// Used for consistency assertions and diagnostics.
    /// </summary>
    public int ExpressionTypeCount => _expressionTypes.Count;

    /// <summary>
    /// Returns the total number of identifier-to-symbol mappings.
    /// </summary>
    public int IdentifierSymbolCount => _identifierSymbols.Count;

    /// <summary>
    /// Records the materialized context-manager lowering for a with-item's context expression.
    /// </summary>
    public void SetContextManagerLowering(Expression contextExpr, ContextManagerLowering lowering)
    {
        Put(_contextManagerLowerings, contextExpr, lowering);
    }

    /// <summary>
    /// Gets the context manager lowering for a with-item's context expression.
    /// Returns null if not recorded (defaults to Disposable in codegen).
    /// </summary>
    /// <remarks>
    /// Lowering-input only (E2 #1056): the lowering pass reads this to build
    /// <c>IrWithItem</c>; code generation reads the IR, never this accessor.
    /// </remarks>
    public ContextManagerLowering? GetContextManagerLoweringForIr(Expression contextExpr)
    {
        return _contextManagerLowerings.TryGetValue(contextExpr, out var lowering) ? lowering : null;
    }

    /// <summary>
    /// Records the variable symbol for a with-item's <c>as</c> variable.
    /// Called during type checking so the symbol is retrievable after the with-scope is exited.
    /// </summary>
    // WithItem justified (#1710): a MAP writer keyed BY the item; the checker has already
    // resolved the `as` target and passes the symbol it bound.
    public void SetWithItemSymbol(WithItem item, VariableSymbol symbol)
    {
        Put(_withItemSymbols, item, symbol);
    }

    /// <summary>
    /// Gets the variable symbol for a with-item's <c>as</c> variable.
    /// Returns null if no symbol was recorded (e.g., no <c>as</c> clause).
    /// </summary>
    // WithItem justified (#1710): a MAP reader keyed BY the item; it walks no half of it.
    public VariableSymbol? GetWithItemSymbol(WithItem item)
    {
        return _withItemSymbols.TryGetValue(item, out var symbol) ? symbol : null;
    }

    /// <summary>
    /// Records the variable symbol an except handler's <c>as</c> clause binds. Called where the
    /// checker binds it, so the binding is known whether or not the handler body reads it.
    /// </summary>
    public void SetExceptHandlerSymbol(ExceptHandler handler, VariableSymbol symbol)
    {
        Put(_exceptHandlerSymbols, handler, symbol);
    }

    /// <inheritdoc/>
    public VariableSymbol? GetExceptHandlerSymbol(ExceptHandler handler)
    {
        return _exceptHandlerSymbols.TryGetValue(handler, out var symbol) ? symbol : null;
    }

    /// <summary>
    /// Records the variable symbol a parameter binds. Called where the checker defines it, so the
    /// binding is reachable from the declaration node whether or not the body reads the parameter.
    /// </summary>
    public void SetParameterSymbol(Parameter parameter, VariableSymbol symbol)
    {
        Put(_parameterSymbols, parameter, symbol);
    }

    /// <inheritdoc/>
    public VariableSymbol? GetParameterSymbol(Parameter parameter)
    {
        return _parameterSymbols.TryGetValue(parameter, out var symbol) ? symbol : null;
    }

    /// <summary>Records the variable symbol a walrus expression binds (#1560 R2).</summary>
    public void SetWalrusSymbol(WalrusExpression walrus, VariableSymbol symbol)
        => Put(_walrusSymbols, walrus, symbol);

    /// <summary>The variable symbol a walrus expression binds, or null when unchecked.</summary>
    public VariableSymbol? GetWalrusSymbol(WalrusExpression walrus)
        => _walrusSymbols.GetValueOrDefault(walrus);

    /// <summary>Records the variable symbol an inline <c>out name: T</c> argument binds (#1560 R3).</summary>
    public void SetInlineOutSymbol(ModifiedArgument argument, VariableSymbol symbol)
        => Put(_inlineOutSymbols, argument, symbol);

    /// <summary>The variable symbol an inline <c>out</c> argument binds, or null when unchecked.</summary>
    public VariableSymbol? GetInlineOutSymbol(ModifiedArgument argument)
        => _inlineOutSymbols.GetValueOrDefault(argument);

    /// <summary>
    /// Records the outer binding one name of a <c>global</c> / <c>nonlocal</c> statement declares
    /// (N6, plan-074752 A8), and the name's extent as a reference to it: the declaration line is an
    /// occurrence of the binding, which rename must rewrite with every read and store.
    /// </summary>
    public void SetDeclaredNameSymbol(DeclaredName declaredName, Symbol symbol)
    {
        Put(_declaredNameSymbols, declaredName, symbol);
        if (declaredName.Span is { } span)
            RecordReference(symbol, span, declaredName.LineStart, declaredName.ColumnStart, declaredName);
    }

    /// <inheritdoc/>
    public Symbol? GetDeclaredNameSymbol(DeclaredName declaredName)
        => _declaredNameSymbols.GetValueOrDefault(declaredName);

    /// <summary>
    /// Records the names a function or accessor body declares <c>global</c> / <c>nonlocal</c>
    /// (plan-4f7aad D1), keyed on the declaring <see cref="FunctionDef"/>, <see cref="PropertyDef"/>
    /// or <see cref="EventDef"/>.
    /// </summary>
    internal void SetN6BodyDeclarations(Statement declaringBody, N6BodyDeclarations declarations)
        => Put(_n6BodyDeclarations, declaringBody, declarations);

    /// <summary>Records the names a property observer's body declares (plan-4f7aad D1).</summary>
    internal void SetN6BodyDeclarations(PropertyObserver observer, N6BodyDeclarations declarations)
        => Put(_n6BodyDeclarations, observer, declarations);

    /// <summary>
    /// The names a function or accessor body declares <c>global</c> / <c>nonlocal</c>, recorded
    /// before any body is checked (plan-4f7aad D1); null when the body declares none.
    /// </summary>
    internal N6BodyDeclarations? GetN6BodyDeclarations(Statement declaringBody)
        => _n6BodyDeclarations.GetValueOrDefault(declaringBody);

    /// <summary>The names a property observer's body declares (plan-4f7aad D1); null when none.</summary>
    internal N6BodyDeclarations? GetN6BodyDeclarations(PropertyObserver observer)
        => _n6BodyDeclarations.GetValueOrDefault(observer);

    /// <summary>
    /// Whether an inline <c>out</c> argument's binding has a resolved type on its symbol: its
    /// annotation, or for <c>auto</c> / <c>out let</c> the callee's resolved, substituted parameter
    /// type the checker wrote back (#1675). plan-775c50 D6: the emitter declares such a binding by
    /// that type before a call emitted once per arm, and has no declaration without one.
    /// </summary>
    public bool HasResolvedInlineOutType(ModifiedArgument argument)
        => GetInlineOutSymbol(argument)?.Type is { } type && type is not UnknownType;

    /// <summary>
    /// Records that <paramref name="rebinding"/> replaced <paramref name="predecessor"/> — the same
    /// variable, rebound. Called from the checker where both are in hand and the scope is alive.
    /// </summary>
    public void SetRebindingPredecessor(VariableSymbol rebinding, VariableSymbol predecessor)
    {
        Put(_rebindingPredecessors, rebinding, predecessor);
    }

    /// <summary>
    /// The binding <paramref name="variable"/> was DECLARED as — the root of its rebinding chain, or
    /// itself when it was never rebound. Predecessor lookups only, so a store check costs one walk
    /// up the chain rather than <see cref="GetBindingChain"/>'s forward scan (#1706).
    /// </summary>
    public VariableSymbol GetRootBinding(VariableSymbol variable)
    {
        // A binding never rebound answers at once: `Count` locks every stripe of the map.
        if (!_rebindingPredecessors.TryGetValue(variable, out var root))
            return variable;

        // The first link is taken; the guard (against a cycle the checker never records) allows `Count` more.
        var guard = _rebindingPredecessors.Count;
        while (_rebindingPredecessors.TryGetValue(root, out var previous) && guard-- > 0)
            root = previous;
        return root;
    }

    /// <inheritdoc/>
    public IReadOnlyList<VariableSymbol> GetBindingChain(Symbol symbol)
    {
        if (symbol is not VariableSymbol variable)
            return System.Array.Empty<VariableSymbol>();

        if (_rebindingPredecessors.IsEmpty)
            return new[] { variable };

        // Back to the root binding. The guard is against a cycle the checker should never record;
        // a malformed chain must not hang the language server.
        var root = variable;
        var guard = _rebindingPredecessors.Count + 1;
        while (_rebindingPredecessors.TryGetValue(root, out var previous) && guard-- > 0)
            root = previous;

        // Forward from the root. Successors are found by scanning, which is cheap: the map holds
        // one entry per rebinding in the compilation and chains are a handful of links.
        var chain = new List<VariableSymbol> { root };
        var current = root;
        while (guard-- > 0)
        {
            var next = _rebindingPredecessors
                .FirstOrDefault(kvp => ReferenceEquals(kvp.Value, current)).Key;

            if (next == null)
                break;

            chain.Add(next);
            current = next;
        }

        return chain;
    }

    /// <summary>
    /// Every binding whose rebinding chain has <paramref name="root"/> as its root (<see cref="GetRootBinding"/>): the root
    /// and every rebinding of it, direct or through another. The chain is a tree — two stores under one <c>global x</c>
    /// are two successors of one binding — of which <see cref="GetBindingChain"/> follows one branch.
    /// </summary>
    internal IReadOnlySet<VariableSymbol> GetRebindingTree(VariableSymbol root)
    {
        var tree = new HashSet<VariableSymbol>(ReferenceEqualityComparer.Instance) { root };
        foreach (var rebinding in _rebindingPredecessors.Keys)
        {
            if (ReferenceEquals(GetRootBinding(rebinding), root))
                tree.Add(rebinding);
        }

        return tree;
    }

    public void SetTargetBinding(Node node, TargetBinding binding)
        => Put(_targetBindings, node, binding);

    public TargetBinding? GetTargetBinding(Node node)
        => _targetBindings.GetValueOrDefault(node);

    /// <inheritdoc/>
    public Symbol? GetDeclaredStoreBinding(Node storeTarget)
        => GetTargetBinding(storeTarget)?.Writes;

    /// <summary>
    /// Records the symbol a function definition declares. Called where the checker resolves it, so
    /// a nested definition nothing calls is still reachable from its declaration node.
    /// </summary>
    public void SetFunctionDeclarationSymbol(FunctionDef definition, FunctionSymbol symbol)
    {
        Put(_functionDeclarationSymbols, definition, symbol);
    }

    /// <inheritdoc/>
    public FunctionSymbol? GetFunctionDeclarationSymbol(FunctionDef definition)
    {
        return _functionDeclarationSymbols.TryGetValue(definition, out var symbol) ? symbol : null;
    }

    /// <summary>
    /// Records how an equality binary operation (<c>==</c>/<c>!=</c>) should be lowered by codegen.
    /// Only set when the strategy is not the default <see cref="BinaryOpLowering.NativeOperator"/>;
    /// the absence of an entry means codegen should emit a native C# operator.
    /// </summary>
    public void SetBinaryOpLowering(Expression binaryOp, BinaryOpLowering lowering)
    {
        Put(_binaryOpLowerings, binaryOp, lowering);
    }

    /// <summary>
    /// Gets the lowering strategy for an equality binary operation.
    /// Returns <see cref="BinaryOpLowering.NativeOperator"/> when no override was recorded.
    /// </summary>
    /// <remarks>
    /// Lowering-input only (E2 #1056): the lowering pass reads this to build
    /// <c>IrEqualityComparison.Strategy</c>; code generation reads the IR, never this accessor.
    /// Renamed with the <c>ForIr</c> suffix so nothing in <c>CodeGen/</c> can bind it.
    /// </remarks>
    public BinaryOpLowering GetBinaryOpLoweringForIr(Expression binaryOp)
    {
        return _binaryOpLowerings.TryGetValue(binaryOp, out var lowering)
            ? lowering
            : BinaryOpLowering.NativeOperator;
    }

    /// <summary>
    /// Records how an expression in a truthiness context should be lowered by codegen (#1558).
    /// Called by the TypeChecker at every truth position (if, while, and/or/not, assert, ternary,
    /// comprehension filter, match guard) so the emitter reads the tag and never re-derives it.
    /// </summary>
    public void SetTruthinessLowering(Expression expr, TruthinessLowering lowering)
    {
        Put(_truthinessLowerings, expr, lowering);
    }

    /// <summary>
    /// Gets the truthiness lowering for an expression, or <c>null</c> if none was recorded.
    /// </summary>
    public TruthinessLowering? GetTruthinessLowering(Expression expr)
    {
        return _truthinessLowerings.TryGetValue(expr, out var lowering) ? lowering : null;
    }

    /// <summary>
    /// Records how an index access (<c>obj[index]</c>) should be lowered by codegen.
    /// Only set when the strategy is not the default <see cref="IndexAccessLowering.Native"/>;
    /// the absence of an entry means codegen should emit a native C# element access.
    /// </summary>
    public void SetIndexAccessLowering(Expression indexAccess, IndexAccessLowering lowering)
    {
        Put(_indexAccessLowerings, indexAccess, lowering);
    }

    public void SetMultiAxisAccessLowering(Expression multiAxis, MultiAxisAccessLowering lowering)
    {
        Put(_multiAxisAccessLowerings, multiAxis, lowering);
    }

    public MultiAxisAccessLowering? GetMultiAxisAccessLowering(Expression multiAxis)
    {
        return _multiAxisAccessLowerings.TryGetValue(multiAxis, out var lowering) ? lowering : null;
    }

    public void SetOperatorLowering(Node node, OperatorLowering lowering)
    {
        Put(_operatorLowerings, node, lowering);
    }

    /// <summary>
    /// Gets the operator lowering recorded for <paramref name="node"/> (a <c>BinaryOp</c>, a
    /// <c>UnaryOp</c>, an augmented or <c>??=</c> <c>Assignment</c> or a super operator
    /// <c>FunctionCall</c>), or
    /// <c>null</c> when none was recorded (read as <see cref="OperatorLoweringKind.Native"/>).
    /// </summary>
    /// <remarks>
    /// Lowering-input only (P82 tranche 3, #2443, plan-92249e D2): the lowering pass reads this to
    /// build the <c>IIrOperatorSite</c> nodes (<c>IrOperatorExpression</c>,
    /// <c>IrOperatorAssignment</c>, <c>IrEqualityComparison.Operator</c>,
    /// <c>IrOptionalStoreWrap.Operator</c>); code generation reads the IR, never this accessor. The
    /// other readers are semantic (the constant-eligibility validator and the checker's own
    /// read-modify-write of <c>NarrowTo</c>), both before any IR exists. Renamed with the
    /// <c>ForIr</c> suffix so nothing in <c>CodeGen/</c> can bind it.
    /// </remarks>
    public OperatorLowering? GetOperatorLoweringForIr(Node node)
    {
        return _operatorLowerings.TryGetValue(node, out var lowering) ? lowering : null;
    }

    public void SetIterationLowering(Expression iterator, IterationLowering lowering)
    {
        Put(_iterationLowerings, iterator, lowering);
    }

    public IterationLowering? GetIterationLowering(Expression iterator)
    {
        return _iterationLowerings.TryGetValue(iterator, out var lowering) ? lowering : null;
    }

    public void SetComparisonChainLowering(Expression chain, ComparisonChainLowering lowering)
    {
        Put(_comparisonChainLowerings, chain, lowering);
    }

    public ComparisonChainLowering? GetComparisonChainLowering(Expression chain)
    {
        return _comparisonChainLowerings.TryGetValue(chain, out var lowering) ? lowering : null;
    }

    /// <summary>
    /// Gets the lowering strategy for an index access.
    /// Returns <see cref="IndexAccessLowering.Native"/> when no override was recorded.
    /// </summary>
    /// <remarks>
    /// Lowering-input only (E2 #1056): the lowering pass reads this to build
    /// <c>IrIndexAccess.Strategy</c>; code generation reads the IR, never this accessor.
    /// Renamed with the <c>ForIr</c> suffix so nothing in <c>CodeGen/</c> can bind it.
    /// </remarks>
    public IndexAccessLowering GetIndexAccessLoweringForIr(Expression indexAccess)
    {
        return _indexAccessLowerings.TryGetValue(indexAccess, out var lowering)
            ? lowering
            : IndexAccessLowering.Native;
    }

    /// <summary>
    /// Records that the member access requires an interface cast on the receiver.
    /// Only set when the member is exclusively available through an explicitly-implemented interface.
    /// </summary>
    public void SetInterfaceCastLowering(Expression memberAccess, InterfaceCastLowering lowering)
    {
        Put(_interfaceCastLowerings, memberAccess, lowering);
    }

    /// <summary>
    /// Gets the interface cast lowering for a member access, or <c>null</c> when no cast is needed.
    /// </summary>
    public InterfaceCastLowering? GetInterfaceCastLowering(Expression memberAccess)
    {
        return _interfaceCastLowerings.TryGetValue(memberAccess, out var lowering) ? lowering : null;
    }

    /// <summary>
    /// Records the normalized <see cref="GenericReference"/> fact for a generic-reference index access
    /// (<c>callee[T, ...]</c>), produced by the GenericReferenceResolver. The emitter reads this to
    /// lower the reference by <see cref="GenericReference.Kind"/> without re-deriving the callee shape
    /// (Critical Rule 2 pattern (b); #1143).
    /// </summary>
    /// <summary>
    /// Records the type a member-access/index RECEIVER node denotes, for the emitter to spell the
    /// receiver of a static member from the recorded type rather than re-deriving it from the AST
    /// shape (Rule 2). Set by <c>ClassifyTypeDenotingReceiver</c> (#1817, #1864).
    /// </summary>
    public void SetDenotedType(Expression receiver, SemanticType type)
    {
        Put(_denotedTypes, receiver, type);
    }

    /// <summary>
    /// Gets the type a receiver denotes, or <c>null</c> when the node is not a recorded type-denoting
    /// receiver (the emitter then generates the receiver expression normally).
    /// </summary>
    public SemanticType? GetDenotedType(Expression receiver)
    {
        return _denotedTypes.TryGetValue(receiver, out var type) ? type : null;
    }

    public void SetGenericReference(Expression indexAccess, GenericReference reference)
    {
        Put(_genericReferences, indexAccess, reference);
    }

    /// <summary>
    /// Gets the normalized <see cref="GenericReference"/> fact for an index access, or <c>null</c> when
    /// the node is not a resolved generic reference (ordinary value indexing).
    /// </summary>
    public GenericReference? GetGenericReference(Expression indexAccess)
    {
        return _genericReferences.TryGetValue(indexAccess, out var reference) ? reference : null;
    }

    /// <summary>
    /// Records the original CLR method name resolved for a member access on a CLR-backed receiver,
    /// so codegen can preserve acronym casing without reflecting. Only set when a non-trivial CLR
    /// name was resolved.
    /// </summary>
    public void SetResolvedClrMemberName(Expression memberAccess, string clrName)
    {
        Put(_resolvedClrMemberNames, memberAccess, clrName);
    }

    /// <summary>
    /// Gets the original CLR method name resolved for a member access, or <c>null</c> when none was
    /// recorded (codegen then applies normal name mangling).
    /// </summary>
    /// <remarks>
    /// Lowering-input only (E2 #1056): the lowering pass reads this to build
    /// <c>IrMemberAccess.ResolvedClrMemberName</c>; code generation reads the IR, never this accessor.
    /// Renamed with the <c>ForIr</c> suffix so nothing in <c>CodeGen/</c> can bind it.
    /// </remarks>
    public string? GetResolvedClrMemberNameForIr(Expression memberAccess)
    {
        return _resolvedClrMemberNames.TryGetValue(memberAccess, out var name) ? name : null;
    }

    /// <summary>
    /// Records that a method-call member access must be emitted as a static extension-method call
    /// (<c>global::Ext.Method(receiver, args...)</c>) rather than the instance form. Set by the
    /// TypeChecker when a call resolves to a Sharpy extension method that a shadowing BCL instance
    /// method would otherwise capture (#1071, #1072, #1085).
    /// </summary>
    public void SetStaticExtensionDispatch(Expression memberAccess, StaticExtensionDispatch dispatch)
    {
        Put(_staticExtensionDispatches, memberAccess, dispatch);
    }

    /// <summary>
    /// Gets the static-extension dispatch decision for a method-call member access, or <c>null</c>
    /// when the call should emit as an ordinary instance-method invocation.
    /// </summary>
    /// <remarks>
    /// Lowering-input only (E2 #1056): the lowering pass reads this to build
    /// <c>IrMemberAccess.ExtensionDispatch</c>; code generation reads the IR, never this accessor.
    /// Renamed with the <c>ForIr</c> suffix so nothing in <c>CodeGen/</c> can bind it.
    /// </remarks>
    public StaticExtensionDispatch? GetStaticExtensionDispatchForIr(Expression memberAccess)
    {
        return _staticExtensionDispatches.TryGetValue(memberAccess, out var dispatch) ? dispatch : null;
    }

    /// <summary>
    /// Merges all entries from another SemanticInfo into this instance.
    /// Used to combine per-file SemanticInfo back into a project-level instance.
    /// </summary>
    /// <remarks>
    /// Each side-table is merged by its own loop. A key present in both instances must map to an
    /// equal value; a conflict throws <see cref="Diagnostics.SemanticInfoMergeConflictException"/>
    /// naming the table and the node instead of keeping whichever value arrived first (#2443, E2
    /// contract item 4). <c>_symbolReferences</c> is a bag union and cannot conflict.
    /// </remarks>
    public void MergeFrom(SemanticInfo other)
    {
        ThrowIfFrozen(nameof(MergeFrom), key: null);

        foreach (var kvp in other._expressionTypes)
            MergeEntry(_expressionTypes, kvp, other);

        foreach (var kvp in other._identifierSymbols)
            MergeEntry(_identifierSymbols, kvp, other);

        foreach (var kvp in other._declarationSymbols)
            MergeEntry(_declarationSymbols, kvp, other);

        foreach (var kvp in other._definitelyAssignedBareLocals)
            MergeEntry(_definitelyAssignedBareLocals, kvp, other);

        foreach (var kvp in other._runtimeCheckedReads)
            MergeEntry(_runtimeCheckedReads, kvp, other);

        foreach (var kvp in other._runtimeAssignedFlagLocals)
            MergeEntry(_runtimeAssignedFlagLocals, kvp, other);

        foreach (var kvp in other._callTargets)
            MergeEntry(_callTargets, kvp, other);

        foreach (var kvp in other._moduleAccessCrossingClassMembers)
            MergeEntry(_moduleAccessCrossingClassMembers, kvp, other);

        foreach (var kvp in other._classBodySiblingReads)
            MergeEntry(_classBodySiblingReads, kvp, other);

        foreach (var kvp in other._defaultInterfaceDispatches)
            MergeEntry(_defaultInterfaceDispatches, kvp, other);

        foreach (var kvp in other._clrPropertyCallLowerings)
            MergeEntry(_clrPropertyCallLowerings, kvp, other);

        foreach (var kvp in other._callableObjectDispatches)
            MergeEntry(_callableObjectDispatches, kvp, other);

        foreach (var kvp in other._functoolsPartialSpecs)
            MergeEntry(_functoolsPartialSpecs, kvp, other);

        foreach (var kvp in other._typeAnnotations)
            MergeEntry(_typeAnnotations, kvp, other);

        foreach (var kvp in other._narrowedExpressionTypes)
            MergeEntry(_narrowedExpressionTypes, kvp, other);

        foreach (var kvp in other._narrowedReadLowerings)
            MergeEntry(_narrowedReadLowerings, kvp, other);

        foreach (var kvp in other._narrowedReadPassThroughs)
            MergeEntry(_narrowedReadPassThroughs, kvp, other);

        foreach (var kvp in other._sequenceMaterializations)
            MergeEntry(_sequenceMaterializations, kvp, other);

        foreach (var kvp in other._argumentSlotCasts)
            MergeEntry(_argumentSlotCasts, kvp, other);

        foreach (var kvp in other._membershipNeedleBindings)
            MergeEntry(_membershipNeedleBindings, kvp, other);

        foreach (var kvp in other._asyncGuardedUses)
            MergeEntry(_asyncGuardedUses, kvp, other);

        foreach (var kvp in other._importRequirements)
            MergeEntry(_importRequirements, kvp, other, SequenceValueComparer<ModuleLayout>.Instance);

        foreach (var kvp in other._charMaterializations)
            MergeEntry(_charMaterializations, kvp, other);

        foreach (var kvp in other._receiverUnwraps)
            MergeEntry(_receiverUnwraps, kvp, other);

        foreach (var kvp in other._typeTestTypes)
            MergeEntry(_typeTestTypes, kvp, other);

        foreach (var kvp in other._loopTransferTargets)
            MergeEntry(_loopTransferTargets, kvp, other);

        foreach (var kvp in other._matchHostsLoopTransfer)
            MergeEntry(_matchHostsLoopTransfer, kvp, other);

        foreach (var kvp in other._matchNeedsUnreachableDefault)
            MergeEntry(_matchNeedsUnreachableDefault, kvp, other);

        foreach (var kvp in other._matchArmLowerings)
            MergeEntry(_matchArmLowerings, kvp, other);

        foreach (var kvp in other._inferredTypeArguments)
            MergeEntry(_inferredTypeArguments, kvp, other, SequenceValueComparer<SemanticType>.Instance);

        foreach (var kvp in other._memberAccessResolutions)
            MergeEntry(_memberAccessResolutions, kvp, other);

        foreach (var kvp in other._moduleMemberResolutions)
            MergeEntry(_moduleMemberResolutions, kvp, other);

        foreach (var kvp in other._generatorFunctions)
            MergeEntry(_generatorFunctions, kvp, other);

        foreach (var kvp in other._eventAccessNodes)
            MergeEntry(_eventAccessNodes, kvp, other);

        foreach (var kvp in other._typeReferenceNodes)
            MergeEntry(_typeReferenceNodes, kvp, other);

        foreach (var kvp in other._literalDerivedStrings)
            MergeEntry(_literalDerivedStrings, kvp, other);

        foreach (var kvp in other._pyDunderNameReads)
            MergeEntry(_pyDunderNameReads, kvp, other);

        foreach (var kvp in other._conditionalBranchNarrowing)
            MergeEntry(_conditionalBranchNarrowing, kvp, other);

        foreach (var kvp in other._integerConstantCasts)
            MergeEntry(_integerConstantCasts, kvp, other);

        foreach (var kvp in other._nullConditionalOptionalWraps)
            MergeEntry(_nullConditionalOptionalWraps, kvp, other);

        foreach (var kvp in other._typeFactoryArguments)
            MergeEntry(_typeFactoryArguments, kvp, other);

        foreach (var kvp in other._interpolationLowerings)
            MergeEntry(_interpolationLowerings, kvp, other);

        foreach (var kvp in other._enumMemberAccessLowerings)
            MergeEntry(_enumMemberAccessLowerings, kvp, other);

        foreach (var kvp in other._checkedAttributeArguments)
            MergeEntry(_checkedAttributeArguments, kvp, other);

        foreach (var kvp in other._moduleLayouts)
            MergeEntry(_moduleLayouts, kvp, other);

        foreach (var kvp in other._fromImportBoundNames)
            MergeEntry(_fromImportBoundNames, kvp, other, SequenceValueComparer<FromImportBoundName>.Instance);

        foreach (var kvp in other._patternUnionCases)
            MergeEntry(_patternUnionCases, kvp, other);

        foreach (var kvp in other._unionCaseConstructions)
            MergeEntry(_unionCaseConstructions, kvp, other);

        foreach (var kvp in other._patternMemberAccessResolutions)
            MergeEntry(_patternMemberAccessResolutions, kvp, other);

        foreach (var kvp in other._patternConstants)
            MergeEntry(_patternConstants, kvp, other);

        foreach (var kvp in other._patternTypes)
            MergeEntry(_patternTypes, kvp, other);

        foreach (var kvp in other._patternCoverage)
            MergeEntry(_patternCoverage, kvp, other);

        foreach (var kvp in other._errorRecoveryNodes)
            MergeEntry(_errorRecoveryNodes, kvp, other);

        foreach (var kvp in other._errorRecoveryAnnotations)
            MergeEntry(_errorRecoveryAnnotations, kvp, other);

        foreach (var kvp in other._contextManagerLowerings)
            MergeEntry(_contextManagerLowerings, kvp, other);

        foreach (var kvp in other._withItemSymbols)
            MergeEntry(_withItemSymbols, kvp, other);

        foreach (var kvp in other._exceptHandlerSymbols)
            MergeEntry(_exceptHandlerSymbols, kvp, other);

        foreach (var kvp in other._parameterSymbols)
            MergeEntry(_parameterSymbols, kvp, other);

        foreach (var kvp in other._walrusSymbols)
            MergeEntry(_walrusSymbols, kvp, other);

        foreach (var kvp in other._inlineOutSymbols)
            MergeEntry(_inlineOutSymbols, kvp, other);

        foreach (var kvp in other._declaredNameSymbols)
            MergeEntry(_declaredNameSymbols, kvp, other);

        foreach (var kvp in other._n6BodyDeclarations)
            MergeEntry(_n6BodyDeclarations, kvp, other);

        foreach (var kvp in other._rebindingPredecessors)
            MergeEntry(_rebindingPredecessors, kvp, other);

        foreach (var kvp in other._functionDeclarationSymbols)
            MergeEntry(_functionDeclarationSymbols, kvp, other);

        foreach (var kvp in other._binaryOpLowerings)
            MergeEntry(_binaryOpLowerings, kvp, other);

        foreach (var kvp in other._truthinessLowerings)
            MergeEntry(_truthinessLowerings, kvp, other);

        foreach (var kvp in other._indexAccessLowerings)
            MergeEntry(_indexAccessLowerings, kvp, other);

        foreach (var kvp in other._multiAxisAccessLowerings)
            MergeEntry(_multiAxisAccessLowerings, kvp, other);

        foreach (var kvp in other._operatorLowerings)
            MergeEntry(_operatorLowerings, kvp, other);

        foreach (var kvp in other._iterationLowerings)
            MergeEntry(_iterationLowerings, kvp, other);

        foreach (var kvp in other._comparisonChainLowerings)
            MergeEntry(_comparisonChainLowerings, kvp, other);

        foreach (var kvp in other._denotedTypes)
            MergeEntry(_denotedTypes, kvp, other);

        foreach (var kvp in other._genericReferences)
            MergeEntry(_genericReferences, kvp, other);

        foreach (var kvp in other._constructorReferenceLowerings)
            MergeEntry(_constructorReferenceLowerings, kvp, other);

        foreach (var kvp in other._callableReferenceLowerings)
            MergeEntry(_callableReferenceLowerings, kvp, other);

        foreach (var kvp in other._typeCoercionLowerings)
            MergeEntry(_typeCoercionLowerings, kvp, other);

        foreach (var kvp in other._iterableProjections)
            MergeEntry(_iterableProjections, kvp, other);

        foreach (var kvp in other._resolvedClrMemberNames)
            MergeEntry(_resolvedClrMemberNames, kvp, other);

        foreach (var kvp in other._staticExtensionDispatches)
            MergeEntry(_staticExtensionDispatches, kvp, other);

        // Generator bindings are populated per-file during type checking (TypeChecker.Definitions)
        // but read from the merged project SemanticInfo by the generator sub-pipeline
        // (ProjectCompiler.Generators). Without this merge they are silently dropped and no source
        // generator runs (#1042).
        foreach (var kvp in other._generatorBindings)
            MergeEntry(_generatorBindings, kvp, other, SequenceValueComparer<GeneratorBinding>.Instance);

        foreach (var kvp in other._generatedStatements)
            MergeEntry(_generatedStatements, kvp, other);

        foreach (var kvp in other._bracketAttributeResolvedNamespaces)
            MergeEntry(_bracketAttributeResolvedNamespaces, kvp, other);

        foreach (var kvp in other._calleeRoutings)
            MergeEntry(_calleeRoutings, kvp, other);

        foreach (var kvp in other._calleeAliasTargetNames)
            MergeEntry(_calleeAliasTargetNames, kvp, other);

        foreach (var kvp in other._returnLowerings)
            MergeEntry(_returnLowerings, kvp, other);

        foreach (var kvp in other._statementLowerings)
            MergeEntry(_statementLowerings, kvp, other);

        foreach (var kvp in other._sliceLowerings)
            MergeEntry(_sliceLowerings, kvp, other);

        foreach (var kvp in other._interfaceCastLowerings)
            MergeEntry(_interfaceCastLowerings, kvp, other);

        foreach (var kvp in other._targetBindings)
            MergeEntry(_targetBindings, kvp, other);

        foreach (var (symbol, refs) in other._symbolReferences)
        {
            var bag = _symbolReferences.GetOrAdd(symbol, static _ => new ConcurrentBag<SymbolReference>());
            foreach (var reference in refs)
            {
                bag.Add(reference);
            }
        }
    }

    /// <summary>
    /// Copies one side-table entry from <paramref name="source"/> into <paramref name="table"/>. A key
    /// already present must hold an equal value (by <paramref name="comparer"/>, else the value
    /// type's default equality); a different value throws rather than being dropped (#2443).
    /// </summary>
    private static void MergeEntry<TKey, TValue>(
        ConcurrentDictionary<TKey, TValue> table, KeyValuePair<TKey, TValue> entry, SemanticInfo source,
        IEqualityComparer<TValue>? comparer = null,
        [CallerArgumentExpression(nameof(table))] string tableName = "")
        where TKey : notnull
    {
        var existing = table.GetOrAdd(entry.Key, entry.Value);
        if ((comparer ?? EqualityComparer<TValue>.Default).Equals(existing, entry.Value))
            return;

        throw new Diagnostics.SemanticInfoMergeConflictException(
            tableName, DescribeKey(entry.Key, source.CurrentFilePath), existing, entry.Value);
    }

    /// <summary>
    /// Element-wise equality for the list-valued side-tables, whose per-file and project copies are
    /// distinct list instances even when they record the same fact.
    /// </summary>
    private sealed class SequenceValueComparer<T> :
        IEqualityComparer<List<T>>, IEqualityComparer<IReadOnlyList<T>>
    {
        public static readonly SequenceValueComparer<T> Instance = new();

        public bool Equals(List<T>? x, List<T>? y) => SequenceEquals(x, y);
        public bool Equals(IReadOnlyList<T>? x, IReadOnlyList<T>? y) => SequenceEquals(x, y);
        public int GetHashCode(List<T> obj) => obj.Count;
        public int GetHashCode(IReadOnlyList<T> obj) => obj.Count;

        private static bool SequenceEquals(IReadOnlyList<T>? x, IReadOnlyList<T>? y)
            => ReferenceEquals(x, y) || (x != null && y != null && x.SequenceEqual(y));
    }

    // === Symbol Reference Tracking ===

    private void RecordReference(Symbol symbol, Node node)
    {
        ThrowIfFrozen(nameof(_symbolReferences), node);
        if (node.Span == null)
            return;

        RecordReference(symbol, node.Span.Value, node.LineStart, node.ColumnStart, node);
    }

    /// <summary>The one reference recorder: a location by its span and 1-based start.</summary>
    private void RecordReference(Symbol symbol, Text.TextSpan span, int line, int column, object key)
    {
        ThrowIfFrozen(nameof(_symbolReferences), key);
        var reference = new SymbolReference(CurrentFilePath, span, line, column);
        var bag = _symbolReferences.GetOrAdd(symbol, static _ => new ConcurrentBag<SymbolReference>());

        // A symbol's reference set holds each LOCATION once. Two distinct spellings never share a
        // span, so this can only drop a re-record of the SAME spelling — which the annotation cache
        // used to prevent by accident (a cached annotation returns before it reaches here) and which
        // therefore reappeared wherever the cache is off or the resolution runs on a derived copy of
        // the node: `o as? C` resolves both a modifier-stripped copy and the target itself, and
        // counted the one spelling twice. Rename applies an edit per reference, so a duplicate is a
        // duplicate edit (#1263).
        foreach (var existing in bag)
        {
            if (existing == reference)
                return;
        }

        bag.Add(reference);
    }

    /// <summary>
    /// Gets all recorded reference locations for a symbol.
    /// Returns an empty list if no references have been recorded.
    /// </summary>
    public IReadOnlyList<SymbolReference> GetReferences(Symbol symbol)
    {
        return _symbolReferences.TryGetValue(symbol, out var bag)
            ? bag.ToArray()
            : Array.Empty<SymbolReference>();
    }

    /// <inheritdoc/>
    public IReadOnlyList<SymbolReference> FindReferencesBySymbolIdentity(string symbolName, string? declaringFilePath)
    {
        foreach (var (symbol, refs) in _symbolReferences)
        {
            if (symbol.Name == symbolName &&
                string.Equals(symbol.DeclaringFilePath, declaringFilePath, StringComparison.Ordinal))
            {
                return refs.ToArray();
            }
        }
        return Array.Empty<SymbolReference>();
    }

    /// <inheritdoc/>
    public Symbol? FindSymbolByDeclaration(string name, int line, int column)
    {
        foreach (var symbol in _symbolReferences.Keys)
        {
            if (symbol.Name == name
                && symbol.DeclarationLine == line
                && symbol.DeclarationColumn == column)
            {
                return symbol;
            }
        }

        foreach (var symbol in _identifierSymbols.Values)
        {
            if (symbol.Name == name
                && symbol.DeclarationLine == line
                && symbol.DeclarationColumn == column)
            {
                return symbol;
            }
        }

        if (_symbolTable != null)
        {
            foreach (var symbol in _symbolTable.GetAllModuleScopeSymbols())
            {
                if (symbol.Name == name
                    && symbol.DeclarationLine == line
                    && symbol.DeclarationColumn == column)
                {
                    return symbol;
                }
            }
        }

        return null;
    }
}

/// <summary>
/// Records a single location where a symbol is referenced.
/// </summary>
public record SymbolReference(string? FilePath, Text.TextSpan Span, int Line, int Column);

/// <summary>
/// Describes how a with-item's context expression implements the context manager protocol.
/// Used by codegen to decide between C# using statements and explicit Enter/Exit calls.
/// </summary>
public enum ContextManagerKind
{
    /// <summary>Implements IDisposable — use C# using statement.</summary>
    Disposable,

    /// <summary>Implements __enter__/__exit__ dunder protocol — emit Enter()/Exit() calls.</summary>
    DunderProtocol,

    /// <summary>Implements IAsyncDisposable — use C# await using statement.</summary>
    AsyncDisposable,

    /// <summary>Implements __aenter__/__aexit__ async dunder protocol — emit AenterAsync()/AexitAsync() calls.</summary>
    AsyncDunderProtocol
}

/// <summary>
/// Describes whether a context manager's __exit__/__aexit__ can suppress exceptions.
/// </summary>
public enum ContextManagerExitShape
{
    /// <summary>1-parameter __exit__(self) or IDisposable — never suppresses.</summary>
    Simple,

    /// <summary>
    /// The suppression-capable form, <c>__exit__(self, exc_type, exc_val, exc_tb) -&gt; bool</c>.
    /// This is the ONE name for the shape: SPY0703 and its explanation say "suppression-capable"
    /// too, and name the alternative as "the non-suppressing form `__exit__(self) -> None`".
    /// </summary>
    SuppressionCapable
}

/// <summary>
/// Materialized lowering fact for a with-item's context manager. Carries the protocol kind,
/// the exit shape (1-param vs suppression-capable), and the resolved __exit__/__aexit__ method
/// symbol so the emitter never inspects the type symbol directly (Rule 2).
/// </summary>
/// <param name="Kind">The context manager protocol (IDisposable, dunder, async variants).</param>
/// <param name="ExitShape">Whether the __exit__ can suppress exceptions.</param>
/// <param name="ExitMethod">The resolved __exit__/__aexit__ FunctionSymbol, or null for IDisposable.</param>
public sealed record ContextManagerLowering(
    ContextManagerKind Kind,
    ContextManagerExitShape ExitShape,
    FunctionSymbol? ExitMethod);

/// <summary>
/// The accessor codegen applies when reading a narrowed value at a specific read site. Each kind maps
/// to one emitter transformation, so the emitter switches on the tag alone and never re-derives
/// narrowing flow (#1081, Critical Rule 2 pattern (b)).
/// </summary>
public enum NarrowedReadKind
{
    /// <summary>Sharpy <c>T?</c> (<see cref="OptionalType"/>) narrowed to <c>T</c> — emit <c>.Unwrap()</c>.</summary>
    UnwrapOptional,

    /// <summary>Value-type <c>T | None</c> (<see cref="NullableType"/> <c>{IsValueType: true}</c>) — emit <c>.Value</c>.</summary>
    NullableValue,

    /// <summary>Reference-type <c>T | None</c> (<see cref="NullableType"/>) — emit the null-forgiving <c>!</c>.</summary>
    NullForgiving,

    /// <summary>isinstance narrowing — emit a parenthesized cast to <see cref="NarrowedReadLowering.CastTarget"/>.</summary>
    Cast
}

/// <summary>
/// The exact accessor codegen must apply at a narrowed read site, materialized per read node by the
/// TypeChecker (#1081). Node-keyed <see cref="SemanticInfo"/> record (Critical Rule 2 pattern (b)); the
/// emitter looks it up and applies the accessor without re-deriving narrowing origins.
/// </summary>
/// <param name="Kind">Which accessor to apply.</param>
/// <param name="CastTarget">
/// The target type for a <see cref="NarrowedReadKind.Cast"/> lowering (the emitter maps it to syntax and
/// routes builtin collections through the non-generic-interface rule, #912); <c>null</c> for all other kinds.
/// </param>
public sealed record NarrowedReadLowering(NarrowedReadKind Kind, SemanticType? CastTarget = null);

/// <summary>
/// An admitted bare read of a class-body sibling from a position that is not a method body (P21h D8,
/// R-JJ; #2384) — <c>b: int = s</c> beside <c>@static s: int = 2</c>, a property default reading a
/// <c>@static</c> property, a <c>const</c> initializer emitted <c>static readonly</c>. Node-keyed
/// <see cref="SemanticInfo"/> fact (Critical Rule 2 pattern (b)) decided by
/// <c>TypeChecker.TryResolveClassBodySiblingRead</c>; the emitter writes the member's C# name bare,
/// the shape a const read already emits (<c>public int B = K;</c>), which C# resolves in the
/// initializer.
/// </summary>
/// <param name="OwnerName">The type whose body declares the member (the enclosing type or a base).</param>
/// <param name="MemberCSharpName">The C# name the member is declared under.</param>
public sealed record ClassBodySiblingRead(string OwnerName, string MemberCSharpName);

/// <summary>
/// The unwrap codegen applies to a protocol-route RECEIVER before the route's own lowering runs
/// (#1792). Node-keyed <see cref="SemanticInfo"/> fact (Critical Rule 2 pattern (b)) decided by
/// <c>TypeChecker.ProtocolReceiver</c>.
/// </summary>
public enum ReceiverUnwrapKind
{
    /// <summary>
    /// The receiver is a loose <c>T | None</c> whose payload is a C# value type (<c>bytes</c>, a
    /// tuple, a CLR struct), so the emitted receiver is <c>Nullable&lt;T&gt;</c> and the route's
    /// lowering needs the payload: emit <c>.Value</c>. Per spec the loose family dereferences
    /// without a check, so a <c>None</c> receiver raises at runtime exactly as a reference payload's
    /// null dereference does.
    /// </summary>
    NullableValue
}

/// <summary>
/// The exact unwrap codegen must apply at a protocol-route receiver, materialized per receiver node
/// by the TypeChecker (#1792). The emitter looks it up in its expression choke point and applies it
/// without re-deriving what the receiver's wrapper is.
/// </summary>
/// <param name="Kind">Which unwrap to apply.</param>
public sealed record ReceiverUnwrapLowering(ReceiverUnwrapKind Kind);

/// <summary>
/// How codegen converts a value whose emitted C# type is char-based into the Sharpy <c>str</c> its
/// semantic type claims (#1291). Sharpy has no char type — a CLR <c>char</c> is a one-character
/// <c>str</c> at the surface, which is also what Python means by <c>s[0]</c>.
/// </summary>
/// <remarks>
/// The conversion is recorded on the expression that PRODUCES the char, not on the positions that
/// consume it. That is what makes the fix complete rather than per-position: the reported repro alone
/// reached a <c>str</c> annotation, a <c>list()</c> conversion, a slice, a parameter and a
/// <c>return</c>, and each is ordinary str handling once the producer hands back a string.
/// </remarks>
public enum CharMaterializationKind
{
    /// <summary>A scalar <c>char</c> — emit <c>.ToString()</c>.</summary>
    Scalar,

    /// <summary>
    /// A <c>char[]</c> — emit an <c>Array.ConvertAll</c> to <c>string[]</c> of one-character strings.
    /// The copy is deliberate and unavoidable: a <c>string[]</c> view of a <c>char[]</c> does not
    /// exist, so unlike the CLR-sequence materialization next door there is no aliasing alternative
    /// to weigh.
    /// </summary>
    Array,

    /// <summary>
    /// An <c>IEnumerable&lt;char&gt;</c> — emit an <c>Enumerable.Select</c> to
    /// <c>IEnumerable&lt;string&gt;</c> of one-character strings (#1401).
    /// <para>
    /// This is the element half of the CLR-sequence materialization next door, not a replacement for
    /// it: the projection re-represents the elements and #1251's rule still wraps the result in the
    /// Sharpy collection, in that order — which is exactly the order
    /// <c>RoslynEmitter.GenerateExpression</c> applies the two facts in. Lazy by construction, so a
    /// value that never lands in a collection slot pays nothing but the <c>Select</c>.
    /// </para>
    /// </summary>
    Sequence,

    /// <summary>
    /// The REVERSE direction (#1402): a one-character <c>str</c> literal bound to a CLR <c>char</c>
    /// parameter — emit the C# character literal (<c>"a"</c> → <c>'a'</c>).
    /// <para>
    /// Recorded on the ARGUMENT rather than on a producer, because a <c>str</c> going IN has no
    /// char-producing expression to key on: the fact lives on the parameter and is decided at the
    /// call seam. Only a single-character LITERAL carries it — a computed <c>str</c> and a
    /// multi-character literal are refused, because taking the first character would be Sharpy
    /// inventing a truncation .NET never asked for.
    /// </para>
    /// </summary>
    Literal
}

/// <summary>
/// A pattern's resolved union case plus the scrutinee union's substituted type-argument vector.
/// Stored as one value so the case symbol and the vector the emitter needs to spell the closed case
/// type cannot drift apart (#1703, Decision 4). <see cref="ParentTypeArgs"/> is null for a non-generic
/// union.
/// </summary>
public sealed record PatternUnionCaseResolution(
    TypeSymbol CaseSymbol,
    IReadOnlyList<SemanticType>? ParentTypeArgs);

/// <summary>
/// A call's resolved union case CONSTRUCTION: the union the case belongs to and the case itself.
/// The construction twin of <see cref="PatternUnionCaseResolution"/> — recorded by the checker for
/// every callee spelling it accepts as a case constructor, so the emitter spells
/// <c>new &lt;union&gt;.&lt;case&gt;(…)</c> from ONE fact rather than re-deriving the union from the callee's
/// shape and missing the module-qualified spelling (#1674, #1907).
/// </summary>
public sealed record UnionCaseConstruction(
    TypeSymbol UnionSymbol,
    TypeSymbol CaseSymbol);

/// <summary>
/// The type a type operand tests, materialized per operand node by the TypeChecker's classifier
/// (#1207, #1213). A type fact (R-MX), node-keyed in <see cref="SemanticInfo"/> (Critical Rule 2
/// pattern (b)).
/// <para>
/// The classifier is the single authority on what the operand denotes: shapes it cannot resolve to
/// one closed type are rejected at semantic time (SPY0344, SPY0345), so no unresolvable operand
/// reaches codegen. <see cref="TestType"/> is also what the narrowing resolvers narrow to, which is
/// what makes the emitted test and the narrowed type agree by construction rather than by two
/// parallel derivations.
/// </para>
/// </summary>
/// <param name="TestType">The resolved closed type the operand denotes — also the narrowing target.
/// For an <c>except</c> alternation, the common base the clause binds at.</param>
/// <param name="Alternatives">
/// <b><c>except</c> clauses only.</b> The individual exception types of <c>except (A, B) as e:</c>,
/// in written order; <c>null</c> for every other operand. C# has no multi-type catch, so the clause
/// binds at the single <paramref name="TestType"/> and discriminates with a filter over these:
/// <c>catch (Base e) when (e is A || e is B)</c> (#1235). The isinstance tuple form denotes
/// <c>tuple[A, B]</c> (#1532) — one closed type — so only an <c>except</c> binding records a list.
/// </param>
/// <param name="BareSpellingShadowed">
/// Whether the operand's bare name bound <see cref="TestType"/> by yielding past a same-named nested
/// type of a type enclosing the operand (<see cref="NameResolution.YieldedType"/>; plan-777361 D4,
/// ruling A). C# looks a bare name up through the enclosing types' nested types first, so at this site
/// the short spelling names that nested type, not <see cref="TestType"/>: the emitter spells it
/// qualified (P78 review F7). False everywhere else, where the short spelling is kept, as before.
/// </param>
public sealed record TypeTestType(
    SemanticType TestType,
    IReadOnlyList<SemanticType>? Alternatives = null,
    bool BareSpellingShadowed = false);

/// <summary>
/// The emission shape codegen applies for a cast (<c>value to T?</c> / <c>value as? T</c> /
/// <c>value as! T</c>) whose source and stripped target are both plain numeric primitives. The
/// TypeChecker classifies the pair during type checking so the emitter switches on the tag alone and
/// never inspects operand types (#1110, #1306, Critical Rule 2 pattern (b)).
/// </summary>
public enum TypeCoercionLoweringKind
{
    /// <summary>
    /// Widening or identity (int→long/float32/double, long→float32/double, float32→double,
    /// double→float32, and same-type) in the failable form. Emit <c>Optional&lt;T&gt;.Some((T)value)</c>
    /// unconditionally — the value always fits (double→float32 maps overflow to ±∞ and preserves NaN,
    /// both representable). Never routed through the type pattern, which would raise a CS8794-class
    /// "expression is always true/false" warning on an identity source (spy-test C# compiles under
    /// TreatWarningsAsErrors).
    /// </summary>
    NumericAlwaysFits,

    /// <summary>
    /// Narrowing in the failable form (<c>as?</c>). Emit
    /// <c>global::Sharpy.NumericSafeCast.{HelperMethod}(({SourceHubType})value)</c>, which range-checks
    /// and returns <c>None</c> for out-of-range, NaN, or ±∞.
    /// </summary>
    NumericRangeChecked,

    /// <summary>
    /// Narrowing in the throwing form (<c>as!</c> / <c>to</c>). Emit
    /// <c>global::Sharpy.NumericCheckedCast.{HelperMethod}(({SourceHubType})value)</c>, which throws
    /// <c>Sharpy.OverflowError</c> out of range and <c>Sharpy.ValueError</c> for NaN. A bare C# cast
    /// here is <c>unchecked</c>, so it wrapped silently — <c>big as! int</c> printed <c>0</c> (#1306).
    /// Recorded ONLY for pairs that can fail: a widening throw-mode coercion records nothing and keeps
    /// the bare cast, so its generated C# is unchanged.
    /// </summary>
    NumericChecked
}

/// <summary>
/// A materialized numeric cast lowering decision, keyed per coercion node (Critical Rule 2 pattern
/// (b), #1110, #1306). Absent from <see cref="SemanticInfo"/> ⇒ the emitter uses its default lowering
/// for the mode: the type pattern for <c>as?</c> (correct for object/reference/optional/non-numeric
/// sources) and a bare C# cast for <c>as!</c>.
/// </summary>
/// <param name="Kind">Which emission shape to apply.</param>
/// <param name="HelperMethod">
/// For the two range-checked kinds, the helper method to invoke — <c>ToIntOrNone</c> on
/// <c>Sharpy.NumericSafeCast</c>, <c>ToInt</c> on <c>Sharpy.NumericCheckedCast</c>; <c>null</c> for
/// <see cref="TypeCoercionLoweringKind.NumericAlwaysFits"/>.
/// </param>
/// <param name="SourceHubType">
/// The C# keyword the operand is cast to before the call (<c>long</c>, <c>ulong</c>, or <c>double</c>),
/// or <c>null</c> when the operand's own type is already the hub and no cast is emitted. The helpers
/// take only those three parameter shapes; without pinning the hub a <c>uint</c> operand is
/// CS0121-ambiguous between the <c>long</c> and <c>ulong</c> overloads.
/// </param>
public sealed record TypeCoercionLowering(
    TypeCoercionLoweringKind Kind,
    string? HelperMethod = null,
    string? SourceHubType = null);

/// <summary>
/// How codegen must project a builtin-call argument before passing it. The TypeChecker records this
/// per argument node at the single builtin-call recording choke point so the emitter switches on the
/// tag alone and never re-inspects operand types (#1154, Critical Rule 2 pattern (b)).
/// </summary>
public enum IterableProjectionKind
{
    /// <summary>
    /// The source already presents itself as <c>IEnumerable&lt;element&gt;</c> in C# (a list, set,
    /// frozenset, dict view, range/iterator, or any CLR-backed type implementing the interface) —
    /// pass it unchanged. The mark still matters: it is what makes the argument ACCEPTABLE as an
    /// iterable in this position (#1198), and the position tables are the only thing that grants it,
    /// so a user-declared <c>list[int]</c> parameter stays strict.
    /// </summary>
    Direct,

    /// <summary>
    /// Bare (or <c>| None</c>-wrapped) dict in a builtin's iterable-of-keys position — project to
    /// <c>arg.Keys()</c> (<c>DictKeyView&lt;K,V&gt; : IEnumerable&lt;K&gt;</c>). Python iterates a dict's
    /// keys, but the dict's generic enumerable surface is
    /// <c>IEnumerable&lt;KeyValuePair&lt;K,V&gt;&gt;</c>, so an unprojected dict either fails to compile
    /// (CS1503) or binds the builtin's element type to the wrong <c>KeyValuePair</c> (silent-wrong
    /// iteration / runtime crash).
    /// </summary>
    DictKeys,

    /// <summary>
    /// Tuple in an iterable position — spread to a typed array,
    /// <c>new element[] { t.Item1, …, t.ItemN }</c>. <c>System.ValueTuple</c> implements no
    /// <c>IEnumerable&lt;T&gt;</c> at all, so an unprojected tuple that the checker accepts cannot be
    /// lowered (CS1503/CS0411) — the drift #1198's planning found in <c>sorted(t)</c>,
    /// <c>min(t)</c>, <c>max(t)</c>. Recorded only when every element type unifies, so the array is
    /// always well-typed.
    /// </summary>
    TupleToArray,

    /// <summary>
    /// <c>str</c> in a builtin's iterable position — project to
    /// <c>Builtins.ListFromStr(arg)</c>, whose <c>List&lt;string&gt;</c> iterates one-character
    /// STRINGS as Python does. <c>System.String</c> is <c>IEnumerable&lt;char&gt;</c>, not
    /// <c>IEnumerable&lt;string&gt;</c>, so an unprojected str either fails to compile
    /// (<c>sorted(s)</c>, <c>set(s)</c> — CS1503) or binds C#'s <c>T</c> to <c>char</c> while Sharpy
    /// types the element <c>str</c> (<c>enumerate(s)</c>, <c>min(s)</c>, <c>max(s)</c>). The second
    /// is the worse half: it compiles, and <c>print</c> accepts both, so the divergence only
    /// surfaces when something distinguishes them — <c>min(s).upper()</c> is CS1503 and
    /// <c>len(min(s))</c> is CS1061 (#1209).
    /// </summary>
    StrToList
}

/// <summary>
/// How an argument in a builtin's iterable position binds there: the element type it iterates as and
/// the projection codegen applies to make the C# argument an <c>IEnumerable&lt;element&gt;</c>
/// (#1198). Acceptance and lowering are one record on purpose — the TypeChecker records it only for
/// sources it will also lower, so neither half can drift ahead of the other.
/// </summary>
/// <param name="Kind">The projection the emitter applies verbatim.</param>
/// <param name="ElementType">
/// The element type the source iterates as — <c>list[ElementType]</c> is the type the argument binds
/// through in the checker, and the array element type for
/// <see cref="IterableProjectionKind.TupleToArray"/>.
/// </param>
/// <param name="TupleArity">
/// For <see cref="IterableProjectionKind.TupleToArray"/>, the number of <c>.ItemN</c> members to
/// spread; 0 otherwise.
/// </param>
public sealed record IterableArgumentProjection(
    IterableProjectionKind Kind,
    SemanticType ElementType,
    int TupleArity = 0);

public sealed record GeneratorBinding(TypeSymbol GeneratorType, Decorator Trigger);

/// <summary>
/// A materialized decision that a method-call member access dispatches to a static extension method.
/// Codegen emits <c>global::{ExtensionTypeName}.{MethodName}(receiver, args...)</c> so the extension
/// is bound explicitly, never shadowed by a same-named BCL instance method (C# resolves instance
/// methods before extensions). Used for <c>str</c> methods backed by <c>Sharpy.StringExtensions</c>
/// (#1071, #1072, #1085).
/// </summary>
/// <param name="ExtensionTypeName">Fully-qualified extension class name, e.g. <c>Sharpy.StringExtensions</c>.</param>
/// <param name="MethodName">The C# method name to invoke on the extension class, e.g. <c>Split</c>.</param>
public sealed record StaticExtensionDispatch(string ExtensionTypeName, string MethodName);

/// <summary>
/// How codegen should emit an equality binary operation (<c>==</c>/<c>!=</c>).
/// The TypeChecker records this during inference because the emitter cannot re-derive
/// it from the operand types alone (it needs the same operator-resolution rules).
/// </summary>
public enum BinaryOpLowering
{
    /// <summary>Emit a native C# operator (<c>left == right</c> / <c>left != right</c>). Default.</summary>
    NativeOperator,

    /// <summary>
    /// Lower to an instance <c>Equals</c> call: <c>left.Equals(right)</c> (<c>!=</c> wraps in <c>!(...)</c>).
    /// Used for tuples and CLR value types, where the instance call avoids boxing. The
    /// instance-vs-static choice is decided here during inference so the emitter never re-derives it.
    /// </summary>
    EqualsCallInstance,

    /// <summary>
    /// Lower to a static null-safe <c>object.Equals(left, right)</c> call (<c>!=</c> wraps in <c>!(...)</c>).
    /// Used for reference types that implement <c>Equals</c>/<c>IEquatable</c> but define no
    /// <c>op_Equality</c>, where a native C# <c>==</c> would be reference equality (wrong); the static
    /// form preserves null-safety.
    /// </summary>
    EqualsCallStatic,

    /// <summary>
    /// Lower to a C# null pattern check: <c>operand is null</c> (<c>==</c>) / <c>operand is not null</c>
    /// (<c>!=</c>), where <c>operand</c> is the non-None side. Used for <c>x == None</c>/<c>x != None</c>
    /// on reference-semantics types — this bypasses any overloaded <c>op_Equality</c> and matches Python's
    /// identity fallback (a live object <c>== None</c> is <c>False</c>). Operand order is irrelevant (#901).
    /// </summary>
    NoneCheck,

    /// <summary>
    /// Lower to <c>EqualityComparer&lt;T&gt;.Default.Equals(left, right)</c>. Used for type-parameter
    /// operands where C# does not allow native <c>==</c> on unconstrained generic types.
    /// </summary>
    EqualityComparerDefault
}

/// <summary>
/// How codegen should emit an index access (<c>obj[index]</c>). The TypeChecker records this during
/// inference so the emitter switches on the tag alone and never re-inspects operand types (or reflects
/// over CLR indexers) to pick a strategy.
/// </summary>
public enum IndexAccessLowering
{
    /// <summary>Emit a native C# element access (<c>obj[index]</c>). Default.</summary>
    Native,

    /// <summary>
    /// String indexing: <c>global::Sharpy.StringHelpers.GetItem(obj, index)</c> — returns a
    /// single-character string (not a C# <c>char</c>) and supports Python negative indexing.
    /// </summary>
    String,

    /// <summary>
    /// Array indexing: <c>global::Sharpy.ArrayHelpers.GetItem(obj, index)</c> — supports Python
    /// negative indexing over a C# array.
    /// </summary>
    Array,

    /// <summary>
    /// Multi-axis indexing into a CLR <c>params</c> indexer (e.g. numpy's <c>NdArray</c>): a
    /// <c>TupleLiteral</c> index <c>a[1, 2]</c> is spread into separate element-access arguments
    /// <c>a[1, 2]</c> rather than passed as a single tuple (#956).
    /// </summary>
    ParamsSpread,

    /// <summary>
    /// Tuple positional access: <c>t[k]</c> lowers to <c>t.Item(k+1)</c> because C# ValueTuples have
    /// no runtime indexer. The constant index is re-read from the (validated) literal by the emitter.
    /// </summary>
    TupleItem,

    /// <summary>
    /// Provably non-negative <c>list[T]</c> access: <c>xs[i]</c> lowers to
    /// <c>xs.GetItemUnchecked(i)</c>, which skips the negative-index normalization the ordinary
    /// indexer performs (bounds are still enforced, raising <c>IndexError</c>). The TypeChecker only
    /// records this when the index is provably &#8805; 0 — a non-negative int literal, or a
    /// <c>range(...)</c>-loop induction variable that is not reassigned in the loop body (#1052).
    /// </summary>
    NativeUnchecked
}

/// <summary>
/// What the checker decided about a call's bare callee (one <see cref="SemanticInfo"/> entry per
/// call): its <see cref="CalleeRouting"/>, when one was recorded, and the symbol the scope walk bound
/// for it (plan-777361 D5), when one was.
/// </summary>
public readonly record struct CalleeFact(CalleeRouting? Routing, Symbol? Binding);

/// <summary>
/// Whether a function call by Identifier resolves to a builtin or a user-defined symbol.
/// Recorded by the TypeChecker (scope live) so the emitter (scope collapsed) applies it
/// verbatim (#1326, Critical Rule 2 pattern (b)).
/// </summary>
public enum CalleeRouting
{
    /// <summary>
    /// The call targets the BUILTIN of that name. Recorded for the <c>builtins.</c>-qualified
    /// spelling, whose C# form is the bare spelling's — the qualified syntax has none of its own
    /// (<c>Sharpy.Builtins.Dict()</c> names no method), and whether the receiver is the builtins
    /// module is a semantic fact the emitter cannot re-derive from a collapsed scope (#1322).
    /// </summary>
    Builtin,

    /// <summary>
    /// The call targets a USER symbol that shadows a builtin name (#1326).
    /// </summary>
    UserSymbol
}

/// <summary>
/// The base rendering an f-string / t-string hole applies to its value before any format spec:
/// <c>str</c>/<c>repr</c>/<c>ascii</c> from a conversion flag, or the raw value under a spec
/// (<see cref="Format"/>). Chosen by the TypeChecker from the field's conversion and applied
/// verbatim by the emitter (Critical Rule 2 pattern (b), #1814, #1815).
/// </summary>
public enum InterpolationKind
{
    /// <summary>No conversion — a plain hole renders <c>Builtins.Str(v)</c>; under a spec the raw
    /// value <c>v</c> is passed to <c>PyFormat.Apply(v, spec)</c>.</summary>
    Format,

    /// <summary><c>!s</c> — <c>Builtins.Str(v)</c>; under a spec <c>PyFormat.Apply(Str(v), spec)</c>.</summary>
    Str,

    /// <summary><c>!r</c> (or a self-documenting <c>=</c> without a spec) — <c>Builtins.Repr(v)</c>.</summary>
    Repr,

    /// <summary><c>!a</c> — <c>Builtins.Ascii(v)</c>.</summary>
    Ascii
}

/// <summary>
/// A module's place in the module-as-namespace layout (#2039, Decision 28 (a)/(e)):
/// <see cref="NamespaceSegments"/> (relative to the root namespace — <c>pkg/thing.spy</c> →
/// [Pkg, Thing]) holds the members class <see cref="MembersClassName"/> (<c>&lt;X&gt;</c> =
/// <c>ThingModule</c>) and the module's top-level types beside it. <see cref="TestClassName"/> and
/// <see cref="FixtureClassNames"/> are the other classes the module emits into that namespace (the
/// test class <c>&lt;X&gt;Tests</c> when the module declares tests, one <c>&lt;Name&gt;Fixture</c>
/// per <c>@test.fixture</c>, keyed by the fixture function's python name); every module-level
/// collision check seeds the namespace with them, and the emitter names the classes from them.
/// Recorded by <c>CodeGenInfoComputer</c>. Not on the incremental-cache wire (a per-node fact); an
/// imported module's layout crosses files on its <see cref="ModuleSymbol"/>'s CodeGenInfo.
/// <see cref="HasSweep"/> is set only on the source layout a <c>from m import x</c> records: the
/// imported module has a sweep its importer requires at the import's position (plan-775c50 D2, read
/// through <see cref="ImportedStaticFacts"/>, the same fact an <c>import m</c> carries on
/// <see cref="CodeGenInfo.HasSweep"/>).
/// </summary>
public sealed record ModuleLayout(
    IReadOnlyList<string> NamespaceSegments,
    string MembersClassName,
    string? TestClassName = null,
    IReadOnlyDictionary<string, string>? FixtureClassNames = null,
    bool HasSweep = false,
    string? ClrMembersClass = null)
{
    /// <summary>
    /// The layout of a Sharpy module imported by reference (plan-775c50 D10), as an import requirement
    /// names it (<see cref="SemanticInfo.GetImportRequirements"/>): <see cref="ClrMembersClass"/> is the
    /// discovered <c>[SharpyModule]</c> class's CLR full name (nested types joined by <c>.</c>, as
    /// discovery reports it), the class whose
    /// <c>Sharpy.SharpyLoadEntryAttribute</c> member loads it; <see cref="NamespaceSegments"/> is empty
    /// (the module is no source of this project, so no project namespace applies), and
    /// <see cref="MembersClassName"/> is the class's simple name. Never on the incremental-cache wire:
    /// the cache carries a file's OWN layout only (a source module's, which has no CLR class), and
    /// import requirements are recomputed whenever their importer is checked.
    /// </summary>
    public static ModuleLayout ByReference(string clrMembersClass, bool hasSweep)
    {
        var simple = clrMembersClass[(Math.Max(clrMembersClass.LastIndexOf('.'), clrMembersClass.LastIndexOf('+')) + 1)..];
        return new ModuleLayout(Array.Empty<string>(), simple, HasSweep: hasSweep, ClrMembersClass: clrMembersClass);
    }

    /// <summary>
    /// The C# namespace the module's members class and sibling types are declared in, under
    /// <paramref name="rootNamespace"/> (the project namespace; empty or null for none).
    /// </summary>
    public IReadOnlyList<string> NamespaceParts(string? rootNamespace)
    {
        var parts = new List<string>();
        if (!string.IsNullOrEmpty(rootNamespace))
            parts.AddRange(rootNamespace.Split('.'));
        parts.AddRange(NamespaceSegments);
        return parts;
    }

    /// <summary>
    /// The reflection name of the members class under <paramref name="rootNamespace"/> — the entry
    /// type a self-contained publish invokes <c>Main</c> on (<c>Thing.ThingModule</c>).
    /// </summary>
    public string MembersClassFullName(string? rootNamespace)
        => ClrMembersClass ?? string.Join(".", NamespaceParts(rootNamespace).Append(MembersClassName));

    /// <summary>The layout of a module below one source root, with no folder outside it (<see cref="ForModuleBelow"/>).</summary>
    public static ModuleLayout ForModule(Module module, string? sourceRoot, string? filePath)
        => ForModuleBelow(module, sourceRoot, filePath);

    /// <summary>
    /// The ONE layout authority for a module's own layout (#2039, #2102): its namespace segments and
    /// <c>&lt;X&gt;</c> from its file path under <paramref name="roots"/>, the test class
    /// <c>&lt;X&gt;Tests</c> when a top-level function carries a test decorator, and one
    /// <c>&lt;Name&gt;Fixture</c> per <c>@test.fixture</c>. A module with no file identity (an LSP
    /// single-document analysis, the REPL, a source-only compilation) is the nameless module: no
    /// namespace segments, members class <see cref="ModuleIdentifiers.NamelessMembersClassName"/>.
    /// <c>CodeGenInfoComputer</c> records it on the module root; the emitter only reads it.
    /// </summary>
    internal static ModuleLayout ForModuleBelow(Module module, ModuleRoots? roots, string? filePath)
    {
        var hasPath = !string.IsNullOrEmpty(filePath);
        var membersClass = hasPath
            ? ModuleIdentifiers.LayoutMembersClassName(filePath!)
            : ModuleIdentifiers.NamelessMembersClassName;
        var functions = module.Body.Select(s => s.UnwrapDecorated()).OfType<FunctionDef>().ToList();
        var fixtures = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var fixture in functions.Where(f =>
                     f.Decorators.Any(d => !d.IsBracketAttribute && d.Name == DecoratorNames.TestFixture)))
            fixtures.TryAdd(fixture.Name, NameMangler.ToPascalCase(fixture.Name) + "Fixture");
        var hasTests = functions.Any(f => f.Decorators.Any(DecoratorNames.IsTestDecorator)
            && !f.Decorators.Any(d => !d.IsBracketAttribute && d.Name == DecoratorNames.TestFixture));
        return new ModuleLayout(
            hasPath ? ModuleIdentifiers.LayoutNamespaceSegments(roots, filePath!) : new List<string>(),
            membersClass,
            hasTests ? membersClass + "Tests" : null,
            fixtures.Count > 0 ? fixtures : null);
    }
}

/// <summary>
/// How an f-string / t-string hole is lowered: its base rendering (<see cref="Kind"/>) and, when
/// the field carried a <c>:</c> spec, whether that spec is static (all literal text, validated at
/// compile time) and its text. A dynamic spec (containing nested replacement fields) is rendered by
/// the emitter from the nested parts and validated by Core at runtime. <see cref="PlainHoleKind"/> is
/// the static operand kind of a PLAIN <see cref="InterpolationKind.Format"/> hole (no conversion, no
/// spec), null otherwise: a kind that owns its spec (<c>Formattable</c>) or is not static
/// (<c>Unknown</c>) is rendered by <c>PyFormat.Apply(v, "")</c> — CPython's <c>__format__("")</c> —
/// and every other kind by <c>Builtins.Str</c> (#2031, R-CC). Recorded by the TypeChecker, applied
/// verbatim by the emitter (#1814, #1815). Not on the incremental-cache wire (a per-node fact).
/// </summary>
public sealed record InterpolationLowering(
    InterpolationKind Kind, bool SpecIsStatic, string? StaticSpec, FormatOperandKind? PlainHoleKind = null)
{
    /// <summary>Whether a plain hole renders through <c>PyFormat.Apply(v, "")</c> rather than <c>Builtins.Str(v)</c>.</summary>
    public bool PlainHoleAppliesEmptySpec => PlainHoleKind is FormatOperandKind.Formattable or FormatOperandKind.Unknown;
}

/// <summary>Which half of which enum shape a <c>.name</c>/<c>.value</c> instance read takes (#2007).</summary>
public enum EnumMemberAccessKind
{
    /// <summary>An int enum's <c>.name</c>: the python name channel, <c>Sharpy.Builtins.EnumName(e)</c>.</summary>
    IntName,
    /// <summary>An int enum's <c>.value</c>: the underlying integer, <c>(int)e</c>.</summary>
    IntValue,
    /// <summary>A string enum's <c>.name</c>: the singleton's <c>Name</c> property.</summary>
    StringName,
    /// <summary>A string enum's <c>.value</c>: the singleton's <c>Value</c> property.</summary>
    StringValue
}

/// <summary>
/// The lowering of a <c>.name</c>/<c>.value</c> read on an enum instance, recorded by the TypeChecker
/// where it types the access (#2007, #2069). Not on the incremental-cache wire (a per-node fact).
/// </summary>
public sealed record EnumMemberAccessLowering(EnumMemberAccessKind Kind);

/// <summary>
/// Whether a member of a referenced (CLR) type, read in value position, is one C# reads as a constant (plan-777361
/// D8, #2432): a literal field (<c>FieldInfo.IsLiteral</c>, an enum's members included), a <c>const decimal</c>
/// (<c>DecimalConstantAttribute</c>, a constant wherever a decimal can be one but never at an attribute argument), or
/// any other member. Computed on demand by the constant positions from metadata through <c>ClrTypeHelper</c>.
/// </summary>
public enum ClrMemberConstancy
{
    /// <summary>A static property, a <c>static readonly</c> field, a method: no constant.</summary>
    NotConstant,

    /// <summary>A literal field: a C# constant everywhere.</summary>
    Literal,

    /// <summary>A <c>const decimal</c>: a C# constant at a default and a <c>const</c>, never at an attribute argument.</summary>
    DecimalConstant,
}

public enum ReturnLoweringKind
{
    /// <summary>The return operand is a NoneLiteral — elide it, emitting a bare <c>return;</c>.</summary>
    ElideNoneOperand,
    /// <summary>The return operand is a void call — evaluate it, then return: <c>{ f(); return; }</c>.</summary>
    EvaluateOperandThenReturn
}

public sealed record ReturnLowering(ReturnLoweringKind Kind);

public enum StatementLoweringKind
{
    PlainStatement,
    Discard,
    ElideNoneLiteral,
    ElideMethodGroupStatement
}

public sealed record StatementLowering(StatementLoweringKind Kind);

public enum MultiAxisDimensionKind { Index, Slice }
public enum MultiAxisAccessKind { IndexSpread, SliceCall }
public sealed record MultiAxisAccessLowering(
    MultiAxisAccessKind Kind,
    System.Collections.Immutable.ImmutableArray<MultiAxisDimensionKind> Dimensions);

public enum OperatorLoweringKind
{
    Native,
    /// <summary>
    /// <c>/</c> over integer operands only, with a non-zero literal divisor: native
    /// <c>(double)(x) / y</c> (#1623) — the divisor cannot be zero, so no guard is needed and the
    /// expression stays a C# constant when its operands are.
    /// </summary>
    TrueDivisionCastLeft,
    /// <summary>
    /// <c>/</c> over integer operands only, divisor not a non-zero literal:
    /// <c>Builtins.TrueDiv((double)(x), y)</c>, whose zero guard raises <c>ZeroDivisionError</c> (#2517).
    /// </summary>
    GuardedTrueDivisionCastLeft,
    /// <summary>
    /// <c>/</c> with a float32/float64 or decimal operand, divisor not a non-zero literal:
    /// <c>Builtins.TrueDiv(x, y)</c>, whose zero guard raises <c>ZeroDivisionError</c> (#2517). The
    /// same pair with a non-zero literal divisor records nothing (native <c>/</c>).
    /// </summary>
    GuardedTrueDivision,
    ShiftCountCastToInt,
    OptionalNoneTest,

    /// <summary>
    /// <c>x is None</c> / <c>x is not None</c> (None literal on either side) whose subject can hold a
    /// C# null — a reference type, <c>T | None</c>, an unconstrained type parameter (#2224, ruling
    /// R-EJ). Emitted as the null PATTERN <c>x is null</c> / <c>x is not null</c>, which binds no user
    /// <c>operator ==</c>: <c>is</c> never runs user code; <c>==</c> runs <c>__eq__</c> / <c>operator ==</c>.
    /// </summary>
    ReferenceNoneTest,

    /// <summary>
    /// <c>x is None</c> / <c>x is not None</c> whose subject is not provably C#-nullable — a
    /// non-nullable value type (#2224). Emitted as <c>(object)x is null</c>: the subject is evaluated
    /// once, boxed (never null), and no user operator is bound. The pattern <c>x is null</c> would be
    /// CS0037 on a value type and <c>x == null</c> would bind a struct's <c>operator ==</c>.
    /// </summary>
    BoxedNoneTest,

    /// <summary>
    /// <c>is</c> / <c>is not</c> whose operands are the SAME int-backed enum type, either side
    /// possibly <c>E | None</c> (#2669, owner ruling 2026-11-12). An enum member is a singleton in
    /// Python, so identity is equality; an int-backed enum is a C# value type, so
    /// <c>object.ReferenceEquals</c> boxes each operand and always answers False. Emitted as the
    /// native <c>l == r</c> / <c>l != r</c> — the enum's built-in operator, lifted over
    /// <c>Nullable&lt;E&gt;</c> (None is None → True, None against a member → False).
    /// </summary>
    EnumIdentityEquals,

    /// <summary>
    /// <c>is</c> / <c>is not</c> with an int-backed enum operand against anything that is not the same
    /// enum type — <c>object</c>, another enum type, a type parameter, any other value (#2669).
    /// Emitted as <c>EnumHelpers.Identity(l, r)</c> / <c>!EnumHelpers.Identity(l, r)</c>: each operand
    /// is evaluated once, left first, a boxed enum is identical only to a boxed member of the same enum
    /// with the same value (an <c>object</c> holding the member → True; a different enum type → False,
    /// the owner's ruling), and no operand's own <c>Equals</c> is called — <c>is</c> never runs user code
    /// (#2680: <c>object.Equals(l, r)</c> ran a user <c>__eq__</c> on the left).
    /// </summary>
    EnumIdentityObjectEquals,

    /// <summary>
    /// A <see cref="Parser.Ast.TypeCheck"/> the checker resolved as an identity comparison against an
    /// enum MEMBER (<c>t is Tone.A</c>, parsed as a type test because the member is spelled like a
    /// type name) whose operands need no enum lowering — a string-backed enum's members are reference
    /// singletons (#2669). Emitted as <c>object.ReferenceEquals(value, member)</c>, exactly what the
    /// binary <c>is</c> emits with no record; the kind exists so the emitter reads "this type-test node
    /// is an identity comparison" as a recorded fact instead of inferring it from the node's shape.
    /// </summary>
    EnumMemberReferenceIdentity,
    OptionalCoalesceBothOptional,
    OptionalUnwrapOr,
    StringRepeatStrLeft,
    StringRepeatStrRight,
    StringOrdinalCompare,
    TypeParameterCompareTo,

    /// <summary>
    /// A comparison answered by the RIGHT operand's reflected dunder (#1719): the emitter prints the
    /// operands swapped and mirrors an ordering token (<c>1 &lt; d</c> → <c>d &gt; 1</c>), binding a
    /// non-trivial left operand first so evaluation order holds.
    /// </summary>
    ReflectedOperands,
    DecimalPow,
    FloatPow,
    /// <summary><c>**</c> whose operands promote to float32 (#2189): <c>(float)Builtins.FloatPow(x, y)</c> (#2517).</summary>
    Float32Pow,
    IntegerPowInt,
    IntegerPowLong,
    /// <summary><c>CheckedIntPow(ulong, ulong)</c> — both operands are unsigned 64-bit (#1700).</summary>
    IntegerPowULong,
    /// <summary><c>CheckedIntPow(ulong, long)</c> — unsigned base, signed exponent (#1700).</summary>
    IntegerPowULongExponentLong,
    /// <summary><c>CheckedIntPow(long, ulong)</c> — signed base, unsigned exponent (#1700).</summary>
    IntegerPowLongExponentULong,
    NegateLiteralInt,
    NegateLiteralLong,
    /// <summary><c>//</c> with a <c>decimal</c> operand: <c>Builtins.DecimalFloorDiv</c> (native truncating quotient) (#1658).</summary>
    DecimalFloorDivide,
    /// <summary><c>//</c> with a float32/float64 operand (no decimal): the float <c>Builtins.FloorDiv</c> overload (#1658).</summary>
    FloatFloorDivide,
    /// <summary><c>//</c> over integer operands only: the int/long <c>Builtins.FloorDiv</c> overload (#1658).</summary>
    IntegerFloorDivide,
    /// <summary><c>%</c> with a <c>decimal</c> operand: <c>Builtins.DecimalMod</c> (native truncating remainder) (#1658).</summary>
    DecimalModulo,
    /// <summary><c>%</c> over int/long/float32/float64 operands: <c>Builtins.FloorMod</c> (sign of the divisor) (#1658). User <c>__mod__</c> / CLR <c>op_Modulus</c> operands record nothing — native <c>%</c>.</summary>
    FlooredModulo,

    /// <summary>
    /// <c>super().__op__(args)</c> where <c>__op__</c> is an operator dunder
    /// (<see cref="Registry.OperatorRegistry.IsOperatorDunder"/>) — #1740. Recorded on the
    /// <c>FunctionCall</c> node with <see cref="OperatorLowering.NarrowTo"/> set to the resolved
    /// base type. The emitter lowers this to a CAST-based operator application
    /// (<c>((Base)receiver) op args</c>) rather than <c>base op args</c> (never valid C# outside a
    /// member-access qualifier) — valid in every host, instance or static, because C# operator
    /// overload resolution is static and the cast alone selects <c>Base</c>'s operator. A super call
    /// to a NON-operator dunder or a regular method is never tagged with this kind; it needs
    /// <c>base.Method()</c> to bypass virtual dispatch, which is legal only inside an instance
    /// method — see <see cref="CodeGenInfo.RequiresInstanceImpl"/>.
    /// </summary>
    SuperOperatorApplication,

    /// <summary>
    /// <c>x in y</c> / <c>x not in y</c> whose needle is a VALUE-type <c>T | None</c> lifted into a
    /// <c>T</c> slot (#2635): <c>None</c> equals no element, so the test answers <c>False</c>
    /// (<c>True</c> for <c>not in</c>) without calling the container, and otherwise calls its
    /// <c>Contains</c> with the unwrapped value — <c>Builtins.ContainsOptional</c>. Recorded because a
    /// CLR <c>Contains(T)</c> takes no <c>T?</c>. Decided only by <c>TypeChecker.ClassifyMembership</c>;
    /// a reference needle and a needle assignable as it stands record nothing.
    /// </summary>
    MembershipNoneIsFalse,
    /// <summary>
    /// <c>x in y</c> / <c>x not in y</c> whose container is a SUBSEQUENCE container — its CLR type has
    /// a <c>Contains</c> taking the type itself (<c>str</c>, <c>bytes</c>) — and whose needle is a
    /// <c>T | None</c>, value or reference, whose <c>T</c> fits a slot (#2635): a <c>None</c> needle
    /// raises <c>TypeError</c> at run time as Python does — <c>Builtins.ContainsNoneRaises</c>.
    /// Decided only by <c>TypeChecker.ClassifyMembership</c>, before its assignability test.
    /// </summary>
    MembershipNoneRaises,
}

public sealed record OperatorLowering(OperatorLoweringKind Kind, SemanticType? NarrowTo = null);

public enum IterationLoweringKind { EnumValues, StringEnumValues, StringChars }
public sealed record IterationLowering(IterationLoweringKind Kind);

/// <summary>
/// Which of the binary emitters a comparison-chain link lowers through (P93 D3, #2648): a link is its
/// binary twin, so the shape is the arm the binary operator <c>Operands[i] op Operands[i+1]</c> takes.
/// </summary>
public enum ComparisonLinkShape
{
    /// <summary><c>==</c>, <c>!=</c>, <c>&lt;</c>, <c>&lt;=</c>, <c>&gt;</c>, <c>&gt;=</c> — the lowered comparison
    /// (<see cref="ComparisonLinkLowering.Kind"/> the ordering kind, <see cref="ComparisonLinkLowering.Equality"/>
    /// the equality strategy).</summary>
    Comparison,

    /// <summary><c>is</c> / <c>is not</c> between two values, neither the <c>None</c> literal: reference identity,
    /// or the enum identity <see cref="ComparisonLinkLowering.Kind"/> names
    /// (<see cref="OperatorLoweringKind.EnumIdentityEquals"/>, <see cref="OperatorLoweringKind.EnumIdentityObjectEquals"/>,
    /// <see cref="OperatorLoweringKind.EnumMemberReferenceIdentity"/>; <see cref="OperatorLoweringKind.Native"/> is
    /// <c>object.ReferenceEquals</c>).</summary>
    Identity,

    /// <summary><c>is</c> / <c>is not</c> with the <c>None</c> literal on either side (the subject is the other
    /// operand, as for the binary form): <see cref="ComparisonLinkLowering.Kind"/> is the recorded None-test kind
    /// (<see cref="OperatorLoweringKind.OptionalNoneTest"/>, <see cref="OperatorLoweringKind.ReferenceNoneTest"/>,
    /// <see cref="OperatorLoweringKind.BoxedNoneTest"/>), <see cref="OperatorLoweringKind.Native"/> for
    /// <c>None is None</c>.</summary>
    NoneTest,

    /// <summary><c>in</c> / <c>not in</c>: <see cref="ComparisonLinkLowering.Kind"/> is the membership kind
    /// <c>TypeChecker.ClassifyMembership</c> decided (<see cref="OperatorLoweringKind.MembershipNoneIsFalse"/>,
    /// <see cref="OperatorLoweringKind.MembershipNoneRaises"/>, or <see cref="OperatorLoweringKind.Native"/>).</summary>
    Membership,
}

/// <summary>
/// The lowering of one comparison, identity or membership test — a binary operator, or one link of a
/// <see cref="ComparisonChain"/> — as the ONE link routine of the type checker decides it for both positions
/// (#1642; P93 D3, #2648: a chain link is its binary twin). <see cref="Kind"/> is the operator lowering kind the
/// binary form records on its node (the ordering kind of a comparison, the None-test, enum-identity or membership
/// kind); <see cref="Equality"/> is the <c>==</c>/<c>!=</c> strategy (<c>null</c> for every other operator);
/// <see cref="Shape"/> names the binary emitter the link lowers through. A refused link records
/// <see cref="OperatorLoweringKind.Native"/> under its operator's shape.
/// </summary>
public sealed record ComparisonLinkLowering(
    OperatorLoweringKind Kind,
    BinaryOpLowering? Equality,
    ComparisonLinkShape Shape = ComparisonLinkShape.Comparison);

/// <summary>Per-link lowering of a <see cref="ComparisonChain"/>; <c>Links[i]</c> is operator <c>i</c> (#1642).</summary>
public sealed record ComparisonChainLowering(
    System.Collections.Immutable.ImmutableArray<ComparisonLinkLowering> Links);

public enum SliceLoweringKind { List, Array, Str, Bytes, NdArray, UserProtocol, Tuple }

public sealed record SliceLowering(
    SliceLoweringKind Kind,
    SemanticType? ResultType = null,
    int[]? TupleElementIndices = null);

/// <summary>
/// A per-match-arm lowering fact (P13 D5). <see cref="OmitUnreachableDiscard"/> marks a trailing
/// wildcard/binding arm of a match EXPRESSION whose preceding unguarded arms are exhaustive under the
/// EMITTED lowering (deconstruct-to-bool for synthetic Result/Optional, payload+null for a
/// NullableType), so C#'s switch-expression exhaustiveness proves the discard unreachable (CS8510
/// behind SPY0908). The emitter reads the fact and skips the arm (Rule 2); it never re-derives it.
/// <see cref="Throws"/> (#2190, ruling R-DR) marks an arm written <c>raise &lt;exception&gt;</c>
/// whose exception the checker admitted: the emitter lowers it to a C# throw — a
/// <c>throw</c> expression in the switch-expression form, a <c>throw</c> statement in the
/// <c>is</c>-chain form (where an assignment cannot take a throw expression).
/// </summary>
public sealed record MatchArmLowering(bool OmitUnreachableDiscard, bool Throws = false);

// FunctoolsPartialSpec (#1520) lives in FunctoolsPartialSpec.cs, sibling to
// SelfInterfaceBridgeSpec — the same fully-resolved-spec pattern, node-keyed.

/// <summary>
/// How codegen should lower an expression used in a truthiness context (<c>if</c>, <c>while</c>,
/// <c>and</c>/<c>or</c>/<c>not</c>, <c>assert</c>, ternary, comprehension filter, match guard).
/// The TypeChecker records this during checking so the emitter switches on the tag alone and
/// never re-inspects the operand type to pick a conversion (Critical Rule 2 pattern (b), #1558).
/// </summary>
public enum TruthinessLowering
{
    /// <summary>Expression is already <c>bool</c> — no conversion needed.</summary>
    NativeBool,

    /// <summary><c>int</c>: emit <c>x != 0</c>.</summary>
    IntNotZero,

    /// <summary><c>float</c> (double): emit <c>x != 0.0d</c>.</summary>
    FloatNotZero,

    /// <summary><c>long</c>: emit <c>x != 0L</c>.</summary>
    LongNotZero,

    /// <summary><c>str</c>: emit <c>x.Length &gt; 0</c>.</summary>
    StringNotEmpty,

    /// <summary><c>bytes</c>: emit <c>x.Count &gt; 0</c>.</summary>
    BytesNotEmpty,

    /// <summary>Collection implementing <c>ISized</c>: emit <c>x.Count &gt; 0</c>.</summary>
    CollectionNotEmpty,

    /// <summary><c>Optional&lt;T&gt;</c>: emit <c>x.IsSome</c>.</summary>
    OptionalIsSome,

    /// <summary>Nullable <c>T?</c>: emit <c>x != null</c>.</summary>
    NullableNotNull,

    /// <summary>UDT implementing <c>IBoolConvertible</c> (has <c>__bool__</c>): emit <c>x.IsTrue</c>.</summary>
    BoolConvertible,

    /// <summary>UDT implementing <c>ISized</c> (has <c>__len__</c> but not <c>__bool__</c>): emit <c>x.Count &gt; 0</c>.</summary>
    SizedNotEmpty,

    /// <summary><c>NoneType</c>: always false (emit <c>false</c>).</summary>
    AlwaysFalse,

    /// <summary>
    /// A conditional expression in a truthiness position — the test distributes per branch
    /// (R-K). The emitter wraps each branch with its own <see cref="TruthinessLowering"/> fact
    /// rather than wrapping the whole ternary (#1743).
    /// </summary>
    Distributed
}

/// <summary>
/// Records that a member access requires casting the receiver to a CLR interface
/// before accessing the member (explicitly-implemented interface members, #1572).
/// </summary>
/// <param name="InterfaceTypeName">
/// The arity-stripped CLR full name of the interface (e.g. <c>System.Collections.IList</c> or
/// <c>System.Collections.Generic.ICollection</c>). Never carries a <c>`N</c> suffix.
/// </param>
/// <param name="TypeArguments">
/// The closed type arguments of a generic interface, already mapped to semantic types so the
/// emitter can render them without reflection; empty for a non-generic interface.
/// </param>
public sealed record InterfaceCastLowering(string InterfaceTypeName, IReadOnlyList<SemanticType> TypeArguments);

public enum TargetBindingKind { Declares, Rebinds }

/// <summary>
/// What a store target binds (#1974): a fresh binding or a write into an existing one.
/// </summary>
/// <param name="Kind">Whether the store declares a binding or writes through to one.</param>
/// <param name="Writes">
/// The binding a store under the function's <c>global</c> / <c>nonlocal</c> declaration writes (N6,
/// plan-074752 D3): the module's variable or property, an imported variable's source-module symbol
/// (Q3), or the enclosing function's variable. The emitter's store target (D5); null for every
/// other store, which writes its own function's binding.
/// </param>
public sealed record TargetBinding(TargetBindingKind Kind, Symbol? Writes = null);

/// <summary>
/// Recorded on a <see cref="FunctionCall"/> whose callee resolves through <c>__call__</c>.
/// The emitter reads this to emit <c>obj.Invoke(args)</c> instead of <c>obj(args)</c>.
/// </summary>
/// <param name="InvokeMethodName">The CLR method name to emit (always "Invoke").</param>
/// <param name="ReturnType">The return type of the <c>__call__</c> method.</param>
public sealed record CallableObjectDispatch(string InvokeMethodName, SemanticType ReturnType);
