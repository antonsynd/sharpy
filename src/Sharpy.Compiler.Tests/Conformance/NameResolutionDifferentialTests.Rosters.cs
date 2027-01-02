using System.Collections.Immutable;
using System.Reflection;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Tests.Infrastructure;
using Sharpy.Compiler.Tests.Properties.Differential;
using Sharpy.Compiler.Tests.Semantic;
using Sharpy.TestInfrastructure.Oracles;
using Xunit;
using LexerNs = Sharpy.Compiler.Lexer;
using ParameterModifier = Sharpy.Compiler.Parser.Ast.ParameterModifier;
using ParserNs = Sharpy.Compiler.Parser;
using ScopeKind = Sharpy.Compiler.Semantic.SymbolTable.ScopeKind;
using SymbolKind = Sharpy.Compiler.Semantic.SymbolKind;
using TypeKind = Sharpy.Compiler.Semantic.TypeKind;

namespace Sharpy.Compiler.Tests.Conformance;

/// <summary>A type position of the READ family (D3.c roster 6): the image of the <c>TypeAnnotation</c> census.</summary>
internal enum TypePosition
{
    VariableAnnotation,
    ReturnAnnotation,
    ParameterAnnotation,
    ExceptClause,
    AliasTarget,
    PropertyAnnotation,
    AccessorReturn,
    UnionCaseField,
    LambdaReturn,
    CallableReturn,
    CallableParameter,
    OutInlineType,
    Coercion,
    IsInstance,
    TryExceptionType,
    ResultError,
    GenericArgument,
    BaseList,
    PatternType,
}

/// <summary>A construct whose body hosts a <c>let</c> in the LOCAL family (D3.e roster 8).</summary>
internal enum BlockConstruct
{
    IfThen,
    Elif,
    IfElse,
    WhileBody,
    WhileElse,
    ForBody,
    ForElse,
    Try,
    Except,
    TryElse,
    Finally,
    With,
    MatchCase,
}

/// <summary>Where a name can sit in a comprehension (P77b axis 1, deferred row 1): the image of the Expression-typed properties
/// of the comprehension and clause nodes, read by <see cref="NameResolutionRosters.ComprehensionSlots"/>.</summary>
internal enum ComprehensionSlot
{
    Element,
    Key,
    Value,
    Spread,
    Iterable,
    Condition,
    Target,
}

/// <summary>Axis 1's two nestings. Named closed: a function body is python's ordinary comprehension scope and a class body is
/// the one place its scope rule differs.</summary>
internal enum ComprehensionNesting
{
    FunctionBody,
    StaticInitializer,
}

/// <summary>Axis 1's clause shapes, the image of <see cref="NameResolutionRosters.ComprehensionClauses"/>: one <c>for</c>, a second
/// <c>for</c>, an <c>if</c>. A name in a second <c>for</c>'s iterable sits in the comprehension's own scope, where the first's does not.</summary>
internal enum ComprehensionClauseShape
{
    OneFor,
    SecondFor,
    IfClause,
}

/// <summary>How a read reaches an N3 cycle (P77b axis 2, deferred row 3). Named closed: N3's cycle is either the initializer's
/// own read or a read through a call, and a call is one hop however deep.</summary>
internal enum CycleThrough
{
    Direct,
    ThroughDef,
}

/// <summary>Which endpoints an N3 cycle joins (P77b axis 2). Named closed: the cycle joins two module values, a module value and a type's in
/// either file order, two types, or one value with itself through a def (p07: the direct self read is READ's <c>Order.Self</c>).</summary>
internal enum CyclePair
{
    ModuleModule,
    ModuleType,
    TypeModule,
    TypeOtherType,
    SelfThroughDef,
}

/// <summary>When a LOCAL read happens against its binding (P77b axis 4). Named closed: control-flow timing has no compiler enumeration, so the
/// five values are the ways N5's "visible from its binding" can be crossed in time.</summary>
internal enum ReadTimings
{
    SameBlockBelow,
    SameBlockAbove,
    ClosureBeforeConstruct,
    BackEdge,
    FailedGuard,
}

/// <summary>The outer classes of P77b axis 5's let-in product: the image of <see cref="NameResolutionRosters.StoreTargetScopes"/> (Module, FunctionLike
/// as the enclosing function, Block as the same function) and no outer.</summary>
internal enum LetInOuter
{
    None,
    Module,
    Enclosing,
    SameFunction,
}

/// <summary>The class declaring a name a READ reaches, against the class reading it (P77b axis 10). Named closed: <c>TypeSymbol.ContainingType</c>
/// relations have no compiler enumeration.</summary>
internal enum DeclaringRelation
{
    Self,
    Base,
    Other,
    Enclosing,
    Sibling,
}

/// <summary>How a <c>T !E</c> body returns (P77b axis 11). Named closed from <c>tagged_unions_result.md</c>: every example returns <c>Ok(...)</c> or <c>Err(...)</c>, and no implicit wrap exists.</summary>
internal enum ResultValueForm
{
    Ok,
    BareValue,
    Err,
}

/// <summary>N6's declaration shapes (P77b axis 12). Named closed by N6's own bullets (<c>name-resolution.md</c>): a declaration over a binding it cannot write, with
/// nothing to name, after a use, before a same-scope declaration (R-KX), and from each body a function can be; and, since P79's stage 0, by the two
/// rulings that add a bullet: a declared name used as a <c>for</c> / <c>with</c> / <c>except</c> target (R-MI for <c>global</c>, R-LS for <c>nonlocal</c>); and, since
/// the owner's Q4 answer of 2026-12-02 (#2424 comment 7346027657, "every fresh binder"), as a <c>match</c> capture, an <c>as</c> pattern or an <c>out let</c>:
/// <see cref="NameResolutionRosters.N6DeclaredTargets"/> maps every <see cref="LocalTarget"/> to its pair of shapes or out.</summary>
internal enum DeclarationShapes
{
    GlobalOverLet,
    GlobalOverConst,
    NonlocalOverLet,
    NonlocalOverConst,
    GlobalCreatesBinding,
    NonlocalNoBinding,
    ReadBeforeGlobal,
    ReadBeforeNonlocal,
    LetAfterGlobal,
    AnnotatedAfterGlobal,
    GlobalFromInit,
    GlobalFromAccessorSet,
    GlobalFromNestedDef,
    GlobalOverForTarget,
    GlobalOverWithTarget,
    GlobalOverExceptTarget,
    NonlocalOverForTarget,
    NonlocalOverWithTarget,
    NonlocalOverExceptTarget,
    GlobalOverMatchCapture,
    GlobalOverAsPatternCapture,
    GlobalOverOutLet,
    NonlocalOverMatchCapture,
    NonlocalOverAsPatternCapture,
    NonlocalOverOutLet,

    /// <summary>The owner's Q3 answer (2026-12-02): <c>global</c> may name an imported variable, and an imported <c>const</c> stays refused as immutable.</summary>
    GlobalOverImportedConst,

    /// <summary>The owner's O1 answer (2026-12-02, #2424 comment 7348898643): a comprehension's target is refused like every other fresh binder.</summary>
    GlobalOverComprehensionTarget,
    NonlocalOverComprehensionTarget,

    // The first verify pass of plan-074752 (2026-12-02), finding F1: a fresh binder is every binder site of the checker, not the construct targets
    // alone (<see cref="NameResolutionRosters.N6DeclaredBinders"/>). R-KX's pair under <c>nonlocal</c>, a local const, a nested def, a local type alias
    // and a parameter; and python's own refusal of a name declared both ways.
    LetAfterNonlocal,
    AnnotatedAfterNonlocal,
    GlobalOverLocalConst,
    NonlocalOverLocalConst,
    GlobalOverNestedDef,
    NonlocalOverNestedDef,
    GlobalOverLocalTypeAlias,
    NonlocalOverLocalTypeAlias,
    GlobalOverParameter,
    NonlocalOverParameter,
    DeclaredBothWays,

    // Finding F2, and the owner's answer of 2026-12-02 (#2424 comment 7355081315, "Refuse it"): where the declaration itself sits
    // (<see cref="NameResolutionRosters.N6DeclarationPositions"/>). Outside a function it is refused; in a block of a function it is the function's.
    GlobalAtModuleLevel,
    NonlocalAtModuleLevel,
    GlobalInTypeBody,
    NonlocalInTypeBody,
    GlobalInBlock,
    NonlocalInBlock,

    // The second verify pass of plan-074752 (2026-12-02), finding V2, and the owner's answer (#2424 comment 7359112885, "Refuse (Recommended)"):
    // `nonlocal p` over the enclosing function's `ref` / `out` / `in` parameter (<see cref="NameResolutionRosters.N6EnclosingParameterModifiers"/>).
    NonlocalOverRefParameter,
    NonlocalOverOutParameter,
    NonlocalOverInParameter,
}

/// <summary>What a single-file import binds in the importing module (the second verify pass of plan-074752, finding V3): the image of
/// <see cref="NameResolutionRosters.N6ImportedTargets"/>, each a name of a Stdlib module python also has.</summary>
internal enum ImportedBinding
{
    Variable,
    Constant,
    Def,
    Class,
    Module,
}

/// <summary>What the scope chain holds between a declaring function and the binding its declaration names (the second verify pass of plan-074752,
/// finding V1): an enclosing function nearer than the target that binds the name, or one that does not. Named closed: the two answers a function
/// scope gives a name lookup. <see cref="NameResolutionRosters.N6ScopeChains"/> maps every <see cref="StoreTargetScope"/> to them or out.</summary>
internal enum N6Chain
{
    NearerFunctionBinds,
    NearerFunctionPasses,
}

/// <summary>The receiver of a store through a member access (P77b axis 8). Named closed: N7's spellings restricted to stores, plus #2435's derived type and instance local;
/// a <c>MemberAccess</c> receiver has no compiler enumeration.</summary>
internal enum AttributeReceiver
{
    SelfDot,
    TypeName,
    Alias,
    DerivedType,
    InstanceLocal,
}

/// <summary>The scope a STORE targets (tenth pass finding 4): the image of <see cref="ScopeKind"/>.</summary>
internal enum StoreTargetScope
{
    SameBlock,
    EnclosingBlock,
    EnclosingFunction,
    Module,
}

/// <summary>
/// Where in its body a STORE sits (tenth pass finding 4). Named closed with the reason on
/// <see cref="NameResolutionRosters.StoreNestingReason"/>: one representative of the Block families.
/// </summary>
internal enum StoreNesting
{
    Top,
    InsideIf,
}

/// <summary>
/// How a <c>function:</c> scope's name decides its position (D3.c roster 4): the name class only an owner
/// <see cref="ScopeKind.TypeBody"/> reads.
/// </summary>
internal enum FunctionNameClass
{
    Ordinary,
    Init,
}

/// <summary>
/// P85 (#2439): one row of axis 8's operator roster. A scalar row's <see cref="Collection"/> is null; a collection row names the
/// collection whose in-place mutator <c>AugmentedCollectionAssignment.Classify</c> returns for the operator. The slot's initial value,
/// the operand and the result print three different things, so a store that keeps only the operand, or drops the operator, is seen.
/// </summary>
internal sealed record AugmentedOperatorRow(string Spelling, string? Collection, string SlotType, string Initial, string Operand, string Printed)
{
    /// <summary>A set prints in no order python promises, so its read is <c>sorted(...)</c>, and <see cref="Printed"/> is that list.</summary>
    internal bool Sorted => Collection == "set";
}

/// <summary>P85 (#2439): an augmented store's target: an assignment-target shape and, for a member access, its receiver and member.</summary>
internal sealed record AugmentedTargetKey(string Shape, AttributeReceiver? Receiver = null, BindingKind? Member = null)
{
    public override string ToString() => Receiver == null ? Shape : $"{Shape} × {Receiver} × {Member}";
}

/// <summary>
/// A roster source value's image: the vocabulary values it realises, or the table that refines it, or the
/// excluded axis with its reason. Exactly one of the three, which <see cref="Roster.ShapeProblems{TKey,TImage}"/>
/// asserts, so a source is mapped exactly one way.
/// </summary>
internal sealed record RosterEntry<TImage>(
    IReadOnlyList<TImage> Image,
    string? RefinedBy,
    ExcludedAxis? Excluded,
    string? Reason);

internal static class Roster
{
    internal static RosterEntry<T> To<T>(params T[] image) => new(image, null, null, null);

    internal static RosterEntry<T> Refined<T>(string by) => new(Array.Empty<T>(), by, null, null);

    internal static RosterEntry<T> Out<T>(ExcludedAxis axis, string reason) => new(Array.Empty<T>(), null, axis, reason);

    /// <summary>A map with no default arm: a duplicate source is a static-initializer failure naming it.</summary>
    internal static IReadOnlyDictionary<TKey, TValue> Map<TKey, TValue>(params (TKey Key, TValue Value)[] rows)
        where TKey : notnull
    {
        var map = new Dictionary<TKey, TValue>();
        foreach (var (key, value) in rows)
        {
            if (!map.TryAdd(key, value))
                throw new InvalidOperationException($"roster source mapped twice: {key}");
        }

        return map;
    }

    internal static IEnumerable<string> ShapeProblems<TKey, TImage>(
        IReadOnlyDictionary<TKey, RosterEntry<TImage>> map) where TKey : notnull
    {
        foreach (var (key, entry) in map)
        {
            int ways = (entry.Image.Count > 0 ? 1 : 0)
                + (entry.RefinedBy != null ? 1 : 0)
                + (entry.Excluded != null ? 1 : 0);
            if (ways != 1)
                yield return $"{key}: mapped {ways} ways (image, refined-by, excluded: exactly one)";
            if (entry.Excluded != null && string.IsNullOrWhiteSpace(entry.Reason))
                yield return $"{key}: excluded with no reason";
        }
    }

    internal static IEnumerable<T> ImageOf<TKey, T>(IReadOnlyDictionary<TKey, RosterEntry<T>> map) where TKey : notnull
        => map.Values.SelectMany(e => e.Image);

    /// <summary>Both directions of totality: a source with no entry, and an entry with no source.</summary>
    internal static IEnumerable<string> TotalityProblems<TKey>(
        string roster, IEnumerable<TKey> universe, IEnumerable<TKey> keys) where TKey : notnull
    {
        var source = universe.ToHashSet();
        var mapped = keys.ToHashSet();
        foreach (var unmapped in source.Except(mapped).Select(k => k.ToString()).OrderBy(k => k, StringComparer.Ordinal))
            yield return $"{roster}: source value with no map entry: {unmapped}";
        foreach (var phantom in mapped.Except(source).Select(k => k.ToString()).OrderBy(k => k, StringComparer.Ordinal))
            yield return $"{roster}: map entry with no source value: {phantom}";
    }
}

/// <summary>A binder site's image (D3.e): a STORE form, a LOCAL construct target, the kinds it declares, or an excluded axis.</summary>
internal sealed record BinderImage(
    StoreForm? Form,
    LocalTarget? Target,
    IReadOnlyList<BindingKind> Declares,
    ExcludedAxis? Excluded,
    string? Reason)
{
    internal static BinderImage Store(StoreForm form, params BindingKind[] declares) => new(form, null, declares, null, null);

    internal static BinderImage Local(LocalTarget target, params BindingKind[] declares) => new(null, target, declares, null, null);

    internal static BinderImage StoreAndLocal(StoreForm form, LocalTarget target, params BindingKind[] declares)
        => new(form, target, declares, null, null);

    internal static BinderImage Declaring(params BindingKind[] declares) => new(null, null, declares, null, null);

    internal static BinderImage Out(ExcludedAxis axis, string reason) => new(null, null, Array.Empty<BindingKind>(), axis, reason);
}

/// <summary>A Block family's cell in the LOCAL family (roster 8): a <c>let</c> in its body, or a comprehension target.</summary>
internal readonly record struct ConstructCell(BlockConstruct? LetInBody, LocalTarget? Target);

/// <summary>
/// A <see cref="BindingKind"/>'s membership of a product axis (tenth pass findings 1, 3): generated at every body,
/// generated only where a class encloses the body, or left out with its reason. Every kind has one of the three, so
/// the axis cannot be narrower than the roster by omission.
/// </summary>
internal sealed record AxisMembership(bool Generated, bool ClassEnclosedBodiesOnly, ExcludedAxis? Excluded, string? Reason)
{
    internal static readonly AxisMembership Everywhere = new(true, false, null, null);

    internal static readonly AxisMembership ClassEnclosed = new(true, true, null, null);

    internal static AxisMembership Out(ExcludedAxis axis, string reason) => new(false, false, axis, reason);

    internal static AxisMembership Pruned(string reason) => new(false, false, ExcludedAxis.PrunedRepresentative, reason);
}

/// <summary>A body as the holder of an enclosing function's parameter (axis 13, <c>N6EnclosingKindHolders</c>): the plain parameter and the modified
/// one, each generated or out with the structural reason the body's signature gives.</summary>
internal sealed record ParameterHolder(AxisMembership Parameter, AxisMembership Modified)
{
    internal static readonly ParameterHolder Any = new(AxisMembership.Everywhere, AxisMembership.Everywhere);

    internal static ParameterHolder PlainOnly(string reason) => new(AxisMembership.Everywhere, AxisMembership.Out(ExcludedAxis.NotAKind, reason));

    internal static ParameterHolder None(string reason) => new(AxisMembership.Out(ExcludedAxis.NotAKind, reason), AxisMembership.Out(ExcludedAxis.NotAKind, reason));
}

/// <summary>
/// The eight rosters of P77a D3 as data: each compiler enumeration under an explicit map with no default arm. The
/// generator asserts its axes against these; the <c>*Roster_*</c> facts assert these against the compiler's
/// enumerations by reflection and Roslyn, without the generator.
/// </summary>
internal static class NameResolutionRosters
{
    // ---------------------------------------------------------------------------------------------------------
    // Measured literals, @ f1418767d by the facts below. A change is a change to the compiler's inventory:
    // re-measure, map the new value, and update the literal in the same commit.
    // ---------------------------------------------------------------------------------------------------------

    /// <summary><c>VariableSymbol</c> bools with the <c>Symbol</c> base's: 9 + 3.</summary>
    internal const int VariableSymbolBoolCensus = 13;

    /// <summary><c>FunctionSymbol</c>'s own bools (<c>BindingFlags.DeclaredOnly</c>, finding 8): the base's three are
    /// D3.a's flags, already mapped on <see cref="VariableFlags"/>, and no function reads them as a position.</summary>
    internal const int FunctionSymbolDeclaredBoolCensus = 10;

    /// <summary>Binder sites whose receiver type is <c>SymbolTable</c> or <c>Scope</c> (finding 6): the plan's 67 on the
    /// four <c>SymbolTable</c> receivers, plus <c>_globalScope</c> ×3, <c>merged</c> and <c>CurrentScope</c> ×2; plus
    /// NameResolver's module variable (plan-777361 D1) and the type body D2's pre-pass enters (×2). 69 since the four
    /// type checkers and that pre-pass enter a type body through one entry, <c>EnterTypeBodyScope</c>: its nested-type
    /// and type-parameter binders replace CheckClass's, CheckStruct's and CheckInterface's nested-type binders (3) and
    /// the four checkers' type-parameter binders (4). 65 since the checker defines a type parameter in one place,
    /// <c>DefineTypeParameter</c>: it replaces the binders of the signature pre-pass, CheckFunction, CheckInterface,
    /// CheckDelegate and <c>EnterTypeBodyScope</c> (5). 61 since NameResolver does the same, <c>DefineTypeParameters</c>:
    /// it replaces the binders of the class, struct, interface, delegate and union declarations (5). 60 since it defines
    /// a module function at one site, whether the name is free or a builtin's. 59 since a transitive base and a transitive
    /// interface are auto-imported by one method, <c>InheritanceResolver.TryAutoImport</c>. 63 since plan-892fe0 D7: a keyword
    /// walrus is a binder beside the bare one, and its refused position a third; <c>SymbolTable</c> has two wrappers more. 66 with the three stores of
    /// <c>SymbolTable.AsOf</c>, which checks the needle of an <c>in</c> with the names as they were.</summary>
    internal const int BinderSiteCensus = 66;

    /// <summary><c>TypeAnnotation</c>-typed AST properties: 23 since P93 D4 added <c>ComparisonChain.HeadCheckType</c>.</summary>
    internal const int TypeAnnotationScalarCensus = 23;

    /// <summary><c>IEnumerable&lt;TypeAnnotation&gt;</c>-typed AST properties (finding 5).</summary>
    internal const int TypeAnnotationCollectionCensus = 6;

    internal const int PatternSubclassCensus = 15;

    /// <summary>32 since plan-074752 D1 added <c>GlobalStatement</c> and <c>NonlocalStatement</c>.</summary>
    internal const int StatementSubclassCensus = 32;

    internal const int BlockFamilyCensus = 21;

    internal const int FunctionLikeFamilyCensus = 7;

    // ---------------------------------------------------------------------------------------------------------
    // Roster 1: binding kind (D3.a)
    // ---------------------------------------------------------------------------------------------------------

    internal static readonly ImmutableArray<BindingKind> ModuleLevelKinds = ImmutableArray.Create(
        BindingKind.ModuleVar, BindingKind.ModuleLet, BindingKind.ModuleLiteralConst, BindingKind.ModuleComputedConst,
        BindingKind.ModuleProperty, BindingKind.ModuleDef, BindingKind.ModuleClass, BindingKind.ModuleStruct,
        BindingKind.ModuleEnum, BindingKind.ModuleUnion, BindingKind.ModuleInterface, BindingKind.ModuleTypeAlias);

    internal static readonly ImmutableArray<BindingKind> TypeLevelKinds = ImmutableArray.Create(
        BindingKind.StaticField, BindingKind.StaticProperty, BindingKind.StaticMethod,
        BindingKind.ClassLiteralConst, BindingKind.ClassComputedConst, BindingKind.NestedType);

    internal static readonly ImmutableArray<BindingKind> InstanceKinds = ImmutableArray.Create(
        BindingKind.InstanceField, BindingKind.InstanceProperty, BindingKind.InstanceMethod, BindingKind.Constructor);

    internal static readonly ImmutableArray<BindingKind> PositionLocalKinds = ImmutableArray.Create(
        BindingKind.EnclosingLocal, BindingKind.Parameter, BindingKind.Inner, BindingKind.LocalVar, BindingKind.LocalLet,
        BindingKind.LocalLiteralConst, BindingKind.LocalComputedConst, BindingKind.LocalDef, BindingKind.LambdaTypedLocal);

    /// <summary>The one value that is the image of no symbol (finding 6: a builtin IS a symbol, bound by
    /// <c>SymbolTable.PopulateBuiltins</c>).</summary>
    internal static readonly ImmutableArray<BindingKind> NonSymbolKinds = ImmutableArray.Create(BindingKind.None);

    /// <summary>
    /// The defining scope decides the module / type / local split (D3.a, finding 7): all six <see cref="ScopeKind"/>
    /// values, no default arm. <c>InitializerHost</c> is where a comprehension / lambda / walrus local inside an
    /// initializer expression binds; <c>Transparent</c> holds only type parameters.
    /// </summary>
    internal static readonly IReadOnlyDictionary<ScopeKind, RosterEntry<BindingKind>> ScopeSplit = Roster.Map(
        (ScopeKind.Module, Roster.To(ModuleLevelKinds.Add(BindingKind.Builtin).Add(BindingKind.ImportedName).ToArray())),
        (ScopeKind.TypeBody, Roster.To(TypeLevelKinds.AddRange(InstanceKinds).ToArray())),
        (ScopeKind.FunctionLike, Roster.To(PositionLocalKinds.ToArray())),
        (ScopeKind.Block, Roster.To(
            BindingKind.EnclosingLocal, BindingKind.Inner, BindingKind.LocalVar, BindingKind.LocalLet,
            BindingKind.LocalLiteralConst, BindingKind.LocalComputedConst, BindingKind.LocalDef, BindingKind.LambdaTypedLocal)),
        (ScopeKind.InitializerHost, Roster.To(BindingKind.Inner)),
        (ScopeKind.Transparent, Roster.Out<BindingKind>(ExcludedAxis.TypeParametersAndDelegates,
            "a type-parameter scope declares no variable and no C# body (SymbolTable.ScopeKind.Transparent)")));

    internal static readonly IReadOnlyDictionary<SymbolKind, RosterEntry<BindingKind>> SymbolKinds = Roster.Map(
        (SymbolKind.Variable, Roster.Refined<BindingKind>(nameof(VariableCube))),
        (SymbolKind.Parameter, Roster.Refined<BindingKind>(nameof(ParameterModifiers))),
        (SymbolKind.Function, Roster.Refined<BindingKind>(nameof(FunctionCube))),
        (SymbolKind.Type, Roster.Refined<BindingKind>(nameof(TypeKinds))),
        (SymbolKind.Module, Roster.Out<BindingKind>(ExcludedAxis.ProjectRoute, "a module name needs a project route (i)")),
        (SymbolKind.Property, Roster.Out<BindingKind>(ExcludedAxis.DeadEnumValue,
            "no producer: a class property is the non-Symbol PropertySymbol, a module property is VariableSymbol.IsModuleProperty")),
        (SymbolKind.Event, Roster.Out<BindingKind>(ExcludedAxis.DeadEnumValue,
            "no producer: an event is an EventDef record on its owner")),
        (SymbolKind.TypeAlias, Roster.To(BindingKind.ModuleTypeAlias)),
        (SymbolKind.TypeParameter, Roster.Out<BindingKind>(ExcludedAxis.TypeParametersAndDelegates,
            "a T in class G[T] cannot be read or stored as a value (x)")));

    internal static readonly IReadOnlyDictionary<TypeKind, RosterEntry<BindingKind>> TypeKinds = Roster.Map(
        (TypeKind.Class, Roster.To(BindingKind.ModuleClass, BindingKind.NestedType)),
        (TypeKind.Struct, Roster.To(BindingKind.ModuleStruct, BindingKind.NestedType)),
        (TypeKind.Interface, Roster.To(BindingKind.ModuleInterface, BindingKind.NestedType)),
        (TypeKind.Enum, Roster.To(BindingKind.ModuleEnum)),
        (TypeKind.Union, Roster.To(BindingKind.ModuleUnion)),
        (TypeKind.Delegate, Roster.Out<BindingKind>(ExcludedAxis.TypeParametersAndDelegates,
            "no Sharpy declaration: () -> int is the annotation, whose binding is LambdaTypedLocal (x)")));

    internal static readonly IReadOnlyDictionary<TypeBodyMemberKind, RosterEntry<BindingKind>> MemberKinds = Roster.Map(
        (TypeBodyMemberKind.Field, Roster.To(
            BindingKind.StaticField, BindingKind.InstanceField, BindingKind.ClassLiteralConst, BindingKind.ClassComputedConst)),
        (TypeBodyMemberKind.Property, Roster.To(BindingKind.StaticProperty, BindingKind.InstanceProperty)),
        (TypeBodyMemberKind.Event, Roster.Out<BindingKind>(ExcludedAxis.EventsSplitPropertiesTupleStarStores, "events are #2400 (iii)")),
        (TypeBodyMemberKind.Method, Roster.To(BindingKind.StaticMethod, BindingKind.InstanceMethod)),
        (TypeBodyMemberKind.NestedType, Roster.To(BindingKind.NestedType)));

    internal static readonly IReadOnlyDictionary<ParameterModifier, RosterEntry<BindingKind>> ParameterModifiers = Roster.Map(
        (ParameterModifier.None, Roster.To(BindingKind.Parameter)),
        (ParameterModifier.Ref, Roster.Out<BindingKind>(ExcludedAxis.RefInParameterModifiers, "#2154 / #2156's class (xv)")),
        (ParameterModifier.Out, Roster.Refined<BindingKind>(CheckModifiedArgumentSite)),
        (ParameterModifier.In, Roster.Out<BindingKind>(ExcludedAxis.RefInParameterModifiers, "#2154 / #2156's class (xv)")));

    /// <summary>Every <c>bool</c> of <c>VariableSymbol</c>, the base's included (D3.a): by reflection against this map.</summary>
    internal static readonly IReadOnlyDictionary<string, RosterEntry<BindingKind>> VariableFlags = Roster.Map(
        ("IsParameter", Roster.To(BindingKind.Parameter)),
        ("IsConstant", Roster.To(
            BindingKind.ModuleLiteralConst, BindingKind.ModuleComputedConst, BindingKind.ClassLiteralConst,
            BindingKind.ClassComputedConst, BindingKind.LocalLiteralConst, BindingKind.LocalComputedConst)),
        ("IsStatic", Roster.To(BindingKind.StaticField)),
        ("IsCompileTimeConstant", Roster.To(
            BindingKind.ModuleLiteralConst, BindingKind.ClassLiteralConst, BindingKind.LocalLiteralConst)),
        ("IsModuleProperty", Roster.To(BindingKind.ModuleProperty)),
        ("IsLet", Roster.To(BindingKind.ModuleLet, BindingKind.LocalLet)),
        ("IsFinal", Roster.Out<BindingKind>(ExcludedAxis.NotAKind,
            "reads as its field kind; the @final store refusal is a kind rule (fidelity row 2), so it is no STORE outer")),
        ("HasDefaultValue", Roster.Out<BindingKind>(ExcludedAxis.DeclarationWithoutInitializer,
            "a declaration with no initializer reads the CLR default at every order (xii)")),
        ("HasPropertyGetter", Roster.Out<BindingKind>(ExcludedAxis.NotAKind,
            "ModuleProperty's STORE writability: a getter-only property is a must-refuse by kind, left out of the STORE outer axis")),
        ("HasPropertySetter", Roster.Out<BindingKind>(ExcludedAxis.NotAKind,
            "ModuleProperty's STORE writability: the StoreOuter ModuleProperty is the setter-bearing one; READ is unaffected")),
        ("IsNameBacktickEscaped", Roster.Out<BindingKind>(ExcludedAxis.NotAKind,
            "a lexer spelling fact; the generator never backtick-escapes")),
        ("IsReExport", Roster.Out<BindingKind>(ExcludedAxis.ProjectRoute, "a re-export needs a project route (i)")),
        ("IsErrorRecovery", Roster.Out<BindingKind>(ExcludedAxis.NotAKind,
            "a recovery symbol from BindRefusedCapture models no program binding")));

    /// <summary>The flag axis of <see cref="VariableCube"/>: the flags that decide a kind, and no flag.</summary>
    internal static readonly ImmutableArray<string> VariableCubeFlags =
        ImmutableArray.Create(NoFlag, "IsConstant", "IsStatic", "IsModuleProperty", "IsParameter");

    internal const string NoFlag = "NoFlag";

    internal static string CubeKey(SymbolKind kind, ScopeKind scope, string flag) => $"SymbolKind.{kind} × {scope} × {flag}";

    private const string NotInThisScope = "no binder of this scope sets the flag (D3.e's census)";

    /// <summary><c>SymbolKind.Variable</c> × defining <see cref="ScopeKind"/> × deciding flag: the whole product, so a
    /// flag alone never decides a kind. <c>IsLet</c> is no axis: it refuses the binding's stores and moves it to no other row.</summary>
    internal static readonly IReadOnlyDictionary<string, RosterEntry<BindingKind>> VariableCube = Roster.Map(
        (CubeKey(SymbolKind.Variable, ScopeKind.Module, NoFlag), Roster.To(BindingKind.ModuleVar, BindingKind.ModuleLet)),
        (CubeKey(SymbolKind.Variable, ScopeKind.Module, "IsConstant"), Roster.To(BindingKind.ModuleLiteralConst, BindingKind.ModuleComputedConst)),
        (CubeKey(SymbolKind.Variable, ScopeKind.Module, "IsStatic"), Roster.Out<BindingKind>(ExcludedAxis.NotAKind,
            "only a module property sets it at Module (NameResolver.Members.cs DeclaredModuleProperty), and IsModuleProperty decides that kind")),
        (CubeKey(SymbolKind.Variable, ScopeKind.Module, "IsModuleProperty"), Roster.To(BindingKind.ModuleProperty)),
        (CubeKey(SymbolKind.Variable, ScopeKind.Module, "IsParameter"), Roster.Out<BindingKind>(ExcludedAxis.NotAKind, NotInThisScope)),

        (CubeKey(SymbolKind.Variable, ScopeKind.TypeBody, NoFlag), Roster.To(BindingKind.InstanceField)),
        (CubeKey(SymbolKind.Variable, ScopeKind.TypeBody, "IsConstant"), Roster.To(BindingKind.ClassLiteralConst, BindingKind.ClassComputedConst)),
        (CubeKey(SymbolKind.Variable, ScopeKind.TypeBody, "IsStatic"), Roster.To(BindingKind.StaticField)),
        (CubeKey(SymbolKind.Variable, ScopeKind.TypeBody, "IsModuleProperty"), Roster.Out<BindingKind>(ExcludedAxis.NotAKind, NotInThisScope)),
        (CubeKey(SymbolKind.Variable, ScopeKind.TypeBody, "IsParameter"), Roster.Out<BindingKind>(ExcludedAxis.NotAKind, NotInThisScope)),

        (CubeKey(SymbolKind.Variable, ScopeKind.FunctionLike, NoFlag), Roster.To(BindingKind.LocalVar, BindingKind.LocalLet, BindingKind.EnclosingLocal, BindingKind.LambdaTypedLocal)),
        (CubeKey(SymbolKind.Variable, ScopeKind.FunctionLike, "IsConstant"), Roster.To(BindingKind.LocalLiteralConst, BindingKind.LocalComputedConst)),
        (CubeKey(SymbolKind.Variable, ScopeKind.FunctionLike, "IsStatic"), Roster.Out<BindingKind>(ExcludedAxis.NotAKind, NotInThisScope)),
        (CubeKey(SymbolKind.Variable, ScopeKind.FunctionLike, "IsModuleProperty"), Roster.Out<BindingKind>(ExcludedAxis.NotAKind, NotInThisScope)),
        (CubeKey(SymbolKind.Variable, ScopeKind.FunctionLike, "IsParameter"), Roster.To(BindingKind.Parameter, BindingKind.Inner)),

        (CubeKey(SymbolKind.Variable, ScopeKind.Block, NoFlag), Roster.To(BindingKind.LocalVar, BindingKind.LocalLet, BindingKind.EnclosingLocal, BindingKind.Inner, BindingKind.LambdaTypedLocal)),
        (CubeKey(SymbolKind.Variable, ScopeKind.Block, "IsConstant"), Roster.To(BindingKind.LocalLiteralConst, BindingKind.LocalComputedConst)),
        (CubeKey(SymbolKind.Variable, ScopeKind.Block, "IsStatic"), Roster.Out<BindingKind>(ExcludedAxis.NotAKind, NotInThisScope)),
        (CubeKey(SymbolKind.Variable, ScopeKind.Block, "IsModuleProperty"), Roster.Out<BindingKind>(ExcludedAxis.NotAKind, NotInThisScope)),
        (CubeKey(SymbolKind.Variable, ScopeKind.Block, "IsParameter"), Roster.Out<BindingKind>(ExcludedAxis.NotAKind, NotInThisScope)),

        (CubeKey(SymbolKind.Variable, ScopeKind.InitializerHost, NoFlag), Roster.To(BindingKind.Inner)),
        (CubeKey(SymbolKind.Variable, ScopeKind.InitializerHost, "IsConstant"), Roster.Out<BindingKind>(ExcludedAxis.NotAKind, NotInThisScope)),
        (CubeKey(SymbolKind.Variable, ScopeKind.InitializerHost, "IsStatic"), Roster.Out<BindingKind>(ExcludedAxis.NotAKind, NotInThisScope)),
        (CubeKey(SymbolKind.Variable, ScopeKind.InitializerHost, "IsModuleProperty"), Roster.Out<BindingKind>(ExcludedAxis.NotAKind, NotInThisScope)),
        (CubeKey(SymbolKind.Variable, ScopeKind.InitializerHost, "IsParameter"), Roster.Out<BindingKind>(ExcludedAxis.NotAKind, NotInThisScope)),

        (CubeKey(SymbolKind.Variable, ScopeKind.Transparent, NoFlag), Roster.Out<BindingKind>(ExcludedAxis.TypeParametersAndDelegates, NotInThisScope)),
        (CubeKey(SymbolKind.Variable, ScopeKind.Transparent, "IsConstant"), Roster.Out<BindingKind>(ExcludedAxis.TypeParametersAndDelegates, NotInThisScope)),
        (CubeKey(SymbolKind.Variable, ScopeKind.Transparent, "IsStatic"), Roster.Out<BindingKind>(ExcludedAxis.TypeParametersAndDelegates, NotInThisScope)),
        (CubeKey(SymbolKind.Variable, ScopeKind.Transparent, "IsModuleProperty"), Roster.Out<BindingKind>(ExcludedAxis.TypeParametersAndDelegates, NotInThisScope)),
        (CubeKey(SymbolKind.Variable, ScopeKind.Transparent, "IsParameter"), Roster.Out<BindingKind>(ExcludedAxis.TypeParametersAndDelegates, NotInThisScope)));

    /// <summary>The function axis of <see cref="FunctionCube"/>: an ordinary def, a <c>@static</c> one, and <c>__init__</c>.</summary>
    internal static readonly ImmutableArray<string> FunctionCubeClasses = ImmutableArray.Create(NoFlag, "IsStatic", "__init__");

    private const string NoDefStatementHere = "an expression position holds no def statement";

    private const string MemberOnly = "@static and the __init__ name class mean something only on a type's member; here they are the ordinary def's kind";

    /// <summary><c>SymbolKind.Function</c> × owner <see cref="ScopeKind"/> × function class. A lambda-typed local's binding is a
    /// variable (<see cref="VariableCube"/> holds it, which D3.1's round trip reads); its READ is the call, so D3.a maps it here too, for the form.</summary>
    internal static readonly IReadOnlyDictionary<string, RosterEntry<BindingKind>> FunctionCube = Roster.Map(
        (CubeKey(SymbolKind.Function, ScopeKind.Module, NoFlag), Roster.To(BindingKind.ModuleDef)),
        (CubeKey(SymbolKind.Function, ScopeKind.Module, "IsStatic"), Roster.Out<BindingKind>(ExcludedAxis.NotAKind, MemberOnly)),
        (CubeKey(SymbolKind.Function, ScopeKind.Module, "__init__"), Roster.Out<BindingKind>(ExcludedAxis.NotAKind, MemberOnly)),
        (CubeKey(SymbolKind.Function, ScopeKind.TypeBody, NoFlag), Roster.To(BindingKind.InstanceMethod)),
        (CubeKey(SymbolKind.Function, ScopeKind.TypeBody, "IsStatic"), Roster.To(BindingKind.StaticMethod)),
        (CubeKey(SymbolKind.Function, ScopeKind.TypeBody, "__init__"), Roster.To(BindingKind.Constructor)),
        (CubeKey(SymbolKind.Function, ScopeKind.FunctionLike, NoFlag), Roster.To(BindingKind.LocalDef, BindingKind.LambdaTypedLocal)),
        (CubeKey(SymbolKind.Function, ScopeKind.FunctionLike, "IsStatic"), Roster.Out<BindingKind>(ExcludedAxis.NotAKind, MemberOnly)),
        (CubeKey(SymbolKind.Function, ScopeKind.FunctionLike, "__init__"), Roster.Out<BindingKind>(ExcludedAxis.NotAKind, MemberOnly)),
        (CubeKey(SymbolKind.Function, ScopeKind.Block, NoFlag), Roster.To(BindingKind.LocalDef)),
        (CubeKey(SymbolKind.Function, ScopeKind.Block, "IsStatic"), Roster.Out<BindingKind>(ExcludedAxis.NotAKind, MemberOnly)),
        (CubeKey(SymbolKind.Function, ScopeKind.Block, "__init__"), Roster.Out<BindingKind>(ExcludedAxis.NotAKind, MemberOnly)),
        (CubeKey(SymbolKind.Function, ScopeKind.InitializerHost, NoFlag), Roster.Out<BindingKind>(ExcludedAxis.NotAKind, NoDefStatementHere)),
        (CubeKey(SymbolKind.Function, ScopeKind.InitializerHost, "IsStatic"), Roster.Out<BindingKind>(ExcludedAxis.NotAKind, NoDefStatementHere)),
        (CubeKey(SymbolKind.Function, ScopeKind.InitializerHost, "__init__"), Roster.Out<BindingKind>(ExcludedAxis.NotAKind, NoDefStatementHere)),
        (CubeKey(SymbolKind.Function, ScopeKind.Transparent, NoFlag), Roster.Out<BindingKind>(ExcludedAxis.TypeParametersAndDelegates, NotInThisScope)),
        (CubeKey(SymbolKind.Function, ScopeKind.Transparent, "IsStatic"), Roster.Out<BindingKind>(ExcludedAxis.TypeParametersAndDelegates, NotInThisScope)),
        (CubeKey(SymbolKind.Function, ScopeKind.Transparent, "__init__"), Roster.Out<BindingKind>(ExcludedAxis.TypeParametersAndDelegates, NotInThisScope)));

    // ---------------------------------------------------------------------------------------------------------
    // Roster 2: binder sites (D3.e STORE), keyed <file>:<enclosing method>(<argument text>)[#n]. #n numbers the
    // sites with one text in one method, in source order: the two CheckWith(varSymbol) sites bind different things.
    // ---------------------------------------------------------------------------------------------------------

    internal const string CheckModifiedArgumentSite = "TypeChecker.Expressions.cs:CheckModifiedArgument(newSymbol)";

    internal const string ImportBinderSite = "ImportResolver.Symbols.cs:BindImportName(symbol)";

    private const string TypeParameter = "a type parameter is never a value binding (x)";

    private const string ProjectRouteBinder = "an import or a project phase binds this: a single-file generator cannot enumerate it (i)";

    internal static readonly IReadOnlyDictionary<string, BinderImage> BinderSites = Roster.Map(
        // STORE forms
        ("TypeChecker.Statements.cs:CheckAssignment(newSymbol)", BinderImage.Store(StoreForm.Assign, BindingKind.LocalVar, BindingKind.LocalLet, BindingKind.LambdaTypedLocal)),
        // A module variable or `let` is NameResolver's declaration (plan-777361 D1): this store declares locals only.
        ("TypeChecker.Statements.cs:CheckVariableDeclaration(newSymbol)", BinderImage.Store(StoreForm.LetOrVar, BindingKind.LocalVar, BindingKind.LocalLet, BindingKind.LambdaTypedLocal)),
        ("TypeChecker.Expressions.cs:CheckWalrusExpression(newSymbol)#3", BinderImage.Store(StoreForm.Walrus, BindingKind.LocalVar, BindingKind.Inner)),
        (CheckModifiedArgumentSite, BinderImage.StoreAndLocal(StoreForm.OutLet, LocalTarget.OutLet, BindingKind.LocalLet)),

        // LOCAL construct targets
        ("TypeChecker.Statements.cs:CheckFor(loopVarSymbol)", BinderImage.Local(LocalTarget.For)),
        ("TypeChecker.Statements.cs:CheckTry(varSymbol)", BinderImage.Local(LocalTarget.ExceptAs)),
        ("TypeChecker.Statements.cs:CheckWith(varSymbol)#2", BinderImage.Local(LocalTarget.WithAs)),
        ("TypeChecker.Expressions.Literals.cs:CheckComprehensionForClause(loopVarSymbol)", BinderImage.Local(LocalTarget.Comprehension, BindingKind.Inner)),
        ("TypeChecker.Statements.Patterns.cs:CheckPattern(newSymbol)", BinderImage.Local(LocalTarget.MatchCapture)),
        ("TypeChecker.Statements.Patterns.cs:BindAsPatternCapture(newSymbol)", BinderImage.Local(LocalTarget.AsPatternCapture)),

        // Declaring kinds
        ("NameResolver.Declarations.cs:ResolveClassDeclaration(typeSymbol)", BinderImage.Declaring(BindingKind.ModuleClass)),
        ("NameResolver.Declarations.cs:ResolveStructDeclaration(typeSymbol)", BinderImage.Declaring(BindingKind.ModuleStruct)),
        ("NameResolver.Declarations.cs:ResolveInterfaceDeclaration(typeSymbol)", BinderImage.Declaring(BindingKind.ModuleInterface)),
        ("NameResolver.Declarations.cs:ResolveEnumDeclaration(typeSymbol)", BinderImage.Declaring(BindingKind.ModuleEnum)),
        ("NameResolver.Declarations.cs:ResolveUnionDeclaration(unionSymbol)", BinderImage.Declaring(BindingKind.ModuleUnion)),
        ("NameResolver.Members.cs:ResolveFunctionDeclaration(funcSymbol)", BinderImage.Declaring(BindingKind.ModuleDef)),
        ("NameResolver.Members.cs:TryDeclareMember(member)", BinderImage.Declaring(
            BindingKind.StaticField, BindingKind.StaticMethod, BindingKind.InstanceField, BindingKind.InstanceMethod, BindingKind.Constructor)),
        ("NameResolver.Members.cs:ResolveConstantDeclaration(varSymbol)", BinderImage.Declaring(BindingKind.ModuleLiteralConst, BindingKind.ModuleComputedConst)),
        ("NameResolver.Members.cs:ResolveModuleVariableDeclaration(new VariableSymbol)", BinderImage.Declaring(BindingKind.ModuleVar, BindingKind.ModuleLet)),
        ("TypeChecker.Statements.cs:CheckVariableDeclaration(constSymbol)", BinderImage.Declaring(BindingKind.LocalLiteralConst, BindingKind.LocalComputedConst)),
        ("TypeChecker.Statements.cs:DefineTypeBodyConstFields(field)", BinderImage.Declaring(BindingKind.ClassLiteralConst, BindingKind.ClassComputedConst)),
        ("NameResolver.Members.cs:ResolveModulePropertyDeclaration(propSymbol)", BinderImage.Declaring(BindingKind.ModuleProperty)),
        ("NameResolver.Members.cs:ResolveTypeAliasDeclaration(TypeAliasSymbol.CreateFrom(typeAlias, _currentFilePath))", BinderImage.Declaring(BindingKind.ModuleTypeAlias)),
        ("TypeChecker.Definitions.cs:CheckFunction(nestedFuncSymbol)", BinderImage.Declaring(BindingKind.LocalDef)),
        // The one type-body entry: a type's checker, and D2's pre-pass entering a body to resolve its declared
        // members or to check a value at its first read (plan-777361 D2).
        ("TypeChecker.DeclarationOrder.cs:EnterTypeBodyScope(nestedType)", BinderImage.Declaring(BindingKind.NestedType)),
        ("TypeChecker.Definitions.cs:RegisterFunctionParameters(paramSymbol)", BinderImage.Declaring(BindingKind.Parameter)),
        ("TypeChecker.Expressions.Access.Lambdas.cs:CheckLambda(paramSymbol)", BinderImage.Declaring(BindingKind.Inner)),
        ("TypeChecker.Definitions.cs:CheckModuleProperty(paramSymbol)", BinderImage.Declaring(BindingKind.Parameter)),
        ("TypeChecker.Definitions.cs:CheckClassProperty(paramSymbol)", BinderImage.Declaring(BindingKind.Parameter)),

        // The global scope (finding 6): a builtin is a symbol, and these are its binders.
        ("SymbolTable.cs:PopulateBuiltins(typeSymbol)", BinderImage.Declaring(BindingKind.Builtin)),
        ("SymbolTable.cs:PopulateBuiltins(name, typeSymbol)", BinderImage.Declaring(BindingKind.Builtin)),
        ("SymbolTable.cs:PopulateBuiltins(funcSymbol)", BinderImage.Declaring(BindingKind.Builtin)),

        // The one import binder (D2.9): its single-file spelling is a named outer beside Builtin. The module-qualified and
        // other-user-module spellings of the same site stay ExcludedAxis.ProjectRoute (i).
        (ImportBinderSite, BinderImage.Declaring(BindingKind.ImportedName)),

        // Excluded: the census's own subject
        ("TypeChecker.Expressions.cs:CheckWalrusExpression(newSymbol)", BinderImage.Out(ExcludedAxis.NotAKind, "a keyword walrus with no home is refused (SPY0704): bound so that its reads are not refused too")),
        ("TypeChecker.Expressions.cs:CheckWalrusExpression(newSymbol)#2", BinderImage.Out(ExcludedAxis.NotAKind, "the keyword walrus: StoreSpelling.LetWalrus and VarWalrus, which declare as StoreForm.LetOrVar does")),
        ("SymbolTable.cs:Define(symbol, CurrentScope)", BinderImage.Out(ExcludedAxis.CompilerInternal, "SymbolTable.Define over the wrapper that takes a scope: every other row is its caller")),
        ("SymbolTable.cs:DefineInBlock(symbol, scope)", BinderImage.Out(ExcludedAxis.CompilerInternal, "SymbolTable.DefineInBlock over the wrapper that takes a scope: every other row is its caller")),
        ("SymbolTable.cs:AsOf(name, was)", BinderImage.Out(ExcludedAxis.CompilerInternal, "SymbolTable.AsOf puts back what a name meant before the container of an `in` was checked: no new binding")),
        ("SymbolTable.cs:AsOf(name, now)", BinderImage.Out(ExcludedAxis.CompilerInternal, "SymbolTable.AsOf keeps in view a variable of the container that the needle stores too: no new binding")),
        ("SymbolTable.cs:AsOf(name, now)#2", BinderImage.Out(ExcludedAxis.CompilerInternal, "SymbolTable.AsOf brings back what the container defined: no new binding")),
        ("SymbolTable.cs:Define(symbol)", BinderImage.Out(ExcludedAxis.CompilerInternal, "the SymbolTable.Define wrapper over Scope.Define: every other row is its caller")),
        ("SymbolTable.cs:TryDefine(symbol)", BinderImage.Out(ExcludedAxis.CompilerInternal, "the SymbolTable.TryDefine wrapper over Scope.Define: every other row is its caller")),

        // Excluded: type parameters (5)
        ("NameResolver.Declarations.cs:DefineTypeParameters(new TypeParameterSymbol)", BinderImage.Out(ExcludedAxis.TypeParametersAndDelegates, TypeParameter)),
        ("TypeResolver.cs:ResolveInTypeParameterScope(new TypeParameterSymbol)", BinderImage.Out(ExcludedAxis.TypeParametersAndDelegates, TypeParameter)),
        ("TypeResolver.cs:ExpandGenericTypeAlias(typeParamSymbol)", BinderImage.Out(ExcludedAxis.TypeParametersAndDelegates, TypeParameter)),
        ("GenericTypeInferenceService.cs:PushConstraintScope(new TypeParameterSymbol)", BinderImage.Out(ExcludedAxis.TypeParametersAndDelegates, TypeParameter)),
        ("TypeChecker.Definitions.cs:DefineTypeParameter(new TypeParameterSymbol)", BinderImage.Out(ExcludedAxis.TypeParametersAndDelegates, TypeParameter)),

        // Excluded: each with its axis
        ("NameResolver.Declarations.cs:ResolveDelegateDeclaration(typeSymbol)", BinderImage.Out(ExcludedAxis.TypeParametersAndDelegates, "the delegate kind has no value spelling (x)")),
        ("TypeChecker.Definitions.cs:CheckEvent(paramSymbol)", BinderImage.Out(ExcludedAxis.EventsSplitPropertiesTupleStarStores, "an event accessor's value parameter (iii)")),
        ("TypeChecker.Definitions.cs:CheckPropertyObservers(selfSymbol)", BinderImage.Out(ExcludedAxis.PropertyObservers, "experimental, behind property_observers (iv)")),
        ("TypeChecker.Definitions.cs:CheckPropertyObservers(paramSymbol)", BinderImage.Out(ExcludedAxis.PropertyObservers, "experimental, behind property_observers (iv)")),
        ("TypeChecker.Definitions.cs:ResolvePropertyTypes(backingField)", BinderImage.Out(ExcludedAxis.CompilerInternal, "a synthesized backing field: no user spelling")),
        ("TypeChecker.Utilities.cs:RegisterScopedTypeAlias(TypeAliasSymbol.CreateFrom(typeAlias, _currentFilePath))", BinderImage.Out(ExcludedAxis.FunctionScopedTypeAlias, "a TYPE-name binding inside a body (xi)")),
        ("TypeChecker.Statements.cs:CheckWith(varSymbol)", BinderImage.Out(ExcludedAxis.AssertRaisesCapture, "the assert_raises capture, defined in the ENCLOSING scope (xiv)")),
        ("TypeChecker.Statements.Patterns.cs:BindRefusedCapture(recovery)", BinderImage.Out(ExcludedAxis.NotAKind, "error recovery: IsErrorRecovery models no program binding")),
        ("TypeChecker.Statements.Patterns.cs:CheckTupleUnpackingElements(newSymbol)", BinderImage.Out(ExcludedAxis.EventsSplitPropertiesTupleStarStores, "a tuple store (iii)")),
        ("TypeChecker.Statements.Unpacking.cs:DefineUnpackingSymbol(symbol)", BinderImage.Out(ExcludedAxis.EventsSplitPropertiesTupleStarStores, "a tuple / star store (iii)")),
        ("InheritanceResolver.cs:TryAutoImport(found)", BinderImage.Out(ExcludedAxis.ProjectRoute, ProjectRouteBinder)),
        ("TypeChecker.Expressions.cs:TryResolveInlineClrNamespace(moduleSymbol)", BinderImage.Out(ExcludedAxis.ProjectRoute, ProjectRouteBinder)),
        ("ProjectCompiler.Initialization.cs:RestoreCachedSymbols(symbol)", BinderImage.Out(ExcludedAxis.ProjectRoute, ProjectRouteBinder)),
        ("ProjectCompiler.Initialization.cs:RestoreCachedSymbols(symbol)#2", BinderImage.Out(ExcludedAxis.ProjectRoute, ProjectRouteBinder)),
        ("ProjectCompiler.Initialization.cs:RestoreCachedSymbols(symbol)#3", BinderImage.Out(ExcludedAxis.ProjectRoute, ProjectRouteBinder)),
        ("ProjectCompiler.Phases.cs:CollectTypeDeclarations(symbol)", BinderImage.Out(ExcludedAxis.ProjectRoute, ProjectRouteBinder)),
        ("SymbolTable.cs:MergeFrom(symbol)", BinderImage.Out(ExcludedAxis.ProjectRoute, "the per-file to project merge (i)")),
        ("RoslynEmitter.ModuleClass.cs:GenerateModuleMembers(enumSymbol)", BinderImage.Out(ExcludedAxis.CompilerInternal, "the emitter's own table re-registering a declared symbol: not a semantic binder")),
        ("RoslynEmitter.ModuleClass.cs:GenerateModuleMembers(unionSymbol)", BinderImage.Out(ExcludedAxis.CompilerInternal, "the emitter's own table re-registering a declared symbol: not a semantic binder")));

    /// <summary>The store forms with NO binder site. <c>+=</c> never creates a binding: SPY0600 / SPY0200 on an undeclared name.</summary>
    internal static readonly ImmutableArray<StoreForm> NoSiteStoreForms = ImmutableArray.Create(StoreForm.Augmented);

    /// <summary>
    /// The spellings <c>CheckModifiedArgument(newSymbol)</c> binds, one site with four spellings. <c>out let</c> always
    /// introduces (R-BM, #1974), which is the <see cref="StoreForm.OutLet"/> a let by another spelling; <c>out v: T</c> and
    /// <c>out v: auto</c> rebind an existing variable as a walrus does (the checker's own comment), so they are the
    /// <c>out</c> store of excluded axis (iii) and NOT that form. Asserted against the parser's <c>Introducer</c>.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, RosterEntry<StoreForm>> OutSpellings = Roster.Map(
        ("out let v", Roster.To(StoreForm.OutLet)),
        ("out let v: int", Roster.To(StoreForm.OutLet)),
        ("out v: int", Roster.Out<StoreForm>(ExcludedAxis.EventsSplitPropertiesTupleStarStores,
            "rebinds a variable of the same function: an out store of (iii), #2154 / #2156 / P21d; over an outer binding it declares (axis 14)")),
        ("out v: auto", Roster.Out<StoreForm>(ExcludedAxis.EventsSplitPropertiesTupleStarStores,
            "rebinds a variable of the same function: an out store of (iii), #2154 / #2156 / P21d; over an outer binding it declares (axis 14)")));

    // ---------------------------------------------------------------------------------------------------------
    // Roster 3: class-body positions (D3.c (1))
    // ---------------------------------------------------------------------------------------------------------

    internal static string ClassBodyKey(string position, string slot) => $"{position} × {slot}";

    /// <summary>The pairs the dispatch builds. Every other pair of the 8 × 6 product is on <see cref="UnbuiltClassBodyPairs"/>.</summary>
    internal static readonly IReadOnlyDictionary<string, RosterEntry<ReadPosition>> ClassBodyPairs = Roster.Map(
        (ClassBodyKey("MethodBody", "Body"), Roster.To(
            ReadPosition.MethodBody, ReadPosition.StaticMethodBody, ReadPosition.InitBody, ReadPosition.AccessorGetBody,
            ReadPosition.AccessorSetBody, ReadPosition.NestedClassMethodBody, ReadPosition.NestedDefInMethod)),
        (ClassBodyKey("StaticInitializer", "Field"), Roster.To(ReadPosition.StaticInitializer)),
        (ClassBodyKey("InstanceInitializer", "Field"), Roster.To(
            ReadPosition.InstanceFieldInitializer, ReadPosition.DataclassInitFieldInitializer, ReadPosition.StructInitFieldInitializer)),
        (ClassBodyKey("ParameterDefault", "SynthesizedConstructorField"), Roster.To(
            ReadPosition.DataclassFieldInitializer, ReadPosition.StructFieldInitializer)),
        (ClassBodyKey("ConstInitializer", "Const"), Roster.To(ReadPosition.ConstInitializer)),
        (ClassBodyKey("StaticInitializer", "Property"), Roster.To(ReadPosition.StaticPropertyDefault)),
        (ClassBodyKey("InstanceInitializer", "Property"), Roster.To(ReadPosition.InstancePropertyDefault)),
        (ClassBodyKey("ParameterDefault", "Parameter"), Roster.To(ReadPosition.ParameterDefault)),
        // plan-777361 D4: the bodies between a class-level read and its type body that hide the type body's variables.
        (ClassBodyKey("LambdaBody", "Body"), Roster.Refined<ReadPosition>("Nesting.Lambda at a class-level position")),
        (ClassBodyKey("ComprehensionBody", "Body"), Roster.To(ReadPosition.ComprehensionElement)),
        (ClassBodyKey("NestedTypeBody", "Body"), Roster.Refined<ReadPosition>(
            "DeclaringRelation (enclosing / sibling) at a nested type's class-level positions")),
        // plan-777361 D8: a type's method's bracket-attribute argument, read where the method is declared. This pool has
        // no attribute position: the cells are ScopeMeaningDifferentialTests' constant-kind attribute hosts.
        (ClassBodyKey("ParameterDefault", "AttributeArgument"), Roster.Refined<ReadPosition>(
            "ScopeMeaningDifferentialTests' constant-kind DecoratorArgument hosts (plan-777361 D8)")));

    /// <summary>The rest of the product, each a pair no <c>ClassBodyReader</c> construction names.</summary>
    internal static readonly ImmutableArray<string> UnbuiltClassBodyPairs = ImmutableArray.Create(
        ClassBodyKey("MethodBody", "Field"),
        ClassBodyKey("MethodBody", "Property"),
        ClassBodyKey("MethodBody", "Const"),
        ClassBodyKey("MethodBody", "Parameter"),
        ClassBodyKey("MethodBody", "SynthesizedConstructorField"),
        ClassBodyKey("InstanceInitializer", "Body"),
        ClassBodyKey("InstanceInitializer", "Const"),
        ClassBodyKey("InstanceInitializer", "Parameter"),
        ClassBodyKey("InstanceInitializer", "SynthesizedConstructorField"),
        ClassBodyKey("StaticInitializer", "Body"),
        ClassBodyKey("StaticInitializer", "Const"),
        ClassBodyKey("StaticInitializer", "Parameter"),
        ClassBodyKey("StaticInitializer", "SynthesizedConstructorField"),
        ClassBodyKey("ConstInitializer", "Body"),
        ClassBodyKey("ConstInitializer", "Field"),
        ClassBodyKey("ConstInitializer", "Property"),
        ClassBodyKey("ConstInitializer", "Parameter"),
        ClassBodyKey("ConstInitializer", "SynthesizedConstructorField"),
        ClassBodyKey("ParameterDefault", "Body"),
        ClassBodyKey("ParameterDefault", "Field"),
        ClassBodyKey("ParameterDefault", "Property"),
        ClassBodyKey("ParameterDefault", "Const"),
        ClassBodyKey("LambdaBody", "Field"),
        ClassBodyKey("LambdaBody", "Property"),
        ClassBodyKey("LambdaBody", "Const"),
        ClassBodyKey("LambdaBody", "Parameter"),
        ClassBodyKey("LambdaBody", "SynthesizedConstructorField"),
        ClassBodyKey("ComprehensionBody", "Field"),
        ClassBodyKey("ComprehensionBody", "Property"),
        ClassBodyKey("ComprehensionBody", "Const"),
        ClassBodyKey("ComprehensionBody", "Parameter"),
        ClassBodyKey("ComprehensionBody", "SynthesizedConstructorField"),
        ClassBodyKey("NestedTypeBody", "Field"),
        ClassBodyKey("NestedTypeBody", "Property"),
        ClassBodyKey("NestedTypeBody", "Const"),
        ClassBodyKey("NestedTypeBody", "Parameter"),
        ClassBodyKey("NestedTypeBody", "SynthesizedConstructorField"),
        ClassBodyKey("MethodBody", "AttributeArgument"),
        ClassBodyKey("InstanceInitializer", "AttributeArgument"),
        ClassBodyKey("StaticInitializer", "AttributeArgument"),
        ClassBodyKey("ConstInitializer", "AttributeArgument"),
        ClassBodyKey("LambdaBody", "AttributeArgument"),
        ClassBodyKey("ComprehensionBody", "AttributeArgument"),
        ClassBodyKey("NestedTypeBody", "AttributeArgument"));

    // ---------------------------------------------------------------------------------------------------------
    // Roster 4: body positions (D3.c (2))
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The FunctionLike families of <c>ClassifyScope</c>, through <c>ScopeNameFamilies()</c>.</summary>
    internal static readonly IReadOnlyDictionary<string, RosterEntry<ReadPosition>> FunctionLikeFamilies = Roster.Map(
        ("lambda", Roster.To(ReadPosition.LambdaStored, ReadPosition.LambdaImmediate, ReadPosition.LambdaPassed)),
        ("function:", Roster.Refined<ReadPosition>($"{nameof(FunctionFlags)} × {nameof(FunctionOwners)}")),
        ("property:", Roster.To(ReadPosition.AccessorGetBody, ReadPosition.AccessorSetBody, ReadPosition.ModuleAccessorBody)),
        ("pre-pass:", Roster.Out<ReadPosition>(ExcludedAxis.CompilerInternal, "the checker's signature pre-pass: no user position")),
        ("observer:", Roster.Out<ReadPosition>(ExcludedAxis.PropertyObservers, "experimental, behind property_observers (iv)")),
        ("event:", Roster.Out<ReadPosition>(ExcludedAxis.EventsSplitPropertiesTupleStarStores, "an event accessor body (iii)")),
        ("interface-method:", Roster.Out<ReadPosition>(ExcludedAxis.InterfaceUnionEnumGenericHosts, "an interface default method's host (ii)")));

    /// <summary><c>FunctionSymbol</c>'s own bools with <c>BindingFlags.DeclaredOnly</c> (finding 8).</summary>
    internal static readonly IReadOnlyDictionary<string, RosterEntry<ReadPosition>> FunctionFlags = Roster.Map(
        ("IsStatic", Roster.To(ReadPosition.StaticMethodBody)),
        ("IsGenerator", Roster.To(ReadPosition.GeneratorBody)),
        ("IsAsync", Roster.Out<ReadPosition>(ExcludedAxis.AsyncBodies, "the same function: family; the twin needs an await chain (xiii)")),
        ("IsAbstract", Roster.Out<ReadPosition>(ExcludedAxis.NotAKind, "an abstract method has no body to read from")),
        ("IsVirtual", Roster.Out<ReadPosition>(ExcludedAxis.NotAKind, "dispatch, not scope: the inherited read is the declaring-type base axis")),
        ("IsOverride", Roster.Out<ReadPosition>(ExcludedAxis.NotAKind, "dispatch, not scope: the inherited read is the declaring-type base axis")),
        ("IsGeneric", Roster.Out<ReadPosition>(ExcludedAxis.TypeParametersAndDelegates, "a generic body is the same family; its type parameters are (x)")),
        ("IsMustUse", Roster.Out<ReadPosition>(ExcludedAxis.NotAKind, "a decorator fact that leaves the scope family unchanged")),
        ("IsCached", Roster.Out<ReadPosition>(ExcludedAxis.NotAKind, "a decorator fact: a @cached body is a function body")),
        ("IsFormatTemplateReceiver", Roster.Out<ReadPosition>(ExcludedAxis.NotAKind, "a CLR-discovered fact: no Sharpy body carries it")));

    internal static string OwnerKey(ScopeKind owner, FunctionNameClass nameClass) => $"function: × owner {owner} × {nameClass}";

    private const string NameClassIsAMemberFact = "the __init__ name class is a member fact: outside a type body it is the ordinary row's position";

    /// <summary><c>function:</c> × owner <see cref="ScopeKind"/> × name class. A nested type's method is the TypeBody owner.</summary>
    internal static readonly IReadOnlyDictionary<string, RosterEntry<ReadPosition>> FunctionOwners = Roster.Map(
        (OwnerKey(ScopeKind.Module, FunctionNameClass.Ordinary), Roster.To(ReadPosition.FunctionBody)),
        (OwnerKey(ScopeKind.Module, FunctionNameClass.Init), Roster.Out<ReadPosition>(ExcludedAxis.NotAKind, NameClassIsAMemberFact)),
        (OwnerKey(ScopeKind.TypeBody, FunctionNameClass.Ordinary), Roster.To(ReadPosition.MethodBody, ReadPosition.NestedClassMethodBody)),
        (OwnerKey(ScopeKind.TypeBody, FunctionNameClass.Init), Roster.To(ReadPosition.InitBody)),
        (OwnerKey(ScopeKind.FunctionLike, FunctionNameClass.Ordinary), Roster.To(ReadPosition.NestedDefInFunction, ReadPosition.NestedDefInMethod)),
        (OwnerKey(ScopeKind.FunctionLike, FunctionNameClass.Init), Roster.Out<ReadPosition>(ExcludedAxis.NotAKind, NameClassIsAMemberFact)),
        (OwnerKey(ScopeKind.Block, FunctionNameClass.Ordinary), Roster.Out<ReadPosition>(ExcludedAxis.PrunedRepresentative,
            "a def inside a block is transparent to the walk: the FunctionLike owner's nested def stays")),
        (OwnerKey(ScopeKind.Block, FunctionNameClass.Init), Roster.Out<ReadPosition>(ExcludedAxis.NotAKind, NameClassIsAMemberFact)),
        (OwnerKey(ScopeKind.InitializerHost, FunctionNameClass.Ordinary), Roster.Out<ReadPosition>(ExcludedAxis.NotAKind, NoDefStatementHere)),
        (OwnerKey(ScopeKind.InitializerHost, FunctionNameClass.Init), Roster.Out<ReadPosition>(ExcludedAxis.NotAKind, NoDefStatementHere)),
        (OwnerKey(ScopeKind.Transparent, FunctionNameClass.Ordinary), Roster.Out<ReadPosition>(ExcludedAxis.TypeParametersAndDelegates, NotInThisScope)),
        (OwnerKey(ScopeKind.Transparent, FunctionNameClass.Init), Roster.Out<ReadPosition>(ExcludedAxis.TypeParametersAndDelegates, NotInThisScope)));

    /// <summary>The ride-along nestings: a comprehension family's two read positions, on its host position.</summary>
    internal static readonly ImmutableArray<ReadPosition> ComprehensionNestings =
        ImmutableArray.Create(ReadPosition.ComprehensionIterable, ReadPosition.ComprehensionElement);

    // ---------------------------------------------------------------------------------------------------------
    // Roster 5: module positions (D3.c (3))
    // ---------------------------------------------------------------------------------------------------------

    private const string Executable = "refused by kind at every order: ModuleLevelValidator files it SPY0340 (fidelity row 2)";

    /// <summary>A declaration (N6) is refused at module level by the type checker, SPY0623 (plan-074752 D2), which replaced
    /// ModuleLevelValidator's interim SPY0340: the validator admits it and the checker's arm refuses it, both checked.</summary>
    internal const string RefusedByTheChecker = "refused by kind at every order: the type checker files it SPY0623 (plan-074752 D2)";

    private static readonly ReadPosition[] CommonClassBody =
    {
        ReadPosition.BaseList, ReadPosition.StaticInitializer, ReadPosition.ConstInitializer,
        ReadPosition.StaticPropertyDefault, ReadPosition.InstancePropertyDefault, ReadPosition.ParameterDefault,
        ReadPosition.MethodBody,
    };

    /// <summary>Every <c>Statement</c> subclass against <c>ModuleLevelValidator</c>'s split, which a fact parses. A
    /// <see cref="ExcludedAxis.RefusedByKind"/> entry is on the validator's executable side, and only those are.</summary>
    internal static readonly IReadOnlyDictionary<string, RosterEntry<ReadPosition>> Statements = Roster.Map(
        (nameof(VariableDeclaration), Roster.To(ReadPosition.ModuleInitializer)),
        (nameof(PropertyDef), Roster.To(ReadPosition.ModulePropertyInitializer, ReadPosition.ModuleAccessorBody)),
        (nameof(FunctionDef), Roster.To(ReadPosition.ParameterDefault, ReadPosition.FunctionBody)),
        (nameof(ClassDef), Roster.To(CommonClassBody.Concat(new[]
        {
            ReadPosition.InstanceFieldInitializer, ReadPosition.DataclassFieldInitializer, ReadPosition.DataclassInitFieldInitializer,
        }).ToArray())),
        (nameof(StructDef), Roster.To(CommonClassBody.Concat(new[]
        {
            ReadPosition.StructFieldInitializer, ReadPosition.StructInitFieldInitializer,
        }).ToArray())),
        (nameof(InterfaceDef), Roster.To(ReadPosition.BaseList)),
        (nameof(EnumDef), Roster.To(ReadPosition.EnumMemberValue)),
        (nameof(UnionDef), Roster.Refined<ReadPosition>($"{nameof(TypeAnnotationProperties)}: UnionCaseField.Type")),
        (nameof(TypeAlias), Roster.To(ReadPosition.TypeAliasTarget)),
        (nameof(DelegateDef), Roster.Out<ReadPosition>(ExcludedAxis.TypeParametersAndDelegates, "(x)")),
        (nameof(EventDef), Roster.Out<ReadPosition>(ExcludedAxis.EventsSplitPropertiesTupleStarStores, "(iii): a module event is SPY0708 by kind")),
        (nameof(ImportStatement), Roster.Out<ReadPosition>(ExcludedAxis.ProjectRoute, "(i)")),
        (nameof(FromImportStatement), Roster.Out<ReadPosition>(ExcludedAxis.ProjectRoute, "(i)")),
        (nameof(DecoratedStatement), Roster.Refined<ReadPosition>("transparent: ModuleLevelValidator classifies UnwrapDecorated()'s inner statement")),
        (nameof(Assignment), Roster.Out<ReadPosition>(ExcludedAxis.RefusedByKind, Executable)),
        (nameof(ExpressionStatement), Roster.Out<ReadPosition>(ExcludedAxis.RefusedByKind, Executable)),
        (nameof(IfStatement), Roster.Out<ReadPosition>(ExcludedAxis.RefusedByKind, Executable)),
        (nameof(WhileStatement), Roster.Out<ReadPosition>(ExcludedAxis.RefusedByKind, Executable)),
        (nameof(ForStatement), Roster.Out<ReadPosition>(ExcludedAxis.RefusedByKind, Executable)),
        (nameof(TryStatement), Roster.Out<ReadPosition>(ExcludedAxis.RefusedByKind, Executable)),
        (nameof(WithStatement), Roster.Out<ReadPosition>(ExcludedAxis.RefusedByKind, Executable)),
        (nameof(AssertStatement), Roster.Out<ReadPosition>(ExcludedAxis.RefusedByKind, Executable)),
        (nameof(ReturnStatement), Roster.Out<ReadPosition>(ExcludedAxis.RefusedByKind, Executable)),
        (nameof(BreakStatement), Roster.Out<ReadPosition>(ExcludedAxis.RefusedByKind, Executable)),
        (nameof(ContinueStatement), Roster.Out<ReadPosition>(ExcludedAxis.RefusedByKind, Executable)),
        (nameof(RaiseStatement), Roster.Out<ReadPosition>(ExcludedAxis.RefusedByKind, Executable)),
        (nameof(PassStatement), Roster.Out<ReadPosition>(ExcludedAxis.RefusedByKind, Executable)),
        (nameof(GlobalStatement), Roster.Out<ReadPosition>(ExcludedAxis.RefusedByKind, RefusedByTheChecker)),
        (nameof(NonlocalStatement), Roster.Out<ReadPosition>(ExcludedAxis.RefusedByKind, RefusedByTheChecker)),
        (nameof(MatchStatement), Roster.Out<ReadPosition>(ExcludedAxis.RefusedByKind, Executable)),
        (nameof(YieldStatement), Roster.Out<ReadPosition>(ExcludedAxis.RefusedByKind, Executable)),
        (nameof(DeferStatement), Roster.Out<ReadPosition>(ExcludedAxis.RefusedByKind, Executable)));

    // ---------------------------------------------------------------------------------------------------------
    // Roster 6: type positions (D3.c (4), finding 5): scalar ∪ IEnumerable<TypeAnnotation>-typed AST properties.
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    /// A dead AST property, measured by the renderer agent @ f1418767d: <c>case v: Later</c> is SPY0102 because the parser never
    /// sets <c>BindingPattern.Type</c> (its one construction, <c>BindingFromToken</c> in <c>Parser.Statements.cs</c>, does not). The class stays
    /// <see cref="PatternClass.NamesTypeOrMember"/> since it owns the property, but there is no typed-capture cell: the generator
    /// reaches a later type's name in a capture through <c>case Later() as v:</c>. A producer appearing is red.
    /// </summary>
    internal const string TypedCaptureNote =
        "the typed capture has no parser producer (case v: Later is SPY0102): no generated cell, reach a later type's name through case Later() as v:";

    internal static readonly IReadOnlyDictionary<string, RosterEntry<TypePosition>> TypeAnnotationProperties = Roster.Map(
        ("VariableDeclaration.Type", Roster.To(TypePosition.VariableAnnotation)),
        ("FunctionDef.ReturnType", Roster.To(TypePosition.ReturnAnnotation)),
        ("Parameter.Type", Roster.To(TypePosition.ParameterAnnotation)),
        ("ExceptHandler.ExceptionType", Roster.To(TypePosition.ExceptClause)),
        ("TypeAlias.Type", Roster.To(TypePosition.AliasTarget)),
        ("PropertyDef.Type", Roster.To(TypePosition.PropertyAnnotation)),
        ("PropertyDef.ReturnType", Roster.To(TypePosition.AccessorReturn)),
        ("UnionCaseField.Type", Roster.To(TypePosition.UnionCaseField)),
        ("LambdaExpression.ReturnType", Roster.To(TypePosition.LambdaReturn)),
        ("FunctionType.ReturnType", Roster.To(TypePosition.CallableReturn)),
        ("FunctionType.ParameterTypes", Roster.To(TypePosition.CallableParameter)),
        ("ModifiedArgument.InlineType", Roster.To(TypePosition.OutInlineType)),
        ("TypeCoercion.TargetType", Roster.To(TypePosition.Coercion)),
        ("TypeCheck.CheckType", Roster.To(TypePosition.IsInstance)),
        // P93 D4: the type spelling of a chain head `c is Color.RED is d`, moved off its TypeCheck by the parser;
        // the checker gives it CheckTypeCheck's rule, so it is the same position.
        ("ComparisonChain.HeadCheckType", Roster.To(TypePosition.IsInstance)),
        ("TryExpression.ExceptionTypes", Roster.To(TypePosition.TryExceptionType)),
        ("TypeAnnotation.ErrorType", Roster.To(TypePosition.ResultError)),
        ("TypeAnnotation.TypeArguments", Roster.To(TypePosition.GenericArgument)),
        ("ClassDef.BaseClasses", Roster.To(TypePosition.BaseList)),
        ("StructDef.BaseClasses", Roster.To(TypePosition.BaseList)),
        ("InterfaceDef.BaseInterfaces", Roster.To(TypePosition.BaseList)),
        ("BindingPattern.Type", Roster.Out<TypePosition>(ExcludedAxis.DeadEnumValue, TypedCaptureNote)),
        ("TypePattern.Type", Roster.To(TypePosition.PatternType)),
        ("PropertyPattern.Type", Roster.To(TypePosition.PatternType)),
        ("PositionalPattern.Type", Roster.To(TypePosition.PatternType)),
        ("TypeParameterDef.DefaultType", Roster.Out<TypePosition>(ExcludedAxis.TypeParametersAndDelegates, "(x)")),
        ("TypeConstraint.Type", Roster.Out<TypePosition>(ExcludedAxis.TypeParametersAndDelegates, "(x)")),
        ("DelegateDef.ReturnType", Roster.Out<TypePosition>(ExcludedAxis.TypeParametersAndDelegates, "(x)")),
        ("EventDef.Type", Roster.Out<TypePosition>(ExcludedAxis.EventsSplitPropertiesTupleStarStores, "(iii)")));

    // ---------------------------------------------------------------------------------------------------------
    // Roster 7: patterns (D3.e TYPEMEMBER)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The pattern classes that do not read as a generated cell at face value. Only the untyped <c>case v:</c> is
    /// constructible as a <c>BindingPattern</c>, and that is LOCAL's <c>match</c> capture.</summary>
    internal static readonly IReadOnlyDictionary<string, string> PatternNotes = Roster.Map(
        (nameof(BindingPattern), TypedCaptureNote),
        (nameof(AndPattern), "python has no `and` pattern, so a program spelling one has no twin for the control to judge; OrPattern, GuardPattern, AsPattern, TuplePattern and ListPattern keep the composite arm"));

    internal static readonly IReadOnlyDictionary<string, PatternClass> Patterns = Roster.Map(
        (nameof(TypePattern), PatternClass.NamesTypeOrMember),
        (nameof(BindingPattern), PatternClass.NamesTypeOrMember),
        (nameof(MemberAccessPattern), PatternClass.NamesTypeOrMember),
        (nameof(PositionalPattern), PatternClass.NamesTypeOrMember),
        (nameof(PropertyPattern), PatternClass.NamesTypeOrMember),
        (nameof(OrPattern), PatternClass.Composite),
        (nameof(AndPattern), PatternClass.Composite),
        (nameof(GuardPattern), PatternClass.Composite),
        (nameof(AsPattern), PatternClass.Composite),
        (nameof(TuplePattern), PatternClass.Composite),
        (nameof(ListPattern), PatternClass.Composite),
        (nameof(WildcardPattern), PatternClass.CarriesNoName),
        (nameof(LiteralPattern), PatternClass.CarriesNoName),
        (nameof(RelationalPattern), PatternClass.CarriesNoName),
        (nameof(StarPattern), PatternClass.CarriesNoName));

    // ---------------------------------------------------------------------------------------------------------
    // Roster 8: block constructs (D3.e LOCAL): ClassifyScope's Block arms through ScopeNameFamilies(), the ONE source
    // ---------------------------------------------------------------------------------------------------------

    // match-arm is a match EXPRESSION's arm: MatchArm's body is an Expression, so no let sits in it (D3.e names a let
    // here; it cannot be written). Its one binder is the pattern capture CheckPattern(newSymbol) defines in that scope.
    private static RosterEntry<ConstructCell> LetIn(BlockConstruct construct) => Roster.To(new ConstructCell(construct, null));

    private static RosterEntry<ConstructCell> ComprehensionTarget() => Roster.To(new ConstructCell(null, LocalTarget.Comprehension));

    internal static readonly IReadOnlyDictionary<string, RosterEntry<ConstructCell>> BlockFamilies = Roster.Map(
        ("if-then", LetIn(BlockConstruct.IfThen)),
        ("elif", LetIn(BlockConstruct.Elif)),
        ("if-else", LetIn(BlockConstruct.IfElse)),
        ("while-body", LetIn(BlockConstruct.WhileBody)),
        ("while-else", LetIn(BlockConstruct.WhileElse)),
        ("for-body", LetIn(BlockConstruct.ForBody)),
        ("for-else", LetIn(BlockConstruct.ForElse)),
        ("try", LetIn(BlockConstruct.Try)),
        ("except", LetIn(BlockConstruct.Except)),
        ("try-else", LetIn(BlockConstruct.TryElse)),
        ("finally", LetIn(BlockConstruct.Finally)),
        ("with", LetIn(BlockConstruct.With)),
        ("match-case", LetIn(BlockConstruct.MatchCase)),
        ("match-arm", Roster.To(new ConstructCell(null, LocalTarget.MatchCapture))),
        ("list-comprehension", ComprehensionTarget()),
        ("set-comprehension", ComprehensionTarget()),
        ("dict-comprehension", ComprehensionTarget()),
        ("dict-spread-comprehension", ComprehensionTarget()),
        ("generator-expression", ComprehensionTarget()),
        ("header", Roster.Out<ConstructCell>(ExcludedAxis.NotAKind, "holds the name of its header's keyword walrus and no other: KeywordBindingMatrixTests' `header` family")),
        ("defer", Roster.Out<ConstructCell>(ExcludedAxis.GatedConstruct, "behind the defer feature; the harness deploys no flags")));

    // ---------------------------------------------------------------------------------------------------------
    // Findings 1–4: the STORE / LOCAL axes, each total over its source
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The image of roster 4 (finding 2): the positions the body axes of STORE and LOCAL are read from.</summary>
    internal static readonly ImmutableArray<ReadPosition> BodyPositions = ImmutableArray.Create(
        ReadPosition.FunctionBody, ReadPosition.NestedDefInFunction, ReadPosition.GeneratorBody,
        ReadPosition.MethodBody, ReadPosition.StaticMethodBody, ReadPosition.InitBody,
        ReadPosition.AccessorGetBody, ReadPosition.AccessorSetBody, ReadPosition.ModuleAccessorBody,
        ReadPosition.NestedClassMethodBody, ReadPosition.NestedDefInMethod,
        ReadPosition.LambdaStored, ReadPosition.LambdaImmediate, ReadPosition.LambdaPassed);

    /// <summary>The bodies a class encloses: the only ones where a type-level outer means anything.</summary>
    internal static readonly ImmutableArray<ReadPosition> ClassEnclosedBodies = ImmutableArray.Create(
        ReadPosition.MethodBody, ReadPosition.StaticMethodBody, ReadPosition.InitBody,
        ReadPosition.AccessorGetBody, ReadPosition.AccessorSetBody,
        ReadPosition.NestedClassMethodBody, ReadPosition.NestedDefInMethod);

    private static readonly StoreForm[] AllStoreForms =
        { StoreForm.Assign, StoreForm.Augmented, StoreForm.Walrus, StoreForm.OutLet, StoreForm.LetOrVar };

    private const string LambdaShapePruned = "the store binds in the same lambda scope however the lambda is used: LambdaStored stays";

    /// <summary>STORE's body axis (finding 2): which forms each roster-4 position hosts. A lambda's body is one expression, so
    /// it hosts the walrus alone; the plan's hand list named five of these fourteen.</summary>
    internal static readonly IReadOnlyDictionary<ReadPosition, RosterEntry<StoreForm>> StoreBodies = Roster.Map(
        (ReadPosition.FunctionBody, Roster.To(AllStoreForms)),
        (ReadPosition.NestedDefInFunction, Roster.To(AllStoreForms)),
        (ReadPosition.GeneratorBody, Roster.To(AllStoreForms)),
        (ReadPosition.MethodBody, Roster.To(AllStoreForms)),
        (ReadPosition.StaticMethodBody, Roster.To(AllStoreForms)),
        (ReadPosition.InitBody, Roster.To(AllStoreForms)),
        (ReadPosition.AccessorGetBody, Roster.To(AllStoreForms)),
        (ReadPosition.AccessorSetBody, Roster.To(AllStoreForms)),
        (ReadPosition.ModuleAccessorBody, Roster.To(AllStoreForms)),
        (ReadPosition.NestedClassMethodBody, Roster.To(AllStoreForms)),
        (ReadPosition.NestedDefInMethod, Roster.To(AllStoreForms)),
        (ReadPosition.LambdaStored, Roster.To(StoreForm.Walrus)),
        (ReadPosition.LambdaImmediate, Roster.Out<StoreForm>(ExcludedAxis.PrunedRepresentative, LambdaShapePruned)),
        (ReadPosition.LambdaPassed, Roster.Out<StoreForm>(ExcludedAxis.PrunedRepresentative, LambdaShapePruned)));

    private static readonly LocalTarget[] AllLocalTargets =
    {
        LocalTarget.For, LocalTarget.ExceptAs, LocalTarget.WithAs, LocalTarget.Comprehension,
        LocalTarget.MatchCapture, LocalTarget.AsPatternCapture, LocalTarget.OutLet,
    };

    /// <summary>LOCAL's body axis (finding 2): which construct targets each roster-4 position hosts. The statement-bearing
    /// positions, those with a <see cref="LocalTarget.For"/>, also host a <c>let</c> inside a construct body.</summary>
    internal static readonly IReadOnlyDictionary<ReadPosition, RosterEntry<LocalTarget>> LocalBodies = Roster.Map(
        (ReadPosition.FunctionBody, Roster.To(AllLocalTargets)),
        (ReadPosition.NestedDefInFunction, Roster.To(AllLocalTargets)),
        (ReadPosition.GeneratorBody, Roster.To(AllLocalTargets)),
        (ReadPosition.MethodBody, Roster.To(AllLocalTargets)),
        (ReadPosition.StaticMethodBody, Roster.To(AllLocalTargets)),
        (ReadPosition.InitBody, Roster.To(AllLocalTargets)),
        (ReadPosition.AccessorGetBody, Roster.To(AllLocalTargets)),
        (ReadPosition.AccessorSetBody, Roster.To(AllLocalTargets)),
        (ReadPosition.ModuleAccessorBody, Roster.To(AllLocalTargets)),
        (ReadPosition.NestedClassMethodBody, Roster.To(AllLocalTargets)),
        (ReadPosition.NestedDefInMethod, Roster.To(AllLocalTargets)),
        (ReadPosition.LambdaStored, Roster.To(LocalTarget.Comprehension)),
        (ReadPosition.LambdaImmediate, Roster.Out<LocalTarget>(ExcludedAxis.PrunedRepresentative, LambdaShapePruned)),
        (ReadPosition.LambdaPassed, Roster.Out<LocalTarget>(ExcludedAxis.PrunedRepresentative, LambdaShapePruned)));

    private const string SameFunctionIsTargetScope = "a binding of the same function is the target-scope axis, not an outer: EnclosingLocal keeps the arm that crosses a boundary, and as an ENCLOSING function's binding the kind is N6EnclosingTargets' (axis 13)";

    private const string AsModuleVarButItsStores = "ModuleVar's binding under a keyword that refuses its stores and nothing else (SPY0225): KeywordBindingMatrixTests' `store` family holds them, and ModuleVar stays";

    private const string NoSelfOrBareSpelling = "TYPEMEMBER's member axis only: never a bare-name binding";

    /// <summary>STORE's outer axis (finding 1): module-level ∪ type-level and instance kinds ∪ {EnclosingLocal, Builtin, None},
    /// replacing the plan's <c>ClassMember</c>, which is no <see cref="BindingKind"/>.</summary>
    internal static readonly IReadOnlyDictionary<BindingKind, AxisMembership> StoreOuter = Roster.Map(
        (BindingKind.ModuleVar, AxisMembership.Everywhere),
        (BindingKind.ModuleLet, AxisMembership.Pruned(AsModuleVarButItsStores)),
        (BindingKind.ModuleLiteralConst, AxisMembership.Everywhere),
        (BindingKind.ModuleComputedConst, AxisMembership.Everywhere),
        (BindingKind.ModuleProperty, AxisMembership.Everywhere),
        (BindingKind.ModuleDef, AxisMembership.Everywhere),
        (BindingKind.ModuleClass, AxisMembership.Everywhere),
        (BindingKind.ModuleStruct, AxisMembership.Everywhere),
        (BindingKind.ModuleEnum, AxisMembership.Everywhere),
        (BindingKind.ModuleUnion, AxisMembership.Everywhere),
        (BindingKind.ModuleInterface, AxisMembership.Everywhere),
        (BindingKind.ModuleTypeAlias, AxisMembership.Everywhere),
        (BindingKind.StaticField, AxisMembership.ClassEnclosed),
        (BindingKind.StaticProperty, AxisMembership.ClassEnclosed),
        (BindingKind.StaticMethod, AxisMembership.ClassEnclosed),
        (BindingKind.ClassLiteralConst, AxisMembership.ClassEnclosed),
        (BindingKind.ClassComputedConst, AxisMembership.ClassEnclosed),
        (BindingKind.InstanceField, AxisMembership.ClassEnclosed),
        (BindingKind.InstanceProperty, AxisMembership.ClassEnclosed),
        (BindingKind.InstanceMethod, AxisMembership.ClassEnclosed),
        (BindingKind.EnclosingLocal, AxisMembership.Everywhere),
        (BindingKind.Builtin, AxisMembership.Everywhere),
        (BindingKind.ImportedName, AxisMembership.Everywhere),
        (BindingKind.None, AxisMembership.Everywhere),
        (BindingKind.NestedType, AxisMembership.Pruned("a type's bare name binds through the walk (Scope.ResolveName binds types); non-writable by meaning, ModuleClass keeps that arm")),
        (BindingKind.Constructor, AxisMembership.Out(ExcludedAxis.NotAKind, NoSelfOrBareSpelling)),
        (BindingKind.Parameter, AxisMembership.Pruned(SameFunctionIsTargetScope)),
        (BindingKind.Inner, AxisMembership.Pruned("a lambda parameter or comprehension variable: no statement store sits inside one, and a walrus there is the form's own position")),
        (BindingKind.LocalVar, AxisMembership.Pruned(SameFunctionIsTargetScope)),
        (BindingKind.LocalLet, AxisMembership.Pruned(SameFunctionIsTargetScope)),
        (BindingKind.LocalLiteralConst, AxisMembership.Pruned(SameFunctionIsTargetScope)),
        (BindingKind.LocalComputedConst, AxisMembership.Pruned(SameFunctionIsTargetScope)),
        (BindingKind.LocalDef, AxisMembership.Pruned(SameFunctionIsTargetScope)),
        (BindingKind.LambdaTypedLocal, AxisMembership.Pruned(SameFunctionIsTargetScope)));

    /// <summary>READ's outer axis (P77b D1, R-KP): total over the module-level kinds and the three outers beside them. Replaces the hand
    /// array and the budget prune: every kind that reads through an expression is generated.</summary>
    internal static readonly IReadOnlyDictionary<BindingKind, AxisMembership> ReadOuter = Roster.Map(
        (BindingKind.None, AxisMembership.Everywhere),
        (BindingKind.Builtin, AxisMembership.Everywhere),
        (BindingKind.ImportedName, AxisMembership.Everywhere),
        (BindingKind.ModuleVar, AxisMembership.Everywhere),
        (BindingKind.ModuleLiteralConst, AxisMembership.Everywhere),
        (BindingKind.ModuleComputedConst, AxisMembership.Everywhere),
        (BindingKind.ModuleProperty, AxisMembership.Everywhere),
        (BindingKind.ModuleDef, AxisMembership.Everywhere),
        (BindingKind.ModuleClass, AxisMembership.Everywhere),
        (BindingKind.ModuleStruct, AxisMembership.Everywhere),
        (BindingKind.ModuleEnum, AxisMembership.Everywhere),
        (BindingKind.ModuleTypeAlias, AxisMembership.Everywhere),
        (BindingKind.ModuleLet, AxisMembership.Pruned(AsModuleVarButItsStores)),
        (BindingKind.ModuleUnion, AxisMembership.Out(ExcludedAxis.NotAKind, "no expression read")),
        (BindingKind.ModuleInterface, AxisMembership.Out(ExcludedAxis.NotAKind, "no expression read")));

    private const string AsModuleVar = "a value binding of the module: the read above N5's binding shares ModuleVar's arm (N4), and ModuleVar stays";

    private const string AsModuleClass = "shares the F2 arm with ModuleClass, the one type kind that stays (D3.e's pruning order)";

    private const string OneClassAnswer = "R-Y gives one answer for every class member at a method body: StaticField (value) and StaticMethod (callable, S3) stay";

    /// <summary>LOCAL's outer axis (finding 3): the whole roster, with D3.e's pruning order naming every value it leaves out,
    /// and <see cref="ExcludedAxis.PrunedRepresentative"/> on each.</summary>
    internal static readonly IReadOnlyDictionary<BindingKind, AxisMembership> LocalOuter = Roster.Map(
        (BindingKind.None, AxisMembership.Everywhere),
        (BindingKind.ModuleVar, AxisMembership.Everywhere),
        (BindingKind.ModuleDef, AxisMembership.Everywhere),
        (BindingKind.ModuleClass, AxisMembership.Everywhere),
        (BindingKind.ModuleProperty, AxisMembership.Everywhere),
        (BindingKind.ModuleLiteralConst, AxisMembership.Everywhere),
        (BindingKind.EnclosingLocal, AxisMembership.Everywhere),
        (BindingKind.Builtin, AxisMembership.Everywhere),
        (BindingKind.ImportedName, AxisMembership.Everywhere),
        (BindingKind.StaticField, AxisMembership.ClassEnclosed),
        (BindingKind.StaticMethod, AxisMembership.ClassEnclosed),
        (BindingKind.ModuleLet, AxisMembership.Pruned(AsModuleVar)),
        (BindingKind.ModuleComputedConst, AxisMembership.Pruned(AsModuleVar)),
        (BindingKind.ModuleStruct, AxisMembership.Pruned(AsModuleClass)),
        (BindingKind.ModuleEnum, AxisMembership.Pruned(AsModuleClass)),
        (BindingKind.ModuleUnion, AxisMembership.Pruned(AsModuleClass)),
        (BindingKind.ModuleInterface, AxisMembership.Pruned(AsModuleClass)),
        (BindingKind.ModuleTypeAlias, AxisMembership.Pruned(AsModuleClass)),
        (BindingKind.StaticProperty, AxisMembership.Pruned(OneClassAnswer)),
        (BindingKind.ClassLiteralConst, AxisMembership.Pruned(OneClassAnswer)),
        (BindingKind.ClassComputedConst, AxisMembership.Pruned(OneClassAnswer)),
        (BindingKind.NestedType, AxisMembership.Pruned(OneClassAnswer)),
        (BindingKind.InstanceField, AxisMembership.Pruned(OneClassAnswer)),
        (BindingKind.InstanceProperty, AxisMembership.Pruned(OneClassAnswer)),
        (BindingKind.InstanceMethod, AxisMembership.Pruned(OneClassAnswer)),
        (BindingKind.Constructor, AxisMembership.Out(ExcludedAxis.NotAKind, NoSelfOrBareSpelling)),
        (BindingKind.Parameter, AxisMembership.Pruned(SameFunctionIsTargetScope)),
        (BindingKind.Inner, AxisMembership.Pruned("binds only inside its lambda or comprehension: nothing of LOCAL's sits there but the same comprehension target")),
        (BindingKind.LocalVar, AxisMembership.Pruned(SameFunctionIsTargetScope)),
        (BindingKind.LocalLet, AxisMembership.Pruned(SameFunctionIsTargetScope)),
        (BindingKind.LocalLiteralConst, AxisMembership.Pruned(SameFunctionIsTargetScope)),
        (BindingKind.LocalComputedConst, AxisMembership.Pruned(SameFunctionIsTargetScope)),
        (BindingKind.LocalDef, AxisMembership.Pruned(SameFunctionIsTargetScope)),
        (BindingKind.LambdaTypedLocal, AxisMembership.Pruned(SameFunctionIsTargetScope)));

    /// <summary>The position-local kinds LOCAL's binder axis generates (P77b deferred row 5): the ones a declaration statement
    /// binds. The other three are bound by something that is not a statement of the body under test.</summary>
    internal static readonly IReadOnlyDictionary<BindingKind, AxisMembership> LocalKinds = Roster.Map(
        (BindingKind.LocalVar, AxisMembership.Everywhere),
        (BindingKind.LocalLet, AxisMembership.Everywhere),
        (BindingKind.LocalLiteralConst, AxisMembership.Everywhere),
        (BindingKind.LocalComputedConst, AxisMembership.Everywhere),
        (BindingKind.LocalDef, AxisMembership.Everywhere),
        (BindingKind.LambdaTypedLocal, AxisMembership.Everywhere),
        (BindingKind.EnclosingLocal, AxisMembership.Out(ExcludedAxis.NotAKind,
            "a LocalVar seen from a nested def: it sits on LocalOuter as the outer a binder shadows, and its declaration statement is the LocalVar row")),
        (BindingKind.Parameter, AxisMembership.Out(ExcludedAxis.NotAKind,
            "bound by the signature, never by a statement of the body, so no read above its binding exists")),
        (BindingKind.Inner, AxisMembership.Out(ExcludedAxis.NotAKind,
            "a lambda parameter or comprehension variable, bound inside its own expression: LocalTarget.Comprehension is its axis")));

    /// <summary>P77b axis 1's kinds: a comprehension family of <see cref="BlockFamilies"/> and the AST node it scopes, total over both.</summary>
    internal static readonly IReadOnlyDictionary<string, RosterEntry<Type>> ComprehensionKinds = Roster.Map(
        ("list-comprehension", Roster.To(typeof(ListComprehension))),
        ("set-comprehension", Roster.To(typeof(SetComprehension))),
        ("dict-comprehension", Roster.To(typeof(DictComprehension))),
        ("dict-spread-comprehension", Roster.To(typeof(DictSpreadComprehension))),
        ("generator-expression", Roster.To(typeof(GeneratorExpression))));

    /// <summary>P77b axis 1's clauses: every <see cref="ComprehensionClause"/> subclass and every <c>bool</c> it declares is a row or out
    /// with its reason, by reflection (the <see cref="VariableFlags"/> shape).</summary>
    internal static readonly IReadOnlyDictionary<string, RosterEntry<ComprehensionClauseShape>> ComprehensionClauses = Roster.Map(
        ("ForClause", Roster.To(ComprehensionClauseShape.OneFor, ComprehensionClauseShape.SecondFor)),
        ("IfClause", Roster.To(ComprehensionClauseShape.IfClause)),
        ("ForClause.IsAsync", Roster.Out<ComprehensionClauseShape>(ExcludedAxis.AsyncBodies,
            "`async for` needs the twin's await chain, which is not a name axis (xiii)")));

    /// <summary>P77b axis 1's slots (deferred row 1): every Expression-typed property of a comprehension or clause node, read by
    /// reflection against this map, so a slot the AST gains is red until it has a row. <c>Spread</c> is a READ slot like the
    /// others (`{**d for v in [1]}`), and <c>ForClause.Target</c> is the LOCAL-target row.</summary>
    internal static readonly IReadOnlyDictionary<string, RosterEntry<ComprehensionSlot>> ComprehensionSlots = Roster.Map(
        ("ListComprehension.Element", Roster.To(ComprehensionSlot.Element)),
        ("SetComprehension.Element", Roster.To(ComprehensionSlot.Element)),
        ("GeneratorExpression.Element", Roster.To(ComprehensionSlot.Element)),
        ("DictComprehension.Key", Roster.To(ComprehensionSlot.Key)),
        ("DictComprehension.Value", Roster.To(ComprehensionSlot.Value)),
        ("DictSpreadComprehension.Spread", Roster.To(ComprehensionSlot.Spread)),
        ("ForClause.Iterator", Roster.To(ComprehensionSlot.Iterable)),
        ("ForClause.Target", Roster.To(ComprehensionSlot.Target)),
        ("IfClause.Condition", Roster.To(ComprehensionSlot.Condition)));

    /// <summary>The measured count of those properties, a literal so the reflection cannot silently read nothing.</summary>
    internal const int ComprehensionSlotCensus = 9;

    internal static string WalrusKey(ComprehensionSlot slot, ComprehensionNesting nesting) => $"{slot} × {nesting}";

    /// <summary>python3 3.12.13's last line for each walrus it refuses, exactly: the exclusion's reason and its falsifier.</summary>
    internal const string WalrusIterableRefusal = "SyntaxError: assignment expression cannot be used in a comprehension iterable expression";

    internal const string WalrusClassBodyRefusal = "SyntaxError: assignment expression within a comprehension cannot be used in a class body";

    internal const string WalrusTargetRefusal = "SyntaxError: cannot assign to named expression";

    /// <summary>Axis 1's walrus STORE cell at each slot × nesting (deferred row 2): generated, or out because python refuses the
    /// program outright and a must-refuse over its SyntaxError would judge nothing about a name.</summary>
    internal static readonly IReadOnlyDictionary<string, AxisMembership> ComprehensionWalrus = Roster.Map(
        (WalrusKey(ComprehensionSlot.Element, ComprehensionNesting.FunctionBody), AxisMembership.Everywhere),
        (WalrusKey(ComprehensionSlot.Key, ComprehensionNesting.FunctionBody), AxisMembership.Everywhere),
        (WalrusKey(ComprehensionSlot.Value, ComprehensionNesting.FunctionBody), AxisMembership.Everywhere),
        (WalrusKey(ComprehensionSlot.Condition, ComprehensionNesting.FunctionBody), AxisMembership.Everywhere),
        (WalrusKey(ComprehensionSlot.Iterable, ComprehensionNesting.FunctionBody), AxisMembership.Out(ExcludedAxis.NotAKind, WalrusIterableRefusal)),
        // CPython 3.15 (PEP 798) accepts a dict unpacking in a comprehension, so this cell is generated (#2537).
        (WalrusKey(ComprehensionSlot.Spread, ComprehensionNesting.FunctionBody), AxisMembership.Everywhere),
        (WalrusKey(ComprehensionSlot.Target, ComprehensionNesting.FunctionBody), AxisMembership.Out(ExcludedAxis.NotAKind, WalrusTargetRefusal)),
        (WalrusKey(ComprehensionSlot.Element, ComprehensionNesting.StaticInitializer), AxisMembership.Out(ExcludedAxis.NotAKind, WalrusClassBodyRefusal)),
        (WalrusKey(ComprehensionSlot.Key, ComprehensionNesting.StaticInitializer), AxisMembership.Out(ExcludedAxis.NotAKind, WalrusClassBodyRefusal)),
        (WalrusKey(ComprehensionSlot.Value, ComprehensionNesting.StaticInitializer), AxisMembership.Out(ExcludedAxis.NotAKind, WalrusClassBodyRefusal)),
        (WalrusKey(ComprehensionSlot.Condition, ComprehensionNesting.StaticInitializer), AxisMembership.Out(ExcludedAxis.NotAKind, WalrusClassBodyRefusal)),
        (WalrusKey(ComprehensionSlot.Iterable, ComprehensionNesting.StaticInitializer), AxisMembership.Out(ExcludedAxis.NotAKind, WalrusIterableRefusal)),
        (WalrusKey(ComprehensionSlot.Spread, ComprehensionNesting.StaticInitializer), AxisMembership.Out(ExcludedAxis.NotAKind, WalrusClassBodyRefusal)),
        (WalrusKey(ComprehensionSlot.Target, ComprehensionNesting.StaticInitializer), AxisMembership.Out(ExcludedAxis.NotAKind, WalrusTargetRefusal)));

    private const string NoInitializerToCycle = "no initializer of its own: a callable or a type declares no value a read could wait on";

    /// <summary>The endpoints of <c>CycleRoutes</c> (P77b axis 2, deferred row 3): every module-level, type-level and instance kind is an
    /// endpoint or out with its reason, in place of the prose "kinds with an initializer".</summary>
    internal static readonly IReadOnlyDictionary<BindingKind, AxisMembership> CycleEndpoints = Roster.Map(
        (BindingKind.ModuleVar, AxisMembership.Everywhere),
        (BindingKind.ModuleProperty, AxisMembership.Everywhere),
        (BindingKind.ModuleComputedConst, AxisMembership.Everywhere),
        (BindingKind.StaticField, AxisMembership.Everywhere),
        (BindingKind.StaticProperty, AxisMembership.Everywhere),
        (BindingKind.ClassComputedConst, AxisMembership.Everywhere),
        (BindingKind.ModuleLiteralConst, AxisMembership.Out(ExcludedAxis.NotAKind, "a literal reads no name, so no cycle passes through it")),
        (BindingKind.ClassLiteralConst, AxisMembership.Out(ExcludedAxis.NotAKind, "a literal reads no name, so no cycle passes through it")),
        (BindingKind.ModuleLet, AxisMembership.Pruned(AsModuleVarButItsStores)),
        (BindingKind.ModuleDef, AxisMembership.Out(ExcludedAxis.NotAKind, NoInitializerToCycle)),
        (BindingKind.ModuleClass, AxisMembership.Out(ExcludedAxis.NotAKind, NoInitializerToCycle)),
        (BindingKind.ModuleStruct, AxisMembership.Out(ExcludedAxis.NotAKind, NoInitializerToCycle)),
        (BindingKind.ModuleEnum, AxisMembership.Out(ExcludedAxis.NotAKind, NoInitializerToCycle)),
        (BindingKind.ModuleUnion, AxisMembership.Out(ExcludedAxis.NotAKind, NoInitializerToCycle)),
        (BindingKind.ModuleInterface, AxisMembership.Out(ExcludedAxis.NotAKind, NoInitializerToCycle)),
        (BindingKind.ModuleTypeAlias, AxisMembership.Out(ExcludedAxis.NotAKind, NoInitializerToCycle)),
        (BindingKind.StaticMethod, AxisMembership.Out(ExcludedAxis.NotAKind, NoInitializerToCycle)),
        (BindingKind.NestedType, AxisMembership.Out(ExcludedAxis.NotAKind, NoInitializerToCycle)),
        (BindingKind.InstanceMethod, AxisMembership.Out(ExcludedAxis.NotAKind, NoInitializerToCycle)),
        (BindingKind.Constructor, AxisMembership.Out(ExcludedAxis.NotAKind, NoInitializerToCycle)),
        (BindingKind.InstanceField, AxisMembership.Out(ExcludedAxis.NotAKind, "runs at construction, not at load: N3's order and cycle rules name module and type values")),
        (BindingKind.InstanceProperty, AxisMembership.Out(ExcludedAxis.NotAKind, "runs at construction, not at load: N3's order and cycle rules name module and type values")));

    private const string NoCallableEndpoint = "no endpoint is callable: a value is read, never called, and a read through a def is CycleThrough's";

    private const string NoBareTypeRead = "a type's member has no bare spelling from outside its own body: READ's Order.Cycle holds the bare read inside one";

    private const string NoModuleQualifier = "a module value's qualified spelling needs a module name, axis (i)";

    private const string NoSelfAtModule = "a module value has no self";

    internal static string CycleRouteKey(NameResolutionDifferentialTests.Spelling spelling, CyclePair pair) => $"{spelling} × {pair}";

    /// <summary>P77b axis 2: how a read of each endpoint pair is spelled, total over <c>Spelling</c> × <see cref="CyclePair"/>. The bare read of
    /// a module value stays bare in a pair with a type, since the pair's spelling is its type member's read.</summary>
    internal static readonly IReadOnlyDictionary<string, AxisMembership> CycleRoutes = Roster.Map(
        (CycleRouteKey(NameResolutionDifferentialTests.Spelling.Bare, CyclePair.ModuleModule), AxisMembership.Everywhere),
        (CycleRouteKey(NameResolutionDifferentialTests.Spelling.Bare, CyclePair.ModuleType), AxisMembership.Out(ExcludedAxis.NotAKind, NoBareTypeRead)),
        (CycleRouteKey(NameResolutionDifferentialTests.Spelling.Bare, CyclePair.TypeModule), AxisMembership.Out(ExcludedAxis.NotAKind, NoBareTypeRead)),
        (CycleRouteKey(NameResolutionDifferentialTests.Spelling.Bare, CyclePair.TypeOtherType), AxisMembership.Out(ExcludedAxis.NotAKind, NoBareTypeRead)),
        (CycleRouteKey(NameResolutionDifferentialTests.Spelling.Bare, CyclePair.SelfThroughDef), AxisMembership.Everywhere),
        (CycleRouteKey(NameResolutionDifferentialTests.Spelling.Qualified, CyclePair.ModuleModule), AxisMembership.Out(ExcludedAxis.ProjectRoute, NoModuleQualifier)),
        (CycleRouteKey(NameResolutionDifferentialTests.Spelling.Qualified, CyclePair.ModuleType), AxisMembership.Everywhere),
        (CycleRouteKey(NameResolutionDifferentialTests.Spelling.Qualified, CyclePair.TypeModule), AxisMembership.Everywhere),
        (CycleRouteKey(NameResolutionDifferentialTests.Spelling.Qualified, CyclePair.TypeOtherType), AxisMembership.Everywhere),
        (CycleRouteKey(NameResolutionDifferentialTests.Spelling.Qualified, CyclePair.SelfThroughDef), AxisMembership.Everywhere),
        (CycleRouteKey(NameResolutionDifferentialTests.Spelling.Alias, CyclePair.ModuleModule), AxisMembership.Out(ExcludedAxis.NotAKind, "a type alias names a type, never a module value")),
        (CycleRouteKey(NameResolutionDifferentialTests.Spelling.Alias, CyclePair.ModuleType), AxisMembership.Everywhere),
        (CycleRouteKey(NameResolutionDifferentialTests.Spelling.Alias, CyclePair.TypeModule), AxisMembership.Everywhere),
        (CycleRouteKey(NameResolutionDifferentialTests.Spelling.Alias, CyclePair.TypeOtherType), AxisMembership.Everywhere),
        (CycleRouteKey(NameResolutionDifferentialTests.Spelling.Alias, CyclePair.SelfThroughDef), AxisMembership.Everywhere),
        (CycleRouteKey(NameResolutionDifferentialTests.Spelling.Call, CyclePair.ModuleModule), AxisMembership.Out(ExcludedAxis.NotAKind, NoCallableEndpoint)),
        (CycleRouteKey(NameResolutionDifferentialTests.Spelling.Call, CyclePair.ModuleType), AxisMembership.Out(ExcludedAxis.NotAKind, NoCallableEndpoint)),
        (CycleRouteKey(NameResolutionDifferentialTests.Spelling.Call, CyclePair.TypeModule), AxisMembership.Out(ExcludedAxis.NotAKind, NoCallableEndpoint)),
        (CycleRouteKey(NameResolutionDifferentialTests.Spelling.Call, CyclePair.TypeOtherType), AxisMembership.Out(ExcludedAxis.NotAKind, NoCallableEndpoint)),
        (CycleRouteKey(NameResolutionDifferentialTests.Spelling.Call, CyclePair.SelfThroughDef), AxisMembership.Out(ExcludedAxis.NotAKind, NoCallableEndpoint)),
        (CycleRouteKey(NameResolutionDifferentialTests.Spelling.SelfDot, CyclePair.ModuleModule), AxisMembership.Out(ExcludedAxis.NotAKind, NoSelfAtModule)),
        (CycleRouteKey(NameResolutionDifferentialTests.Spelling.SelfDot, CyclePair.ModuleType), AxisMembership.Everywhere),
        (CycleRouteKey(NameResolutionDifferentialTests.Spelling.SelfDot, CyclePair.TypeModule), AxisMembership.Everywhere),
        (CycleRouteKey(NameResolutionDifferentialTests.Spelling.SelfDot, CyclePair.TypeOtherType), AxisMembership.Everywhere),
        (CycleRouteKey(NameResolutionDifferentialTests.Spelling.SelfDot, CyclePair.SelfThroughDef), AxisMembership.Everywhere));

    private const string NoInitializerToObserve = "no initializer to observe: a callable or a type runs nothing at its declaration";

    private const string NoLoadOrder = "a local runs where its block does, which is LOCAL's read timing, never a load order";

    /// <summary>P77b axis 3's ORDER observation (the VALUE observation is every other cell): total over <see cref="BindingKind"/>. A kind with an
    /// initializer that can call a helper prints from it; `init` before `main` is N3 bullet 2.</summary>
    internal static readonly IReadOnlyDictionary<BindingKind, AxisMembership> OrderObservationKinds = Roster.Map(
        (BindingKind.ModuleVar, AxisMembership.Everywhere),
        (BindingKind.ModuleProperty, AxisMembership.Everywhere),
        (BindingKind.ModuleComputedConst, AxisMembership.Everywhere),
        (BindingKind.StaticField, AxisMembership.Everywhere),
        (BindingKind.StaticProperty, AxisMembership.Everywhere),
        (BindingKind.ClassComputedConst, AxisMembership.Everywhere),
        (BindingKind.InstanceField, AxisMembership.Everywhere),
        (BindingKind.InstanceProperty, AxisMembership.Everywhere),
        (BindingKind.ModuleLet, AxisMembership.Pruned(AsModuleVarButItsStores)),
        (BindingKind.ModuleLiteralConst, AxisMembership.Out(ExcludedAxis.NotAKind, "a literal calls no helper, so it has no order to observe")),
        (BindingKind.ClassLiteralConst, AxisMembership.Out(ExcludedAxis.NotAKind, "a literal calls no helper, so it has no order to observe")),
        (BindingKind.ModuleDef, AxisMembership.Out(ExcludedAxis.NotAKind, NoInitializerToObserve)),
        (BindingKind.ModuleClass, AxisMembership.Out(ExcludedAxis.NotAKind, NoInitializerToObserve)),
        (BindingKind.ModuleStruct, AxisMembership.Out(ExcludedAxis.NotAKind, NoInitializerToObserve)),
        (BindingKind.ModuleEnum, AxisMembership.Out(ExcludedAxis.NotAKind, NoInitializerToObserve)),
        (BindingKind.ModuleUnion, AxisMembership.Out(ExcludedAxis.NotAKind, NoInitializerToObserve)),
        (BindingKind.ModuleInterface, AxisMembership.Out(ExcludedAxis.NotAKind, NoInitializerToObserve)),
        (BindingKind.ModuleTypeAlias, AxisMembership.Out(ExcludedAxis.NotAKind, NoInitializerToObserve)),
        (BindingKind.StaticMethod, AxisMembership.Out(ExcludedAxis.NotAKind, NoInitializerToObserve)),
        (BindingKind.NestedType, AxisMembership.Out(ExcludedAxis.NotAKind, NoInitializerToObserve)),
        (BindingKind.InstanceMethod, AxisMembership.Out(ExcludedAxis.NotAKind, NoInitializerToObserve)),
        (BindingKind.Constructor, AxisMembership.Out(ExcludedAxis.NotAKind, NoInitializerToObserve)),
        (BindingKind.EnclosingLocal, AxisMembership.Out(ExcludedAxis.NotAKind, NoLoadOrder)),
        (BindingKind.Parameter, AxisMembership.Out(ExcludedAxis.NotAKind, NoLoadOrder)),
        (BindingKind.Inner, AxisMembership.Out(ExcludedAxis.NotAKind, NoLoadOrder)),
        (BindingKind.LocalVar, AxisMembership.Out(ExcludedAxis.NotAKind, NoLoadOrder)),
        (BindingKind.LocalLet, AxisMembership.Out(ExcludedAxis.NotAKind, NoLoadOrder)),
        (BindingKind.LocalLiteralConst, AxisMembership.Out(ExcludedAxis.NotAKind, NoLoadOrder)),
        (BindingKind.LocalComputedConst, AxisMembership.Out(ExcludedAxis.NotAKind, NoLoadOrder)),
        (BindingKind.LocalDef, AxisMembership.Out(ExcludedAxis.NotAKind, NoLoadOrder)),
        (BindingKind.LambdaTypedLocal, AxisMembership.Out(ExcludedAxis.NotAKind, NoLoadOrder)),
        (BindingKind.Builtin, AxisMembership.Out(ExcludedAxis.NotAKind, "the runtime's, with no initializer of the program's")),
        (BindingKind.ImportedName, AxisMembership.Out(ExcludedAxis.NotAKind, "its module runs it, and N3 orders that before this module's: a project route's question (i)")),
        (BindingKind.None, AxisMembership.Out(ExcludedAxis.NotAKind, "no binding")));

    /// <summary>The loop families axis 4's back edge crosses, a subset of <see cref="BlockFamilies"/> the fact holds it to.</summary>
    internal static readonly ImmutableArray<string> ReadTimingLoops = ImmutableArray.Create("for-body", "while-body");

    /// <summary>The captures axis 4's failed guard binds: the two pattern targets of <see cref="LocalTarget"/>.</summary>
    internal static readonly ImmutableArray<LocalTarget> ReadTimingCaptures = ImmutableArray.Create(LocalTarget.MatchCapture, LocalTarget.AsPatternCapture);

    internal static string LetInKey(string family, LetInOuter outer) => $"{family} × {outer}";

    private const string OneFamilyStandsForTheWalk = "one block family stands for the walk: StoreNestingReason";

    /// <summary>P77b axis 5: every family that hosts a <c>let</c> × every outer class. No outer and the module are generated at each family; the
    /// two outers a nested scope shadows run at <see cref="StoreNestingFamily"/>, since every Block family is walked alike.</summary>
    internal static readonly IReadOnlyDictionary<string, AxisMembership> LetInProduct = Roster.Map(
        BlockFamilies.Where(e => e.Value.Image.Any(i => i.LetInBody != null))
            .SelectMany(e => Enum.GetValues<LetInOuter>().Select(o => (
                LetInKey(e.Key, o),
                o is LetInOuter.None or LetInOuter.Module || e.Key == StoreNestingFamily
                    ? AxisMembership.Everywhere
                    : AxisMembership.Out(ExcludedAxis.PrunedRepresentative, OneFamilyStandsForTheWalk))))
            .ToArray());

    /// <summary>P77b axis 11: an alias spelled at every type position, or out with its reason.</summary>
    internal static readonly IReadOnlyDictionary<TypePosition, AxisMembership> TypePositionSpellings = Roster.Map(
        (TypePosition.VariableAnnotation, AxisMembership.Everywhere),
        (TypePosition.ReturnAnnotation, AxisMembership.Everywhere),
        (TypePosition.ParameterAnnotation, AxisMembership.Everywhere),
        (TypePosition.ExceptClause, AxisMembership.Everywhere),
        (TypePosition.AliasTarget, AxisMembership.Everywhere),
        (TypePosition.PropertyAnnotation, AxisMembership.Everywhere),
        (TypePosition.AccessorReturn, AxisMembership.Everywhere),
        (TypePosition.UnionCaseField, AxisMembership.Everywhere),
        (TypePosition.LambdaReturn, AxisMembership.Everywhere),
        (TypePosition.CallableReturn, AxisMembership.Everywhere),
        (TypePosition.CallableParameter, AxisMembership.Everywhere),
        (TypePosition.OutInlineType, AxisMembership.Everywhere),
        (TypePosition.Coercion, AxisMembership.Everywhere),
        (TypePosition.IsInstance, AxisMembership.Everywhere),
        (TypePosition.TryExceptionType, AxisMembership.Everywhere),
        (TypePosition.ResultError, AxisMembership.Everywhere),
        (TypePosition.GenericArgument, AxisMembership.Everywhere),
        (TypePosition.BaseList, AxisMembership.Everywhere),
        (TypePosition.PatternType, AxisMembership.Out(ExcludedAxis.NotAKind, "a pattern's type is roster 7's, read by TYPEMEMBER's pattern cells")));

    /// <summary>P77b axis 7: a type kind's image as a host of body positions, total over <see cref="TypeKind"/>.</summary>
    internal static readonly IReadOnlyDictionary<TypeKind, RosterEntry<string>> HostKinds = Roster.Map(
        (TypeKind.Class, Roster.To("class", "dataclass")),
        (TypeKind.Struct, Roster.To("struct")),
        (TypeKind.Interface, Roster.Out<string>(ExcludedAxis.InterfaceUnionEnumGenericHosts, "P78's and P75's hand matrices (ii)")),
        (TypeKind.Enum, Roster.Out<string>(ExcludedAxis.InterfaceUnionEnumGenericHosts, "P78's and P75's hand matrices (ii)")),
        (TypeKind.Union, Roster.Out<string>(ExcludedAxis.InterfaceUnionEnumGenericHosts, "P78's and P75's hand matrices (ii)")),
        (TypeKind.Delegate, Roster.Out<string>(ExcludedAxis.TypeParametersAndDelegates, "no Sharpy declaration (x)")));

    /// <summary>Each host's membership of the body positions: READ's class arm is the class host, this axis the struct's.</summary>
    internal static readonly IReadOnlyDictionary<string, AxisMembership> HostBodies = Roster.Map(
        ("class", AxisMembership.Everywhere),
        ("struct", AxisMembership.Everywhere),
        ("dataclass", AxisMembership.Pruned("a dataclass body is a class body")));

    /// <summary>R-KT's positions: where <c>self</c> reaches a C# closure, so a struct's would be captured (CS1673). A comprehension and a generator body are lowered
    /// without capturing <c>this</c> and they run: the class arm's green there is this arm's positive control.</summary>
    internal static readonly ImmutableArray<ReadPosition> StructClosureBodies = ImmutableArray.Create(
        ReadPosition.LambdaStored, ReadPosition.LambdaImmediate, ReadPosition.LambdaPassed, ReadPosition.NestedDefInMethod);

    /// <summary>The body positions that also spell a stored lambda around the read (#2434's <c>st2_init_lambda</c> and <c>st2_accessor_get_lambda</c>).</summary>
    internal static readonly ImmutableArray<ReadPosition> StructLambdaNestingBodies = ImmutableArray.Create(ReadPosition.InitBody, ReadPosition.AccessorGetBody);

    /// <summary>The members axis 7 reads from a struct body: a value and a callable, each instance and <c>@static</c>.</summary>
    internal static readonly ImmutableArray<BindingKind> StructHostTargets = ImmutableArray.Create(
        BindingKind.InstanceField, BindingKind.StaticField, BindingKind.InstanceMethod, BindingKind.StaticMethod);

    /// <summary>P77b axis 8: every arm of <c>FirstInvalidAssignmentTarget</c>'s switch, the compiler's one authority for an assignment target, is a form or out with its reason.</summary>
    internal static readonly IReadOnlyDictionary<string, RosterEntry<string>> AssignmentTargetShapes = Roster.Map(
        ("Identifier", Roster.To("the bare forms of STORE")),
        ("MemberAccess", Roster.To("the attribute store")),
        ("IndexAccess", Roster.Out<string>(ExcludedAxis.NotAKind, "the receiver is a read and the element is a value, no name is stored")),
        ("TupleLiteral", Roster.To("axis 13's TupleLeaf: a store over an outer binding (N6); a tuple that declares its names stays (iii), BinderSites' rows")),
        ("StarExpression", Roster.To("axis 13's StarHead: a store over an outer binding beside a starred target (N6); the starred leaf's own slot stays (iii), BlockScopeRedeclarationMatrixTests' spelling")));

    /// <summary>Axis 13 (P79 stage 0; #2424, #2151): the forms a bare store crosses a function boundary in, the image of the compiler's own enumeration of
    /// them, <c>TypeChecker.BareStoreForm</c> (read by reflection: <c>N6StoreForms_AreTotalOverTheCompilersBareStoreForms</c>). A value is the spellings the
    /// product generates for it, or out with its reason.</summary>
    internal static readonly IReadOnlyDictionary<string, RosterEntry<string>> N6StoreForms = Roster.Map(
        ("Plain", Roster.To("Assign")),
        ("Augmented", Roster.To("Augmented")),
        ("Walrus", Roster.To("Walrus")),
        ("TupleElement", Roster.To("TupleLeaf", "StarHead")),
        ("CoalesceAssign", Roster.Out<string>(ExcludedAxis.NotAKind,
            "`??=` has no python spelling, so no twin: a hand matrix carries it (a form the differential cannot enumerate)")));

    /// <summary>The module scope's image on axis 13: every module-level kind STORE's outer roster generates at every body, and the from-imported name
    /// (the owner's Q3 answer, 2026-12-02: <c>global</c> may name it). Read from <see cref="StoreOuter"/>, never listed: a kind the roster gains is a
    /// target the product owes. The verdict is the kind's: a variable or property is N6's, a constant is refused as any write to it is, a def or type
    /// is R-KY's.</summary>
    internal static readonly ImmutableArray<BindingKind> N6ModuleTargets = StoreOuter
        .Where(e => e.Value.Generated && !e.Value.ClassEnclosedBodiesOnly && (ModuleLevelKinds.Contains(e.Key) || e.Key == BindingKind.ImportedName))
        .Select(e => e.Key)
        .OrderBy(k => k)
        .ToImmutableArray();

    /// <summary>The enclosing-function scope's image on axis 13 (the second verify pass of plan-074752, finding V2: it was the hand single
    /// <c>EnclosingLocal</c>): every kind a function scope holds, read from <see cref="ScopeSplit"/>'s <c>FunctionLike</c> row
    /// (<c>N6EnclosingTargets_AreTheKindsAFunctionScopeHolds</c>), as the binding of a function that ENCLOSES the storing one. The verdict is the kind's:
    /// a variable or a plain parameter is N6's; a <c>let</c> or a constant is refused as any write to it is, declared or not; a nested def is R-KY's
    /// (the owner's answer, #2424 comment 7359112885: "Refuse, SPY0622 (Recommended)").</summary>
    internal static readonly IReadOnlyDictionary<BindingKind, AxisMembership> N6EnclosingTargets = Roster.Map(
        (BindingKind.EnclosingLocal, AxisMembership.Everywhere),
        (BindingKind.Parameter, AxisMembership.Everywhere),
        (BindingKind.Inner, AxisMembership.Out(ExcludedAxis.NotAKind,
            "a lambda's parameter or a comprehension's variable: no def statement nests inside either, so no function can declare over it; a nested lambda's walrus is the lambda-walrus cells' (plan-074752 A7)")),
        (BindingKind.LocalVar, AxisMembership.Pruned("a variable of the enclosing function IS EnclosingLocal: LocalVar names it from its own function")),
        (BindingKind.LocalLet, AxisMembership.Everywhere),
        (BindingKind.LocalLiteralConst, AxisMembership.Everywhere),
        (BindingKind.LocalComputedConst, AxisMembership.Everywhere),
        (BindingKind.LocalDef, AxisMembership.Everywhere),
        (BindingKind.LambdaTypedLocal, AxisMembership.Pruned(
            "a variable of function type: the store spellings write an int, so every cell would be the type verdict; its N6 verdict is EnclosingLocal's (VariableCube maps both from Variable × FunctionLike × NoFlag)")));

    /// <summary>The kinds <see cref="N6EnclosingTargets"/> generates, in the vocabulary's order.</summary>
    internal static readonly ImmutableArray<BindingKind> N6EnclosingTargetKinds = N6EnclosingTargets
        .Where(e => e.Value.Generated)
        .Select(e => e.Key)
        .OrderBy(k => k)
        .ToImmutableArray();

    private const string AGetterDeclaresNoParameter = "a getter's signature has no parameter (`property get f(self)`, `property get f()`): the function that holds the binding cannot hold this kind";
    private const string ASettersValueTakesNoModifier = "a setter's one parameter is the assigned value: `h.f = v` has no argument to spell `ref` / `out` on, and a C# setter's `value` takes no modifier";
    private const string AnIteratorTakesNoModifiedParameter = "the CLR's iterators cannot have ref, in or out parameters (CS1623): no generator with one is a program";

    /// <summary>The bodies that hold a binding of a kind beside <c>EnclosingLocal</c> (finding V2; the owner's answer, #2424 comment 7360624467: "Full
    /// product"): total over roster 4's statement bodies, every one of them a holder of every kind. A <c>let</c>, a constant and a nested def are
    /// statements of the body, so each body holds them as it holds <c>EnclosingLocal</c>; the parameter is the body's own signature, and a body is out
    /// for it only where that signature cannot declare one, with the structural reason. <c>Parameter</c> is the plain parameter, <c>Modified</c> the
    /// <c>ref</c> / <c>out</c> / <c>in</c> one (<see cref="N6EnclosingParameterModifiers"/>).</summary>
    internal static readonly IReadOnlyDictionary<ReadPosition, ParameterHolder> N6EnclosingKindHolders = Roster.Map(
        (ReadPosition.FunctionBody, ParameterHolder.Any),
        (ReadPosition.MethodBody, ParameterHolder.Any),
        (ReadPosition.StaticMethodBody, ParameterHolder.Any),
        (ReadPosition.InitBody, ParameterHolder.Any),
        (ReadPosition.AccessorGetBody, ParameterHolder.None(AGetterDeclaresNoParameter)),
        (ReadPosition.AccessorSetBody, ParameterHolder.PlainOnly(ASettersValueTakesNoModifier)),
        (ReadPosition.ModuleAccessorBody, ParameterHolder.None(AGetterDeclaresNoParameter)),
        (ReadPosition.NestedClassMethodBody, ParameterHolder.Any),
        (ReadPosition.NestedDefInMethod, ParameterHolder.Any),
        (ReadPosition.NestedDefInFunction, ParameterHolder.Any),
        (ReadPosition.GeneratorBody, ParameterHolder.PlainOnly(AnIteratorTakesNoModifiedParameter)));

    /// <summary>The enclosing function's parameter by its modifier (finding V2; the owner's answer, #2424 comment 7359112885: <c>nonlocal p</c> over the
    /// enclosing function's <c>ref</c> / <c>out</c> / <c>in</c> parameter, "Refuse (Recommended)"; "a plain parameter still takes <c>nonlocal</c>"): the
    /// image of the parser's <see cref="ParameterModifier"/>. A modified parameter's image is the declaration shape that refuses it; its undeclared store
    /// is generated beside it, N6's refusal.</summary>
    internal static readonly IReadOnlyDictionary<ParameterModifier, RosterEntry<DeclarationShapes>> N6EnclosingParameterModifiers = Roster.Map(
        (ParameterModifier.None, Roster.Refined<DeclarationShapes>("N6EnclosingTargets' Parameter: a plain parameter is a target of the product, and `nonlocal` writes it")),
        (ParameterModifier.Ref, Roster.To(DeclarationShapes.NonlocalOverRefParameter)),
        (ParameterModifier.Out, Roster.To(DeclarationShapes.NonlocalOverOutParameter)),
        (ParameterModifier.In, Roster.To(DeclarationShapes.NonlocalOverInParameter)));

    private const string NeedsAUserModule = "no Stdlib name with a python twin is generated for it: it needs a user module, the project route (i); StoreTargetMatrixTests' two-file kind axis (plan-074752 A4)";

    /// <summary>The symbol an import binds, as the target of a function's store (the second verify pass of plan-074752, finding V3: the imported target
    /// was one kind, the variable <c>string.digits</c>): the module-level kinds of <see cref="N6ModuleTargets"/>, which is what a <c>from</c>-import can
    /// bind, and the module's own name, which <c>import m</c> binds (<c>SymbolKind.Module</c>). The verdict is the kind's: a variable is N6's, with
    /// <c>global</c> allowed (Q3); a constant is refused as immutable; a def, a class and the module's own name are R-KY's (the owner's answer, #2424
    /// comment 7359112885: "Refuse, SPY0622 (Recommended)"). A kind with no single-file route is the plan's two-file matrix, which reads this axis.</summary>
    internal static readonly IReadOnlyDictionary<string, RosterEntry<ImportedBinding>> N6ImportedTargets = Roster.Map(
        (nameof(BindingKind.ModuleVar), Roster.To(ImportedBinding.Variable)),
        (nameof(BindingKind.ModuleLiteralConst), Roster.To(ImportedBinding.Constant)),
        (nameof(BindingKind.ModuleComputedConst), Roster.Out<ImportedBinding>(ExcludedAxis.PrunedRepresentative,
            "an importer sees a constant: literal or computed is a fact of its declaring module, and ModuleLiteralConst keeps the arm")),
        (nameof(BindingKind.ModuleProperty), Roster.Out<ImportedBinding>(ExcludedAxis.ProjectRoute, NeedsAUserModule)),
        (nameof(BindingKind.ModuleDef), Roster.To(ImportedBinding.Def)),
        (nameof(BindingKind.ModuleClass), Roster.To(ImportedBinding.Class)),
        (nameof(BindingKind.ModuleStruct), Roster.Out<ImportedBinding>(ExcludedAxis.ProjectRoute, NeedsAUserModule)),
        (nameof(BindingKind.ModuleEnum), Roster.Out<ImportedBinding>(ExcludedAxis.ProjectRoute, NeedsAUserModule)),
        (nameof(BindingKind.ModuleUnion), Roster.Out<ImportedBinding>(ExcludedAxis.ProjectRoute, NeedsAUserModule)),
        (nameof(BindingKind.ModuleInterface), Roster.Out<ImportedBinding>(ExcludedAxis.ProjectRoute, NeedsAUserModule)),
        (nameof(BindingKind.ModuleTypeAlias), Roster.Out<ImportedBinding>(ExcludedAxis.ProjectRoute, NeedsAUserModule)),
        (ImportedModuleKey, Roster.To(ImportedBinding.Module)));

    /// <summary>The key of <see cref="N6ImportedTargets"/> for the module's own name.</summary>
    internal const string ImportedModuleKey = "SymbolKind.Module";

    /// <summary>What the scope chain holds between the declaring function and the declared binding (the second verify pass of plan-074752, finding V1;
    /// R-RK: "within one function a name is <c>global</c>, <c>nonlocal</c> or neither for the whole function"): the image of <see cref="StoreTargetScope"/>.
    /// A target reached across a function boundary has enclosing functions nearer than it, and each either binds the name or passes it on. Every USE of a
    /// declared name follows the declaration past a nearer binding, the read as well as the store; <c>nonlocal</c> names the nearest enclosing function
    /// that BINDS the name. A binder of the declaring function itself is axis 12's (<see cref="N6DeclaredBinders"/>).</summary>
    internal static readonly IReadOnlyDictionary<StoreTargetScope, RosterEntry<N6Chain>> N6ScopeChains = Roster.Map(
        (StoreTargetScope.SameBlock, Roster.Out<N6Chain>(ExcludedAxis.NotAKind, "no function boundary lies between a store and a binding of its own block")),
        (StoreTargetScope.EnclosingBlock, Roster.Out<N6Chain>(ExcludedAxis.NotAKind, "no function boundary lies between a store and a binding of its own function")),
        (StoreTargetScope.EnclosingFunction, Roster.To(N6Chain.NearerFunctionBinds, N6Chain.NearerFunctionPasses)),
        (StoreTargetScope.Module, Roster.To(N6Chain.NearerFunctionBinds, N6Chain.NearerFunctionPasses)));

    private const string ALambdaHoldsNoDef = "a lambda's body is one expression: it holds no statement, so no def of a chain is declared in it and no `global` / `nonlocal` is written there";

    /// <summary>The bodies a scope chain starts in (the owner's answer, #2424 comment 7361993746: "Widen to every body"; the axis was generated from
    /// axis 12's two): total over <see cref="StoreBodies"/>, the store axis's own body roster. The chain's functions are defs nested in the body, so a
    /// body holds a chain when it holds a statement, and it is out only where it cannot, with the structural reason.</summary>
    internal static readonly IReadOnlyDictionary<ReadPosition, AxisMembership> N6ScopeChainHolders = Roster.Map(
        (ReadPosition.FunctionBody, AxisMembership.Everywhere),
        (ReadPosition.NestedDefInFunction, AxisMembership.Everywhere),
        (ReadPosition.GeneratorBody, AxisMembership.Everywhere),
        (ReadPosition.MethodBody, AxisMembership.Everywhere),
        (ReadPosition.StaticMethodBody, AxisMembership.Everywhere),
        (ReadPosition.InitBody, AxisMembership.Everywhere),
        (ReadPosition.AccessorGetBody, AxisMembership.Everywhere),
        (ReadPosition.AccessorSetBody, AxisMembership.Everywhere),
        (ReadPosition.ModuleAccessorBody, AxisMembership.Everywhere),
        (ReadPosition.NestedClassMethodBody, AxisMembership.Everywhere),
        (ReadPosition.NestedDefInMethod, AxisMembership.Everywhere),
        (ReadPosition.LambdaStored, AxisMembership.Out(ExcludedAxis.NotAKind, ALambdaHoldsNoDef)),
        (ReadPosition.LambdaImmediate, AxisMembership.Out(ExcludedAxis.NotAKind, ALambdaHoldsNoDef)),
        (ReadPosition.LambdaPassed, AxisMembership.Out(ExcludedAxis.NotAKind, ALambdaHoldsNoDef)));

    /// <summary>Axis 13's targets: the two scopes of <see cref="StoreTargetScope"/> a store reaches only across a function boundary, each by the kinds the
    /// product writes there. The module scope's are <see cref="N6ModuleTargets"/>, the enclosing function's <see cref="N6EnclosingTargetKinds"/>. The two
    /// same-function scopes are <c>SameFunctionStoreCell</c>'s.</summary>
    internal static readonly IReadOnlyDictionary<StoreTargetScope, RosterEntry<BindingKind>> N6StoreTargets = Roster.Map(
        (StoreTargetScope.SameBlock, Roster.Out<BindingKind>(ExcludedAxis.NotAKind, "no function boundary is crossed: N6-same-function's cells")),
        (StoreTargetScope.EnclosingBlock, Roster.Out<BindingKind>(ExcludedAxis.NotAKind, "no function boundary is crossed: N6-same-function's cells")),
        (StoreTargetScope.EnclosingFunction, Roster.To(N6EnclosingTargetKinds.ToArray())),
        (StoreTargetScope.Module, Roster.To(N6ModuleTargets.ToArray())));

    /// <summary>The kinds STORE's outer roster generates at every body that are no target of axis 13's product, each with where its cells are. With the
    /// product's targets they are the whole of that roster (<c>N6StoreTargets_AreTheWholeOuterRoster</c>).</summary>
    internal static readonly IReadOnlyDictionary<BindingKind, string> N6TargetsOutsideTheProduct = new Dictionary<BindingKind, string>
    {
        [BindingKind.Builtin] = "a module variable spelled as a builtin is a ModuleVar: the spelling is BuiltinStoreCells' axis, three forms above, below and under global",
        [BindingKind.None] = "nothing to cross into: undeclared it is N5's new local, declared it is axis 12's GlobalCreatesBinding (R-RK) and NonlocalNoBinding",
    };

    /// <summary>Axis 13's argument forms (the owner's Q2 answer, 2026-12-02, #2424 comment 7346027657: <c>out x</c> and <c>ref x</c> over an outer binding are N6
    /// stores): the image of the parser's <see cref="ParameterModifier"/>, the compiler's enumeration of what an argument may do to the variable it names.
    /// <c>TypeChecker.BareStoreForm</c> has no value for them until the rule lands, and <see cref="N6StoreForms"/> goes red when it gains one.</summary>
    internal static readonly IReadOnlyDictionary<ParameterModifier, RosterEntry<string>> N6ArgumentStoreForms = Roster.Map(
        (ParameterModifier.None, Roster.Out<string>(ExcludedAxis.NotAKind, "a plain argument reads its variable")),
        (ParameterModifier.Ref, Roster.To("RefArg")),
        (ParameterModifier.Out, Roster.To("OutArg")),
        (ParameterModifier.In, Roster.Out<string>(ExcludedAxis.NotAKind, "a read-only reference: the callee cannot store through it")));

    /// <summary>Axis 14 (the owner's O2 ruling, 2026-12-02, #2424 comment 7350088330: an inline <c>out</c> declaration over a name bound outside the calling
    /// function "is a new local x that setit() created"): what the parser admits after <c>out</c> at a call, its two dimensions (<c>let</c> or none; no
    /// annotation, a type, <c>auto</c>), each a spelling the product generates or out with its reason. <c>N6InlineOutSpellings_AreTheParsersInlineDeclarations</c>
    /// reads each key back through the parser. What a spelling does over a local of the SAME function is #1974's and is not this axis.</summary>
    internal static readonly IReadOnlyDictionary<(bool Let, string Annotation), RosterEntry<string>> N6InlineOutSpellings = Roster.Map(
        ((false, ""), Roster.Out<string>(ExcludedAxis.NotAKind, "`out x` declares nothing: it names a variable that exists, axis 13's OutArg")),
        ((false, "int"), Roster.To("OutTyped")),
        ((false, "auto"), Roster.To("OutAuto")),
        ((true, ""), Roster.To("OutLet")),
        ((true, "int"), Roster.To("OutLetTyped")),
        ((true, "auto"), Roster.To("OutLetAuto")));

    /// <summary>Axis 12's declared-target shapes (R-MI, R-LS, and the owner's Q4 answer of 2026-12-02, "every fresh binder"): every construct of the binder
    /// census's LOCAL-target class binds a fresh name, so a name the function declared <c>global</c> / <c>nonlocal</c> may not be its target. The image is the
    /// pair (global shape, nonlocal shape). The owner's O1 answer of 2026-12-02 (#2424 comment 7348898643) puts the comprehension's target in with the rest,
    /// against python, which binds it in the comprehension's own scope: the map has no value out.</summary>
    internal static readonly IReadOnlyDictionary<LocalTarget, RosterEntry<DeclarationShapes>> N6DeclaredTargets = Roster.Map(
        (LocalTarget.For, Roster.To(DeclarationShapes.GlobalOverForTarget, DeclarationShapes.NonlocalOverForTarget)),
        (LocalTarget.ExceptAs, Roster.To(DeclarationShapes.GlobalOverExceptTarget, DeclarationShapes.NonlocalOverExceptTarget)),
        (LocalTarget.WithAs, Roster.To(DeclarationShapes.GlobalOverWithTarget, DeclarationShapes.NonlocalOverWithTarget)),
        (LocalTarget.Comprehension, Roster.To(DeclarationShapes.GlobalOverComprehensionTarget, DeclarationShapes.NonlocalOverComprehensionTarget)),
        (LocalTarget.MatchCapture, Roster.To(DeclarationShapes.GlobalOverMatchCapture, DeclarationShapes.NonlocalOverMatchCapture)),
        (LocalTarget.AsPatternCapture, Roster.To(DeclarationShapes.GlobalOverAsPatternCapture, DeclarationShapes.NonlocalOverAsPatternCapture)),
        (LocalTarget.OutLet, Roster.To(DeclarationShapes.GlobalOverOutLet, DeclarationShapes.NonlocalOverOutLet)));

    /// <summary>Axis 12's shapes no program can spell without a second error, each out with its reason as STORE's outer roster prunes
    /// <c>ModuleLet</c>: the store it would allow is refused whether or not a declaration stands above it. "A declaration over a <c>let</c> or a
    /// constant" stays covered by <c>NonlocalOverLet</c>, <c>GlobalOverConst</c> and <c>GlobalOverImportedConst</c>. Every shape not
    /// named here is generated (<c>DeclarationShapeFedFailures</c>), and a shape named here that has a cell is red.</summary>
    internal static readonly IReadOnlyDictionary<DeclarationShapes, AxisMembership> N6PrunedDeclarationShapes = new Dictionary<DeclarationShapes, AxisMembership>
    {
        [DeclarationShapes.GlobalOverLet] = AxisMembership.Pruned(
            AsModuleVarButItsStores),
    };

    private const string StoreWritesTheDeclaredBinding = "under a declaration this store writes the declared binding and binds nothing: axis 13's declared half";

    private const string BindsInATypeBody = "binds in a type body, where a declaration is itself refused (N6DeclarationPositions)";

    /// <summary>Axis 12's declared binders (the first verify pass of plan-074752, finding F1; the owner's Q4 answer, "every fresh binder"): every binder
    /// site the checker runs inside a body, keyed as the census keys it (<see cref="BinderSites"/>), is a pair of shapes (the declared name bound by it
    /// under <c>global</c> and under <c>nonlocal</c>), is refined by the construct-target roster, or is out with its reason.
    /// <c>N6DeclaredBinders_AreTotalOverTheCheckersBinderSites</c> holds the keys to the compiler scan: a binder the checker gains is a shape the
    /// generator owes.</summary>
    internal static readonly IReadOnlyDictionary<string, RosterEntry<DeclarationShapes>> N6DeclaredBinders = Roster.Map(
        ("TypeChecker.Statements.cs:CheckAssignment(newSymbol)", Roster.Out<DeclarationShapes>(ExcludedAxis.NotAKind, StoreWritesTheDeclaredBinding)),
        ("TypeChecker.Expressions.cs:CheckWalrusExpression(newSymbol)", Roster.Out<DeclarationShapes>(ExcludedAxis.NotAKind, "a refused position: no body holds it")),
        ("TypeChecker.Expressions.cs:CheckWalrusExpression(newSymbol)#2", Roster.Out<DeclarationShapes>(ExcludedAxis.NotAKind, "a keyword walrus makes a binding beside the declared one: KeywordBindingMatrixTests")),
        ("TypeChecker.Expressions.cs:CheckWalrusExpression(newSymbol)#3", Roster.Out<DeclarationShapes>(ExcludedAxis.NotAKind, StoreWritesTheDeclaredBinding)),
        ("TypeChecker.Statements.Patterns.cs:CheckTupleUnpackingElements(newSymbol)", Roster.Out<DeclarationShapes>(ExcludedAxis.NotAKind, StoreWritesTheDeclaredBinding)),
        ("TypeChecker.Statements.Unpacking.cs:DefineUnpackingSymbol(symbol)", Roster.Out<DeclarationShapes>(ExcludedAxis.NotAKind, StoreWritesTheDeclaredBinding)),
        // R-KX: a `let` or an annotated declaration of a declared name.
        ("TypeChecker.Statements.cs:CheckVariableDeclaration(newSymbol)", Roster.To(
            DeclarationShapes.LetAfterGlobal, DeclarationShapes.LetAfterNonlocal, DeclarationShapes.AnnotatedAfterGlobal, DeclarationShapes.AnnotatedAfterNonlocal)),
        ("TypeChecker.Statements.cs:CheckVariableDeclaration(constSymbol)", Roster.To(DeclarationShapes.GlobalOverLocalConst, DeclarationShapes.NonlocalOverLocalConst)),
        ("TypeChecker.Definitions.cs:CheckFunction(nestedFuncSymbol)", Roster.To(DeclarationShapes.GlobalOverNestedDef, DeclarationShapes.NonlocalOverNestedDef)),
        ("TypeChecker.Utilities.cs:RegisterScopedTypeAlias(TypeAliasSymbol.CreateFrom(typeAlias, _currentFilePath))",
            Roster.To(DeclarationShapes.GlobalOverLocalTypeAlias, DeclarationShapes.NonlocalOverLocalTypeAlias)),
        ("TypeChecker.Definitions.cs:RegisterFunctionParameters(paramSymbol)", Roster.To(DeclarationShapes.GlobalOverParameter, DeclarationShapes.NonlocalOverParameter)),

        // The construct targets: N6DeclaredTargets, keyed by the LocalTarget each site's BinderSites row names.
        (CheckModifiedArgumentSite, Roster.Refined<DeclarationShapes>(nameof(N6DeclaredTargets))),
        ("TypeChecker.Statements.cs:CheckFor(loopVarSymbol)", Roster.Refined<DeclarationShapes>(nameof(N6DeclaredTargets))),
        ("TypeChecker.Statements.cs:CheckTry(varSymbol)", Roster.Refined<DeclarationShapes>(nameof(N6DeclaredTargets))),
        ("TypeChecker.Statements.cs:CheckWith(varSymbol)#2", Roster.Refined<DeclarationShapes>(nameof(N6DeclaredTargets))),
        ("TypeChecker.Expressions.Literals.cs:CheckComprehensionForClause(loopVarSymbol)", Roster.Refined<DeclarationShapes>(nameof(N6DeclaredTargets))),
        ("TypeChecker.Statements.Patterns.cs:CheckPattern(newSymbol)", Roster.Refined<DeclarationShapes>(nameof(N6DeclaredTargets))),
        ("TypeChecker.Statements.Patterns.cs:BindAsPatternCapture(newSymbol)", Roster.Refined<DeclarationShapes>(nameof(N6DeclaredTargets))),

        // Out: each with its reason.
        ("TypeChecker.Statements.cs:CheckWith(varSymbol)", Roster.Out<DeclarationShapes>(ExcludedAxis.AssertRaisesCapture,
            "the assert_raises capture has no python twin (xiv): a hand cell of the plan's declaration matrix (plan-074752 A5)")),
        ("TypeChecker.Expressions.Access.Lambdas.cs:CheckLambda(paramSymbol)", Roster.Out<DeclarationShapes>(ExcludedAxis.NotAKind,
            "a lambda's parameter binds in the lambda's own function, which has no statement to declare with")),
        ("TypeChecker.Definitions.cs:CheckModuleProperty(paramSymbol)", Roster.Out<DeclarationShapes>(ExcludedAxis.PrunedRepresentative,
            "an accessor's parameter is a parameter of its body: RegisterFunctionParameters' pair stays")),
        ("TypeChecker.Definitions.cs:CheckClassProperty(paramSymbol)", Roster.Out<DeclarationShapes>(ExcludedAxis.PrunedRepresentative,
            "an accessor's parameter is a parameter of its body: RegisterFunctionParameters' pair stays")),
        ("TypeChecker.Statements.cs:DefineTypeBodyConstFields(field)", Roster.Out<DeclarationShapes>(ExcludedAxis.NotAKind, BindsInATypeBody)),
        ("TypeChecker.DeclarationOrder.cs:EnterTypeBodyScope(nestedType)", Roster.Out<DeclarationShapes>(ExcludedAxis.NotAKind, BindsInATypeBody)),
        ("TypeChecker.Definitions.cs:ResolvePropertyTypes(backingField)", Roster.Out<DeclarationShapes>(ExcludedAxis.CompilerInternal, "a synthesized backing field: no user spelling")),
        ("TypeChecker.Definitions.cs:DefineTypeParameter(new TypeParameterSymbol)", Roster.Out<DeclarationShapes>(ExcludedAxis.TypeParametersAndDelegates, TypeParameter)),
        ("TypeChecker.Definitions.cs:CheckEvent(paramSymbol)", Roster.Out<DeclarationShapes>(ExcludedAxis.EventsSplitPropertiesTupleStarStores, "an event accessor's value parameter (iii)")),
        ("TypeChecker.Definitions.cs:CheckPropertyObservers(selfSymbol)", Roster.Out<DeclarationShapes>(ExcludedAxis.PropertyObservers, "experimental, behind property_observers (iv)")),
        ("TypeChecker.Definitions.cs:CheckPropertyObservers(paramSymbol)", Roster.Out<DeclarationShapes>(ExcludedAxis.PropertyObservers, "experimental, behind property_observers (iv)")),
        ("TypeChecker.Statements.Patterns.cs:BindRefusedCapture(recovery)", Roster.Out<DeclarationShapes>(ExcludedAxis.NotAKind, "error recovery: IsErrorRecovery models no program binding")),
        ("TypeChecker.Expressions.cs:TryResolveInlineClrNamespace(moduleSymbol)", Roster.Out<DeclarationShapes>(ExcludedAxis.ProjectRoute, ProjectRouteBinder)));

    /// <summary>Axis 12's declaration positions (the first verify pass of plan-074752, finding F2; the owner's answer of 2026-12-02, #2424 comment
    /// 7355081315: <c>global x</c> in a class body, "Refuse it"): where a <c>global</c> / <c>nonlocal</c> statement sits, the image of the compiler's
    /// <see cref="ScopeKind"/>. The declared status is a function's (R-RK), so outside one the statement is refused; in a block of a function it is
    /// that function's, as python reads it.</summary>
    internal static readonly IReadOnlyDictionary<ScopeKind, RosterEntry<DeclarationShapes>> N6DeclarationPositions = Roster.Map(
        (ScopeKind.Module, Roster.To(DeclarationShapes.GlobalAtModuleLevel, DeclarationShapes.NonlocalAtModuleLevel)),
        (ScopeKind.TypeBody, Roster.To(DeclarationShapes.GlobalInTypeBody, DeclarationShapes.NonlocalInTypeBody)),
        (ScopeKind.FunctionLike, Roster.Refined<DeclarationShapes>("axis 13's declared half: every statement body of roster 4")),
        (ScopeKind.Block, Roster.To(DeclarationShapes.GlobalInBlock, DeclarationShapes.NonlocalInBlock)),
        (ScopeKind.InitializerHost, Roster.Out<DeclarationShapes>(ExcludedAxis.NotAKind, "an initializer is an expression: it hosts no statement")),
        (ScopeKind.Transparent, Roster.Out<DeclarationShapes>(ExcludedAxis.TypeParametersAndDelegates, "a type-parameter scope hosts no statement")));

    /// <summary>The type bodies a declaration can be written in: the image of the compiler's <see cref="TypeKind"/>, each by its keyword and the one
    /// member that makes the body a legal one without the declaration.</summary>
    internal static readonly IReadOnlyDictionary<TypeKind, RosterEntry<(string Keyword, string Member)>> N6DeclarationTypeBodies = Roster.Map(
        (TypeKind.Class, Roster.To(("class", "v: int = 2"))),
        (TypeKind.Struct, Roster.To(("struct", "v: int = 2"))),
        (TypeKind.Interface, Roster.To(("interface", "def m(self) -> int: ..."))),
        (TypeKind.Enum, Roster.To(("enum", "RED = 1"))),
        (TypeKind.Union, Roster.To(("union", "case V(f: int)"))),
        (TypeKind.Delegate, Roster.Out<(string, string)>(ExcludedAxis.TypeParametersAndDelegates, "no Sharpy declaration and no body (x)")));

    /// <summary>Where an argument store (<c>out x</c>, <c>ref x</c>, an inline <c>out</c> declaration) sits against the function it stores from (the first
    /// verify pass of plan-074752, finding F6): the image of <see cref="NameResolutionDifferentialTests.Nesting"/>. Python has no <c>out</c>; the twin
    /// renders the call as an assignment statement, so only a statement position has one.</summary>
    internal static readonly IReadOnlyDictionary<NameResolutionDifferentialTests.Nesting, RosterEntry<string>> N6ArgumentStoreNestings = Roster.Map(
        (NameResolutionDifferentialTests.Nesting.Direct, Roster.To("axis 13's OutArg and RefArg, axis 14's five spellings")),
        (NameResolutionDifferentialTests.Nesting.ComprehensionIterable, Roster.Out<string>(ExcludedAxis.NotAKind,
            "an expression host has no assignment-statement twin: StoreTargetMatrixTests' host axis (plan-074752 A4, A11)")),
        (NameResolutionDifferentialTests.Nesting.ComprehensionElement, Roster.Out<string>(ExcludedAxis.NotAKind,
            "an expression host has no assignment-statement twin: StoreTargetMatrixTests' host axis (plan-074752 A4, A11)")),
        (NameResolutionDifferentialTests.Nesting.Lambda, Roster.Out<string>(ExcludedAxis.NotAKind,
            "an expression host has no assignment-statement twin: StoreTargetMatrixTests' host axis (plan-074752 A4, A11)")));

    /// <summary>The members an attribute store reaches: roster 1's type-level and instance kinds, each a row or out.</summary>
    internal static readonly IReadOnlyDictionary<BindingKind, AxisMembership> AttributeStoreMembers = Roster.Map(
        (BindingKind.StaticField, AxisMembership.Everywhere),
        (BindingKind.StaticProperty, AxisMembership.Everywhere),
        (BindingKind.StaticMethod, AxisMembership.Everywhere),
        (BindingKind.ClassLiteralConst, AxisMembership.Everywhere),
        (BindingKind.ClassComputedConst, AxisMembership.Everywhere),
        (BindingKind.InstanceField, AxisMembership.Everywhere),
        (BindingKind.InstanceProperty, AxisMembership.Everywhere),
        (BindingKind.InstanceMethod, AxisMembership.Everywhere),
        (BindingKind.NestedType, AxisMembership.Pruned("a type's name is non-writable by meaning: the STORE outer's ModuleClass keeps that arm")),
        (BindingKind.Constructor, AxisMembership.Out(ExcludedAxis.NotAKind, NoSelfOrBareSpelling)));

    /// <summary>Which store forms a member access can spell. The parser binds a name and never a member for the other three: measured SPY0143 on <c>(self.x := 15)</c>,
    /// SPY0107 on <c>let self.x = 15</c> and SPY0104 on <c>f0(out let self.x)</c>, and python refuses the walrus alike.</summary>
    internal static readonly IReadOnlyDictionary<StoreForm, AxisMembership> AttributeStoreForms = Roster.Map(
        (StoreForm.Assign, AxisMembership.Everywhere),
        (StoreForm.Augmented, AxisMembership.Everywhere),
        (StoreForm.Walrus, AxisMembership.Out(ExcludedAxis.NotAKind, "the parser binds a name, never a member")),
        (StoreForm.OutLet, AxisMembership.Out(ExcludedAxis.NotAKind, "the parser binds a name, never a member")),
        (StoreForm.LetOrVar, AxisMembership.Out(ExcludedAxis.NotAKind, "the parser binds a name, never a member")));

    internal static string AttributeBodyKey(AttributeReceiver receiver, ReadPosition body) => $"{receiver} × {body}";

    private const string NoSelfInScope = "no self in scope: SPY0200 on `self` is python's NameError, a type-system agreement (fidelity row 2), not a name verdict";

    private const string OneBodyForTheReceiver = "the receiver × member product runs at the method body, and only self and the type name reach the other bodies (D2's table)";

    /// <summary>Which receivers each body hosts. <c>self</c> follows <c>IsSelfBearing</c>, which the fact holds it to.</summary>
    internal static readonly IReadOnlyDictionary<string, AxisMembership> AttributeStoreBodies = Roster.Map(
        (AttributeBodyKey(AttributeReceiver.SelfDot, ReadPosition.MethodBody), AxisMembership.Everywhere),
        (AttributeBodyKey(AttributeReceiver.SelfDot, ReadPosition.InitBody), AxisMembership.Everywhere),
        (AttributeBodyKey(AttributeReceiver.SelfDot, ReadPosition.StaticMethodBody), AxisMembership.Out(ExcludedAxis.NotAKind, NoSelfInScope)),
        (AttributeBodyKey(AttributeReceiver.SelfDot, ReadPosition.FunctionBody), AxisMembership.Out(ExcludedAxis.NotAKind, NoSelfInScope)),
        (AttributeBodyKey(AttributeReceiver.TypeName, ReadPosition.MethodBody), AxisMembership.Everywhere),
        (AttributeBodyKey(AttributeReceiver.TypeName, ReadPosition.InitBody), AxisMembership.Everywhere),
        (AttributeBodyKey(AttributeReceiver.TypeName, ReadPosition.StaticMethodBody), AxisMembership.Everywhere),
        (AttributeBodyKey(AttributeReceiver.TypeName, ReadPosition.FunctionBody), AxisMembership.Everywhere),
        (AttributeBodyKey(AttributeReceiver.Alias, ReadPosition.MethodBody), AxisMembership.Everywhere),
        (AttributeBodyKey(AttributeReceiver.Alias, ReadPosition.InitBody), AxisMembership.Pruned(OneBodyForTheReceiver)),
        (AttributeBodyKey(AttributeReceiver.Alias, ReadPosition.StaticMethodBody), AxisMembership.Pruned(OneBodyForTheReceiver)),
        (AttributeBodyKey(AttributeReceiver.Alias, ReadPosition.FunctionBody), AxisMembership.Pruned(OneBodyForTheReceiver)),
        (AttributeBodyKey(AttributeReceiver.DerivedType, ReadPosition.MethodBody), AxisMembership.Everywhere),
        (AttributeBodyKey(AttributeReceiver.DerivedType, ReadPosition.InitBody), AxisMembership.Pruned(OneBodyForTheReceiver)),
        (AttributeBodyKey(AttributeReceiver.DerivedType, ReadPosition.StaticMethodBody), AxisMembership.Pruned(OneBodyForTheReceiver)),
        (AttributeBodyKey(AttributeReceiver.DerivedType, ReadPosition.FunctionBody), AxisMembership.Pruned(OneBodyForTheReceiver)),
        (AttributeBodyKey(AttributeReceiver.InstanceLocal, ReadPosition.MethodBody), AxisMembership.Everywhere),
        (AttributeBodyKey(AttributeReceiver.InstanceLocal, ReadPosition.InitBody), AxisMembership.Pruned(OneBodyForTheReceiver)),
        (AttributeBodyKey(AttributeReceiver.InstanceLocal, ReadPosition.StaticMethodBody), AxisMembership.Pruned(OneBodyForTheReceiver)),
        (AttributeBodyKey(AttributeReceiver.InstanceLocal, ReadPosition.FunctionBody), AxisMembership.Pruned(OneBodyForTheReceiver)));

    /// <summary>
    /// P85 axis 8 (#2439): the operators of an augmented store, total over <see cref="AssignmentOperator"/>. A generated operator has one scalar
    /// row and one row per collection <c>AugmentedCollectionAssignment.Classify</c> mutates in place for it; the fact holds the collection rows to
    /// that set by calling it. <c>//=</c> and <c>%=</c> start negative, so a truncating division prints differently from python's floor.
    /// </summary>
    internal static readonly IReadOnlyDictionary<AssignmentOperator, RosterEntry<AugmentedOperatorRow>> AugmentedOperators = Roster.Map(
        (AssignmentOperator.Assign, Roster.Out<AugmentedOperatorRow>(ExcludedAxis.NotAKind, "the plain store: axis 8's Assign form cells")),
        (AssignmentOperator.PlusAssign, Roster.To(
            new AugmentedOperatorRow("+=", null, "int", "20", "7", "27"),
            new AugmentedOperatorRow("+=", "list", "list[int]", "[1]", "[2]", "[1, 2]"))),
        (AssignmentOperator.MinusAssign, Roster.To(
            new AugmentedOperatorRow("-=", null, "int", "20", "7", "13"),
            new AugmentedOperatorRow("-=", "set", "set[int]", "{1, 2}", "{2}", "[1]"))),
        (AssignmentOperator.StarAssign, Roster.To(
            new AugmentedOperatorRow("*=", null, "int", "20", "7", "140"),
            new AugmentedOperatorRow("*=", "list", "list[int]", "[1, 2]", "2", "[1, 2, 1, 2]"))),
        (AssignmentOperator.SlashAssign, Roster.To(new AugmentedOperatorRow("/=", null, "float", "5.0", "2.0", "2.5"))),
        (AssignmentOperator.DoubleSlashAssign, Roster.To(new AugmentedOperatorRow("//=", null, "int", "-20", "7", "-3"))),
        (AssignmentOperator.PercentAssign, Roster.To(new AugmentedOperatorRow("%=", null, "int", "-20", "7", "1"))),
        (AssignmentOperator.PowerAssign, Roster.To(new AugmentedOperatorRow("**=", null, "int", "2", "5", "32"))),
        (AssignmentOperator.AndAssign, Roster.To(
            new AugmentedOperatorRow("&=", null, "int", "12", "10", "8"),
            new AugmentedOperatorRow("&=", "set", "set[int]", "{1, 2}", "{2, 3}", "[2]"))),
        (AssignmentOperator.OrAssign, Roster.To(
            new AugmentedOperatorRow("|=", null, "int", "12", "3", "15"),
            new AugmentedOperatorRow("|=", "set", "set[int]", "{1, 2}", "{3}", "[1, 2, 3]"),
            new AugmentedOperatorRow("|=", "dict", "dict[str, int]", "{\"k\": 1}", "{\"m\": 2}", "{'k': 1, 'm': 2}"))),
        (AssignmentOperator.XorAssign, Roster.To(
            new AugmentedOperatorRow("^=", null, "int", "12", "5", "9"),
            new AugmentedOperatorRow("^=", "set", "set[int]", "{1, 2}", "{2, 3}", "[1, 3]"))),
        (AssignmentOperator.LeftShiftAssign, Roster.To(new AugmentedOperatorRow("<<=", null, "int", "3", "2", "12"))),
        (AssignmentOperator.RightShiftAssign, Roster.To(new AugmentedOperatorRow(">>=", null, "int", "64", "3", "8"))),
        (AssignmentOperator.NullCoalesceAssign, Roster.Out<AugmentedOperatorRow>(ExcludedAxis.NotAKind,
            "`??=` has no python spelling, so no twin: the hand fixture class_with_init/init_augmented_store_2439 carries it")),
        (AssignmentOperator.MatMulAssign, Roster.Out<AugmentedOperatorRow>(ExcludedAxis.GatedConstruct,
            "`@=` is behind the matmul feature (GatedConstruct.cs): the experimental hand fixture init_augmented_matmul_2439 carries it")));

    private const string MethodNotAStoreTarget = "a method is refused as a store target by kind: axis 8's Assign and Augmented cells (kind:SPY0606)";

    private const string ConstIsIceAtEveryPosition = "a const store is #2435's ICE (CS0131/CS0176) at every position: axis 8's Assign and Augmented cells, ledger";

    private const string InstanceThroughTheType = "an instance member through the type name is refused by kind (SPY0290): axis 8's existing cells";

    private const string NestedTypeNotWritable = "a type's name is non-writable by meaning, as AttributeStoreMembers prunes it";

    /// <summary>
    /// P85 axis 8 (#2439): the targets of an augmented store at InitBody, total over <see cref="AssignmentTargetShapes"/>' keys, with a member
    /// access refined by <see cref="AttributeStoreMembers"/>' keys × the receivers <see cref="AttributeStoreBodies"/> generates at InitBody.
    /// An event's <c>+=</c> is not an <see cref="AttributeStoreMembers"/> kind: no python twin (ExcludedAxis.EventsSplitPropertiesTupleStarStores),
    /// so the hand fixture carries it.
    /// </summary>
    internal static readonly IReadOnlyDictionary<AugmentedTargetKey, AxisMembership> AugmentedInitTargets = Roster.Map(
        (new AugmentedTargetKey("Identifier"), AxisMembership.Out(ExcludedAxis.NotAKind, "a bare name's augmented store is STORE's bare family, which no constructor arm intercepts")),
        (new AugmentedTargetKey("IndexAccess"), AxisMembership.Everywhere),
        (new AugmentedTargetKey("TupleLiteral"), AxisMembership.Everywhere),
        (new AugmentedTargetKey("StarExpression"), AxisMembership.Out(ExcludedAxis.EventsSplitPropertiesTupleStarStores,
            "a starred augmented target is the parser's refusal: star stores are #2154/#2156/P21d's")),
        (new AugmentedTargetKey("MemberAccess", AttributeReceiver.SelfDot, BindingKind.InstanceField), AxisMembership.Everywhere),
        (new AugmentedTargetKey("MemberAccess", AttributeReceiver.SelfDot, BindingKind.InstanceProperty), AxisMembership.Everywhere),
        (new AugmentedTargetKey("MemberAccess", AttributeReceiver.SelfDot, BindingKind.StaticField), AxisMembership.Out(ExcludedAxis.RefusedByKind,
            "#2435's cells (R-KU): store/attribute/SelfDot/StaticField/Augmented/InitBody, the plan's D3")),
        (new AugmentedTargetKey("MemberAccess", AttributeReceiver.SelfDot, BindingKind.StaticProperty), AxisMembership.Out(ExcludedAxis.RefusedByKind,
            "#2435's class: CS0176 at __init__ top and in a method alike, no Augmented cell; ledger")),
        (new AugmentedTargetKey("MemberAccess", AttributeReceiver.SelfDot, BindingKind.StaticMethod), AxisMembership.Out(ExcludedAxis.RefusedByKind, MethodNotAStoreTarget)),
        (new AugmentedTargetKey("MemberAccess", AttributeReceiver.SelfDot, BindingKind.InstanceMethod), AxisMembership.Out(ExcludedAxis.RefusedByKind, MethodNotAStoreTarget)),
        (new AugmentedTargetKey("MemberAccess", AttributeReceiver.SelfDot, BindingKind.ClassLiteralConst), AxisMembership.Out(ExcludedAxis.RefusedByKind, ConstIsIceAtEveryPosition)),
        (new AugmentedTargetKey("MemberAccess", AttributeReceiver.SelfDot, BindingKind.ClassComputedConst), AxisMembership.Out(ExcludedAxis.RefusedByKind, ConstIsIceAtEveryPosition)),
        (new AugmentedTargetKey("MemberAccess", AttributeReceiver.SelfDot, BindingKind.NestedType), AxisMembership.Pruned(NestedTypeNotWritable)),
        (new AugmentedTargetKey("MemberAccess", AttributeReceiver.SelfDot, BindingKind.Constructor), AxisMembership.Out(ExcludedAxis.NotAKind, NoSelfOrBareSpelling)),
        (new AugmentedTargetKey("MemberAccess", AttributeReceiver.TypeName, BindingKind.InstanceField), AxisMembership.Out(ExcludedAxis.RefusedByKind, InstanceThroughTheType)),
        (new AugmentedTargetKey("MemberAccess", AttributeReceiver.TypeName, BindingKind.InstanceProperty), AxisMembership.Out(ExcludedAxis.RefusedByKind, InstanceThroughTheType)),
        (new AugmentedTargetKey("MemberAccess", AttributeReceiver.TypeName, BindingKind.StaticField), AxisMembership.Everywhere),
        (new AugmentedTargetKey("MemberAccess", AttributeReceiver.TypeName, BindingKind.StaticProperty), AxisMembership.Everywhere),
        (new AugmentedTargetKey("MemberAccess", AttributeReceiver.TypeName, BindingKind.StaticMethod), AxisMembership.Out(ExcludedAxis.RefusedByKind, MethodNotAStoreTarget)),
        (new AugmentedTargetKey("MemberAccess", AttributeReceiver.TypeName, BindingKind.InstanceMethod), AxisMembership.Out(ExcludedAxis.RefusedByKind, MethodNotAStoreTarget)),
        (new AugmentedTargetKey("MemberAccess", AttributeReceiver.TypeName, BindingKind.ClassLiteralConst), AxisMembership.Out(ExcludedAxis.RefusedByKind, ConstIsIceAtEveryPosition)),
        (new AugmentedTargetKey("MemberAccess", AttributeReceiver.TypeName, BindingKind.ClassComputedConst), AxisMembership.Out(ExcludedAxis.RefusedByKind, ConstIsIceAtEveryPosition)),
        (new AugmentedTargetKey("MemberAccess", AttributeReceiver.TypeName, BindingKind.NestedType), AxisMembership.Pruned(NestedTypeNotWritable)),
        (new AugmentedTargetKey("MemberAccess", AttributeReceiver.TypeName, BindingKind.Constructor), AxisMembership.Out(ExcludedAxis.NotAKind, NoSelfOrBareSpelling)));

    /// <summary>Axis 6's binder (deferred row 4): the statements each LOCAL binder spells in a loop body, reading the iteration variable
    /// <c>i</c> and binding <c>y</c>, total over <see cref="LocalKinds"/>'s generated kinds. Each runs and prints the first iteration's
    /// value @ 82acda375 (<c>const y: int = i</c> included). A `\n` starts the statement's next line.</summary>
    internal static readonly IReadOnlyDictionary<BindingKind, RosterEntry<string>> LoopBodyBinders = Roster.Map(
        (BindingKind.LocalVar, Roster.To("y = i", "y: int = i")),
        (BindingKind.LocalLet, Roster.To("let y = i")),
        (BindingKind.LocalComputedConst, Roster.To("const y: int = i")),
        (BindingKind.LocalDef, Roster.To("def y() -> int:\n    return i")),
        (BindingKind.LambdaTypedLocal, Roster.To("y: () -> int = lambda: i")),
        (BindingKind.LocalLiteralConst, Roster.Out<string>(ExcludedAxis.NotAKind, "a literal is the same value every iteration, so fresh-per-iteration has nothing to show")));

    private const string TheWalkIsTheSame = "same walk: R-LG names with and except, the bodies a fresh binding might not have reached";

    /// <summary>Axis 6's enclosure (R-LG): the loop body itself, or a block family nested in it, total over the families that host a binder.</summary>
    internal static readonly IReadOnlyDictionary<string, AxisMembership> LoopBodyEnclosures = Roster.Map(
        BlockFamilies.Where(e => e.Value.Image.Any(i => i.LetInBody != null)).Select(e => e.Key)
            .Select(f => (f, f is "with" or "except" ? AxisMembership.Everywhere : AxisMembership.Out(ExcludedAxis.PrunedRepresentative, TheWalkIsTheSame)))
            .Append(("direct", AxisMembership.Everywhere))
            .ToArray());

    /// <summary>STORE's target scope (finding 4): the image of <see cref="ScopeKind"/>, the other three with their reasons.</summary>
    internal static readonly IReadOnlyDictionary<ScopeKind, RosterEntry<StoreTargetScope>> StoreTargetScopes = Roster.Map(
        (ScopeKind.Block, Roster.To(StoreTargetScope.SameBlock, StoreTargetScope.EnclosingBlock)),
        (ScopeKind.FunctionLike, Roster.To(StoreTargetScope.EnclosingFunction)),
        (ScopeKind.Module, Roster.To(StoreTargetScope.Module)),
        (ScopeKind.TypeBody, Roster.Out<StoreTargetScope>(ExcludedAxis.NotAKind,
            "a type body is the STORE outer axis's type-level kinds (finding 1): a bare store never targets it")),
        (ScopeKind.Transparent, Roster.Out<StoreTargetScope>(ExcludedAxis.TypeParametersAndDelegates, "declares no variable")),
        (ScopeKind.InitializerHost, Roster.Out<StoreTargetScope>(ExcludedAxis.NotAKind,
            "an initializer is an expression: only a walrus binds there, as the Inner kind, and it is not a function boundary")));

    // ---------------------------------------------------------------------------------------------------------
    // D5: TYPEMEMBER's declaring kind × member, the shape that had no roster
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>TYPEMEMBER's declaring kinds: <see cref="TypeKinds"/>' sources by the spelling that declares them. The two class spellings
    /// route differently (a dataclass synthesizes its constructor), so each is a value.</summary>
    internal static readonly IReadOnlyDictionary<TypeKind, RosterEntry<string>> TypeMemberDeclaringKinds = Roster.Map(
        (TypeKind.Class, Roster.To("class", "dataclass")),
        (TypeKind.Struct, Roster.To("struct")),
        (TypeKind.Interface, Roster.To("interface")),
        (TypeKind.Enum, Roster.To("enum")),
        (TypeKind.Union, Roster.To("union")),
        (TypeKind.Delegate, Roster.Out<string>(ExcludedAxis.TypeParametersAndDelegates, "the delegate kind has no member to read (x)")));

    /// <summary>The members <see cref="TypeBodyMemberKind"/> does not tell apart and TYPEMEMBER's reads do: each is read by another spelling.</summary>
    internal static readonly ImmutableArray<string> TypeMemberExtraMembers = ImmutableArray.Create("constructor", "static-method", "case");

    internal static string TypeMemberKey(string kind, string member) => $"{kind} × {member}";

    private const string EventsAreTheirOwnAxis = "events are #2400 (iii)";

    private const string NoCaseInThisBody = "a case belongs to an enum or a union: `case W()` in this body is SPY0103 (measured @ d076feee7)";

    private const string EnumBodyHoldsCases = "an enum body holds `NAME = value` cases and nothing else: SPY0101 or SPY0103 (measured @ d076feee7)";

    private const string UnionBodyHoldsCasesAndMethods = "a union body holds cases and instance methods: SPY0104 (measured @ d076feee7)";

    /// <summary>Why no TYPEMEMBER cell reads a nested type (plan-777361 T5b: the membership predicate names it a member).</summary>
    private const string ANestedTypeIsATypeDenotingChain =
        "a nested type is no member of the type's value: `Later.Inner.v` is a type-denoting chain whose read is the nested type's static member, "
        + "typed at both orders by D2's nested type sites (measured @ c8d507b5e: 1 before and after, for class, struct, dataclass and interface); "
        + "through an alias (`A.Inner.v`) it is SPY0203 at both orders, which is the alias receiver's question and no order's (python3.15: "
        + "a TypeAliasType has no attribute 'Inner')";

    /// <summary>Which member each declaring kind can declare (D5). An <c>Out</c> entry is a pair the kind cannot declare, measured by
    /// compiling it, or an axis named elsewhere. A pair it can declare is generated, which a roster over the pairs that happened to be
    /// spelled could not say: <c>union × method</c> is in the spec, and <c>interface × field</c> and <c>interface × static-method</c> compile.</summary>
    internal static readonly IReadOnlyDictionary<string, AxisMembership> TypeMemberShapes = Roster.Map(
        (TypeMemberKey("class", "field"), AxisMembership.Everywhere),
        (TypeMemberKey("class", "property"), AxisMembership.Everywhere),
        (TypeMemberKey("class", "event"), AxisMembership.Out(ExcludedAxis.EventsSplitPropertiesTupleStarStores, EventsAreTheirOwnAxis)),
        (TypeMemberKey("class", "method"), AxisMembership.Everywhere),
        (TypeMemberKey("class", "constructor"), AxisMembership.Everywhere),
        (TypeMemberKey("class", "static-method"), AxisMembership.Everywhere),
        (TypeMemberKey("class", "case"), AxisMembership.Out(ExcludedAxis.NotAKind, NoCaseInThisBody)),
        (TypeMemberKey("class", "nestedtype"), AxisMembership.Out(ExcludedAxis.NotAKind, ANestedTypeIsATypeDenotingChain)),

        (TypeMemberKey("dataclass", "field"), AxisMembership.Everywhere),
        (TypeMemberKey("dataclass", "property"), AxisMembership.Everywhere),
        (TypeMemberKey("dataclass", "event"), AxisMembership.Out(ExcludedAxis.EventsSplitPropertiesTupleStarStores, EventsAreTheirOwnAxis)),
        (TypeMemberKey("dataclass", "method"), AxisMembership.Everywhere),
        (TypeMemberKey("dataclass", "constructor"), AxisMembership.Everywhere),
        (TypeMemberKey("dataclass", "static-method"), AxisMembership.Everywhere),
        (TypeMemberKey("dataclass", "case"), AxisMembership.Out(ExcludedAxis.NotAKind, NoCaseInThisBody)),
        (TypeMemberKey("dataclass", "nestedtype"), AxisMembership.Out(ExcludedAxis.NotAKind, ANestedTypeIsATypeDenotingChain)),

        (TypeMemberKey("struct", "field"), AxisMembership.Everywhere),
        (TypeMemberKey("struct", "property"), AxisMembership.Everywhere),
        (TypeMemberKey("struct", "event"), AxisMembership.Out(ExcludedAxis.EventsSplitPropertiesTupleStarStores, EventsAreTheirOwnAxis)),
        (TypeMemberKey("struct", "method"), AxisMembership.Everywhere),
        (TypeMemberKey("struct", "constructor"), AxisMembership.Everywhere),
        (TypeMemberKey("struct", "static-method"), AxisMembership.Everywhere),
        (TypeMemberKey("struct", "case"), AxisMembership.Out(ExcludedAxis.NotAKind, NoCaseInThisBody)),
        (TypeMemberKey("struct", "nestedtype"), AxisMembership.Out(ExcludedAxis.NotAKind, ANestedTypeIsATypeDenotingChain)),

        (TypeMemberKey("interface", "field"), AxisMembership.Everywhere),
        (TypeMemberKey("interface", "property"), AxisMembership.Everywhere),
        (TypeMemberKey("interface", "event"), AxisMembership.Out(ExcludedAxis.EventsSplitPropertiesTupleStarStores, EventsAreTheirOwnAxis)),
        (TypeMemberKey("interface", "method"), AxisMembership.Everywhere),
        (TypeMemberKey("interface", "constructor"), AxisMembership.Out(ExcludedAxis.NotAKind, "an interface has no constructor: SPY0413 (measured @ d076feee7)")),
        (TypeMemberKey("interface", "static-method"), AxisMembership.Everywhere),
        (TypeMemberKey("interface", "case"), AxisMembership.Out(ExcludedAxis.NotAKind, NoCaseInThisBody)),
        (TypeMemberKey("interface", "nestedtype"), AxisMembership.Out(ExcludedAxis.NotAKind, ANestedTypeIsATypeDenotingChain)),

        (TypeMemberKey("enum", "field"), AxisMembership.Out(ExcludedAxis.NotAKind, EnumBodyHoldsCases)),
        (TypeMemberKey("enum", "property"), AxisMembership.Out(ExcludedAxis.NotAKind, EnumBodyHoldsCases)),
        (TypeMemberKey("enum", "event"), AxisMembership.Out(ExcludedAxis.NotAKind, EnumBodyHoldsCases)),
        (TypeMemberKey("enum", "method"), AxisMembership.Out(ExcludedAxis.NotAKind, EnumBodyHoldsCases)),
        (TypeMemberKey("enum", "constructor"), AxisMembership.Out(ExcludedAxis.NotAKind, EnumBodyHoldsCases)),
        (TypeMemberKey("enum", "static-method"), AxisMembership.Out(ExcludedAxis.NotAKind, EnumBodyHoldsCases)),
        (TypeMemberKey("enum", "case"), AxisMembership.Everywhere),
        (TypeMemberKey("enum", "nestedtype"), AxisMembership.Out(ExcludedAxis.NotAKind, EnumBodyHoldsCases)),

        (TypeMemberKey("union", "field"), AxisMembership.Out(ExcludedAxis.NotAKind, UnionBodyHoldsCasesAndMethods)),
        (TypeMemberKey("union", "property"), AxisMembership.Out(ExcludedAxis.NotAKind, UnionBodyHoldsCasesAndMethods)),
        (TypeMemberKey("union", "event"), AxisMembership.Out(ExcludedAxis.NotAKind, UnionBodyHoldsCasesAndMethods)),
        (TypeMemberKey("union", "method"), AxisMembership.Everywhere),
        (TypeMemberKey("union", "constructor"), AxisMembership.Everywhere),
        (TypeMemberKey("union", "static-method"), AxisMembership.Out(ExcludedAxis.NotAKind, UnionBodyHoldsCasesAndMethods)),
        (TypeMemberKey("union", "case"), AxisMembership.Out(ExcludedAxis.NotAKind, "a union's case is read through its constructor call: the union × constructor row")),
        (TypeMemberKey("union", "nestedtype"), AxisMembership.Out(ExcludedAxis.NotAKind, UnionBodyHoldsCasesAndMethods)));

    /// <summary>The Block family <see cref="StoreNesting.InsideIf"/> stands for.</summary>
    internal const string StoreNestingFamily = "if-then";

    /// <summary>
    /// Why <see cref="StoreNesting"/> is {top, inside if} and not the image of roster 8. Verified by reading the route:
    /// <c>CheckAssignment</c> reads no scope name, <c>StatementStorePredecessor</c> calls
    /// <c>SymbolTable.Lookup(name, searchParents: true)</c>, and <c>Scope.ResolveName</c> branches only on the
    /// function-like and class-like predicates, so every Block family is walked alike.
    /// </summary>
    internal const string StoreNestingReason =
        "one representative of the Block families, since every Block family writes through identically at base";
}

public partial class NameResolutionDifferentialTests
{
    private const string SyntheticBinderFile = "SyntheticBinders.cs";

    private static readonly string[] BinderMethodNames = { "Define", "DefineAs", "TryDefine", "DefineInBlock" };

    private static readonly string[] BinderReceiverTypes =
    {
        "Sharpy.Compiler.Semantic.SymbolTable",
        "Sharpy.Compiler.Semantic.Scope",
    };

    private sealed record BinderSite(string Key, int Line, string Receiver, string ReceiverType, string? ArgumentType, IReadOnlyList<string> EnclosingParameters);

    private sealed record BinderScan(
        IReadOnlyList<BinderSite> Sites,
        IReadOnlyList<string> Rejected,
        IReadOnlyList<string> Unresolved);

    private static readonly Lazy<BinderScan> CompilerBinders = new(ScanTheCompiler);

    private static string CompilerSourceDir()
        => Path.Combine(DispatchSiteScan.FindRepoRoot(), "src", "Sharpy.Compiler");

    private static IEnumerable<string> CompilerSourceFiles()
        => Directory.GetFiles(CompilerSourceDir(), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .OrderBy(f => f, StringComparer.Ordinal);

    private static SyntaxTree ParseCSharp(string source, string path)
        => CSharpSyntaxTree.ParseText(
            source, CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest), path: path);

    private static BinderScan ScanTheCompiler()
    {
        var csproj = Path.Combine(CompilerSourceDir(), "Sharpy.Compiler.csproj");
        var trees = CompilerSourceFiles().Select(f => ParseCSharp(File.ReadAllText(f), f)).ToList();
        trees.Add(ParseCSharp(DispatchSiteScan.BuildGlobalUsingsSource(csproj), "GlobalUsings.synthesized.cs"));
        var references = DispatchSiteScan.BuildReferences(
            DispatchSiteScan.ReadAliasMap(csproj), DispatchSiteScan.GetAssemblyName(csproj));
        return ScanBinders(trees, references);
    }

    /// <summary>
    /// The ONE classifier, which the compiler census and the synthetic control both run through. Candidates by spelling
    /// (<c>Define</c>, <c>DefineAs</c>, <c>TryDefine</c> in any position, so <c>?.Define(</c>, a bare <c>Define(</c> and a method
    /// group are all seen), then the positive filter: the bound method's containing type is <c>SymbolTable</c> or
    /// <c>Scope</c>. Anything else with the spelling is listed as rejected, and a call that binds to nothing is listed as
    /// unresolved rather than silently dropped.
    /// </summary>
    private static BinderScan ScanBinders(IReadOnlyList<SyntaxTree> trees, IEnumerable<MetadataReference> references)
    {
        var compilation = CSharpCompilation.Create(
            "BinderSiteScan",
            trees,
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
                .WithNullableContextOptions(NullableContextOptions.Enable));

        var sites = new List<BinderSite>();
        var rejected = new List<string>();
        var unresolved = new List<string>();
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var tree in trees)
        {
            var file = Path.GetFileName(tree.FilePath);
            if (file == "GlobalUsings.synthesized.cs")
                continue;

            var candidates = tree.GetCompilationUnitRoot().DescendantNodes()
                .OfType<SimpleNameSyntax>()
                .Where(n => BinderMethodNames.Contains(n.Identifier.ValueText))
                .ToList();
            if (candidates.Count == 0)
                continue;

            var model = compilation.GetSemanticModel(tree);
            foreach (var name in candidates)
            {
                var line = name.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                var info = model.GetSymbolInfo(name);
                var symbol = info.Symbol ?? info.CandidateSymbols.FirstOrDefault();
                var invocation = InvocationOf(name);

                if (symbol == null)
                {
                    if (invocation != null)
                        unresolved.Add($"{file}:{line}: {invocation}");
                    continue;
                }

                if (symbol is not IMethodSymbol method)
                {
                    rejected.Add($"{file}:{line}: {name} is a {symbol.Kind}");
                    continue;
                }

                var receiverType = method.ContainingType.ToDisplayString();
                if (!BinderReceiverTypes.Contains(receiverType))
                {
                    rejected.Add($"{file}:{line}: {receiverType}.{name}");
                    continue;
                }

                var baseKey = $"{file}:{EnclosingMethod(name)}({ArgumentText(invocation)})";
                var ordinal = seen[baseKey] = seen.GetValueOrDefault(baseKey) + 1;
                sites.Add(new BinderSite(
                    ordinal == 1 ? baseKey : $"{baseKey}#{ordinal}", line, ReceiverText(name), receiverType,
                    invocation == null ? null : model.GetTypeInfo(invocation.ArgumentList.Arguments.Last().Expression).Type?.Name,
                    EnclosingParameterTypes(name)));
            }
        }

        return new BinderScan(sites, rejected, unresolved);
    }

    private static InvocationExpressionSyntax? InvocationOf(SimpleNameSyntax name) => name.Parent switch
    {
        InvocationExpressionSyntax direct when direct.Expression == name => direct,
        MemberAccessExpressionSyntax member when member.Name == name
            && member.Parent is InvocationExpressionSyntax outer && outer.Expression == member => outer,
        MemberBindingExpressionSyntax binding when binding.Name == name
            && binding.Parent is InvocationExpressionSyntax bound && bound.Expression == binding => bound,
        _ => null,
    };

    private static string ReceiverText(SimpleNameSyntax name) => name.Parent switch
    {
        MemberAccessExpressionSyntax member when member.Name == name => member.Expression.ToString(),
        MemberBindingExpressionSyntax binding when binding.Parent?.Parent is ConditionalAccessExpressionSyntax access =>
            access.Expression.ToString(),
        _ => "this",
    };

    /// <summary>The type names of the enclosing method's parameters, the last dotted segment: what that method is handed.</summary>
    private static IReadOnlyList<string> EnclosingParameterTypes(SyntaxNode node)
    {
        var list = node.Ancestors().Select(a => a switch
        {
            LocalFunctionStatementSyntax local => local.ParameterList,
            MethodDeclarationSyntax method => method.ParameterList,
            ConstructorDeclarationSyntax constructor => constructor.ParameterList,
            _ => null,
        }).FirstOrDefault(p => p != null);
        return list == null
            ? Array.Empty<string>()
            : list.Parameters.Select(p => p.Type?.ToString().Split('.').Last() ?? "").ToList();
    }

    private static string EnclosingMethod(SyntaxNode node)
    {
        foreach (var ancestor in node.Ancestors())
        {
            switch (ancestor)
            {
                case LocalFunctionStatementSyntax local:
                    return local.Identifier.ValueText;
                case MethodDeclarationSyntax method:
                    return method.Identifier.ValueText;
                case ConstructorDeclarationSyntax constructor:
                    return constructor.Identifier.ValueText;
                case PropertyDeclarationSyntax property:
                    return property.Identifier.ValueText;
            }
        }

        return "<no method>";
    }

    private static string ArgumentText(InvocationExpressionSyntax? invocation)
    {
        if (invocation == null)
            return "<method group>";

        return string.Join(", ", invocation.ArgumentList.Arguments.Select(a =>
        {
            // `new TypeParameterSymbol { ... }` keys on its head: the initializer is not the site's identity.
            var text = a.ToString();
            var cut = text.IndexOfAny(new[] { '{', '\r', '\n' });
            return (cut < 0 ? text : text[..cut]).Trim();
        }));
    }

    /// <summary>
    /// Where a symbol's <c>Kind</c> comes from, read before writing this: only <c>Kind = SymbolKind.X</c> initializers and
    /// <c>with</c> expressions (<c>Symbol.Kind</c> is <c>init</c>; no symbol's <c>Kind</c> is assigned from a variable @ f1418767d).
    /// So a member access <c>SymbolKind.value</c> is a producer in a value-flowing position: the right of an assignment,
    /// an argument, a return, an arrow body, an initializer or a switch-expression arm, through parentheses and either branch of a
    /// conditional. A comparison or a pattern arm consumes the value and is not a producer. A syntax scan of one file's text, so a
    /// test can feed it a snippet.
    /// </summary>
    private static List<string> SymbolKindProducers(string source, string file, string valueName)
    {
        var found = new List<string>();
        foreach (var access in ParseCSharp(source, file).GetCompilationUnitRoot().DescendantNodes().OfType<MemberAccessExpressionSyntax>())
        {
            if (access.Name.Identifier.ValueText != valueName
                || RightmostName(access.Expression) != "SymbolKind")
            {
                continue;
            }

            SyntaxNode value = access;
            while (value.Parent is ParenthesizedExpressionSyntax
                   || (value.Parent is ConditionalExpressionSyntax conditional && conditional.Condition != value))
            {
                value = value.Parent;
            }

            bool producer = value.Parent switch
            {
                AssignmentExpressionSyntax assignment => assignment.Right == value,
                ArgumentSyntax or ReturnStatementSyntax or ArrowExpressionClauseSyntax or EqualsValueClauseSyntax => true,
                SwitchExpressionArmSyntax arm => arm.Expression == value,
                _ => false,
            };
            if (producer)
                found.Add($"{file}:{access.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: {value.Parent}");
        }

        return found;
    }

    private static string? RightmostName(ExpressionSyntax expression) => expression switch
    {
        IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
        MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
        AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
        _ => null,
    };

    private static List<string> CompilerSymbolKindProducers(string valueName)
        => CompilerSourceFiles()
            .SelectMany(f => SymbolKindProducers(File.ReadAllText(f), Path.GetFileName(f), valueName))
            .ToList();

    private static IEnumerable<string> BoolProperties(Type type, BindingFlags flags)
        => type.GetProperties(flags).Where(p => p.PropertyType == typeof(bool)).Select(p => p.Name);

    private static IEnumerable<string> ConcreteSubclasses(Type root)
        => root.Assembly.GetTypes()
            .Where(t => root.IsAssignableFrom(t) && !t.IsAbstract && t != root)
            .Select(t => t.Name);

    private static List<string> FamiliesClassifiedAs(ScopeKind kind)
        => ScopeKindRosterTests.ScopeNameFamilies()
            .Select(f => f.Family)
            .Distinct(StringComparer.Ordinal)
            .Where(f => SymbolTable.ClassifyScope(ScopeKindRosterTests.SpecimenFor(f)) == kind)
            .ToList();

    private static void AssertNoProblems(IEnumerable<string> problems, string because)
    {
        var list = problems.ToList();
        list.Should().BeEmpty(because + "\n" + string.Join("\n", list));
    }

    // =========================================================================================================
    // Roster 1: binding kind
    // =========================================================================================================

    [Fact]
    public void BindingKindRoster_EveryEnumValue_IsMappedExactlyOneWay()
    {
        var problems = new List<string>();
        problems.AddRange(Roster.TotalityProblems("SymbolKind", Enum.GetValues<SymbolKind>(), NameResolutionRosters.SymbolKinds.Keys));
        problems.AddRange(Roster.TotalityProblems("TypeKind", Enum.GetValues<TypeKind>(), NameResolutionRosters.TypeKinds.Keys));
        problems.AddRange(Roster.TotalityProblems("TypeBodyMemberKind", Enum.GetValues<TypeBodyMemberKind>(), NameResolutionRosters.MemberKinds.Keys));
        problems.AddRange(Roster.TotalityProblems("ParameterModifier", Enum.GetValues<ParameterModifier>(), NameResolutionRosters.ParameterModifiers.Keys));
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.SymbolKinds));
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.TypeKinds));
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.MemberKinds));
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.ParameterModifiers));

        AssertNoProblems(problems, "every value of D3.a's enumerations is mapped or excluded, with no default arm");
    }

    [Fact]
    public void BindingKindRoster_VariableCube_IsTheWholeProductAndRespectsTheScopeSplit()
    {
        var universe = Enum.GetValues<ScopeKind>().SelectMany(scope => NameResolutionRosters.VariableCubeFlags
            .Select(flag => NameResolutionRosters.CubeKey(SymbolKind.Variable, scope, flag)));
        var problems = Roster.TotalityProblems("VariableCube", universe, NameResolutionRosters.VariableCube.Keys).ToList();
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.VariableCube));
        problems.AddRange(ScopeSplitProblems(NameResolutionRosters.VariableCube, SymbolKind.Variable));

        AssertNoProblems(problems, "a flag alone never decides a kind: each scope × flag cell of SymbolKind.Variable is mapped or excluded");
    }

    [Fact]
    public void BindingKindRoster_FunctionCube_IsTheWholeProductAndRespectsTheScopeSplit()
    {
        var universe = Enum.GetValues<ScopeKind>().SelectMany(scope => NameResolutionRosters.FunctionCubeClasses
            .Select(cls => NameResolutionRosters.CubeKey(SymbolKind.Function, scope, cls)));
        var problems = Roster.TotalityProblems("FunctionCube", universe, NameResolutionRosters.FunctionCube.Keys).ToList();
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.FunctionCube));
        problems.AddRange(ScopeSplitProblems(NameResolutionRosters.FunctionCube, SymbolKind.Function));

        AssertNoProblems(problems, "each owner scope × function class of SymbolKind.Function is mapped or excluded");
    }

    private static IEnumerable<string> ScopeSplitProblems(
        IReadOnlyDictionary<string, RosterEntry<BindingKind>> cube, SymbolKind kind)
    {
        foreach (var scope in Enum.GetValues<ScopeKind>())
        {
            if (!NameResolutionRosters.ScopeSplit.TryGetValue(scope, out var split))
                continue;
            var prefix = NameResolutionRosters.CubeKey(kind, scope, "");
            foreach (var (key, entry) in cube.Where(row => row.Key.StartsWith(prefix, StringComparison.Ordinal)))
            {
                foreach (var outside in entry.Image.Except(split.Image))
                    yield return $"{key} → {outside}, which the {scope} split does not hold";
            }
        }
    }

    [Fact]
    public void BindingKindRoster_ScopeSplit_MapsAllSixScopeKinds()
    {
        var problems = Roster.TotalityProblems("ScopeKind split", Enum.GetValues<ScopeKind>(), NameResolutionRosters.ScopeSplit.Keys).ToList();
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.ScopeSplit));

        var inASplit = Roster.ImageOf(NameResolutionRosters.ScopeSplit).ToHashSet();
        problems.AddRange(Enum.GetValues<BindingKind>()
            .Except(NameResolutionRosters.NonSymbolKinds)
            .Where(k => !inASplit.Contains(k))
            .Select(k => $"BindingKind.{k} has no defining scope in the split"));

        AssertNoProblems(problems, "the module / type / local split is a map over ScopeKind with no default arm (tenth pass finding 7)");
    }

    [Fact]
    public void BindingKindRoster_VariableFlags_MatchReflection()
    {
        // GetProperties() without DeclaredOnly: the base's flags are D3.a's flags too.
        var flags = BoolProperties(typeof(VariableSymbol), BindingFlags.Public | BindingFlags.Instance).ToList();

        flags.Should().HaveCount(NameResolutionRosters.VariableSymbolBoolCensus,
            "a new VariableSymbol or Symbol flag is red until mapped, and the count is a measured literal: "
            + string.Join(", ", flags.OrderBy(f => f, StringComparer.Ordinal)));

        var problems = Roster.TotalityProblems("VariableSymbol flag", flags, NameResolutionRosters.VariableFlags.Keys).ToList();
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.VariableFlags));
        problems.AddRange(NameResolutionRosters.VariableCubeFlags
            .Where(f => f != NameResolutionRosters.NoFlag && !flags.Contains(f))
            .Select(f => $"the cube's flag axis names {f}, which VariableSymbol does not declare"));

        AssertNoProblems(problems, "every VariableSymbol bool is mapped to the kinds it refines or excluded with its reason");
    }

    [Fact]
    public void BindingKindRoster_EveryKind_IsTheImageOfASource()
    {
        // Not the scope split, the kind groups or the binder census: those restate the kinds, so they could
        // not catch an orphan. Builtin's and ImportedName's source is the binder census, each with its own fact below.
        var image = Roster.ImageOf(NameResolutionRosters.SymbolKinds)
            .Concat(Roster.ImageOf(NameResolutionRosters.TypeKinds))
            .Concat(Roster.ImageOf(NameResolutionRosters.MemberKinds))
            .Concat(Roster.ImageOf(NameResolutionRosters.ParameterModifiers))
            .Concat(Roster.ImageOf(NameResolutionRosters.VariableFlags))
            .Concat(Roster.ImageOf(NameResolutionRosters.VariableCube))
            .Concat(Roster.ImageOf(NameResolutionRosters.FunctionCube))
            .ToHashSet();

        var problems = Enum.GetValues<BindingKind>()
            .Except(NameResolutionRosters.NonSymbolKinds)
            .Where(k => k != BindingKind.Builtin && k != BindingKind.ImportedName && !image.Contains(k))
            .Select(k => $"BindingKind.{k} is the image of no source value (an orphan the compiler cannot bind)")
            .ToList();
        problems.AddRange(NameResolutionRosters.NonSymbolKinds
            .Where(image.Contains)
            .Select(k => $"BindingKind.{k} is declared the image of no symbol but a source maps to it"));

        AssertNoProblems(problems, "every BindingKind is the image of at least one compiler enumeration value");
    }

    [Fact]
    public void BindingKindRoster_KindGroups_PartitionTheEnum()
    {
        var groups = NameResolutionRosters.ModuleLevelKinds
            .Concat(NameResolutionRosters.TypeLevelKinds)
            .Concat(NameResolutionRosters.InstanceKinds)
            .Concat(NameResolutionRosters.PositionLocalKinds)
            .Append(BindingKind.Builtin)
            .Append(BindingKind.ImportedName)
            .Append(BindingKind.None)
            .ToList();

        groups.Should().BeEquivalentTo(Enum.GetValues<BindingKind>(),
            "the generator's outer axes are built from these groups, so they hold each kind exactly once");
    }

    [Fact]
    public void BindingKindRoster_Builtin_IsTheGlobalScopeBinderAndOnlyNoneIsNoSymbol()
    {
        var builtinSites = CompilerBinders.Value.Sites
            .Where(s => s.Receiver == "_globalScope")
            .Select(s => s.Key)
            .ToList();

        builtinSites.Should().NotBeEmpty("SymbolTable.PopulateBuiltins binds every builtin through _globalScope");
        var problems = builtinSites
            .Where(key => !NameResolutionRosters.BinderSites.TryGetValue(key, out var image)
                || !image.Declares.Contains(BindingKind.Builtin))
            .Select(key => $"{key} binds a builtin but its entry does not declare BindingKind.Builtin")
            .ToList();
        problems.AddRange(NameResolutionRosters.BinderSites
            .Where(row => row.Value.Declares.Contains(BindingKind.Builtin) && !builtinSites.Contains(row.Key))
            .Select(row => $"{row.Key} declares BindingKind.Builtin but is no _globalScope site"));

        AssertNoProblems(problems, "a builtin IS a symbol, and the global scope's binder sites are its source (tenth pass finding 6)");
        NameResolutionRosters.NonSymbolKinds.Should().Equal(new[] { BindingKind.None }, "None is the one kind with no symbol");
    }

    /// <summary>D2.9, deferred row 6: <c>EveryKind_IsTheImageOfASource</c> excludes the binder census, so this is the kind's catcher.
    /// The site is read from the scan as well as the map: a renamed binder cannot leave the row naming nothing.</summary>
    [Fact]
    public void BindingKindRoster_ImportedName_IsTheImportBinderSite()
    {
        CompilerBinders.Value.Sites.Select(s => s.Key).Should().Contain(NameResolutionRosters.ImportBinderSite,
            "ImportResolver.BindImportName is the one binder a from-import reaches");

        var declaring = NameResolutionRosters.BinderSites
            .Where(row => row.Value.Declares.Contains(BindingKind.ImportedName))
            .Select(row => row.Key)
            .ToList();

        declaring.Should().Equal(new[] { NameResolutionRosters.ImportBinderSite },
            "the import binder declares ImportedName, and no other binder site does");
    }

    [Fact]
    public void BindingKindRoster_DeadEnumValues_HaveNoProducer()
    {
        var dead = NameResolutionRosters.SymbolKinds
            .Where(row => row.Value.Excluded == ExcludedAxis.DeadEnumValue)
            .Select(row => row.Key)
            .ToList();
        dead.Should().BeEquivalentTo(new[] { SymbolKind.Property, SymbolKind.Event });

        // The positive control on the real tree: the same scan finds the producers of a live value, or it is vacuous.
        var live = CompilerSymbolKindProducers(nameof(SymbolKind.Variable));
        live.Should().NotBeEmpty("the producer scan must see the construction sites of a live value");
        Output.WriteLine($"SymbolKind.Variable producers: {live.Count}");

        var producers = dead.SelectMany(value => CompilerSymbolKindProducers(value.ToString())).ToList();
        AssertNoProblems(producers, "a producer of a dead SymbolKind is red until the value is mapped in SymbolKinds");
    }

    [Fact]
    public void BindingKindRoster_ProducerScan_SeesAProducerAndIgnoresAConsumer()
    {
        const string producing = """
            var a = new VariableSymbol { Kind = SymbolKind.Property };
            var b = s with { Kind = flag ? Semantic.SymbolKind.Property : SymbolKind.Variable };
            var c = Make(SymbolKind.Property);
            """;
        const string consuming = """
            if (s.Kind == SymbolKind.Property) { }
            switch (s.Kind) { case SymbolKind.Property: break; }
            var d = s.Kind switch { SymbolKind.Property => 1, _ => 2 };
            """;

        SymbolKindProducers(producing, "snippet.cs", nameof(SymbolKind.Property)).Should().HaveCount(3,
            "an object initializer, a with expression's conditional and an argument are all construction positions");
        SymbolKindProducers(consuming, "snippet.cs", nameof(SymbolKind.Property)).Should().BeEmpty(
            "a comparison, a case label and a switch-arm pattern read the value and produce nothing");
    }

    // =========================================================================================================
    // Roster 2: binder sites
    // =========================================================================================================

    [Fact]
    public void BinderSiteRoster_Census_MatchesTheMeasuredLiteral()
    {
        var scan = CompilerBinders.Value;
        foreach (var site in scan.Sites)
            Output.WriteLine($"{site.Key}  @{site.Line}  {site.ReceiverType} via {site.Receiver}");
        foreach (var rejected in scan.Rejected)
            Output.WriteLine($"rejected: {rejected}");
        Output.WriteLine($"sites {scan.Sites.Count}, rejected {scan.Rejected.Count}, unresolved {scan.Unresolved.Count}");

        scan.Unresolved.Should().BeEmpty("a call that binds to nothing is a blind spot of the positive filter");
        scan.Sites.Should().HaveCount(NameResolutionRosters.BinderSiteCensus,
            "the census is a measured literal: a new binder site is mapped and counted in the same commit\n"
            + string.Join("\n", scan.Sites.Select(s => $"{s.Key} @{s.Line} via {s.Receiver}")));
        scan.Sites.Select(s => s.Receiver).Distinct().Should().Contain(new[] { "_globalScope", "CurrentScope", "merged" },
            "the census is on receiver TYPE: the four SymbolTable receivers alone miss the Scope binders (tenth pass finding 6)");
    }

    [Fact]
    public void BinderSiteRoster_EverySite_IsMappedAndEveryEntry_HasASite()
    {
        var problems = Roster.TotalityProblems(
            "binder site", CompilerBinders.Value.Sites.Select(s => s.Key), NameResolutionRosters.BinderSites.Keys).ToList();

        foreach (var (key, image) in NameResolutionRosters.BinderSites)
        {
            bool mapped = image.Form != null || image.Target != null || image.Declares.Count > 0;
            if (mapped == (image.Excluded != null))
                problems.Add($"{key}: mapped AND excluded, or neither");
            if (image.Excluded != null && string.IsNullOrWhiteSpace(image.Reason))
                problems.Add($"{key}: excluded with no reason");
        }

        AssertNoProblems(problems, "every binder site is a STORE form, a LOCAL target, a declaring kind or an excluded axis, with no default arm");
    }

    [Fact]
    public void BinderSiteRoster_StoreForms_AreTheImageOfTheCensusExceptTheNoSiteForm()
    {
        var image = NameResolutionRosters.BinderSites.Values
            .Where(i => i.Form != null).Select(i => i.Form!.Value).ToHashSet();

        var problems = Enum.GetValues<StoreForm>()
            .Except(NameResolutionRosters.NoSiteStoreForms)
            .Where(f => !image.Contains(f))
            .Select(f => $"StoreForm.{f} is the image of no binder site")
            .ToList();
        problems.AddRange(NameResolutionRosters.NoSiteStoreForms
            .Where(image.Contains)
            .Select(f => $"StoreForm.{f} is named the no-site form but a binder site maps to it"));
        NameResolutionRosters.NoSiteStoreForms.Should().Equal(new[] { StoreForm.Augmented }, "+= is the ONE form with no binder site");

        AssertNoProblems(problems, "the form roster says explicitly which form creates no binding");
    }

    [Fact]
    public void BinderSiteRoster_PositiveFilter_RejectsAnUnrelatedDefine()
    {
        const string source = """
            namespace Sharpy.Compiler.Semantic
            {
                public class Symbol { }
                public class SymbolTable
                {
                    public void Define(Symbol s) { }
                    public bool TryDefine(Symbol s) { Define(s); return true; }
                }
                public class Scope { public void DefineAs(string n, Symbol s) { } }
            }
            namespace Unrelated
            {
                using Sharpy.Compiler.Semantic;
                public class Registry { public void Define(object o) { } }
                public class User
                {
                    public void Use(SymbolTable t, Scope s, Registry r, Symbol x)
                    {
                        t.Define(x);
                        t?.TryDefine(x);
                        s.DefineAs("a", x);
                        r.Define(x);
                        Action<Symbol> group = t.Define;
                        missing.Define(x);
                    }
                }
            }
            """;

        var scan = ScanBinders(
            new[] { ParseCSharp("global using System;\n" + source, SyntheticBinderFile) },
            DispatchSiteScan.BuildReferences(new Dictionary<string, string>(), "Sharpy.Compiler"));

        scan.Sites.Select(s => s.Key).Should().BeEquivalentTo(
            new[]
            {
                $"{SyntheticBinderFile}:TryDefine(s)",
                $"{SyntheticBinderFile}:Use(x)",
                $"{SyntheticBinderFile}:Use(x)#2",
                $"{SyntheticBinderFile}:Use(\"a\", x)",
                $"{SyntheticBinderFile}:Use(<method group>)",
            },
            "the bare call, the member call, the ?. call, the Scope call and the method group are all binders");
        scan.Rejected.Should().ContainSingle().Which.Should().Contain("Unrelated.Registry.Define",
            "a Define on another type is listed as rejected, never a site");
        scan.Unresolved.Should().ContainSingle().Which.Should().Contain("missing.Define",
            "a call that binds to nothing is reported, not dropped");
    }

    [Fact]
    public void BinderSiteRoster_OutSpellings_AreNamedAgainstTheParser()
    {
        var problems = new List<string>();
        foreach (var (spelling, entry) in NameResolutionRosters.OutSpellings)
        {
            var source = $"def g() -> None:\n    f({spelling})\n";
            var lexer = new LexerNs.Lexer(source);
            var tokens = new List<LexerNs.Token>();
            LexerNs.Token token;
            do
            {
                token = lexer.NextToken();
                tokens.Add(token);
            }
            while (token.Type != LexerNs.TokenType.Eof);

            var module = new ParserNs.Parser(tokens).ParseModule();
            var argument = module.Body.Cast<Node>().SelectMany(Descendants).OfType<ModifiedArgument>().SingleOrDefault();
            if (argument?.InlineName != "v" || argument.Modifier != ParameterModifier.Out)
            {
                problems.Add($"'{spelling}' does not parse as an inline out binding of v");
                continue;
            }

            bool isOutLetForm = entry.Image.Contains(StoreForm.OutLet);
            if ((argument.Introducer == Introducer.Let) != isOutLetForm)
                problems.Add($"'{spelling}': the parser says {argument.Introducer}, the roster says StoreForm.OutLet={isOutLetForm}");
        }

        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.OutSpellings));
        AssertNoProblems(problems, "StoreForm.OutLet is exactly the spellings CheckModifiedArgument treats as introducing (Introducer, R-BM)");
    }

    private static IEnumerable<Node> Descendants(Node node)
        => node.GetChildNodes().SelectMany(Descendants).Prepend(node);

    [Fact]
    public void BinderSiteRoster_StoreOuter_IsTotalOverBindingKind()
    {
        var problems = OuterAxisProblems("StoreOuter", NameResolutionRosters.StoreOuter).ToList();
        foreach (var kind in NameResolutionRosters.ModuleLevelKinds.Where(k => k != BindingKind.ModuleLet).Append(BindingKind.EnclosingLocal).Append(BindingKind.Builtin).Append(BindingKind.None))
        {
            if (NameResolutionRosters.StoreOuter.TryGetValue(kind, out var member) && !(member.Generated && !member.ClassEnclosedBodiesOnly))
                problems.Add($"StoreOuter: {kind} is an outer at every body (finding 1)");
        }

        // ModuleLet is out because its stores are refused by the keyword: this reads that reason, so the exclusion cannot outlive it.
        if (NameResolutionRosters.StoreOuter[BindingKind.ModuleLet].Generated)
            problems.Add("StoreOuter: ModuleLet is generated, and no store under it is accepted");
        foreach (var (keyword, refused) in new[] { ("let", true), ("var", false) })
        {
            if (RunSharpy($"{keyword} x: int = 5\ndef main() -> None:\n    global x\n    x = 6\n    print(x)\n").AllCodes.Contains("SPY0225") != refused)
                problems.Add($"StoreOuter: a store to a module `{keyword}` is {(refused ? "not " : "")}refused, and ModuleLet's exclusion says otherwise");
        }

        foreach (var kind in new[]
        {
            BindingKind.StaticField, BindingKind.StaticProperty, BindingKind.StaticMethod, BindingKind.ClassLiteralConst,
            BindingKind.ClassComputedConst, BindingKind.InstanceField, BindingKind.InstanceProperty, BindingKind.InstanceMethod,
        })
        {
            if (NameResolutionRosters.StoreOuter.TryGetValue(kind, out var member) && !member.ClassEnclosedBodiesOnly)
                problems.Add($"StoreOuter: {kind} replaces ClassMember, at the bodies a class encloses (finding 1)");
        }

        AssertNoProblems(problems, "STORE's outer is the image of the kind roster, never a hand list naming a value the roster lacks");
    }

    [Fact]
    public void BinderSiteRoster_StoreBodies_AreTheImageOfRosterFour()
    {
        var problems = BodyAxisProblems("StoreBodies", NameResolutionRosters.StoreBodies.Keys).ToList();
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.StoreBodies));
        AssertNoProblems(problems, "STORE's body axis is roster 4's image, each position excluded by name if it cannot host the form (finding 2)");
    }

    [Fact]
    public void BinderSiteRoster_StoreTargetScope_IsTheImageOfScopeKind()
    {
        var problems = Roster.TotalityProblems("ScopeKind → StoreTargetScope", Enum.GetValues<ScopeKind>(), NameResolutionRosters.StoreTargetScopes.Keys).ToList();
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.StoreTargetScopes));
        var image = Roster.ImageOf(NameResolutionRosters.StoreTargetScopes).ToHashSet();
        problems.AddRange(Enum.GetValues<StoreTargetScope>().Where(s => !image.Contains(s)).Select(s => $"StoreTargetScope.{s} is the image of no ScopeKind"));

        AssertNoProblems(problems, "the target-scope axis is derived from ScopeKind (finding 4)");
    }

    [Fact]
    public void BinderSiteRoster_StoreNesting_NamesABlockFamily()
    {
        SymbolTable.ClassifyScope(NameResolutionRosters.StoreNestingFamily).Should().Be(ScopeKind.Block,
            "StoreNesting.InsideIf stands for one Block family");
        NameResolutionRosters.BlockFamilies[NameResolutionRosters.StoreNestingFamily].Image
            .Should().ContainSingle().Which.LetInBody.Should().NotBeNull("the representative is a statement block, one a store can sit in");
        Enum.GetValues<StoreNesting>().Should().Equal(StoreNesting.Top, StoreNesting.InsideIf);
    }

    private static IEnumerable<string> OuterAxisProblems(string axis, IReadOnlyDictionary<BindingKind, AxisMembership> outer)
    {
        foreach (var problem in Roster.TotalityProblems(axis, Enum.GetValues<BindingKind>(), outer.Keys))
            yield return problem;

        foreach (var (kind, member) in outer)
        {
            if (member.Generated == (member.Excluded != null))
                yield return $"{axis}: {kind} is generated AND excluded, or neither";
            if (member.Excluded != null && string.IsNullOrWhiteSpace(member.Reason))
                yield return $"{axis}: {kind} is excluded with no reason";
        }
    }

    private static IEnumerable<string> BodyAxisProblems(string axis, IEnumerable<ReadPosition> keys)
    {
        foreach (var problem in Roster.TotalityProblems(axis, NameResolutionRosters.BodyPositions, keys))
            yield return problem;

        var rosterFourImage = Roster.ImageOf(NameResolutionRosters.FunctionLikeFamilies)
            .Concat(Roster.ImageOf(NameResolutionRosters.FunctionFlags))
            .Concat(Roster.ImageOf(NameResolutionRosters.FunctionOwners))
            .ToHashSet();
        foreach (var problem in Roster.TotalityProblems($"{axis}: BodyPositions vs roster 4", rosterFourImage, NameResolutionRosters.BodyPositions))
            yield return problem;
    }

    // =========================================================================================================
    // Rosters 3–6: read positions
    // =========================================================================================================

    [Fact]
    public void ReadPositionRoster_ClassBodyPairs_TheProductIsTotal()
    {
        var positions = Enum.GetNames(ClassBodyEnum("ClassBodyReadPosition"));
        var slots = Enum.GetNames(ClassBodyEnum("ClassBodyReadSlot"));
        var product = positions.SelectMany(p => slots.Select(s => NameResolutionRosters.ClassBodyKey(p, s))).ToList();
        product.Should().HaveCount(56, "the two private enums are 8 × 7 @ plan-777361 T10 (D4 adds three body positions, D8 the attribute argument's slot), a measured literal");

        var mapped = NameResolutionRosters.ClassBodyPairs.Keys.Concat(NameResolutionRosters.UnbuiltClassBodyPairs).ToList();
        var problems = Roster.TotalityProblems("ClassBodyReadPosition × ClassBodyReadSlot", product, mapped).ToList();
        problems.AddRange(mapped.GroupBy(k => k).Where(g => g.Count() > 1).Select(g => $"{g.Key} is both built and unbuilt"));
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.ClassBodyPairs));

        // "Unbuilt" is checked against the dispatch, or the list could hide a pair it builds.
        problems.AddRange(Roster.TotalityProblems(
            "pair a ClassBodyReader construction names", BuiltClassBodyPairs(), NameResolutionRosters.ClassBodyPairs.Keys));

        AssertNoProblems(problems, "every pair of the 8 × 7 product is mapped to positions or listed unbuilt, and the built list is what the dispatch builds");
    }

    private static Type ClassBodyEnum(string name)
    {
        var type = typeof(TypeChecker).GetNestedType(name, BindingFlags.NonPublic);
        type.Should().NotBeNull($"{name} is a private nested enum of TypeChecker");
        return type!;
    }

    /// <summary>Each construction whose arguments name a position and a slot: a conditional's two positions are two pairs.</summary>
    private static IEnumerable<string> BuiltClassBodyPairs()
    {
        var source = File.ReadAllText(Path.Combine(CompilerSourceDir(), "Semantic", "TypeChecker.ClassScopeRule.cs"));
        var pairs = new HashSet<string>(StringComparer.Ordinal);

        foreach (var arguments in ParseCSharp(source, "TypeChecker.ClassScopeRule.cs").GetCompilationUnitRoot().DescendantNodes().OfType<ArgumentListSyntax>())
        {
            if (arguments.Arguments.Count < 2)
                continue;

            var named = arguments.Arguments.Take(2).Select(a => a.DescendantNodesAndSelf()
                .OfType<MemberAccessExpressionSyntax>()
                .ToList()).ToList();
            var positions = named[0].Where(m => m.Expression.ToString() == "ClassBodyReadPosition").Select(m => m.Name.ToString());
            var slots = named[1].Where(m => m.Expression.ToString() == "ClassBodyReadSlot").Select(m => m.Name.ToString()).ToList();
            foreach (var pair in positions.SelectMany(p => slots.Select(s => NameResolutionRosters.ClassBodyKey(p, s))))
                pairs.Add(pair);
        }

        return pairs;
    }

    [Fact]
    public void ReadPositionRoster_FunctionLikeFamilies_AreMapped()
    {
        var families = FamiliesClassifiedAs(ScopeKind.FunctionLike);
        families.Should().HaveCount(NameResolutionRosters.FunctionLikeFamilyCensus,
            "the census is a measured literal: " + string.Join(", ", families));

        var problems = Roster.TotalityProblems("FunctionLike family", families, NameResolutionRosters.FunctionLikeFamilies.Keys).ToList();
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.FunctionLikeFamilies));
        AssertNoProblems(problems, "every FunctionLike family of ClassifyScope has a body position or an exclusion");
    }

    [Fact]
    public void ReadPositionRoster_FunctionSymbolFlags_MatchReflection()
    {
        // DeclaredOnly, tenth pass finding 8: the base's three (IsNameBacktickEscaped, IsReExport, IsErrorRecovery) are
        // symbol facts mapped on VariableFlags, and no scope family reads them. Without it the count is 13.
        var flags = BoolProperties(typeof(FunctionSymbol), BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).ToList();

        flags.Should().HaveCount(NameResolutionRosters.FunctionSymbolDeclaredBoolCensus,
            "a new FunctionSymbol flag is red until mapped, and the count is a measured literal: "
            + string.Join(", ", flags.OrderBy(f => f, StringComparer.Ordinal)));

        var problems = Roster.TotalityProblems("FunctionSymbol flag", flags, NameResolutionRosters.FunctionFlags.Keys).ToList();
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.FunctionFlags));
        AssertNoProblems(problems, "every FunctionSymbol bool refines the function: family or is excluded with its reason");
    }

    [Fact]
    public void ReadPositionRoster_FunctionOwners_AreTheProductOfOwnerAndNameClass()
    {
        var universe = Enum.GetValues<ScopeKind>().SelectMany(owner => Enum.GetValues<FunctionNameClass>()
            .Select(nameClass => NameResolutionRosters.OwnerKey(owner, nameClass)));
        var problems = Roster.TotalityProblems("function: owner × name class", universe, NameResolutionRosters.FunctionOwners.Keys).ToList();
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.FunctionOwners));
        AssertNoProblems(problems, "the function: family's owner × name class is total, with no default arm");
    }

    [Fact]
    public void ReadPositionRoster_StatementSubclasses_MatchModuleLevelValidator()
    {
        var subclasses = ConcreteSubclasses(typeof(Statement)).ToList();
        subclasses.Should().HaveCount(NameResolutionRosters.StatementSubclassCensus,
            "the census is a measured literal: " + string.Join(", ", subclasses.OrderBy(s => s, StringComparer.Ordinal)));

        var problems = Roster.TotalityProblems("Statement subclass", subclasses, NameResolutionRosters.Statements.Keys).ToList();
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.Statements));

        var split = ModuleLevelValidatorSplit();
        var checker = File.ReadAllText(Path.Combine(CompilerSourceDir(), "Semantic", "TypeChecker.cs"));
        foreach (var (statement, entry) in NameResolutionRosters.Statements)
        {
            bool executable = split.Executable.Contains(statement) || !split.Admitted.Contains(statement);
            bool transparent = statement == nameof(DecoratedStatement);
            if (transparent)
            {
                if (split.Executable.Contains(statement) || split.Admitted.Contains(statement))
                    problems.Add($"{statement} is mapped transparent, but the validator names it");
                continue;
            }

            bool refused = entry.Excluded == ExcludedAxis.RefusedByKind;
            if (entry.Reason == NameResolutionRosters.RefusedByTheChecker)
            {
                if (executable)
                    problems.Add($"{statement}: the roster says the type checker refuses it, but ModuleLevelValidator files it executable");
                if (!checker.Contains($"case {statement} ", StringComparison.Ordinal)
                    || !System.Text.RegularExpressions.Regex.IsMatch(checker, $@"case {statement} \w+:\s*(//[^\n]*\s*)*RefuseN6DeclarationOutsideAFunction\("))
                    problems.Add($"{statement}: the roster says the type checker refuses it, but its CheckStatementCore arm does not call RefuseN6DeclarationOutsideAFunction");
                continue;
            }

            if (refused != executable)
                problems.Add($"{statement}: the roster says refused-by-kind={refused}, ModuleLevelValidator says executable={executable}");
        }

        if (!split.Let.Contains(nameof(Assignment)))
            problems.Add("Assignment { Introducer } is a module `let` with no type, but the validator's arm for it does not name it");
        if (!split.Admitted.Contains(nameof(VariableDeclaration)) || split.Let.Contains(nameof(VariableDeclaration)))
            problems.Add("VariableDeclaration { Introducer } is the ModuleLet kind's module route, and the validator does not admit it");

        split.Text.Should().Contain("UnwrapDecorated()", "DecoratedStatement's transparency is the validator's unwrap");

        AssertNoProblems(problems, "the module-position roster is checked against the validator's admitted / executable split, not restated");
    }

    private sealed record ValidatorSplit(HashSet<string> Admitted, HashSet<string> Executable, HashSet<string> Let, string Text);

    /// <summary>The first <c>switch</c> of <c>ModuleLevelValidator</c>, by arm: an arm that files <c>executableStatements</c> or
    /// <c>introductions</c>, and every other arm, which admits. A label's own pattern gives the statement type; a <c>default</c> has
    /// none, so a statement in no arm is executable by the validator's default.</summary>
    private static ValidatorSplit ModuleLevelValidatorSplit()
    {
        var text = File.ReadAllText(Path.Combine(CompilerSourceDir(), "Semantic", "Validation", "ModuleLevelValidator.cs"));
        var dispatch = ParseCSharp(text, "ModuleLevelValidator.cs").GetCompilationUnitRoot()
            .DescendantNodes().OfType<SwitchStatementSyntax>().First();

        var admitted = new HashSet<string>(StringComparer.Ordinal);
        var executable = new HashSet<string>(StringComparer.Ordinal);
        var let = new HashSet<string>(StringComparer.Ordinal);

        foreach (var section in dispatch.Sections)
        {
            var body = string.Concat(section.Statements.Select(s => s.ToString()));
            var side = body.Contains("executableStatements.Add", StringComparison.Ordinal) ? executable
                : body.Contains("introductions.Add", StringComparison.Ordinal) ? let
                : admitted;

            foreach (var label in section.Labels)
            {
                var name = label switch
                {
                    CaseSwitchLabelSyntax plain => plain.Value.ToString(),
                    CasePatternSwitchLabelSyntax { Pattern: DeclarationPatternSyntax declared } => declared.Type.ToString(),
                    CasePatternSwitchLabelSyntax { Pattern: TypePatternSyntax typed } => typed.Type.ToString(),
                    CasePatternSwitchLabelSyntax { Pattern: RecursivePatternSyntax recursive } => recursive.Type?.ToString(),
                    CasePatternSwitchLabelSyntax { Pattern: ConstantPatternSyntax constant } => constant.Expression.ToString(),
                    _ => null,
                };
                if (name != null)
                    side.Add(name);
            }
        }

        return new ValidatorSplit(admitted, executable, let, text);
    }

    [Fact]
    public void ReadPositionRoster_TypeAnnotationCensus_ScalarAndCollection()
    {
        var properties = typeof(TypeAnnotation).Assembly.GetTypes()
            .Where(t => t.Namespace == typeof(TypeAnnotation).Namespace)
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .ToList();

        var scalar = properties.Where(p => typeof(TypeAnnotation).IsAssignableFrom(p.PropertyType)).Select(PropertyKey).ToList();
        var collection = properties
            .Where(p => p.PropertyType != typeof(string) && p.PropertyType.GetInterfaces()
                .Any(i => i.IsGenericType
                    && i.GetGenericTypeDefinition() == typeof(IEnumerable<>)
                    && typeof(TypeAnnotation).IsAssignableFrom(i.GetGenericArguments()[0])))
            .Select(PropertyKey)
            .ToList();

        scalar.Should().HaveCount(NameResolutionRosters.TypeAnnotationScalarCensus,
            "the scalar census is a measured literal: " + string.Join(", ", scalar.OrderBy(k => k, StringComparer.Ordinal)));
        collection.Should().HaveCount(NameResolutionRosters.TypeAnnotationCollectionCensus,
            "the collection census is a measured literal (tenth pass finding 5): " + string.Join(", ", collection.OrderBy(k => k, StringComparer.Ordinal)));

        var problems = Roster.TotalityProblems("TypeAnnotation property", scalar.Concat(collection), NameResolutionRosters.TypeAnnotationProperties.Keys).ToList();
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.TypeAnnotationProperties));
        var image = Roster.ImageOf(NameResolutionRosters.TypeAnnotationProperties).ToHashSet();
        problems.AddRange(Enum.GetValues<TypePosition>().Where(p => !image.Contains(p)).Select(p => $"TypePosition.{p} is the image of no property"));

        AssertNoProblems(problems, "every AST property typed TypeAnnotation or IEnumerable<TypeAnnotation> is a type position or excluded");
    }

    private static string PropertyKey(PropertyInfo property) => $"{property.DeclaringType!.Name}.{property.Name}";

    /// <summary>Base lists and alias targets are in both rosters, which cross-check as patterns do against roster 6.</summary>
    [Fact]
    public void ReadPositionRoster_TypePositions_CrossCheckTheModulePositions()
    {
        var problems = new List<string>();

        void CrossCheck(TypePosition typePosition, ReadPosition readPosition)
        {
            var fromTypes = NameResolutionRosters.TypeAnnotationProperties
                .Where(row => row.Value.Image.Contains(typePosition))
                .Select(row => row.Key.Split('.')[0]);
            var fromStatements = NameResolutionRosters.Statements
                .Where(row => row.Value.Image.Contains(readPosition))
                .Select(row => row.Key);
            problems.AddRange(Roster.TotalityProblems($"{typePosition} ↔ ReadPosition.{readPosition}", fromTypes, fromStatements));
        }

        CrossCheck(TypePosition.BaseList, ReadPosition.BaseList);
        CrossCheck(TypePosition.AliasTarget, ReadPosition.TypeAliasTarget);

        AssertNoProblems(problems, "the statement that owns a base list or alias target owns the type position, in both rosters");
    }

    [Fact]
    public void ReadPositionRoster_EveryPosition_IsTheImageOfARoster()
    {
        var image = Roster.ImageOf(NameResolutionRosters.ClassBodyPairs)
            .Concat(Roster.ImageOf(NameResolutionRosters.FunctionLikeFamilies))
            .Concat(Roster.ImageOf(NameResolutionRosters.FunctionFlags))
            .Concat(Roster.ImageOf(NameResolutionRosters.FunctionOwners))
            .Concat(Roster.ImageOf(NameResolutionRosters.Statements))
            .ToHashSet();

        // A comprehension's two positions ride their host, so they are fed by the comprehension Block families.
        if (Roster.ImageOf(NameResolutionRosters.BlockFamilies).Any(c => c.Target == LocalTarget.Comprehension))
            image.UnionWith(NameResolutionRosters.ComprehensionNestings);

        AssertNoProblems(
            Enum.GetValues<ReadPosition>().Where(p => !image.Contains(p)).Select(p => $"ReadPosition.{p} is the image of no roster value"),
            "the position vocabulary holds nothing the rosters cannot generate");
    }

    // =========================================================================================================
    // Roster 7: patterns
    // =========================================================================================================

    [Fact]
    public void PatternKindRoster_EverySubclass_IsClassed()
    {
        var subclasses = ConcreteSubclasses(typeof(Pattern)).ToList();
        subclasses.Should().HaveCount(NameResolutionRosters.PatternSubclassCensus,
            "the census is a measured literal: " + string.Join(", ", subclasses.OrderBy(s => s, StringComparer.Ordinal)));

        AssertNoProblems(
            Roster.TotalityProblems("Pattern subclass", subclasses, NameResolutionRosters.Patterns.Keys),
            "every Pattern subclass is in one of TYPEMEMBER's three classes, with no default arm");
    }

    [Fact]
    public void PatternKindRoster_ClassesCrossCheckTheTypeAnnotationCensus()
    {
        var problems = new List<string>();
        foreach (var type in typeof(Pattern).Assembly.GetTypes().Where(t => typeof(Pattern).IsAssignableFrom(t) && !t.IsAbstract))
        {
            if (!NameResolutionRosters.Patterns.TryGetValue(type.Name, out var patternClass))
                continue;

            var owned = type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            var typeAnnotated = owned.Where(p => typeof(TypeAnnotation).IsAssignableFrom(p.PropertyType)).ToList();
            bool memberAccess = owned.Any(p => p.PropertyType == typeof(ImmutableArray<string>) && p.Name == nameof(MemberAccessPattern.Parts));
            bool ownsPattern = owned.Any(p => typeof(Pattern).IsAssignableFrom(p.PropertyType)
                || typeof(IEnumerable<Pattern>).IsAssignableFrom(p.PropertyType));

            if ((typeAnnotated.Count > 0 || memberAccess) && patternClass != PatternClass.NamesTypeOrMember)
                problems.Add($"{type.Name} owns a type annotation or member access but is {patternClass}");

            foreach (var property in typeAnnotated)
            {
                var key = PropertyKey(property);
                if (!NameResolutionRosters.TypeAnnotationProperties.TryGetValue(key, out var entry)
                    || (!entry.Image.Contains(TypePosition.PatternType) && entry.Excluded != ExcludedAxis.DeadEnumValue))
                {
                    problems.Add($"{key} is a pattern's type annotation but roster 6 maps it neither to TypePosition.PatternType nor as dead");
                }
            }

            if (patternClass == PatternClass.Composite && !ownsPattern)
                problems.Add($"{type.Name} is Composite but owns no inner pattern");
            if (patternClass == PatternClass.CarriesNoName && typeAnnotated.Count > 0)
                problems.Add($"{type.Name} is CarriesNoName but owns a type annotation");
        }

        AssertNoProblems(problems, "a pattern's class follows from what it owns: a type annotation or member access names a type, an inner pattern composes");
    }

    /// <summary>Dead exactly when nothing sets it: each pattern's type annotation, in both directions. A pattern with a
    /// producer that the roster calls dead loses a position; a dead one the roster maps generates a cell that is SPY0102.</summary>
    [Fact]
    public void PatternKindRoster_DeadTypeAnnotations_HaveNoProducer()
    {
        var problems = new List<string>();
        var sources = CompilerSourceFiles().Select(f => (File: Path.GetFileName(f), Text: File.ReadAllText(f))).ToList();

        foreach (var type in typeof(Pattern).Assembly.GetTypes().Where(t => typeof(Pattern).IsAssignableFrom(t) && !t.IsAbstract))
        {
            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(p => typeof(TypeAnnotation).IsAssignableFrom(p.PropertyType)))
            {
                var key = PropertyKey(property);
                if (!NameResolutionRosters.TypeAnnotationProperties.TryGetValue(key, out var entry))
                    continue; // the census fact names an unmapped property

                var producers = sources.SelectMany(s => AstPropertyProducers(s.Text, s.File, type.Name, property.Name)).ToList();
                Output.WriteLine($"{key}: {producers.Count} producers");
                bool dead = entry.Excluded == ExcludedAxis.DeadEnumValue;
                if (dead != (producers.Count == 0))
                    problems.Add($"{key}: the roster says dead={dead}, the compiler has {producers.Count} producers\n  " + string.Join("\n  ", producers));
            }
        }

        NameResolutionRosters.PatternNotes.Should().ContainKey(nameof(BindingPattern));
        AssertNoProblems(problems, "a dead AST property is excluded with its reason, and only a dead one");
    }

    [Fact]
    public void PatternKindRoster_ProducerScan_SeesAProducerAndIgnoresAnotherType()
    {
        const string snippet = """
            var a = new BindingPattern { Name = n, Type = t };
            var b = new Ast.BindingPattern { Type = t };
            var c = new BindingPattern { Name = n };
            var d = new TypePattern { Type = t };
            var e = new Other { Type = t };
            """;

        AstPropertyProducers(snippet, "snippet.cs", nameof(BindingPattern), nameof(BindingPattern.Type)).Should().HaveCount(2,
            "an initializer setting the property is a producer, with or without the namespace alias; the unset one and other types are not");
    }

    /// <summary>A construction of <paramref name="typeName"/> whose object initializer sets <paramref name="property"/>: how every AST
    /// pattern is built. A syntax scan of one file's text, so a test can feed it a snippet.</summary>
    private static IEnumerable<string> AstPropertyProducers(string source, string file, string typeName, string property)
    {
        if (!source.Contains(typeName, StringComparison.Ordinal))
            return Array.Empty<string>();

        return ParseCSharp(source, file).GetCompilationUnitRoot().DescendantNodes()
            .OfType<ObjectCreationExpressionSyntax>()
            .Where(creation => creation.Type.ToString().Split('.').Last() == typeName
                && creation.Initializer != null
                && creation.Initializer.Expressions.OfType<AssignmentExpressionSyntax>()
                    .Any(a => a.Left is IdentifierNameSyntax left && left.Identifier.ValueText == property))
            .Select(creation => $"{file}:{creation.GetLocation().GetLineSpan().StartLinePosition.Line + 1}")
            .ToList();
    }

    // =========================================================================================================
    // Roster 8: local constructs
    // =========================================================================================================

    [Fact]
    public void ReadOuterRoster_IsTotalOverModuleLevelKindsAndTheNamedOuters()
    {
        var universe = NameResolutionRosters.ModuleLevelKinds.Append(BindingKind.Builtin).Append(BindingKind.ImportedName).Append(BindingKind.None);
        var problems = Roster.TotalityProblems("ReadOuter", universe, NameResolutionRosters.ReadOuter.Keys).ToList();
        foreach (var (kind, member) in NameResolutionRosters.ReadOuter)
        {
            if (member.Generated == (member.Excluded != null))
                problems.Add($"ReadOuter: {kind} is generated AND excluded, or neither");
            if (member.Excluded != null && string.IsNullOrWhiteSpace(member.Reason))
                problems.Add($"ReadOuter: {kind} is excluded with no reason");
        }

        AssertNoProblems(problems, "READ's outer is the whole module-level group and the named outers, never a hand array beside it");

        // Literal, not the group again: R-KP restored exactly these, and what is left out is the three kinds with no read.
        NameResolutionRosters.ReadOuter.Where(e => !e.Value.Generated).Select(e => e.Key).Should().BeEquivalentTo(
            new[] { BindingKind.ModuleLet, BindingKind.ModuleUnion, BindingKind.ModuleInterface });
        Builtins.Select(b => b.Name).Should().Equal("abs", "len", "max", "int");
    }

    [Fact]
    public void LocalConstructRoster_EveryBlockFamily_IsMapped()
    {
        var families = FamiliesClassifiedAs(ScopeKind.Block);
        families.Should().HaveCount(NameResolutionRosters.BlockFamilyCensus,
            "the census is a measured literal: " + string.Join(", ", families));

        var problems = Roster.TotalityProblems("Block family", families, NameResolutionRosters.BlockFamilies.Keys).ToList();
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.BlockFamilies));

        var constructs = Roster.ImageOf(NameResolutionRosters.BlockFamilies).Select(c => c.LetInBody).ToHashSet();
        problems.AddRange(Enum.GetValues<BlockConstruct>().Where(c => !constructs.Contains(c)).Select(c => $"BlockConstruct.{c} is the image of no Block family"));

        AssertNoProblems(problems, "every Block family hosts a let in its body, is a comprehension target, or is excluded");
    }

    [Fact]
    public void LocalConstructRoster_EveryLocalTarget_IsTheImageOfABinderSite()
    {
        var targets = NameResolutionRosters.BinderSites.Values.Where(i => i.Target != null).Select(i => i.Target!.Value).ToList();

        AssertNoProblems(
            Roster.TotalityProblems("LocalTarget", Enum.GetValues<LocalTarget>(), targets),
            "LOCAL's construct targets are the binder census's LOCAL-target class: both directions");
    }

    [Fact]
    public void LocalConstructRoster_OuterAxis_IsTotalOverBindingKind()
    {
        var problems = OuterAxisProblems("LocalOuter", NameResolutionRosters.LocalOuter).ToList();
        problems.AddRange(NameResolutionRosters.LocalOuter
            .Where(row => !row.Value.Generated && NameResolutionRosters.ModuleLevelKinds.Concat(NameResolutionRosters.TypeLevelKinds).Contains(row.Key)
                && row.Value.Excluded != ExcludedAxis.PrunedRepresentative)
            .Select(row => $"LocalOuter: {row.Key} is left out, and only D3.e's pruning order may leave a module or type kind out"));

        AssertNoProblems(problems, "LOCAL's outer is the whole roster, or a value names why it is pruned (finding 3)");
    }

    [Fact]
    public void LocalKindsRoster_IsTotalOverPositionLocalKinds()
    {
        var problems = Roster.TotalityProblems("LocalKinds", NameResolutionRosters.PositionLocalKinds, NameResolutionRosters.LocalKinds.Keys).ToList();
        foreach (var (kind, member) in NameResolutionRosters.LocalKinds)
        {
            if (member.Generated == (member.Excluded != null))
                problems.Add($"LocalKinds: {kind} is generated AND excluded, or neither");
            if (member.Excluded != null && string.IsNullOrWhiteSpace(member.Reason))
                problems.Add($"LocalKinds: {kind} is excluded with no reason");
            if (member.ClassEnclosedBodiesOnly)
                problems.Add($"LocalKinds: {kind} is a local, and a local binds alike at every body");
        }

        AssertNoProblems(problems, "LOCAL's binder axis is the position-local group, with a reason on each kind it leaves out");

        // A literal, not the group again: the group is what could lose a value and still read total.
        NameResolutionRosters.LocalKinds.Where(e => e.Value.Generated).Select(e => e.Key).Should().BeEquivalentTo(
            new[]
            {
                BindingKind.LocalVar, BindingKind.LocalLet, BindingKind.LocalLiteralConst,
                BindingKind.LocalComputedConst, BindingKind.LocalDef, BindingKind.LambdaTypedLocal,
            });
        LocalKinds.Should().Equal(NameResolutionRosters.LocalKinds.Where(e => e.Value.Generated).Select(e => e.Key).OrderBy(k => k),
            "the generator reads the roster, and a hand array beside it is the open-axis shape");
    }

    [Fact]
    public void LoopBodyBindersRoster_IsTotalOverLocalKinds()
    {
        var generated = NameResolutionRosters.LocalKinds.Where(e => e.Value.Generated).Select(e => e.Key);
        var problems = Roster.TotalityProblems("LoopBodyBinders", generated, NameResolutionRosters.LoopBodyBinders.Keys).ToList();
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.LoopBodyBinders));

        AssertNoProblems(problems, "axis 6's binder is LocalKinds' whole generated set, each kind a statement spelling or out with its reason");
    }

    [Fact]
    public void ComprehensionSlotsRoster_IsTotalOverTheNodesExpressionProperties()
    {
        var nodes = typeof(Expression).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && (typeof(ComprehensionClause).IsAssignableFrom(t)
                || (typeof(Expression).IsAssignableFrom(t) && (t.Name.EndsWith("Comprehension", StringComparison.Ordinal) || t == typeof(GeneratorExpression)))))
            .ToList();
        var properties = nodes
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(p => typeof(Expression).IsAssignableFrom(p.PropertyType))
            .Select(PropertyKey)
            .ToList();

        properties.Should().HaveCount(NameResolutionRosters.ComprehensionSlotCensus,
            "the census is a measured literal: " + string.Join(", ", properties.OrderBy(k => k, StringComparer.Ordinal)));

        var problems = Roster.TotalityProblems("ComprehensionSlots", properties, NameResolutionRosters.ComprehensionSlots.Keys).ToList();
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.ComprehensionSlots));
        var image = Roster.ImageOf(NameResolutionRosters.ComprehensionSlots).ToHashSet();
        problems.AddRange(Enum.GetValues<ComprehensionSlot>().Where(s => !image.Contains(s)).Select(s => $"ComprehensionSlot.{s} is the image of no property"));

        AssertNoProblems(problems, "a slot a name can sit in is an Expression-typed property of the node, never a list in prose");
    }

    [Fact]
    public void ComprehensionKindsRoster_IsTotalOverTheBlockFamiliesAndTheNodes()
    {
        var families = NameResolutionRosters.BlockFamilies
            .Where(e => e.Value.Image.Any(c => c.Target == LocalTarget.Comprehension))
            .Select(e => e.Key);
        var problems = Roster.TotalityProblems("ComprehensionKinds (a comprehension family)", families, NameResolutionRosters.ComprehensionKinds.Keys).ToList();

        var nodes = ConcreteSubclasses(typeof(Expression))
            .Where(n => n.EndsWith("Comprehension", StringComparison.Ordinal) || n == nameof(GeneratorExpression));
        problems.AddRange(Roster.TotalityProblems("ComprehensionKinds (an Expression subclass)", nodes,
            Roster.ImageOf(NameResolutionRosters.ComprehensionKinds).Select(t => t.Name)));
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.ComprehensionKinds));

        AssertNoProblems(problems, "axis 1's kind is every comprehension family and every comprehension node, both directions");
        NameResolutionRosters.ComprehensionKinds.Should().HaveCount(5, "a measured literal, so the two reflections cannot both read nothing");
    }

    [Fact]
    public void ComprehensionClausesRoster_IsTotalOverTheSubclassesAndTheirFlags()
    {
        var clauses = typeof(Expression).Assembly.GetTypes()
            .Where(t => typeof(ComprehensionClause).IsAssignableFrom(t) && !t.IsAbstract)
            .ToList();
        var universe = clauses.Select(t => t.Name)
            .Concat(clauses.SelectMany(t => BoolProperties(t, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Select(b => $"{t.Name}.{b}")));
        var problems = Roster.TotalityProblems("ComprehensionClauses (a clause subclass or a clause flag)", universe, NameResolutionRosters.ComprehensionClauses.Keys).ToList();
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.ComprehensionClauses));

        AssertNoProblems(problems, "a clause or a clause flag is a row, or out with its reason");
        NameResolutionRosters.ComprehensionClauses.Keys.Should().BeEquivalentTo(new[] { "ForClause", "IfClause", "ForClause.IsAsync" }, "measured literals");
        Roster.ImageOf(NameResolutionRosters.ComprehensionClauses).Should().BeEquivalentTo(Enum.GetValues<ComprehensionClauseShape>());
    }

    [Fact]
    public void ComprehensionWalrusRoster_IsTheWholeProduct()
    {
        var product = Enum.GetValues<ComprehensionSlot>()
            .SelectMany(slot => Enum.GetValues<ComprehensionNesting>().Select(nesting => NameResolutionRosters.WalrusKey(slot, nesting)));
        var problems = Roster.TotalityProblems("ComprehensionWalrus", product, NameResolutionRosters.ComprehensionWalrus.Keys).ToList();
        foreach (var (key, member) in NameResolutionRosters.ComprehensionWalrus)
        {
            if (member.Generated == (member.Excluded != null))
                problems.Add($"ComprehensionWalrus: {key} is generated AND excluded, or neither");
        }

        AssertNoProblems(problems, "every slot × nesting is a walrus cell or out with python's own refusal");
    }

    /// <summary>An exclusion's reason is a claim about python, and an excluded cell never runs for the control to catch it. So
    /// each reason runs here, one program per distinct line, and it has to be python's exact last line.</summary>
    [SkippableFact]
    public void ComprehensionWalrusRoster_EachExclusion_IsPythonsOwnRefusal()
    {
        var oracle = PythonBatchOracle.Over(PythonInterpreter.RequireOrSkip(minMinor: 12));
        var probes = new[]
        {
            (Line: NameResolutionRosters.WalrusIterableRefusal, Source: "def f():\n    r = [v for v in [(y := 1)]]\n"),
            (Line: NameResolutionRosters.WalrusClassBodyRefusal, Source: "class C:\n    r = [(y := v) for v in [1]]\n"),
            (Line: NameResolutionRosters.WalrusTargetRefusal, Source: "def f():\n    r = [v for (y := v) in [1]]\n"),
        };

        // The generated row with the same read runs: the control that the probe's shape is not refused for another reason.
        var requests = probes.Select((p, i) => new PyRequest(i, p.Source))
            .Append(new PyRequest(probes.Length, "def f():\n    r = [(y := v) for v in [1]]\n    return y\nprint(f())\n"))
            .ToList();
        var verdicts = oracle.RunBatch(requests, PythonBatchTimeoutMs);

        for (int i = 0; i < probes.Length; i++)
        {
            Assert.True(verdicts[i].SyntaxError, $"{probes[i].Line}: python did not refuse the probe");
            Assert.Equal(probes[i].Line, LastLine(verdicts[i].Stderr));
        }

        Assert.Equal(new PyOutcome(PyKind.Ran, "1"), ClassifyPython(verdicts[probes.Length]));

        var reasons = NameResolutionRosters.ComprehensionWalrus.Values.Where(m => !m.Generated).Select(m => m.Reason!).ToHashSet(StringComparer.Ordinal);
        reasons.Should().BeEquivalentTo(probes.Select(p => p.Line), "every reason on the roster has a probe here, and no probe outlives its reason");
    }

    [Fact]
    public void CycleEndpointsRoster_IsTotalOverTheThreeKindGroups()
    {
        var universe = NameResolutionRosters.ModuleLevelKinds.Concat(NameResolutionRosters.TypeLevelKinds).Concat(NameResolutionRosters.InstanceKinds);
        var problems = Roster.TotalityProblems("CycleEndpoints", universe, NameResolutionRosters.CycleEndpoints.Keys).ToList();
        foreach (var (kind, member) in NameResolutionRosters.CycleEndpoints)
        {
            if (member.Generated == (member.Excluded != null))
                problems.Add($"CycleEndpoints: {kind} is generated AND excluded, or neither");
            if (member.Excluded != null && string.IsNullOrWhiteSpace(member.Reason))
                problems.Add($"CycleEndpoints: {kind} is excluded with no reason");
        }

        AssertNoProblems(problems, "a kind is an N3 cycle endpoint or names why it cannot be one");

        // Literals, not the groups again: what an endpoint is, and the closed set a read reaches it through.
        NameResolutionRosters.CycleEndpoints.Where(e => e.Value.Generated).Select(e => e.Key).Should().BeEquivalentTo(new[]
        {
            BindingKind.ModuleVar, BindingKind.ModuleProperty, BindingKind.ModuleComputedConst,
            BindingKind.StaticField, BindingKind.StaticProperty, BindingKind.ClassComputedConst,
        });
        Enum.GetValues<CycleThrough>().Should().Equal(CycleThrough.Direct, CycleThrough.ThroughDef);
    }

    [Fact]
    public void CycleRoutesRoster_IsTotalOverSpellingAndPair()
    {
        var product = Enum.GetValues<Spelling>().SelectMany(s => Enum.GetValues<CyclePair>().Select(p => NameResolutionRosters.CycleRouteKey(s, p)));
        var problems = Roster.TotalityProblems("CycleRoutes (a spelling × pair with no cycle cell and no exclusion)", product, NameResolutionRosters.CycleRoutes.Keys).ToList();
        foreach (var (key, member) in NameResolutionRosters.CycleRoutes)
        {
            if (member.Generated == (member.Excluded != null))
                problems.Add($"CycleRoutes: {key} is generated AND excluded, or neither");
            if (member.Excluded != null && string.IsNullOrWhiteSpace(member.Reason))
                problems.Add($"CycleRoutes: {key} is excluded with no reason");
        }

        AssertNoProblems(problems, "every spelling × endpoint pair is a cell or names why it cannot be one");

        // Literals, not the enums again: which routes generate cells, and that the two enums are the ones this table was written over.
        NameResolutionRosters.CycleRoutes.Where(e => e.Value.Generated).Select(e => e.Key).Should().BeEquivalentTo(new[]
        {
            "Bare × ModuleModule", "Bare × SelfThroughDef",
            "Qualified × ModuleType", "Qualified × TypeModule", "Qualified × TypeOtherType", "Qualified × SelfThroughDef",
            "Alias × ModuleType", "Alias × TypeModule", "Alias × TypeOtherType", "Alias × SelfThroughDef",
            "SelfDot × ModuleType", "SelfDot × TypeModule", "SelfDot × TypeOtherType", "SelfDot × SelfThroughDef",
        });
        Enum.GetNames<Spelling>().Should().Equal("Bare", "Qualified", "Alias", "Call", "SelfDot");
    }

    [Fact]
    public void OrderObservationKindsRoster_IsTotalOverBindingKind()
    {
        var problems = Roster.TotalityProblems("OrderObservationKinds", Enum.GetValues<BindingKind>(), NameResolutionRosters.OrderObservationKinds.Keys).ToList();
        foreach (var (kind, member) in NameResolutionRosters.OrderObservationKinds)
        {
            if (member.Generated == (member.Excluded != null))
                problems.Add($"OrderObservationKinds: {kind} is generated AND excluded, or neither");
            if (member.Excluded != null && string.IsNullOrWhiteSpace(member.Reason))
                problems.Add($"OrderObservationKinds: {kind} is excluded with no reason");
        }

        AssertNoProblems(problems, "every binding kind is an order cell or names why its initializer has no order to observe");

        // A literal, not the enum again: the kinds D2's table names, and that the two observations are a closed pair.
        NameResolutionRosters.OrderObservationKinds.Where(e => e.Value.Generated).Select(e => e.Key).Should().BeEquivalentTo(new[]
        {
            BindingKind.ModuleVar, BindingKind.ModuleProperty, BindingKind.ModuleComputedConst, BindingKind.StaticField,
            BindingKind.StaticProperty, BindingKind.ClassComputedConst, BindingKind.InstanceField, BindingKind.InstanceProperty,
        });
    }

    [Fact]
    public void ReadTimingsRoster_IsTheNamedClosedSetOverItsConstructs()
    {
        // A literal, not the enum again: the five timings are named closed, and a sixth is a decision.
        Enum.GetNames<ReadTimings>().Should().Equal("SameBlockBelow", "SameBlockAbove", "ClosureBeforeConstruct", "BackEdge", "FailedGuard");

        NameResolutionRosters.BlockFamilies.Keys.Should().Contain(NameResolutionRosters.ReadTimingLoops, "the back edge crosses roster 8's loop families");
        NameResolutionRosters.Patterns.Keys.Should().Contain("GuardPattern", "the failed guard is roster 7's");
        NameResolutionRosters.ReadTimingCaptures.Should().BeSubsetOf(Enum.GetValues<LocalTarget>());
    }

    [Fact]
    public void LetInProductRoster_IsTotalOverTheLetFamiliesAndTheOuters()
    {
        var families = NameResolutionRosters.BlockFamilies.Where(e => e.Value.Image.Any(i => i.LetInBody != null)).Select(e => e.Key).ToList();
        var product = families.SelectMany(f => Enum.GetValues<LetInOuter>().Select(o => NameResolutionRosters.LetInKey(f, o)));
        AssertNoProblems(
            Roster.TotalityProblems("LetInProduct", product, NameResolutionRosters.LetInProduct.Keys),
            "every family hosting a let × every outer class is a cell or names why it is pruned");

        // Literals, not the roster again: thirteen families × four outers, of which the module and no-outer columns and one family's other two generate.
        families.Should().HaveCount(13);
        Enum.GetNames<LetInOuter>().Should().Equal("None", "Module", "Enclosing", "SameFunction");
        NameResolutionRosters.LetInProduct.Should().HaveCount(52);
        NameResolutionRosters.LetInProduct.Count(e => e.Value.Generated).Should().Be(28);
        BlockShapes.Select(b => b.Family).Should().BeEquivalentTo(families, "a family's row is what its cells cite");
    }

    [Fact]
    public void LoopBodyEnclosuresRoster_IsTotalOverTheFamiliesThatHostABinder()
    {
        var universe = NameResolutionRosters.BlockFamilies.Where(e => e.Value.Image.Any(i => i.LetInBody != null)).Select(e => e.Key).Append("direct");
        AssertNoProblems(
            Roster.TotalityProblems("LoopBodyEnclosures", universe, NameResolutionRosters.LoopBodyEnclosures.Keys),
            "a family nested in a loop body is an enclosure or names why it is pruned");

        // A literal, not the roster again: R-LG names exactly these.
        NameResolutionRosters.LoopBodyEnclosures.Where(e => e.Value.Generated).Select(e => e.Key).Should().BeEquivalentTo(new[] { "direct", "with", "except" });
    }

    [Fact]
    public void DeclaringRelationRoster_IsTheNamedClosedSet()
    {
        // A literal, not the enum again: a relation the literal does not name is a decision, not a value.
        Enum.GetNames<DeclaringRelation>().Should().Equal("Self", "Base", "Other", "Enclosing", "Sibling");
    }

    [Fact]
    public void TypePositionSpellingsRoster_IsTotalOverTypePosition()
    {
        var problems = Roster.TotalityProblems("TypePositionSpellings", Enum.GetValues<TypePosition>(), NameResolutionRosters.TypePositionSpellings.Keys).ToList();
        foreach (var (position, member) in NameResolutionRosters.TypePositionSpellings)
        {
            if (member.Generated == (member.Excluded != null))
                problems.Add($"TypePositionSpellings: {position} is generated AND excluded, or neither");
        }

        AssertNoProblems(problems, "an alias reaches every type position, or the position names why not");

        // Literals, not the enum again: what is left out, the count the census of type annotations stands on, and the closed result forms.
        NameResolutionRosters.TypePositionSpellings.Where(e => !e.Value.Generated).Select(e => e.Key).Should().Equal(TypePosition.PatternType);
        NameResolutionRosters.TypePositionSpellings.Should().HaveCount(19);
        Enum.GetNames<ResultValueForm>().Should().Equal("Ok", "BareValue", "Err");
    }

    [Fact]
    public void DeclarationShapesRoster_IsTheNamedClosedSet()
    {
        // A literal, not the enum again: N6's bullets, and a shape the literal does not name is a decision.
        Enum.GetNames<DeclarationShapes>().Should().Equal(
            "GlobalOverLet", "GlobalOverConst", "NonlocalOverLet", "NonlocalOverConst", "GlobalCreatesBinding", "NonlocalNoBinding",
            "ReadBeforeGlobal", "ReadBeforeNonlocal", "LetAfterGlobal", "AnnotatedAfterGlobal", "GlobalFromInit", "GlobalFromAccessorSet", "GlobalFromNestedDef",
            "GlobalOverForTarget", "GlobalOverWithTarget", "GlobalOverExceptTarget", "NonlocalOverForTarget", "NonlocalOverWithTarget", "NonlocalOverExceptTarget",
            "GlobalOverMatchCapture", "GlobalOverAsPatternCapture", "GlobalOverOutLet", "NonlocalOverMatchCapture", "NonlocalOverAsPatternCapture", "NonlocalOverOutLet",
            "GlobalOverImportedConst", "GlobalOverComprehensionTarget", "NonlocalOverComprehensionTarget",
            "LetAfterNonlocal", "AnnotatedAfterNonlocal", "GlobalOverLocalConst", "NonlocalOverLocalConst", "GlobalOverNestedDef", "NonlocalOverNestedDef",
            "GlobalOverLocalTypeAlias", "NonlocalOverLocalTypeAlias", "GlobalOverParameter", "NonlocalOverParameter", "DeclaredBothWays",
            "GlobalAtModuleLevel", "NonlocalAtModuleLevel", "GlobalInTypeBody", "NonlocalInTypeBody", "GlobalInBlock", "NonlocalInBlock",
            "NonlocalOverRefParameter", "NonlocalOverOutParameter", "NonlocalOverInParameter");
        // The one shape out of the pool, with its reason: a module `let` is refused at its own declaration (plan-074752 T7).
        NameResolutionRosters.N6PrunedDeclarationShapes.Keys.Should().Equal(DeclarationShapes.GlobalOverLet);
        NameResolutionRosters.N6PrunedDeclarationShapes.Values.Should().OnlyContain(m => !m.Generated && m.Excluded == ExcludedAxis.PrunedRepresentative);
    }

    [Fact]
    public void HostKindsRoster_IsTotalOverTypeKind()
    {
        var problems = Roster.TotalityProblems("HostKinds", Enum.GetValues<TypeKind>(), NameResolutionRosters.HostKinds.Keys).ToList();
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.HostKinds));
        problems.AddRange(Roster.TotalityProblems("HostBodies", Roster.ImageOf(NameResolutionRosters.HostKinds), NameResolutionRosters.HostBodies.Keys));
        AssertNoProblems(problems, "a type kind hosts bodies or names why it does not, and each host is a body axis or pruned");

        // Literals, not the enum again.
        Roster.ImageOf(NameResolutionRosters.HostKinds).Should().BeEquivalentTo(new[] { "class", "dataclass", "struct" });
        NameResolutionRosters.HostBodies.Where(e => e.Value.Generated).Select(e => e.Key).Should().BeEquivalentTo(new[] { "class", "struct" });
    }

    /// <summary>R-KT's set is read off what the generator renders, never listed beside it: a position is a C# closure when its read sits in a lambda or in a def nested in a def.</summary>
    [Fact]
    public void HostKindsRoster_ClosureBodies_AreWhatPlaceInClassRendersThroughAClosure()
    {
        static int Leading(string line) => line.Length - line.TrimStart().Length;

        static bool ThroughAClosure(ReadPosition p)
        {
            var lines = PlaceInClass(p, Nesting.Direct, "E0").Members;
            var at = Enumerable.Range(0, lines.Count).First(i => lines[i].Contains("E0", StringComparison.Ordinal));
            if (lines[at].Contains("lambda", StringComparison.Ordinal))
                return true;

            int defs = 0;
            int indent = Leading(lines[at]);
            for (int i = at - 1; i >= 0; i--)
            {
                if (Leading(lines[i]) >= indent)
                    continue;
                indent = Leading(lines[i]);
                if (lines[i].TrimStart().StartsWith("def ", StringComparison.Ordinal))
                    defs++;
            }

            return defs >= 2;
        }

        ClassBodies.Where(ThroughAClosure).Should().BeEquivalentTo(NameResolutionRosters.StructClosureBodies,
            "R-KT refuses what C# refuses, so its positions are the ones rendered through a C# lambda or local function");

        // The scan's positive control and the two positions the arm hinges on, as literals.
        ClassBodies.Where(ThroughAClosure).Should().Contain(ReadPosition.LambdaStored).And.Contain(ReadPosition.NestedDefInMethod)
            .And.NotContain(ReadPosition.GeneratorBody).And.NotContain(ReadPosition.ComprehensionElement).And.NotContain(ReadPosition.NestedClassMethodBody);
    }

    private const string AssignmentTargetMethod = "FirstInvalidAssignmentTarget";

    private static string TypeCheckerSource(string file)
        => File.ReadAllText(Path.Combine(CompilerSourceDir(), "Semantic", file));

    /// <summary>The <c>case &lt;Type&gt;</c> labels of the first switch in one method, read by Roslyn, and whether it has a default arm. A default arm is what makes the labels the universe: every other shape is SPY0225.</summary>
    private static (IReadOnlyList<string> Arms, bool HasDefault) SwitchArmsOf(string source, string method)
    {
        var declaration = ParseCSharp(source, "scan.cs").GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.Text == method);
        var labels = declaration.DescendantNodes().OfType<SwitchStatementSyntax>().First().Sections.SelectMany(s => s.Labels).ToList();
        var arms = labels.Select(label => label switch
        {
            CaseSwitchLabelSyntax value => value.Value.ToString(),
            CasePatternSwitchLabelSyntax { Pattern: DeclarationPatternSyntax typed } => typed.Type.ToString(),
            CasePatternSwitchLabelSyntax { Pattern: ConstantPatternSyntax constant } => constant.Expression.ToString(),
            _ => null,
        }).Where(a => a != null).Select(a => a!).ToList();
        return (arms, labels.OfType<DefaultSwitchLabelSyntax>().Any());
    }

    [Fact]
    public void AssignmentTargetShapesRoster_IsTotalOverTheSwitchArms()
    {
        var (arms, hasDefault) = SwitchArmsOf(TypeCheckerSource("TypeChecker.Utilities.cs"), AssignmentTargetMethod);
        hasDefault.Should().BeTrue("the default arm is what makes every other shape SPY0225, so the scanned arms are the universe");
        arms.Should().HaveCount(5, "a measured literal: " + string.Join(", ", arms));

        var problems = Roster.TotalityProblems("AssignmentTargetShapes", arms, NameResolutionRosters.AssignmentTargetShapes.Keys).ToList();
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.AssignmentTargetShapes));
        AssertNoProblems(problems, "every arm of the compiler's one assignment-target switch is a form or out with its reason, and every row is an arm");
    }

    /// <summary>The scan's two controls: it sees an arm it was not told about, and the partial list it replaces really is partial.</summary>
    [Fact]
    public void AssignmentTargetShapesRoster_Scan_SeesASyntheticArmAndTheIsSitesAreAStrictSubset()
    {
        var source = TypeCheckerSource("TypeChecker.Utilities.cs");
        var (arms, _) = SwitchArmsOf(source, AssignmentTargetMethod);
        var withFoo = source.Replace("            case Identifier:\n            case MemberAccess:", "            case Foo:\n            case Identifier:\n            case MemberAccess:", StringComparison.Ordinal);
        withFoo.Should().NotBe(source, "the control edits the real switch");
        SwitchArmsOf(withFoo, AssignmentTargetMethod).Arms.Should().Contain("Foo").And.HaveCount(arms.Count + 1);

        var isSites = System.Text.RegularExpressions.Regex.Matches(TypeCheckerSource("TypeChecker.Statements.cs"), @"assignment\.Target is (\w+)")
            .Select(m => m.Groups[1].Value).Where(t => t != "not").Distinct().ToList();
        isSites.Should().NotBeEmpty("the control reads a real list");
        isSites.Should().BeSubsetOf(arms);
        isSites.Should().HaveCountLessThan(arms.Count, "the assignment.Target is sites name only some of the shapes, which is why they are not the source");
    }

    [Fact]
    public void AttributeStoreRosters_AreTotalOverTheirSources()
    {
        var problems = Roster.TotalityProblems("AttributeStoreMembers", NameResolutionRosters.TypeLevelKinds.Concat(NameResolutionRosters.InstanceKinds), NameResolutionRosters.AttributeStoreMembers.Keys).ToList();
        problems.AddRange(Roster.TotalityProblems("AttributeStoreForms", Enum.GetValues<StoreForm>(), NameResolutionRosters.AttributeStoreForms.Keys));
        var bodies = new[] { ReadPosition.MethodBody, ReadPosition.InitBody, ReadPosition.StaticMethodBody, ReadPosition.FunctionBody };
        problems.AddRange(Roster.TotalityProblems("AttributeStoreBodies",
            Enum.GetValues<AttributeReceiver>().SelectMany(r => bodies.Select(b => NameResolutionRosters.AttributeBodyKey(r, b))),
            NameResolutionRosters.AttributeStoreBodies.Keys));
        foreach (var body in bodies)
            if (NameResolutionRosters.AttributeStoreBodies[NameResolutionRosters.AttributeBodyKey(AttributeReceiver.SelfDot, body)].Generated != IsSelfBearing(body))
                problems.Add($"AttributeStoreBodies: self at {body} disagrees with IsSelfBearing, the predicate READ keys `self.` on");
        AssertNoProblems(problems, "the attribute store's members, forms and bodies are the images of their sources");

        // Literals, not the groups again.
        NameResolutionRosters.AttributeStoreMembers.Count(e => e.Value.Generated).Should().Be(8);
        NameResolutionRosters.AttributeStoreForms.Where(e => e.Value.Generated).Select(e => e.Key).Should().BeEquivalentTo(new[] { StoreForm.Assign, StoreForm.Augmented });
        Enum.GetNames<AttributeReceiver>().Should().Equal("SelfDot", "TypeName", "Alias", "DerivedType", "InstanceLocal");
        // A receiver re-pruned by an `Out` entry is still total, so totality cannot see it, and the census and the allowlist can be re-pinned with it.
        NameResolutionRosters.AttributeStoreBodies.Where(e => e.Value.Generated).Select(e => e.Key).Should().BeEquivalentTo(new[]
        {
            "SelfDot × MethodBody", "SelfDot × InitBody",
            "TypeName × MethodBody", "TypeName × InitBody", "TypeName × StaticMethodBody", "TypeName × FunctionBody",
            "Alias × MethodBody", "DerivedType × MethodBody", "InstanceLocal × MethodBody",
        });
    }

    private static readonly string[] ClassifiedCollections = { "list", "set", "dict" };

    /// <summary>The (operator, collection) pairs <c>Classify</c> mutates in place, by calling it on a <c>self.x op= v</c> node.</summary>
    internal static IEnumerable<string> ClassifiedCollectionPairs()
        => Enum.GetValues<AssignmentOperator>().SelectMany(op => ClassifiedCollections
            .Where(c => AugmentedCollectionAssignment.Classify(
                new Assignment { Operator = op, Target = new MemberAccess { Object = new Identifier { Name = "self" }, Member = "x" } },
                new GenericType { Name = c }) != null)
            .Select(c => $"{op} × {c}"));

    /// <summary>The operator a spelling parses to: the row's python spelling is the key's, read back by the compiler's own parser.</summary>
    private static AssignmentOperator? ParsedOperator(string spelling)
    {
        var tokens = new LexerNs.Lexer($"x {spelling} 1\n").TokenizeAll();
        return new ParserNs.Parser(tokens).ParseModule().Body.OfType<Assignment>().SingleOrDefault()?.Operator;
    }

    [Fact]
    public void AugmentedOperatorsRoster_IsTotalOverAssignmentOperator_AndItsCollectionRowsAreClassifys()
    {
        var roster = NameResolutionRosters.AugmentedOperators;
        var problems = Roster.TotalityProblems("AugmentedOperators", Enum.GetValues<AssignmentOperator>(), roster.Keys).ToList();
        problems.AddRange(Roster.ShapeProblems(roster));
        foreach (var (op, entry) in roster.Where(e => e.Value.Image.Count > 0))
        {
            if (entry.Image.Count(r => r.Collection == null) != 1)
                problems.Add($"AugmentedOperators: {op} has {entry.Image.Count(r => r.Collection == null)} scalar rows, and a generated operator has exactly one");
            foreach (var row in entry.Image.Where(r => ParsedOperator(r.Spelling) != op))
                problems.Add($"AugmentedOperators: {op}'s row spells '{row.Spelling}', which parses as {ParsedOperator(row.Spelling)?.ToString() ?? "nothing"}");
        }

        var rows = roster.SelectMany(e => e.Value.Image.Where(r => r.Collection != null).Select(r => $"{e.Key} × {r.Collection}"));
        problems.AddRange(Roster.TotalityProblems("AugmentedOperators' collection rows", ClassifiedCollectionPairs(), rows));
        AssertNoProblems(problems, "every operator has a scalar row or names why not, and the collection rows are the pairs Classify mutates in place");

        // Literals, not the roster again: the 12 scalar operators and Classify's 7 arms.
        roster.SelectMany(e => e.Value.Image).Count(r => r.Collection == null).Should().Be(12);
        ClassifiedCollectionPairs().Should().HaveCount(7);
        roster.Where(e => e.Value.Image.Count == 0).Select(e => e.Key).Should().BeEquivalentTo(new[]
        {
            AssignmentOperator.Assign, AssignmentOperator.NullCoalesceAssign, AssignmentOperator.MatMulAssign,
        });
    }

    /// <summary>The universe: each assignment-target shape, a member access refined by every attribute-store member × each receiver InitBody hosts.</summary>
    internal static IEnumerable<AugmentedTargetKey> AugmentedTargetUniverse()
        => NameResolutionRosters.AssignmentTargetShapes.Keys.SelectMany(shape => shape != "MemberAccess"
            ? new[] { new AugmentedTargetKey(shape) }
            : Enum.GetValues<AttributeReceiver>()
                .Where(r => NameResolutionRosters.AttributeStoreBodies[NameResolutionRosters.AttributeBodyKey(r, ReadPosition.InitBody)].Generated)
                .SelectMany(r => NameResolutionRosters.AttributeStoreMembers.Keys.Select(m => new AugmentedTargetKey(shape, r, m))));

    [Fact]
    public void AugmentedInitTargetsRoster_IsTotalOverTheTargetShapesMembersAndInitReceivers()
    {
        var roster = NameResolutionRosters.AugmentedInitTargets;
        var problems = Roster.TotalityProblems("AugmentedInitTargets", AugmentedTargetUniverse(), roster.Keys).ToList();
        problems.AddRange(roster.Where(e => !e.Value.Generated && string.IsNullOrWhiteSpace(e.Value.Reason)).Select(e => $"AugmentedInitTargets: {e.Key} is out with no reason"));
        AssertNoProblems(problems, "every target shape × member × InitBody receiver is generated or out with its reason");

        // A literal, not the roster again: an `Out` entry is still total, so totality cannot see a re-prune.
        AugmentedTargetUniverse().Should().HaveCount(24);
        roster.Where(e => e.Value.Generated).Select(e => e.Key.ToString()).Should().BeEquivalentTo(new[]
        {
            "IndexAccess", "TupleLiteral",
            "MemberAccess × SelfDot × InstanceField", "MemberAccess × SelfDot × InstanceProperty",
            "MemberAccess × TypeName × StaticField", "MemberAccess × TypeName × StaticProperty",
        });
    }

    [Fact]
    public void TypeMemberShapesRoster_IsTotalOverTheDeclaringKindsAndMembers()
    {
        var problems = Roster.TotalityProblems("TypeMemberDeclaringKinds", Enum.GetValues<TypeKind>(), NameResolutionRosters.TypeMemberDeclaringKinds.Keys).ToList();
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.TypeMemberDeclaringKinds));
        problems.AddRange(Roster.TotalityProblems("TypeMemberDeclaringKinds' excluded sources",
            NameResolutionRosters.TypeKinds.Where(e => e.Value.Excluded != null).Select(e => e.Key),
            NameResolutionRosters.TypeMemberDeclaringKinds.Where(e => e.Value.Excluded != null).Select(e => e.Key)));
        var members = Enum.GetValues<TypeBodyMemberKind>().Select(k => k.ToString().ToLowerInvariant()).Concat(NameResolutionRosters.TypeMemberExtraMembers).ToList();
        problems.AddRange(Roster.TotalityProblems("TypeMemberShapes",
            Roster.ImageOf(NameResolutionRosters.TypeMemberDeclaringKinds).SelectMany(k => members.Select(m => NameResolutionRosters.TypeMemberKey(k, m))),
            NameResolutionRosters.TypeMemberShapes.Keys));
        problems.AddRange(NameResolutionRosters.TypeMemberShapes
            .Where(e => !e.Value.Generated && string.IsNullOrWhiteSpace(e.Value.Reason))
            .Select(e => $"TypeMemberShapes: {e.Key} is out with no reason"));
        AssertNoProblems(problems, "every declaring kind × member is generated or out with its reason");

        // A literal, not the roster again: an `Out` entry is still total, so totality cannot see a re-prune, and the census can be re-pinned with it.
        NameResolutionRosters.TypeMemberShapes.Where(e => e.Value.Generated).Select(e => e.Key).Should().BeEquivalentTo(new[]
        {
            "class × field", "class × property", "class × method", "class × constructor", "class × static-method",
            "dataclass × field", "dataclass × property", "dataclass × method", "dataclass × constructor", "dataclass × static-method",
            "struct × field", "struct × property", "struct × method", "struct × constructor", "struct × static-method",
            "interface × field", "interface × property", "interface × method", "interface × static-method",
            "enum × case",
            "union × method", "union × constructor",
        });
    }

    [Fact]
    public void LocalConstructRoster_LocalBodies_AreTheImageOfRosterFour()
    {
        var problems = BodyAxisProblems("LocalBodies", NameResolutionRosters.LocalBodies.Keys).ToList();
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.LocalBodies));
        AssertNoProblems(problems, "LOCAL's body axis is roster 4's image, each position excluded by name if it cannot host the target (finding 2)");
    }
}
