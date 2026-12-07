using FluentAssertions;
using Sharpy.Compiler.Analysis.ControlFlow;
using Xunit;
using ParameterModifier = Sharpy.Compiler.Parser.Ast.ParameterModifier;

namespace Sharpy.Compiler.Tests.Conformance;

/// <summary>A use of a name a function declares <c>global</c> or <c>nonlocal</c>, by the compiler phase that answers it (P79b stage 0; #2424 comment
/// 7398519089). The image of the by-spelling lookup census (<see cref="NameResolutionDifferentialTests.N6LookupSites"/>, verify pass 1's F1): every site
/// that resolves a name by its spelling is one of these, or out with its reason; each value is generated or out with the reason the run cannot judge it.</summary>
internal enum N6Consumer
{
    /// <summary><c>print(x)</c>: the read arm, which P79's D2 already routes through the declaration (the control column).</summary>
    Read,

    /// <summary><c>print(x(1))</c>: the bare-callee resolver.</summary>
    Call,

    /// <summary><c>x = 15</c>: store validation (the slot's type and mutability).</summary>
    Store,

    /// <summary><c>x += 2</c>: store validation of a read-then-write.</summary>
    Augmented,

    /// <summary><c>x = 3</c> then <c>f0(out x)</c>: the rebinding symbol a declared store records, read by the next store of the name.</summary>
    ArgumentAfterStore,

    /// <summary>A declared store in one nested def, an undeclared read of the name in its sibling: definite assignment.</summary>
    SiblingRead,

    /// <summary>A narrowed <c>T | None</c> read after a call that stores <c>None</c> through the declaration (R-TA).</summary>
    Narrowing,

    /// <summary><c>print((x := 15))</c>: the walrus's own store seam (<c>CheckWalrusExpression</c>).</summary>
    Walrus,

    /// <summary><c>r0(ref x)</c>: a <c>ref</c> argument naming the declared binding.</summary>
    RefArgument,

    /// <summary><c>lam = lambda p: x(p)</c> (not <c>f</c>, the holder's own name): an untyped lambda parameter with no contextual type, inferred from the parameter of the def the body's callee
    /// spelling resolves to (<c>InferParamTypesFromCall</c>). A callable variable infers nothing in either half (SPY0343), so the outer is a def.</summary>
    LambdaBodyCall,

    /// <summary><c>lam = lambda p: p + x</c>: the same inference from the type of the variable the body's operand spelling resolves to
    /// (<c>TryResolveExpressionType</c>).</summary>
    LambdaBodyOperand,

    /// <summary><c>functools.partial(x, 1)()</c>: the partial's target resolved by its spelling.</summary>
    PartialCall,

    /// <summary><c>x ??= 2</c>: out, the twin renderer has no row for <c>??=</c> (axis 13 excludes it for the same reason).</summary>
    Coalesce,

    /// <summary><c>1 |&gt; x</c>: out, python has no pipe, so the twin renderer has no row.</summary>
    PipeCall,

    /// <summary>The SPY0621 steer's choice of <c>global</c> / <c>nonlocal</c>: out, the sweep judges codes and never message text.</summary>
    Steer,

    /// <summary>A backtick-escaped or builtin-spelled module name under a declaration: out, the owner's hand matrix (#2424 comment 7424075320).</summary>
    EscapedIdentity,

    /// <summary>LSP rename and references: out, a language-server request is not a program the sweep runs.</summary>
    LspReferences,
}

/// <summary>What the function between the declaring function and the declared binding holds of the same spelling (P79b stage 0): the image of
/// <see cref="NameResolutionRosters.LocalKinds"/> × <see cref="NameResolutionRosters.ParameterModifiers"/> × <see cref="LocalTarget"/> under
/// <see cref="NameResolutionDifferentialTests.N6NearerSources"/>.</summary>
internal enum N6Nearer
{
    None,
    Local,
    OtherTypedLocal,
    UnassignedLocal,
    LocalDef,
    LocalConst,
    LocalLet,
    InParameter,

    /// <summary>R-SZ: the function between binds the name AFTER the declaring def (<c>nonlocal</c> only).</summary>
    LaterLocal,

    LocalComputedConst,
    Parameter,

    /// <summary>A construct target: the declaring def sits in the construct's block, where the target is the holder's binding (R-KZ: a target is
    /// block-scoped, so after its block it binds nothing a nested def reads).</summary>
    ForTarget,
    ExceptTarget,
    WithTarget,
    MatchCapture,
    AsPatternCapture,
    OutLetTarget,

    /// <summary>The holder's <c>ref</c> parameter (plan-4f7aad W5): bound at entry to the argument's value, as <see cref="InParameter"/>.</summary>
    RefParameter,

    /// <summary>The holder's <c>out</c> parameter (plan-4f7aad W5): unassigned at entry, so the holder assigns it first (<c>x = 21</c>), as axis 13's
    /// <c>out</c> parameter does; its unassigned read is <see cref="UnassignedLocal"/>'s.</summary>
    OutParameter,
}

/// <summary>Where the enclosing function binds a <c>nonlocal</c> name against the declaring def (R-SZ).</summary>
internal enum N6BindingOrder
{
    BoundBefore,
    BoundAfter,
}

/// <summary>How the reader of the narrowing consumer narrows a <c>T | None</c> binding (R-TA): the statement route, the image of
/// <see cref="NarrowingActionKind"/> × polarity and the store arm (<see cref="NameResolutionDifferentialTests.N6NarrowingSources"/>), and the expression route,
/// the image of the checker's <c>ApplyNarrowings</c> call sites (<see cref="NameResolutionDifferentialTests.N6NarrowingRouteSources"/>; verify pass 2's F-C,
/// the owner's "Add to the generator (Recommended)", #2424 comment 7428301084).</summary>
internal enum N6Narrowing
{
    IsNotNone,
    Store,
    IsNoneElse,
    IsNoneReturn,
    IsInstance,
    NotIsInstanceElse,
    NotIsInstanceReturn,

    /// <summary><c>x is not None and reset() and show(x)</c>: the read in an <c>and</c>'s right operand.</summary>
    AndRight,

    /// <summary><c>x is None or not reset() or show(x)</c>: the read in an <c>or</c>'s right operand.</summary>
    OrRight,

    /// <summary><c>show(x) if x is not None and reset() else False</c>: the read in a conditional expression's then branch.</summary>
    TernaryThen,

    /// <summary><c>False if x is None or not reset() else show(x)</c>: the read in a conditional expression's else branch.</summary>
    TernaryElse,
}

/// <summary>Where the function that stores <c>None</c> through its declaration is spelled against the narrowing reader (verify pass 1's F3: the narrower runs
/// at a function's entry, before that function's declarations resolve). A closed literal set.</summary>
internal enum N6DeclaringPosition
{
    DeclaredBefore,
    DeclaredAfter,
}

/// <summary>A use of the declared spelling in the declaring function (D8): the image of the use sites of the checker's declared-name pass, each section of
/// <c>CheckN6DeclaredNameUses</c>' walker that calls <c>Use</c> (<see cref="NameResolutionDifferentialTests.N6UseFormSources"/>; verify pass 2's F-D, the
/// owner's "Close the axis (Recommended)", #2424 comment 7428301084). A binder's section is out (axis 12 holds it). A nested def's default naming the
/// spelling is out: Sharpy refuses a non-constant default (SPY0401) wherever it sits, so no position of it is judged by the declaration.</summary>
internal enum N6UseForm
{
    Read,
    Store,
    Augmented,
    SubscriptStore,
    ForSubscriptTarget,

    /// <summary><c>print((x := [15]))</c>: python's "assigned to before" the declaration.</summary>
    Walrus,
}

/// <summary>Where the use sits against the declaration (D8): above it, between two declarations, or after an adjacent repeat. A closed literal set.</summary>
internal enum N6UsePosition
{
    AboveDeclaration,
    BetweenDeclarations,
    AdjacentRepeat,
}

/// <summary>A store a type-body initializer makes to a module binding (R-SY): the image of <see cref="StoreForm"/> and the argument modifiers under
/// <see cref="NameResolutionDifferentialTests.TypeBodyStoreForms"/>.</summary>
internal enum N6TypeBodyStoreForm
{
    Walrus,
    OutArgument,
    RefArgument,
}

/// <summary>
/// P79b stage 0 (#2424, #2151; charter §3.20m′): every consumer of a declared name reads the declared binding. Under <c>global x</c> / <c>nonlocal x</c>
/// every use of <c>x</c> asks one recorded fact, the declared outer binding, and a nearer binding of the spelling never answers (plan-074752 D2's predicate).
/// This file generates consumer × outer binding × nearer binding × holder × declaration, the R-SZ order cells, R-TA's narrowing cells, D8's declaration
/// positions and the type-body initializer stores R-SY refuses (#2151 comment 7398519361). Each axis is the image of a compiler enumeration or a closed
/// literal set (the owner's F1 answer, #2424 comment 7424075320: "Close all six"), with its totality assertion below. The core values (the stage's first
/// seven consumers, three outers, nine nearers, two narrowings) are generated at every holder; a value the closure added is generated over every other
/// axis's full value set at <see cref="N6ClosureHolders"/> (the sweep's budget, the owner's Q6 answer).
/// </summary>
public partial class NameResolutionDifferentialTests
{
    /// <summary>The consumer axis: each value generated, or out with its reason (the axis the generator cannot enumerate, which the plan's hand cells take).</summary>
    internal static readonly IReadOnlyDictionary<N6Consumer, AxisMembership> N6Consumers = Roster.Map(
        (N6Consumer.Read, AxisMembership.Everywhere),
        (N6Consumer.Call, AxisMembership.Everywhere),
        (N6Consumer.Store, AxisMembership.Everywhere),
        (N6Consumer.Augmented, AxisMembership.Everywhere),
        (N6Consumer.ArgumentAfterStore, AxisMembership.Everywhere),
        (N6Consumer.SiblingRead, AxisMembership.Everywhere),
        (N6Consumer.Narrowing, AxisMembership.Everywhere),
        (N6Consumer.Walrus, AxisMembership.Everywhere),
        (N6Consumer.RefArgument, AxisMembership.Everywhere),
        (N6Consumer.LambdaBodyCall, AxisMembership.Everywhere),
        (N6Consumer.LambdaBodyOperand, AxisMembership.Everywhere),
        (N6Consumer.PartialCall, AxisMembership.Everywhere),
        (N6Consumer.Coalesce, AxisMembership.Out(ExcludedAxis.NotAKind,
            "`??=` has no TwinRenderer row (axis 13 excludes CoalesceAssign for the same reason): StoreTargetMatrixTests' `??=` matrix takes the nearer axis")),
        (N6Consumer.PipeCall, AxisMembership.Out(ExcludedAxis.NotAKind,
            "python has no `|>`, so TwinRenderer has no row: a hand cell over N6Nearer beside the `??=` matrix")),
        (N6Consumer.Steer, AxisMembership.Out(ExcludedAxis.NotAKind,
            "the steer is message text, and the sweep judges codes: a refusal fixture with @line:col and the message substring")),
        (N6Consumer.EscapedIdentity, AxisMembership.Out(ExcludedAxis.NotAKind,
            "the owner's hand axis (#2424 comment 7424075320): declaration × use × module spelling, each {bare, escaped}; python has no escape")),
        (N6Consumer.LspReferences, AxisMembership.Out(ExcludedAxis.NotAKind,
            "a language-server request is not a program the sweep runs: Sharpy.Lsp.Tests' rename / references matrix")));

    /// <summary>The consumers over a module outer and over an enclosing binding. Sibling reads are module-only: under <c>nonlocal</c> the declared store
    /// writes the very binding the sibling reads, so the nearer axis has nothing to stand between them.</summary>
    private static readonly N6Consumer[] N6ModuleConsumers =
    {
        N6Consumer.Read, N6Consumer.Call, N6Consumer.Store, N6Consumer.Augmented, N6Consumer.ArgumentAfterStore, N6Consumer.SiblingRead,
        N6Consumer.Walrus, N6Consumer.RefArgument, N6Consumer.LambdaBodyOperand, N6Consumer.PartialCall,
    };

    private static readonly N6Consumer[] N6EnclosingConsumers =
    {
        N6Consumer.Read, N6Consumer.Call, N6Consumer.Store, N6Consumer.Augmented, N6Consumer.ArgumentAfterStore,
        N6Consumer.Walrus, N6Consumer.RefArgument, N6Consumer.LambdaBodyOperand, N6Consumer.PartialCall,
    };

    /// <summary>The consumers over a def (the module's, or the enclosing function's under <c>nonlocal</c>): the call forms.</summary>
    private static readonly N6Consumer[] N6DefConsumers = { N6Consumer.Call, N6Consumer.LambdaBodyCall, N6Consumer.PartialCall };

    private const string DeclarationRefused = "the declaration itself is refused (measured @ 25462ae26), so no consumer under it compiles: axis 12 / 13 hold the refusal";

    private const string NotADeclarationTarget = "a type body's member: `global` names a module binding and `nonlocal` a function's, never a type body's (axis 13 refuses)";

    /// <summary>The outer axis, total over <see cref="BindingKind"/> (verify pass 1's F1): each kind's image is the consumers generated over it, or it is out with
    /// its reason. <see cref="BindingKind.Parameter"/> and <see cref="BindingKind.LocalDef"/> are the ENCLOSING function's (under <c>nonlocal</c>).</summary>
    internal static readonly IReadOnlyDictionary<BindingKind, RosterEntry<N6Consumer>> N6ConsumerOuters = Roster.Map(
        (BindingKind.ModuleVar, Roster.To(N6ModuleConsumers)),
        (BindingKind.ModuleProperty, Roster.To(N6ModuleConsumers)),
        (BindingKind.EnclosingLocal, Roster.To(N6EnclosingConsumers)),
        (BindingKind.ModuleDef, Roster.To(N6DefConsumers)),
        (BindingKind.ModuleClass, Roster.To(N6Consumer.Call)),
        (BindingKind.ModuleStruct, Roster.To(N6Consumer.Call)),
        (BindingKind.ImportedName, Roster.To(N6Consumer.Read)),
        (BindingKind.Parameter, Roster.To(N6EnclosingConsumers)),
        (BindingKind.LocalDef, Roster.To(N6DefConsumers)),
        (BindingKind.ModuleLet, Roster.Out<N6Consumer>(ExcludedAxis.NotAKind, "refused at its own declaration (SPY0340), as StoreOuter's ModuleLet")),
        (BindingKind.ModuleLiteralConst, Roster.Out<N6Consumer>(ExcludedAxis.NotAKind, DeclarationRefused + " (SPY0225, GlobalOverConst)")),
        (BindingKind.ModuleComputedConst, Roster.Out<N6Consumer>(ExcludedAxis.NotAKind, DeclarationRefused + " (SPY0225)")),
        (BindingKind.LocalLet, Roster.Out<N6Consumer>(ExcludedAxis.NotAKind, DeclarationRefused + " (SPY0225, NonlocalOverLet)")),
        (BindingKind.LocalLiteralConst, Roster.Out<N6Consumer>(ExcludedAxis.NotAKind, DeclarationRefused + " (SPY0225, NonlocalOverConst)")),
        (BindingKind.LocalComputedConst, Roster.Out<N6Consumer>(ExcludedAxis.NotAKind, DeclarationRefused + " (SPY0225)")),
        (BindingKind.Builtin, Roster.Out<N6Consumer>(ExcludedAxis.NotAKind, DeclarationRefused + " (SPY0623, R-RK: `global` never creates a binding)")),
        (BindingKind.None, Roster.Out<N6Consumer>(ExcludedAxis.NotAKind, DeclarationRefused + " (SPY0623, R-RK; NonlocalNoBinding)")),
        (BindingKind.ModuleEnum, Roster.Out<N6Consumer>(ExcludedAxis.NotAKind,
            "an enum's members are qualified, so a bare use of the name is a type position; a store is axis 13's N6-type-kind")),
        (BindingKind.ModuleUnion, Roster.Out<N6Consumer>(ExcludedAxis.NotAKind,
            "a union's cases are qualified, so a bare use of the name is a type position; a store is axis 13's N6-type-kind")),
        (BindingKind.ModuleInterface, Roster.Out<N6Consumer>(ExcludedAxis.NotAKind,
            "an interface is never constructed or read as a value; a store is axis 13's N6-type-kind")),
        (BindingKind.ModuleTypeAlias, Roster.Out<N6Consumer>(ExcludedAxis.NotAKind,
            "an alias names a type: its call constructs the aliased class (ModuleClass's row); a store is axis 13's N6-type-kind")),
        (BindingKind.LambdaTypedLocal, Roster.Out<N6Consumer>(ExcludedAxis.PrunedRepresentative,
            "the callable spelling of EnclosingLocal: its call consumers bind `x: (int) -> int = lambda …`, which is this kind")),
        (BindingKind.Inner, Roster.Out<N6Consumer>(ExcludedAxis.NotAKind,
            "a lambda parameter or comprehension variable: no def nests inside the expression that binds it, so no declaration names it")),
        (BindingKind.LocalVar, Roster.Out<N6Consumer>(ExcludedAxis.NotAKind,
            "the holder's own variable is the nearer axis (N6Nearer.Local); seen from a nested def it is EnclosingLocal")),
        (BindingKind.StaticField, Roster.Out<N6Consumer>(ExcludedAxis.NotAKind, NotADeclarationTarget)),
        (BindingKind.StaticProperty, Roster.Out<N6Consumer>(ExcludedAxis.NotAKind, NotADeclarationTarget)),
        (BindingKind.StaticMethod, Roster.Out<N6Consumer>(ExcludedAxis.NotAKind, NotADeclarationTarget)),
        (BindingKind.ClassLiteralConst, Roster.Out<N6Consumer>(ExcludedAxis.NotAKind, NotADeclarationTarget)),
        (BindingKind.ClassComputedConst, Roster.Out<N6Consumer>(ExcludedAxis.NotAKind, NotADeclarationTarget)),
        (BindingKind.NestedType, Roster.Out<N6Consumer>(ExcludedAxis.NotAKind, NotADeclarationTarget)),
        (BindingKind.InstanceField, Roster.Out<N6Consumer>(ExcludedAxis.NotAKind, NotADeclarationTarget)),
        (BindingKind.InstanceProperty, Roster.Out<N6Consumer>(ExcludedAxis.NotAKind, NotADeclarationTarget)),
        (BindingKind.InstanceMethod, Roster.Out<N6Consumer>(ExcludedAxis.NotAKind, NotADeclarationTarget)),
        (BindingKind.Constructor, Roster.Out<N6Consumer>(ExcludedAxis.NotAKind, NotADeclarationTarget)));

    /// <summary>The nearer axis's sources (verify pass 1's F1): every key of <see cref="NameResolutionRosters.LocalKinds"/>, every
    /// <see cref="ParameterModifier"/> and every <see cref="LocalTarget"/>, plus "no binding" and R-SZ's later binding, each mapped to the nearer values it
    /// spells or out with its reason.</summary>
    internal static readonly IReadOnlyDictionary<string, RosterEntry<N6Nearer>> N6NearerSources = Roster.Map(
        ("none", Roster.To(N6Nearer.None)),
        ("R-SZ: the function between binds the name after the declaring def", Roster.To(N6Nearer.LaterLocal)),
        ("LocalKinds.LocalVar", Roster.To(N6Nearer.Local, N6Nearer.OtherTypedLocal, N6Nearer.UnassignedLocal)),
        ("LocalKinds.LocalLet", Roster.To(N6Nearer.LocalLet)),
        ("LocalKinds.LocalLiteralConst", Roster.To(N6Nearer.LocalConst)),
        ("LocalKinds.LocalComputedConst", Roster.To(N6Nearer.LocalComputedConst)),
        ("LocalKinds.LocalDef", Roster.To(N6Nearer.LocalDef)),
        ("LocalKinds.LambdaTypedLocal", Roster.To(N6Nearer.Local)),
        ("LocalKinds.EnclosingLocal", Roster.Out<N6Nearer>(ExcludedAxis.NotAKind,
            "the holder's enclosing function's binding is a `nonlocal`'s outer (EnclosingLocal), never a nearer binding")),
        ("LocalKinds.Parameter", Roster.Refined<N6Nearer>("ParameterModifier.*")),
        ("LocalKinds.Inner", Roster.Out<N6Nearer>(ExcludedAxis.NotAKind,
            "a lambda parameter or comprehension variable binds inside its own expression, never in the holder scope a nested def reads")),
        ("ParameterModifier.None", Roster.To(N6Nearer.Parameter)),
        ("ParameterModifier.In", Roster.To(N6Nearer.InParameter)),
        // W5: the twin is the plain parameter's program, as InParameter's is (python has no modifier), never TwinRenderer's ref / out row.
        ("ParameterModifier.Ref", Roster.To(N6Nearer.RefParameter)),
        ("ParameterModifier.Out", Roster.To(N6Nearer.OutParameter)),
        ("LocalTarget.For", Roster.To(N6Nearer.ForTarget)),
        ("LocalTarget.ExceptAs", Roster.To(N6Nearer.ExceptTarget)),
        ("LocalTarget.WithAs", Roster.To(N6Nearer.WithTarget)),
        ("LocalTarget.MatchCapture", Roster.To(N6Nearer.MatchCapture)),
        ("LocalTarget.AsPatternCapture", Roster.To(N6Nearer.AsPatternCapture)),
        ("LocalTarget.OutLet", Roster.To(N6Nearer.OutLetTarget)),
        ("LocalTarget.Comprehension", Roster.Out<N6Nearer>(ExcludedAxis.NotAKind,
            "a comprehension's target binds in the comprehension's own scope (R-QS), where no def nests: never the holder's binding")));

    /// <summary>The narrowing axis's sources (verify pass 1's F1): every <see cref="NarrowingActionKind"/> × polarity {then, else, early exit}, and the store
    /// arm (<c>HasRemoveNoneFact</c> on an assignment, the census's flow-key rows), each mapped to its narrowing.</summary>
    internal static readonly IReadOnlyDictionary<string, RosterEntry<N6Narrowing>> N6NarrowingSources = Roster.Map(
        ("RemoveNone × then", Roster.To(N6Narrowing.IsNotNone)),
        ("RemoveNone × else", Roster.To(N6Narrowing.IsNoneElse)),
        ("RemoveNone × early exit", Roster.To(N6Narrowing.IsNoneReturn)),
        ("IsType × then", Roster.To(N6Narrowing.IsInstance)),
        ("IsType × else", Roster.To(N6Narrowing.NotIsInstanceElse)),
        ("IsType × early exit", Roster.To(N6Narrowing.NotIsInstanceReturn)),
        ("store arm", Roster.To(N6Narrowing.Store)));

    private static readonly string[] NarrowingPolarities = { "then", "else", "early exit" };

    /// <summary>The narrowing axis's expression route (verify pass 2's F-C): every call of <c>TypeNarrowingContext.ApplyNarrowings</c> in the compiler, keyed
    /// <c>file:Method</c> with an ordinal past the first (<see cref="ApplyNarrowingsSites"/>), mapped to the narrowing whose read it scopes. A site the
    /// compiler gains is red until it has a row.</summary>
    internal static readonly IReadOnlyDictionary<string, RosterEntry<N6Narrowing>> N6NarrowingRouteSources = Roster.Map(
        ("TypeChecker.Expressions.Operators.cs:CheckBooleanAndOp", Roster.To(N6Narrowing.AndRight)),
        ("TypeChecker.Expressions.Operators.cs:CheckBooleanOrOp", Roster.To(N6Narrowing.OrRight)),
        ("TypeChecker.Expressions.Operators.cs:CheckConditionalExpression", Roster.To(N6Narrowing.TernaryThen)),
        ("TypeChecker.Expressions.Operators.cs:CheckConditionalExpression#2", Roster.To(N6Narrowing.TernaryElse)));

    private const string BinderAtEveryPosition = "a binder of the declared spelling: refused at every position (the prior check refuses any binder above the "
        + "declaration, the binder refusal after it), so position never moves its verdict; axis 12's binder × declaration cells hold it";

    /// <summary>A use of the declared spelling no <c>Use</c> section reaches (the review's Codex 3): <c>ForStatement</c>'s section passes its target's
    /// identifiers to <c>Use</c> as a binder, and <c>TargetIdentifiers</c> never yields the receiver of <c>for x[0] in …</c>, so the walker does not see it
    /// (T9 adds it). A key of <see cref="N6UseFormSources"/> beside the walker's sections.</summary>
    internal const string UncoveredForSubscriptReceiver = "ForStatement's subscript target receiver (no Use call: T9)";

    /// <summary>The use-form axis's sources (verify pass 2's F-D): every section of <c>CheckN6DeclaredNameUses</c>' walker that calls <c>Use</c>, keyed by its
    /// case pattern (<see cref="N6UseSites"/>), and the uses no section reaches (<see cref="UncoveredForSubscriptReceiver"/>), mapped to the use forms that
    /// reach it or out with its reason. A section the walker gains is red until mapped; each mapped form's program holds its source's node
    /// (<see cref="N6UseFormPairProblem"/>), so a swapped mapping is red.</summary>
    internal static readonly IReadOnlyDictionary<string, RosterEntry<N6UseForm>> N6UseFormSources = Roster.Map(
        ("Identifier", Roster.To(N6UseForm.Read, N6UseForm.Store, N6UseForm.Augmented, N6UseForm.SubscriptStore)),
        ("WalrusExpression", Roster.To(N6UseForm.Walrus)),
        (UncoveredForSubscriptReceiver, Roster.To(N6UseForm.ForSubscriptTarget)),
        ("ForStatement", Roster.Out<N6UseForm>(ExcludedAxis.NotAKind, BinderAtEveryPosition + " (R-MI: its target's identifiers)")),
        ("FunctionDef", Roster.Out<N6UseForm>(ExcludedAxis.NotAKind, BinderAtEveryPosition + " (Q4)")),
        ("TypeAlias", Roster.Out<N6UseForm>(ExcludedAxis.NotAKind, BinderAtEveryPosition + " (Q4)")),
        ("VariableDeclaration", Roster.Out<N6UseForm>(ExcludedAxis.NotAKind, BinderAtEveryPosition + " (R-KX; Q4 for a const)")),
        ("Assignment { IsLet: true }", Roster.Out<N6UseForm>(ExcludedAxis.NotAKind, BinderAtEveryPosition + " (R-KX)")),
        ("WithStatement", Roster.Out<N6UseForm>(ExcludedAxis.NotAKind, BinderAtEveryPosition + " (R-MI)")),
        ("TryStatement", Roster.Out<N6UseForm>(ExcludedAxis.NotAKind, BinderAtEveryPosition + " (R-MI)")),
        ("BindingPattern", Roster.Out<N6UseForm>(ExcludedAxis.NotAKind, BinderAtEveryPosition + " (R-MI)")),
        ("AsPattern", Roster.Out<N6UseForm>(ExcludedAxis.NotAKind, BinderAtEveryPosition + " (R-MI)")),
        ("ForClause", Roster.Out<N6UseForm>(ExcludedAxis.NotAKind, BinderAtEveryPosition + " (O1)")),
        ("ListComprehension or SetComprehension or DictComprehension or DictSpreadComprehension or GeneratorExpression",
            Roster.Out<N6UseForm>(ExcludedAxis.NotAKind, BinderAtEveryPosition + " (O1: the outermost comprehension's target)")),
        ("ModifiedArgument { InlineName: not null }", Roster.Out<N6UseForm>(ExcludedAxis.NotAKind, BinderAtEveryPosition + " (O2: an inline out declaration)")));

    /// <summary>The type-body store forms' sources (verify pass 1's F1): every <see cref="StoreForm"/>, every spelling of
    /// <see cref="NameResolutionRosters.OutSpellings"/> and every argument <see cref="ParameterModifier"/>, each mapped or out with its reason.</summary>
    internal static readonly IReadOnlyDictionary<string, RosterEntry<N6TypeBodyStoreForm>> TypeBodyStoreForms = Roster.Map(
        ("StoreForm.Walrus", Roster.To(N6TypeBodyStoreForm.Walrus)),
        ("StoreForm.Assign", Roster.Out<N6TypeBodyStoreForm>(ExcludedAxis.NotAKind, "a statement, and an initializer is an expression")),
        ("StoreForm.Augmented", Roster.Out<N6TypeBodyStoreForm>(ExcludedAxis.NotAKind, "a statement, and an initializer is an expression")),
        ("StoreForm.LetOrVar", Roster.Out<N6TypeBodyStoreForm>(ExcludedAxis.NotAKind, "a statement, and an initializer is an expression")),
        ("StoreForm.OutLet", Roster.Refined<N6TypeBodyStoreForm>("OutSpellings")),
        ("out let v", Roster.Out<N6TypeBodyStoreForm>(ExcludedAxis.NotAKind, "binds a fresh `let` (R-BM), never the module binding")),
        ("out let v: int", Roster.Out<N6TypeBodyStoreForm>(ExcludedAxis.NotAKind, "binds a fresh `let` (R-BM), never the module binding")),
        ("out v: int", Roster.Out<N6TypeBodyStoreForm>(ExcludedAxis.NotAKind,
            "declares a new local over an outer name (the owner's O2 ruling, axis 14's N6-inline-out), never a store to the module binding")),
        ("out v: auto", Roster.Out<N6TypeBodyStoreForm>(ExcludedAxis.NotAKind,
            "declares a new local over an outer name (the owner's O2 ruling, axis 14's N6-inline-out), never a store to the module binding")),
        ("ParameterModifier.Out", Roster.To(N6TypeBodyStoreForm.OutArgument)),
        ("ParameterModifier.Ref", Roster.To(N6TypeBodyStoreForm.RefArgument)),
        ("ParameterModifier.In", Roster.Out<N6TypeBodyStoreForm>(ExcludedAxis.NotAKind, "an `in` argument is read, never stored")),
        ("ParameterModifier.None", Roster.Out<N6TypeBodyStoreForm>(ExcludedAxis.NotAKind, "a plain argument is read, never stored")));

    /// <summary>The holders a value the closure added is generated at: axis 12's two bodies (<c>DeclarationBodies</c>), a free function's and a method's. The
    /// full holder product of those values is the owner's (the sweep's budget, Q6); the core values keep every holder.</summary>
    internal static readonly ReadPosition[] N6ClosureHolders = { ReadPosition.FunctionBody, ReadPosition.MethodBody };

    /// <summary>The core of each axis: generated at every holder of <see cref="N6ConsumerHolders"/>.</summary>
    private static bool IsCoreConsumer(N6Consumer c) => c <= N6Consumer.Narrowing;

    private static bool IsCoreNearer(N6Nearer n) => n <= N6Nearer.LaterLocal;

    private static bool IsCoreOuter(BindingKind k) => k is BindingKind.ModuleVar or BindingKind.ModuleProperty or BindingKind.EnclosingLocal;

    /// <summary>A consumer that reads without a declaration of its own: its undeclared half is the positive control (the nearer binding answers there).</summary>
    private static bool HasUndeclaredHalf(N6Consumer c, BindingKind outer) =>
        c is N6Consumer.Read or N6Consumer.Call && outer is not (BindingKind.ModuleClass or BindingKind.ModuleStruct);

    /// <summary>The holder axis (the owner's Q3 answer, #2424 comment 7421509157: "Widen to every body"): every body of
    /// <see cref="NameResolutionRosters.N6ScopeChainHolders"/>, which is every statement body the store axis generates from.</summary>
    private static IEnumerable<ReadPosition> N6ConsumerHolders() =>
        NameResolutionRosters.N6ScopeChainHolders.Where(e => e.Value.Generated).Select(e => e.Key).OrderBy(p => p);

    private static bool HoldsAModifiedParameter(ReadPosition holder) =>
        NameResolutionRosters.N6EnclosingKindHolders.TryGetValue(holder, out var h) && h.Modified.Generated;

    /// <summary>A nearer binding that is the holder's modified parameter: python has no modifier, so its twin is the plain parameter's program.</summary>
    private static bool IsModifiedParameter(N6Nearer n) => n is N6Nearer.InParameter or N6Nearer.RefParameter or N6Nearer.OutParameter;

    private static bool HoldsAParameter(ReadPosition holder) =>
        NameResolutionRosters.N6EnclosingKindHolders.TryGetValue(holder, out var h) && h.Parameter.Generated;

    /// <summary>Is (consumer, nearer, declared) generated over a module outer? Each exclusion has its structural reason: a def read as a value prints a function
    /// object (python prints an address); an undeclared call over a nearer that is not callable is a type error in python and in Sharpy alike.</summary>
    private static bool N6ConsumerCellIsGenerated(N6Consumer consumer, BindingKind outer, N6Nearer nearer, ReadPosition holder, bool declared)
    {
        if (IsModifiedParameter(nearer) && !HoldsAModifiedParameter(holder))
            return false;
        if (nearer == N6Nearer.Parameter && !HoldsAParameter(holder))
            return false;
        if (!declared && !HasUndeclaredHalf(consumer, outer))
            return false;
        if (consumer == N6Consumer.SiblingRead && nearer == N6Nearer.LocalDef)
            return false;
        if (!declared && consumer == N6Consumer.Read && nearer == N6Nearer.LocalDef)
            return false;
        if (!declared && consumer == N6Consumer.Call && nearer is not (N6Nearer.None or N6Nearer.Local or N6Nearer.LocalDef))
            return false;
        return true;
    }

    /// <summary>The signature a consumer calls the name with.</summary>
    private enum N6Callee
    {
        Value,
        IntToInt,
    }

    private static N6Callee CalleeOf(N6Consumer c) => c switch
    {
        N6Consumer.Call or N6Consumer.PartialCall or N6Consumer.LambdaBodyCall => N6Callee.IntToInt,
        _ => N6Callee.Value,
    };

    /// <summary>How <c>main</c> (and a read consumer) reads the binding after the holder ran.</summary>
    private static string ConsumerRead(N6Consumer c, BindingKind outer) => c switch
    {
        N6Consumer.Call or N6Consumer.LambdaBodyCall => outer is BindingKind.ModuleClass or BindingKind.ModuleStruct ? "x(1).v" : "x(1)",
        N6Consumer.PartialCall => "functools.partial(x, 1)()",
        _ => "x",
    };

    /// <summary>A read consumer's statements in the declaring def: a print of the read, or the lambda whose untyped parameter the body's use of the name types
    /// (no contextual type: the lambda is bound to an unannotated local), then a call of it with 1.</summary>
    private static string[] ConsumerUse(N6Consumer c, BindingKind outer) => c switch
    {
        N6Consumer.LambdaBodyCall => new[] { "lam = lambda p: x(p)", "print(lam(1))" },
        N6Consumer.LambdaBodyOperand => new[] { "lam = lambda p: p + x", "print(lam(1))" },
        _ => new[] { $"print({ConsumerRead(c, outer)})" },
    };

    /// <summary>What a read consumer prints in the declaring def when the binding it reads holds <paramref name="value"/>: the operand form adds its argument 1.</summary>
    private static string UsePrints(N6Consumer c, string value) =>
        c == N6Consumer.LambdaBodyOperand ? (int.Parse(value, System.Globalization.CultureInfo.InvariantCulture) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) : value;

    private static bool IsReadConsumer(N6Consumer c) =>
        c is N6Consumer.Read or N6Consumer.Call or N6Consumer.PartialCall or N6Consumer.LambdaBodyCall or N6Consumer.LambdaBodyOperand;

    private static string Typed(N6Callee callee) => callee == N6Callee.IntToInt ? "(int) -> int" : "int";

    private static string CallableLambda(N6Callee callee, int add) => $"lambda v: v + {add}";

    private static string[] CallableDef(N6Callee callee, int add) => new[] { "def x(v: int) -> int:", $"    return v + {add}" };

    /// <summary>The value SiblingRead's declaring def stores: no nearer binding holds it (<see cref="N6Consumers_AWrongBindingPrintsADifferentValue"/>), so a
    /// sibling that reads the module binding where the holder's answers prints a different number (the review's R3: it was 15, OutLetTarget's value).</summary>
    private const string SiblingStoredValue = "19";

    /// <summary>The module's binding of the spelling, and what the consumer reads of it.</summary>
    private static (string[] Lines, string Value) ModuleOuterOf(BindingKind outer, N6Consumer consumer)
    {
        var callee = CalleeOf(consumer);
        return outer switch
        {
            BindingKind.ModuleVar => (new[] { callee == N6Callee.Value ? "x: int = 5" : $"x: {Typed(callee)} = {CallableLambda(callee, 1)}" },
                callee == N6Callee.Value ? "5" : "2"),
            BindingKind.ModuleProperty => (new[] { callee == N6Callee.Value ? "property x: int = 5" : $"property x: {Typed(callee)} = {CallableLambda(callee, 1)}" },
                callee == N6Callee.Value ? "5" : "2"),
            BindingKind.ModuleDef => (CallableDef(callee, 1), "2"),
            BindingKind.ModuleClass => (new[] { "class x:", "    v: int", "    def __init__(self, v: int) -> None:", "        self.v = v + 1" }, "2"),
            BindingKind.ModuleStruct => (new[] { "struct x:", "    v: int = 0" }, "1"),
            BindingKind.ImportedName => (new[] { "from math import pi as x" }, "3.141592653589793"),
            _ => throw new ArgumentOutOfRangeException(nameof(outer), outer, "not a module outer of the consumer product"),
        };
    }

    /// <summary>A construct target's head (the lines whose block the declaring def sits in), the block's indent and the target's value there.</summary>
    private static (string[] Head, int Indent, string Value)? ConstructNearer(N6Nearer nearer) => nearer switch
    {
        N6Nearer.ForTarget => (new[] { "for x in [13]:" }, 4, "13"),
        N6Nearer.ExceptTarget => (new[] { "try:", "    raise ValueError(\"v\")", "except ValueError as x:" }, 4, "v"),
        N6Nearer.WithTarget => (new[] { "with CM() as x:" }, 4, "7"),
        N6Nearer.MatchCapture => (new[] { "match 13:", "    case x:" }, 8, "13"),
        N6Nearer.AsPatternCapture => (new[] { "match 13:", "    case 13 as x:" }, 8, "13"),
        _ => null,
    };

    private static readonly string[] ContextManagerHelper =
        { "class CM:", "    def __enter__(self) -> int:", "        return 7", "    def __exit__(self) -> None:", "        pass" };

    private static readonly string[] RefHelper = { "def r0(v: ref int) -> None:", "    v = v + 10" };

    /// <summary>The holder's binding of the spelling, as the lines ahead of the declaring def (a parameter is the host's, a construct target wraps).</summary>
    private static string[] NearerLines(N6Nearer nearer, N6Callee callee) => nearer switch
    {
        N6Nearer.None or N6Nearer.InParameter or N6Nearer.RefParameter or N6Nearer.Parameter => Array.Empty<string>(),
        // An `out` parameter is unassigned at entry: the holder assigns it the value the other parameters are handed (axis 13's `out` parameter does too).
        N6Nearer.OutParameter => new[] { "x = 21" },
        N6Nearer.Local => new[] { callee == N6Callee.Value ? "x: int = 13" : $"x: {Typed(callee)} = {CallableLambda(callee, 1000)}" },
        N6Nearer.OtherTypedLocal => new[] { "x: str = \"near\"" },
        N6Nearer.UnassignedLocal => new[] { $"x: {Typed(callee)}" },
        N6Nearer.LocalDef => callee == N6Callee.Value ? new[] { "def x() -> int:", "    return 7" } : CallableDef(callee, 100),
        N6Nearer.LocalConst => new[] { "const x: int = 27" },
        N6Nearer.LocalComputedConst => new[] { "const x: int = eleven()" },
        N6Nearer.LocalLet => new[] { "let x = 13" },
        N6Nearer.OutLetTarget => new[] { "f0(out let x)" },
        _ => throw new ArgumentOutOfRangeException(nameof(nearer), nearer, "no holder line for this nearer binding"),
    };

    /// <summary>What a read of the spelling prints in the holder's nested def when the nearer binding answers it (python's closure read), or null where python
    /// raises NameError (an unassigned local). <paramref name="noneValue"/> is what it prints when the holder binds nothing.</summary>
    private static string? NearerPrints(N6Nearer nearer, string noneValue, N6Callee callee) => nearer switch
    {
        N6Nearer.None => noneValue,
        N6Nearer.Local => callee == N6Callee.Value ? "13" : "1001",
        N6Nearer.OtherTypedLocal => "near",
        N6Nearer.UnassignedLocal => null,
        N6Nearer.LocalDef => callee == N6Callee.Value ? throw new InvalidOperationException("a def read as a value is not generated") : "101",
        N6Nearer.LocalConst => "27",
        N6Nearer.LocalComputedConst => "11",
        N6Nearer.LocalLet => "13",
        N6Nearer.InParameter or N6Nearer.RefParameter or N6Nearer.OutParameter or N6Nearer.Parameter => "21",
        N6Nearer.OutLetTarget => "15",
        _ => ConstructNearer(nearer)?.Value ?? throw new ArgumentOutOfRangeException(nameof(nearer)),
    };

    /// <summary>The module helpers a program needs, each once.</summary>
    private static IEnumerable<string> ConsumerHelpers(N6Consumer consumer, N6Nearer nearer)
    {
        if (consumer == N6Consumer.ArgumentAfterStore || nearer == N6Nearer.OutLetTarget)
            foreach (var l in OutLetHelper)
                yield return l;
        if (consumer == N6Consumer.RefArgument)
            foreach (var l in RefHelper)
                yield return l;
        if (nearer == N6Nearer.WithTarget)
            foreach (var l in ContextManagerHelper)
                yield return l;
    }

    /// <summary>The holder's statements: the nearer binding, then the defs and their calls, inside the construct's block where the nearer is a target.</summary>
    private static List<string> WithNearer(N6Nearer nearer, N6Callee callee, IEnumerable<string> rest)
    {
        if (ConstructNearer(nearer) is var (head, indent, _))
            return head.Concat(Indent(rest, indent)).ToList();
        return NearerLines(nearer, callee).Concat(rest).ToList();
    }

    /// <summary>A consumer over a module outer: the module binds <c>x</c>; the holder (<paramref name="holder"/>) binds the nearer spelling, then a nested def
    /// <c>g</c> uses the name under <c>global x</c> (or without it); <c>main</c> reads the module binding after the holder ran. Under the declaration python acts on
    /// the module binding whatever the holder binds, and so must Sharpy.</summary>
    private static NameCell N6ModuleConsumerCell(N6Consumer consumer, BindingKind outer, N6Nearer nearer, ReadPosition holder, bool declared)
    {
        var callee = CalleeOf(consumer);
        var (moduleDecl, moduleValue) = ModuleOuterOf(outer, consumer);
        string read = ConsumerRead(consumer, outer);

        // A nested def's own body already holds a `g`: the consumer takes another name there, as N6's storing function does.
        string inner = N6InnerName(holder);
        var g = new List<string> { $"def {inner}() -> None:" };
        if (declared)
            g.Add("    global x");
        string? gPrints;
        string moduleAfter;
        switch (consumer)
        {
            case N6Consumer.Read:
            case N6Consumer.Call:
            case N6Consumer.LambdaBodyCall:
            case N6Consumer.LambdaBodyOperand:
            case N6Consumer.PartialCall:
                g.AddRange(Indent(ConsumerUse(consumer, outer)));
                gPrints = declared ? UsePrints(consumer, moduleValue) : NearerPrints(nearer, moduleValue, callee) is string near ? UsePrints(consumer, near) : null;
                moduleAfter = moduleValue;
                break;
            case N6Consumer.Store:
                g.AddRange(new[] { "    x = 15", "    print(x)" });
                (gPrints, moduleAfter) = ("15", "15");
                break;
            case N6Consumer.Augmented:
                g.AddRange(new[] { "    x += 2", "    print(x)" });
                (gPrints, moduleAfter) = ("7", "7");
                break;
            case N6Consumer.ArgumentAfterStore:
                g.AddRange(new[] { "    x = 3", "    f0(out x)", "    print(x)" });
                (gPrints, moduleAfter) = ("15", "15");
                break;
            case N6Consumer.Walrus:
                g.Add("    print((x := 15))");
                (gPrints, moduleAfter) = ("15", "15");
                break;
            case N6Consumer.RefArgument:
                g.AddRange(new[] { "    r0(ref x)", "    print(x)" });
                (gPrints, moduleAfter) = ("15", "15");
                break;
            case N6Consumer.SiblingRead:
                g.Add($"    x = {SiblingStoredValue}");
                // The sibling declares nothing: it reads the holder's binding, or the module's (just written) when the holder binds none.
                gPrints = NearerPrints(nearer, SiblingStoredValue, N6Callee.Value);
                moduleAfter = SiblingStoredValue;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(consumer), consumer, "not a module consumer");
        }
        var rest = new List<string>(g);
        if (consumer == N6Consumer.SiblingRead)
            rest.AddRange(new[] { "def h() -> None:", "    print(x)" });
        rest.Add($"{inner}()");
        if (consumer == N6Consumer.SiblingRead)
            rest.Add("h()");
        var stmts = WithNearer(nearer, callee, rest);

        bool stdlib = consumer == N6Consumer.PartialCall || outer == BindingKind.ImportedName;
        string Program(bool modified)
        {
            List<string> host, call;
            if (IsModifiedParameter(nearer) && modified)
            {
                var (parameter, argument, before) = nearer switch
                {
                    N6Nearer.InParameter => ("x: in int", "21", Array.Empty<string>()),
                    N6Nearer.RefParameter => ("x: ref int", "ref y0", new[] { "y0: int = 21" }),
                    _ => ("x: out int", "out let y0", Array.Empty<string>()),
                };
                (host, call) = HostWithParameter(holder, stmts, parameter, argument, before);
            }
            else if (IsModifiedParameter(nearer))
                (host, call) = HostWithParameter(holder, stmts, "x: int", "21", Array.Empty<string>());
            else if (nearer == N6Nearer.Parameter)
                (host, call) = HostWithParameter(holder, stmts, "x: int", "21", Array.Empty<string>());
            else
                (host, call) = Host(holder, stmts);
            var lines = new List<string>(moduleDecl);
            lines.AddRange(ConsumerHelpers(consumer, nearer));
            lines.AddRange(host);
            var program = WithHelpers(Join(lines) + MainBlock(call.Append($"print({read})").ToArray()));
            return consumer == N6Consumer.PartialCall ? "import functools\n" + program : program;
        }

        PyOutcome python = gPrints == null ? PyOutcome.Name("x") : PyOutcome.Ran(JoinOut(gPrints, moduleAfter));
        Expected expected;
        if (declared && outer is BindingKind.ModuleDef or BindingKind.ModuleClass or BindingKind.ModuleStruct)
            // The owner (#2424 comment 7430743614, 2026-12-05): "Refuse, as the spec says (Recommended)": `global x` names a module variable or property,
            // so over a class, struct or def the declaration is refused (SPY0623, variable_scoping.md), whatever the use under it; python runs it.
            expected = Refuse(python, "N6-declaration");
        else if (gPrints == null)
            // The holder's unassigned local is what the undeclared read means: python's NameError, definite assignment's refusal.
            expected = Refuse(python, "N5");
        else if (consumer is N6Consumer.ArgumentAfterStore or N6Consumer.RefArgument && outer == BindingKind.ModuleProperty)
            // A property is no `out` / `ref` argument, declared or not (plan-074752 D3: SPY0389 stays).
            expected = Refuse(python, "kind:SPY0389");
        else if (declared && !(consumer == N6Consumer.SiblingRead && nearer != N6Nearer.None))
            expected = new Expected(SharpyTag.MustRun, python.Value, python, "N6");
        else
            expected = new Expected(SharpyTag.MustRun, python.Value, python, nearer == N6Nearer.None ? "N1" : "N1-innermost");

        return new NameCell
        {
            Key = CellId("store", "consumer", consumer, $"outer={outer}", nearer, holder, declared ? "global" : "no-decl"),
            Family = Family.Store,
            Source = Program(modified: true),
            TwinSource = IsModifiedParameter(nearer) ? Program(modified: false) : null,
            NeedsStdlib = stdlib,
            Tag = expected.Tag,
            Model = expected.Model,
            Python = expected.Python,
            Rule = expected.Rule,
            Target = outer,
            Outer = outer,
            Position = holder,
        };
    }

    /// <summary>A consumer over an enclosing function's binding under <c>nonlocal</c>: the holder binds <c>x</c> (a variable, its parameter or a def), a nested
    /// def uses it. R-SZ: a binding made after the nested def (<see cref="N6BindingOrder.BoundAfter"/>), or a function between that binds the name after the
    /// declaring def (<see cref="N6Nearer.LaterLocal"/>), refuses the declaration; python captures and runs both.</summary>
    private static NameCell N6EnclosingConsumerCell(N6Consumer consumer, BindingKind kind, N6BindingOrder order, N6Nearer nearer, ReadPosition holder)
    {
        var callee = CalleeOf(consumer);
        string read = ConsumerRead(consumer, BindingKind.EnclosingLocal);
        var binding = kind == BindingKind.LocalDef
            ? CallableDef(callee, 1)
            : new[] { callee == N6Callee.Value ? "x: int = 13" : $"x: {Typed(callee)} = {CallableLambda(callee, 1)}" };
        // The function between's later binding: a def for the lambda-body call, whose inference reads a def's parameter (a callable variable is SPY0343).
        string[] later = callee == N6Callee.Value ? new[] { "x: int = 7" }
            : consumer == N6Consumer.LambdaBodyCall ? CallableDef(callee, 1000) : new[] { $"x: {Typed(callee)} = {CallableLambda(callee, 1000)}" };
        int outerValue = callee == N6Callee.Value ? 13 : 2;
        int middleValue = callee == N6Callee.Value ? 7 : 1001;
        var use = consumer switch
        {
            _ when IsReadConsumer(consumer) => ConsumerUse(consumer, BindingKind.EnclosingLocal),
            N6Consumer.Store => new[] { "x = 15", "print(x)" },
            N6Consumer.Augmented => new[] { "x += 2", "print(x)" },
            N6Consumer.ArgumentAfterStore => new[] { "x = 3", "f0(out x)", "print(x)" },
            N6Consumer.Walrus => new[] { "print((x := 15))" },
            N6Consumer.RefArgument => new[] { "r0(ref x)", "print(x)" },
            _ => throw new ArgumentOutOfRangeException(nameof(consumer), consumer, "not an enclosing consumer"),
        };
        // What the declaring def prints, and what the binding holds after it ran.
        int Written(int target) => consumer switch
        {
            _ when IsReadConsumer(consumer) => target,
            N6Consumer.Augmented => target + 2,
            N6Consumer.RefArgument => target + 10,
            _ => 15,
        };
        int Printed(int target) => consumer == N6Consumer.LambdaBodyOperand ? target + 1 : Written(target);
        string inner = N6InnerName(holder);
        var g = new List<string> { $"def {inner}() -> None:", "    nonlocal x" };
        g.AddRange(Indent(use));
        var own = kind == BindingKind.Parameter ? Array.Empty<string>() : binding;
        var stmts = new List<string>();
        string printed;
        if (nearer == N6Nearer.LaterLocal)
        {
            // The function between binds the name after the declaring def: python's target is the function between.
            stmts.AddRange(own);
            stmts.Add("def m() -> None:");
            stmts.AddRange(Indent(g));
            stmts.AddRange(Indent(later.Concat(new[] { $"{inner}()", $"print({read})" })));
            stmts.AddRange(new[] { "m()", $"print({read})" });
            printed = JoinOut(Printed(middleValue), Written(middleValue), outerValue);
        }
        else
        {
            if (order == N6BindingOrder.BoundBefore)
                stmts.AddRange(own);
            stmts.AddRange(g);
            if (order == N6BindingOrder.BoundAfter)
                stmts.AddRange(own);
            stmts.AddRange(new[] { $"{inner}()", $"print({read})" });
            printed = JoinOut(Printed(outerValue), Written(outerValue));
        }
        List<string> host, call;
        if (kind == BindingKind.Parameter)
            (host, call) = HostWithParameter(holder, stmts, $"x: {Typed(callee)}", callee == N6Callee.Value ? "13" : CallableLambda(callee, 1), Array.Empty<string>());
        else
            (host, call) = Host(holder, stmts);
        var lines = new List<string>(ConsumerHelpers(consumer, N6Nearer.None));
        lines.AddRange(host);
        var python = PyOutcome.Ran(printed);
        var expected = order == N6BindingOrder.BoundAfter || nearer == N6Nearer.LaterLocal
            ? Refuse(python, "N6-declaration")
            : new Expected(SharpyTag.MustRun, python.Value, python, "N6");
        var program = WithHelpers(Join(lines) + MainBlock(call.ToArray()));
        return new NameCell
        {
            Key = CellId("store", "consumer", consumer, kind == BindingKind.EnclosingLocal ? "outer=EnclosingLocal" : $"outer={kind}", nearer, order, holder, "nonlocal"),
            Family = Family.Store,
            Source = consumer == N6Consumer.PartialCall ? "import functools\n" + program : program,
            NeedsStdlib = consumer == N6Consumer.PartialCall,
            Tag = expected.Tag,
            Model = expected.Model,
            Python = expected.Python,
            Rule = expected.Rule,
            Target = kind,
            Outer = BindingKind.EnclosingLocal,
            Position = holder,
        };
    }

    /// <summary>The narrowing statements and where the declaring function sits; <paramref name="control"/> reads <c>x + 1</c> with no declaring function.</summary>
    private static List<string> NarrowingStatements(N6Narrowing narrowing, string[] reset, bool resetAfterTest, string read)
    {
        var after = resetAfterTest ? reset : Array.Empty<string>();
        var front = resetAfterTest ? Array.Empty<string>() : reset;
        var s = new List<string>(front);
        switch (narrowing)
        {
            case N6Narrowing.IsNotNone:
            case N6Narrowing.IsInstance:
                s.Add(narrowing == N6Narrowing.IsNotNone ? "if x is not None:" : "if isinstance(x, int):");
                s.AddRange(Indent(after));
                s.AddRange(Indent(read));
                break;
            case N6Narrowing.IsNoneElse:
            case N6Narrowing.NotIsInstanceElse:
                s.Add(narrowing == N6Narrowing.IsNoneElse ? "if x is None:" : "if not isinstance(x, int):");
                s.AddRange(new[] { "    print(\"no\")", "else:" });
                s.AddRange(Indent(after));
                s.AddRange(Indent(read));
                break;
            case N6Narrowing.IsNoneReturn:
            case N6Narrowing.NotIsInstanceReturn:
                s.Add(narrowing == N6Narrowing.IsNoneReturn ? "if x is None:" : "if not isinstance(x, int):");
                s.Add("    return");
                s.AddRange(after);
                s.AddRange(read);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(narrowing));
        }
        return s;
    }

    private static IEnumerable<string> Indent(string line) => new[] { "    " + line };

    /// <summary>The order the stage's first narrowing cells were spelled in (the core, generated at every holder).</summary>
    private static N6DeclaringPosition CoreNarrowingPosition(BindingKind outer, N6Narrowing narrowing) =>
        outer == BindingKind.EnclosingLocal && narrowing == N6Narrowing.Store ? N6DeclaringPosition.DeclaredAfter : N6DeclaringPosition.DeclaredBefore;

    /// <summary>R-TA (the owner, 2026-12-04: "all your recs"): a binding that any function declares <c>global</c> or <c>nonlocal</c> is not narrowed. The holder
    /// narrows the binding, calls a function that stores <c>None</c> through its declaration, and reads: python prints <c>None</c>, and so must Sharpy. The declaring
    /// function is spelled before the narrowing reader or after it (F3: the narrower runs at a function's entry, before its declarations resolve).</summary>
    private static NameCell N6NarrowingCell(BindingKind outer, N6Narrowing narrowing, N6DeclaringPosition position, ReadPosition holder)
    {
        var lines = new List<string>();
        var stmts = new List<string>();
        bool module = outer != BindingKind.EnclosingLocal;
        bool after = position == N6DeclaringPosition.DeclaredAfter;
        string initial = narrowing == N6Narrowing.Store ? "None" : "3";
        string[] reset = { "reset()" };
        if (module)
        {
            lines.Add(outer == BindingKind.ModuleProperty ? $"property x: int | None = {initial}" : $"x: int | None = {initial}");
            var resetDef = new[] { "def reset() -> None:", "    global x", "    x = None" };
            if (!after)
                lines.AddRange(resetDef);
            if (narrowing == N6Narrowing.Store)
                stmts.AddRange(new[] { "global x", "x = 3", "reset()", "print(x)" });
            else
                stmts.AddRange(NarrowingStatements(narrowing, reset, resetAfterTest: true, "print(x)"));
            var (host, call) = Host(holder, stmts);
            lines.AddRange(host);
            if (after)
                lines.AddRange(resetDef);
            return NarrowingCell(lines, call, outer, narrowing, position, holder, "global", "None");
        }
        var nestedReset = new[] { "def reset() -> None:", "    nonlocal x", "    x = None" };
        stmts.Add($"x: int | None = {initial}");
        if (narrowing == N6Narrowing.Store)
        {
            if (!after)
                stmts.AddRange(nestedReset);
            stmts.Add("x = 3");
            if (after)
                stmts.AddRange(nestedReset);
            stmts.AddRange(new[] { "reset()", "print(x)" });
        }
        else
        {
            stmts.AddRange(NarrowingStatements(narrowing, after ? nestedReset.Append("reset()").ToArray() : reset, resetAfterTest: true, "print(x)")
                .Select(l => l));
            if (!after)
                stmts.InsertRange(1, nestedReset);
        }
        var (h, c) = Host(holder, stmts);
        return NarrowingCell(h, c, outer, narrowing, position, holder, "nonlocal", "None");
    }

    /// <summary>R-TA's positive control (verify pass 1's M3): a binding no function declares still narrows, so <c>x + 1</c> compiles and prints 4.</summary>
    private static NameCell N6NarrowingControlCell(N6Narrowing narrowing, ReadPosition holder)
    {
        var stmts = new List<string> { narrowing == N6Narrowing.Store ? "x: int | None = None" : "x: int | None = 3" };
        if (narrowing == N6Narrowing.Store)
            stmts.AddRange(new[] { "x = 3", "print(x + 1)" });
        else
            stmts.AddRange(NarrowingStatements(narrowing, Array.Empty<string>(), resetAfterTest: true, "print(x + 1)"));
        var (h, c) = Host(holder, stmts);
        var cell = NarrowingCell(h, c, BindingKind.LocalVar, narrowing, null, holder, "control", "4");
        return cell;
    }

    /// <summary>Whether a narrowing is the expression route's (<see cref="N6NarrowingRouteSources"/>), whose reset call sits in the narrowing expression.</summary>
    private static bool IsExpressionRoute(N6Narrowing narrowing) => Roster.ImageOf(N6NarrowingRouteSources).Contains(narrowing);

    /// <summary>The expression route's printed expression: <paramref name="reset"/> is <c>reset()</c> (a function that stores <c>None</c> through its
    /// declaration and returns <c>True</c>) or, in the control, <c>True</c>; <paramref name="read"/> is the narrowed read.</summary>
    private static string NarrowingExpression(N6Narrowing narrowing, string reset, string read) => narrowing switch
    {
        N6Narrowing.AndRight => $"x is not None and {reset} and show({read})",
        N6Narrowing.OrRight => $"x is None or not {reset} or show({read})",
        N6Narrowing.TernaryThen => $"show({read}) if x is not None and {reset} else False",
        N6Narrowing.TernaryElse => $"False if x is None or not {reset} else show({read})",
        _ => throw new ArgumentOutOfRangeException(nameof(narrowing)),
    };

    private static readonly string[] ShowDef = { "def show(v: int | None) -> bool:", "    print(v)", "    return True" };

    /// <summary>R-TA over the expression route (F-C): the reset runs inside the narrowing expression, then <c>show</c> prints the read and returns <c>True</c>,
    /// so python prints <c>None</c> and <c>True</c> whatever <c>and</c> / <c>or</c> return. Under <c>nonlocal</c> the declaring def is spelled before the
    /// reader only: it must exist before the expression that calls it runs, and one expression statement has no "after" for it.</summary>
    private static NameCell N6ExpressionNarrowingCell(BindingKind outer, N6Narrowing narrowing, N6DeclaringPosition position, ReadPosition holder)
    {
        var lines = new List<string>(ShowDef);
        string read = $"print({NarrowingExpression(narrowing, "reset()", "x")})";
        if (outer != BindingKind.EnclosingLocal)
        {
            lines.Insert(0, outer == BindingKind.ModuleProperty ? "property x: int | None = 3" : "x: int | None = 3");
            var resetDef = new[] { "def reset() -> bool:", "    global x", "    x = None", "    return True" };
            if (position == N6DeclaringPosition.DeclaredBefore)
                lines.AddRange(resetDef);
            var (host, call) = Host(holder, new List<string> { read });
            lines.AddRange(host);
            if (position == N6DeclaringPosition.DeclaredAfter)
                lines.AddRange(resetDef);
            return NarrowingCell(lines, call, outer, narrowing, position, holder, "global", "None\nTrue");
        }
        // One expression statement has no "after" for the declaring def: the generator owes the enclosing local DeclaredBefore only.
        if (position != N6DeclaringPosition.DeclaredBefore)
            throw new ArgumentOutOfRangeException(nameof(position), position, "the enclosing local's expression route is spelled DeclaredBefore only");
        var stmts = new List<string> { "x: int | None = 3", "def reset() -> bool:", "    nonlocal x", "    x = None", "    return True", read };
        var (h, c) = Host(holder, stmts);
        lines.AddRange(h);
        return NarrowingCell(lines, c, outer, narrowing, position, holder, "nonlocal", "None\nTrue");
    }

    /// <summary>The expression route's positive control: no function declares the binding, so the narrowed <c>x + 1</c> compiles and prints 4.</summary>
    private static NameCell N6ExpressionNarrowingControlCell(N6Narrowing narrowing, ReadPosition holder)
    {
        var lines = new List<string>(ShowDef);
        var (h, c) = Host(holder, new List<string> { "x: int | None = 3", $"print({NarrowingExpression(narrowing, "True", "x + 1")})" });
        lines.AddRange(h);
        return NarrowingCell(lines, c, BindingKind.LocalVar, narrowing, null, holder, "control", "4\nTrue");
    }

    private static NameCell NarrowingCell(List<string> lines, List<string> call, BindingKind outer, N6Narrowing narrowing, N6DeclaringPosition? position,
        ReadPosition holder, string mark, string printed)
    {
        var python = PyOutcome.Ran(printed);
        return new NameCell
        {
            Key = CellId("store", "consumer", N6Consumer.Narrowing, $"outer={outer}", narrowing, position, holder, mark),
            Family = Family.Store,
            Source = Join(lines) + MainBlock(call.ToArray()),
            Tag = SharpyTag.MustRun,
            Model = printed,
            Python = python,
            Rule = "R-TA",
            Target = outer,
            Outer = outer,
            Position = holder,
        };
    }

    /// <summary>A use form's statements: the use of the declared spelling D8 places against the declaration.</summary>
    private static string[] N6UseLines(N6UseForm form) => form switch
    {
        N6UseForm.Read => new[] { "print(x)" },
        N6UseForm.Store => new[] { "x = [15]" },
        N6UseForm.Augmented => new[] { "x += [2]" },
        N6UseForm.SubscriptStore => new[] { "x[0] = 15" },
        N6UseForm.ForSubscriptTarget => new[] { "for x[0] in [15]:", "    pass" },
        N6UseForm.Walrus => new[] { "print((x := [15]))" },
        _ => throw new ArgumentOutOfRangeException(nameof(form)),
    };

    /// <summary>The source → form pair check (the review's Codex 3): the form's statements, parsed, hold the node its source's walker section reads the spelling
    /// from: an <c>Identifier</c> <c>x</c> outside any <c>for</c> target, a walrus binding <c>x</c>, or a <c>for</c> target subscripting <c>x</c>. Null when it does.</summary>
    internal static string? N6UseFormPairProblem(string source, N6UseForm form)
    {
        var lexer = new Sharpy.Compiler.Lexer.Lexer("def g() -> None:\n" + string.Join("\n", N6UseLines(form).Select(l => "    " + l)) + "\n");
        var module = new Sharpy.Compiler.Parser.Parser(lexer.TokenizeAll()).ParseModule();
        static IEnumerable<Sharpy.Compiler.Parser.Ast.Node> Below(Sharpy.Compiler.Parser.Ast.Node n) => n.GetChildNodes().SelectMany(c => Below(c).Prepend(c));
        var nodes = Below(module).ToList();
        var inForTargets = nodes.OfType<Sharpy.Compiler.Parser.Ast.ForStatement>()
            .SelectMany(f => Below(f.Target).Prepend(f.Target)).ToHashSet(ReferenceEqualityComparer.Instance);
        bool holds = source switch
        {
            "Identifier" => nodes.OfType<Sharpy.Compiler.Parser.Ast.Identifier>().Any(i => i.Name == "x" && !inForTargets.Contains(i)),
            "WalrusExpression" => nodes.OfType<Sharpy.Compiler.Parser.Ast.WalrusExpression>().Any(w => w.Target == "x"),
            UncoveredForSubscriptReceiver => nodes.OfType<Sharpy.Compiler.Parser.Ast.ForStatement>()
                .Any(f => f.Target is Sharpy.Compiler.Parser.Ast.IndexAccess { Object: Sharpy.Compiler.Parser.Ast.Identifier { Name: "x" } }),
            _ => false,
        };
        return holds ? null : $"N6UseFormSources: {source} → {form}: the form's program holds no node {source}'s section reads the spelling from";
    }

    /// <summary>D8 (CPython 3.15.2 is the twin): a use of the declared spelling above its declaration, or between two declarations of it, is python's
    /// SyntaxError and Sharpy's SPY0623; after an adjacent repeat it runs.</summary>
    private static NameCell N6DeclarationPositionCell(N6UseForm form, N6UsePosition position, bool global, ReadPosition holder)
    {
        string keyword = global ? "global" : "nonlocal";
        string[] use = N6UseLines(form);
        string decl = $"{keyword} x";
        var body = position switch
        {
            N6UsePosition.AboveDeclaration => use.Append(decl).ToArray(),
            N6UsePosition.BetweenDeclarations => new[] { decl }.Concat(use).Append(decl).ToArray(),
            _ => new[] { decl, decl }.Concat(use).ToArray(),
        };
        int start = global ? 5 : 13;
        string after = form switch
        {
            N6UseForm.Read => $"[{start}]\n[{start}]",
            N6UseForm.Augmented => $"[{start}, 2]",
            N6UseForm.Walrus => "[15]\n[15]",
            _ => "[15]",
        };
        string verb = form is N6UseForm.Store or N6UseForm.Augmented or N6UseForm.Walrus ? "is assigned to before" : "is used prior to";
        var python = position == N6UsePosition.AdjacentRepeat
            ? PyOutcome.Ran(after)
            : PythonRefuses($"name 'x' {verb} {keyword} declaration");
        var expected = position == N6UsePosition.AdjacentRepeat
            ? new Expected(SharpyTag.MustRun, after, python, "N6")
            : Refuse(python, "N6-declaration");
        List<string> lines, call;
        if (global)
        {
            (lines, call) = Host(holder, body);
            lines.Insert(0, "x: list[int] = [5]");
            call.Add("print(x)");
        }
        else
        {
            var stmts = new List<string> { "x: list[int] = [13]", "def g() -> None:" };
            stmts.AddRange(Indent(body));
            stmts.AddRange(new[] { "g()", "print(x)" });
            (lines, call) = Host(holder, stmts);
        }
        return new NameCell
        {
            Key = CellId("store", "declaration-position", form, position, holder, keyword),
            Family = Family.Store,
            Source = Join(lines) + MainBlock(call.ToArray()),
            Tag = expected.Tag,
            Model = expected.Model,
            Python = expected.Python,
            Rule = expected.Rule,
            Target = global ? BindingKind.ModuleVar : BindingKind.EnclosingLocal,
            Outer = global ? BindingKind.ModuleVar : BindingKind.EnclosingLocal,
            Position = holder,
        };
    }

    /// <summary>The consumer product: the core values at every holder of <see cref="N6ConsumerHolders"/>, every value the closure added at
    /// <see cref="N6ClosureHolders"/>, each over every value of the other axes.</summary>
    private static IEnumerable<NameCell> N6ConsumerCells()
    {
        var holders = N6ConsumerHolders().ToList();
        bool At(ReadPosition holder, bool core) => core || N6ClosureHolders.Contains(holder);

        foreach (var (outer, entry) in N6ConsumerOuters.Where(e => e.Value.Excluded == null && e.Key is not (BindingKind.EnclosingLocal or BindingKind.Parameter or BindingKind.LocalDef)).OrderBy(e => e.Key))
            foreach (var consumer in entry.Image)
                foreach (var nearer in Enum.GetValues<N6Nearer>().Where(n => n != N6Nearer.LaterLocal))
                    foreach (var holder in holders)
                        foreach (var declared in new[] { false, true })
                            if (At(holder, IsCoreConsumer(consumer) && IsCoreOuter(outer) && IsCoreNearer(nearer))
                                && N6ConsumerCellIsGenerated(consumer, outer, nearer, holder, declared))
                                yield return N6ModuleConsumerCell(consumer, outer, nearer, holder, declared);

        foreach (var kind in new[] { BindingKind.EnclosingLocal, BindingKind.Parameter, BindingKind.LocalDef })
            foreach (var consumer in N6ConsumerOuters[kind].Image)
                foreach (var (order, nearer) in new[]
                         {
                             (N6BindingOrder.BoundBefore, N6Nearer.None), (N6BindingOrder.BoundAfter, N6Nearer.None), (N6BindingOrder.BoundBefore, N6Nearer.LaterLocal),
                         })
                    foreach (var holder in holders)
                    {
                        // A parameter is bound at the function's entry, before any def in it: no order puts it after the declaring def.
                        if (kind == BindingKind.Parameter && (order == N6BindingOrder.BoundAfter || !HoldsAParameter(holder)))
                            continue;
                        if (At(holder, IsCoreConsumer(consumer) && kind == BindingKind.EnclosingLocal))
                            yield return N6EnclosingConsumerCell(consumer, kind, order, nearer, holder);
                    }

        var statementRoute = Enum.GetValues<N6Narrowing>().Where(n => !IsExpressionRoute(n)).ToList();
        var expressionRoute = Enum.GetValues<N6Narrowing>().Where(IsExpressionRoute).ToList();
        foreach (var outer in new[] { BindingKind.ModuleVar, BindingKind.ModuleProperty, BindingKind.EnclosingLocal })
            foreach (var narrowing in statementRoute)
                foreach (var position in Enum.GetValues<N6DeclaringPosition>())
                    foreach (var holder in holders)
                        if (At(holder, narrowing is N6Narrowing.IsNotNone or N6Narrowing.Store && position == CoreNarrowingPosition(outer, narrowing)))
                            yield return N6NarrowingCell(outer, narrowing, position, holder);
        foreach (var narrowing in statementRoute)
            foreach (var holder in N6ClosureHolders)
                yield return N6NarrowingControlCell(narrowing, holder);

        // F-C: the expression route at the closure holders (the owner's answer); under `nonlocal` the declaring def precedes the reader.
        foreach (var outer in new[] { BindingKind.ModuleVar, BindingKind.ModuleProperty, BindingKind.EnclosingLocal })
            foreach (var narrowing in expressionRoute)
                foreach (var position in Enum.GetValues<N6DeclaringPosition>())
                    foreach (var holder in N6ClosureHolders)
                        if (outer != BindingKind.EnclosingLocal || position == N6DeclaringPosition.DeclaredBefore)
                            yield return N6ExpressionNarrowingCell(outer, narrowing, position, holder);
        foreach (var narrowing in expressionRoute)
            foreach (var holder in N6ClosureHolders)
                yield return N6ExpressionNarrowingControlCell(narrowing, holder);

        foreach (var form in Enum.GetValues<N6UseForm>())
            foreach (var position in Enum.GetValues<N6UsePosition>())
                foreach (var global in new[] { true, false })
                    foreach (var holder in N6ClosureHolders)
                        yield return N6DeclarationPositionCell(form, position, global, holder);
    }

    // ------------------------------------------------------------------------------------------- //
    // R-SY: a store that no function hosts (#2151 comment 7398519361)
    // ------------------------------------------------------------------------------------------- //

    private const string NotAHostOfAStore = "a type position: no expression is evaluated there that could hold a store";

    /// <summary>The positions <see cref="NameResolutionRosters.StoreBodies"/> does not hold, by what a store from each would be: a type body's initializer and an
    /// enum member's value are R-SY's (generated, with the nestings a type body's initializer admits); the rest are out with their reason. With StoreBodies this
    /// is total over <see cref="ReadPosition"/>.</summary>
    internal static readonly IReadOnlyDictionary<ReadPosition, RosterEntry<Nesting>> TypeBodyStoreHosts = Roster.Map(
        (ReadPosition.StaticInitializer, Roster.To(Nesting.Direct, Nesting.ComprehensionIterable, Nesting.ComprehensionElement, Nesting.Lambda)),
        (ReadPosition.InstanceFieldInitializer, Roster.To(Nesting.Direct, Nesting.ComprehensionIterable, Nesting.ComprehensionElement, Nesting.Lambda)),
        (ReadPosition.DataclassFieldInitializer, Roster.To(Nesting.Direct)),
        (ReadPosition.DataclassInitFieldInitializer, Roster.To(Nesting.Direct)),
        (ReadPosition.StructFieldInitializer, Roster.To(Nesting.Direct)),
        (ReadPosition.StructInitFieldInitializer, Roster.To(Nesting.Direct)),
        (ReadPosition.ConstInitializer, Roster.To(Nesting.Direct)),
        (ReadPosition.StaticPropertyDefault, Roster.To(Nesting.Direct)),
        (ReadPosition.InstancePropertyDefault, Roster.To(Nesting.Direct)),
        (ReadPosition.ParameterDefault, Roster.To(Nesting.Direct)),
        (ReadPosition.EnumMemberValue, Roster.To(Nesting.Direct)),
        (ReadPosition.ComprehensionIterable, Roster.Out<Nesting>(ExcludedAxis.NotAKind, "a Block nesting, not a host: the nesting axis of the two field initializers generates it")),
        (ReadPosition.ComprehensionElement, Roster.Out<Nesting>(ExcludedAxis.NotAKind, "a Block nesting, not a host: the nesting axis of the two field initializers generates it")),
        (ReadPosition.ModuleInitializer, Roster.Out<Nesting>(ExcludedAxis.NotAKind,
            "a walrus at a module initializer is #1974's (P21b; charter row 6c⁶‴′, #2457 cell 5): module level holds declarations only (R-SR)")),
        (ReadPosition.ModulePropertyInitializer, Roster.Out<Nesting>(ExcludedAxis.NotAKind,
            "a module property's initializer is a module initializer: #1974's, as ModuleInitializer")),
        (ReadPosition.TypeAliasTarget, Roster.Out<Nesting>(ExcludedAxis.NotAKind, NotAHostOfAStore)),
        (ReadPosition.BaseList, Roster.Out<Nesting>(ExcludedAxis.NotAKind, NotAHostOfAStore)));

    /// <summary>The module bindings a type-body store targets: R-SY names a module variable; a property is a module binding (N7).</summary>
    private static readonly BindingKind[] TypeBodyStoreTargets = { BindingKind.ModuleVar, BindingKind.ModuleProperty };

    /// <summary>Where a store sits in a field initializer of the two hosts with a nesting axis, and how <c>main</c> reads the field.</summary>
    private static Placed PlaceTypeBodyStore(ReadPosition p, Nesting nesting, string e)
    {
        if (p == ReadPosition.InstanceFieldInitializer && nesting != Nesting.Direct)
            return nesting switch
            {
                Nesting.ComprehensionIterable => new(new[] { $"r: list[int] = [v0 for v0 in [{e}]]" }, "H().r[0]"),
                Nesting.ComprehensionElement => new(new[] { $"r: list[int] = [{e} for v0 in [1]]" }, "H().r[0]"),
                Nesting.Lambda => new(new[] { $"r: () -> int = lambda: {e}" }, "H().r()"),
                _ => throw new ArgumentOutOfRangeException(nameof(nesting)),
            };
        return PlaceInClass(p, nesting, e);
    }

    private static string TypeBodyStoreSource(ReadPosition p, Nesting nesting, BindingKind target, N6TypeBodyStoreForm form)
    {
        string e = form switch
        {
            N6TypeBodyStoreForm.OutArgument => "setit(out x)",
            N6TypeBodyStoreForm.RefArgument => "bump(ref x)",
            _ => "(x := 15)",
        };
        string moduleDecl = target == BindingKind.ModuleProperty ? "property x: int = 5" : "x: int = 5";
        var lines = new List<string> { moduleDecl };
        // Each helper returns 15, as the walrus does, so the field reads alike in every form.
        if (form == N6TypeBodyStoreForm.OutArgument)
            lines.AddRange(new[] { "def setit(v: out int) -> int:", "    v = 15", "    return 15" });
        if (form == N6TypeBodyStoreForm.RefArgument)
            lines.AddRange(new[] { "def bump(v: ref int) -> int:", "    v = v + 10", "    return 15" });
        string access;
        string[]? setup = null;
        if (p == ReadPosition.EnumMemberValue)
        {
            var (enumLines, enumAccess) = PlaceAtModule(p, nesting, e);
            lines.AddRange(enumLines);
            access = enumAccess;
        }
        else
        {
            var placed = PlaceTypeBodyStore(p, nesting, e);
            lines.Add(HostHeader(p));
            lines.AddRange(Indent(placed.Members));
            access = placed.Access;
            setup = placed.Setup;
        }
        var main = (setup ?? Array.Empty<string>()).Concat(new[] { $"print({access})", "print(x)" }).ToArray();
        return Join(lines) + MainBlock(main);
    }

    /// <summary>R-SY (the owner, 2026-12-04: "all your recs"; Q2 "Refuse (Recommended)" for the argument forms): a store in a type body's initializer to a module
    /// binding is refused: no function hosts the store, so none can declare <c>global</c>. In a lambda the store is the lambda's, which cannot declare either:
    /// N6's refusal. A property is no <c>out</c> / <c>ref</c> argument anywhere (kind:SPY0389). python binds a class attribute (or the lambda's own local) and
    /// leaves the module binding at 5; in a comprehension in a class body python refuses the walrus itself. An argument store has no python spelling in an
    /// expression: its twin is the walrus, which binds what python would bind.</summary>
    private static NameCell TypeBodyStoreCell(ReadPosition p, Nesting nesting, BindingKind target, N6TypeBodyStoreForm form)
    {
        var python = nesting switch
        {
            Nesting.ComprehensionIterable => new PyOutcome(PyKind.SyntaxError, NameResolutionRosters.WalrusIterableRefusal),
            Nesting.ComprehensionElement => new PyOutcome(PyKind.SyntaxError, NameResolutionRosters.WalrusClassBodyRefusal),
            _ => PyOutcome.Ran(JoinOut(15, 5)),
        };
        bool argument = form != N6TypeBodyStoreForm.Walrus;
        var expected = Refuse(python, argument && target == BindingKind.ModuleProperty ? "kind:SPY0389" : nesting == Nesting.Lambda ? "N6" : "R-SY");
        return new NameCell
        {
            Key = CellId("store", "type-body-store", p, nesting == Nesting.Direct ? null : nesting, argument ? form : null, $"outer={target}"),
            Family = Family.Store,
            Source = TypeBodyStoreSource(p, nesting, target, form),
            TwinSource = argument ? TypeBodyStoreSource(p, nesting, target, N6TypeBodyStoreForm.Walrus) : null,
            Tag = expected.Tag,
            Model = expected.Model,
            Python = expected.Python,
            Rule = expected.Rule,
            Target = target,
            Outer = target,
            Position = p,
            Form = argument ? null : StoreForm.Walrus,
        };
    }

    private static IEnumerable<NameCell> TypeBodyStoreCells()
    {
        foreach (var form in Roster.ImageOf(TypeBodyStoreForms).Distinct().OrderBy(f => f))
            foreach (var (p, entry) in TypeBodyStoreHosts.Where(e => e.Value.Excluded == null).OrderBy(e => e.Key))
                foreach (var nesting in entry.Image)
                    foreach (var target in TypeBodyStoreTargets)
                        yield return TypeBodyStoreCell(p, nesting, target, form);
    }

    /// <summary>F1 (verify pass 1; the owner's "Close all six"): each axis of the consumer product is the image of its source, total both ways, with every
    /// exclusion reasoned. The consumer axis's source is the lookup census (<see cref="N6LookupCensus_EverySiteIsAConsumerOrOutWithItsReason"/>).</summary>
    [Fact]
    public void N6ConsumerAxes_AreTheImagesOfTheirSources()
    {
        var problems = new List<string>();
        problems.AddRange(Roster.TotalityProblems("N6Consumers", Enum.GetValues<N6Consumer>(), N6Consumers.Keys));
        foreach (var (consumer, member) in N6Consumers.Where(e => !e.Value.Generated))
            if (string.IsNullOrWhiteSpace(member.Reason))
                problems.Add($"N6Consumers: {consumer} is out with no reason");

        // Outer: total over BindingKind; the generated consumers are exactly the outers' image.
        problems.AddRange(Roster.TotalityProblems("N6ConsumerOuters", Enum.GetValues<BindingKind>(), N6ConsumerOuters.Keys));
        problems.AddRange(Roster.ShapeProblems(N6ConsumerOuters));
        var generated = N6Consumers.Where(e => e.Value.Generated).Select(e => e.Key).ToHashSet();
        var outerImage = Roster.ImageOf(N6ConsumerOuters).Append(N6Consumer.Narrowing).ToHashSet();
        problems.AddRange(Roster.TotalityProblems("N6Consumers generated ← N6ConsumerOuters", generated, outerImage));

        // Nearer: total over LocalKinds' keys, ParameterModifier and LocalTarget, plus "none" and R-SZ's later binding; its image is the whole enum.
        var nearerUniverse = NameResolutionRosters.LocalKinds.Keys.Select(k => $"LocalKinds.{k}")
            .Concat(Enum.GetValues<ParameterModifier>().Select(m => $"ParameterModifier.{m}"))
            .Concat(Enum.GetValues<LocalTarget>().Select(t => $"LocalTarget.{t}"))
            .Append("none").Append("R-SZ: the function between binds the name after the declaring def");
        problems.AddRange(Roster.TotalityProblems("N6NearerSources", nearerUniverse, N6NearerSources.Keys));
        problems.AddRange(Roster.ShapeProblems(N6NearerSources));
        foreach (var (key, entry) in N6NearerSources.Where(e => e.Value.RefinedBy != null))
            if (!N6NearerSources.Keys.Any(k => k.StartsWith(entry.RefinedBy!.TrimEnd('*'), StringComparison.Ordinal)))
                problems.Add($"N6NearerSources: {key} is refined by {entry.RefinedBy}, which has no rows");
        problems.AddRange(Roster.TotalityProblems("N6Nearer ← N6NearerSources", Enum.GetValues<N6Nearer>(), Roster.ImageOf(N6NearerSources)));

        // Narrowing: NarrowingActionKind × polarity, and the store arm.
        var narrowingUniverse = Enum.GetValues<NarrowingActionKind>().SelectMany(k => NarrowingPolarities.Select(p => $"{k} × {p}")).Append("store arm");
        problems.AddRange(Roster.TotalityProblems("N6NarrowingSources", narrowingUniverse, N6NarrowingSources.Keys));
        problems.AddRange(Roster.ShapeProblems(N6NarrowingSources));
        // F-C: the expression route is the image of the ApplyNarrowings call sites; with the statement route it is the whole enum, the routes disjoint.
        problems.AddRange(Roster.TotalityProblems("N6NarrowingRouteSources ← ApplyNarrowings sites", ApplyNarrowingsSites.Value, N6NarrowingRouteSources.Keys));
        problems.AddRange(Roster.ShapeProblems(N6NarrowingRouteSources));
        problems.AddRange(Roster.TotalityProblems("N6Narrowing ← N6NarrowingSources ∪ N6NarrowingRouteSources", Enum.GetValues<N6Narrowing>(),
            Roster.ImageOf(N6NarrowingSources).Concat(Roster.ImageOf(N6NarrowingRouteSources))));
        foreach (var both in Roster.ImageOf(N6NarrowingSources).Intersect(Roster.ImageOf(N6NarrowingRouteSources)))
            problems.Add($"N6Narrowing: {both} is both a statement and an expression narrowing");

        // F-D: the use-form axis is the image of the declared-name walker's Use sections.
        problems.AddRange(Roster.TotalityProblems("N6UseFormSources ← CheckN6DeclaredNameUses' Use sections and the uncovered uses",
            N6UseSites.Value.Distinct().Append(UncoveredForSubscriptReceiver), N6UseFormSources.Keys));
        problems.AddRange(Roster.ShapeProblems(N6UseFormSources));
        problems.AddRange(Roster.TotalityProblems("N6UseForm ← N6UseFormSources", Enum.GetValues<N6UseForm>(), Roster.ImageOf(N6UseFormSources)));
        // Codex 3: the pairs, not only the two sets: a form mapped to a source whose node its program does not hold is red (a swap included).
        foreach (var (source, entry) in N6UseFormSources.Where(e => e.Value.Excluded == null))
            foreach (var form in entry.Image)
                if (N6UseFormPairProblem(source, form) is string pair)
                    problems.Add(pair);

        // Type-body store form: StoreForm, OutSpellings and the argument modifiers.
        var formUniverse = Enum.GetValues<StoreForm>().Select(f => $"StoreForm.{f}")
            .Concat(NameResolutionRosters.OutSpellings.Keys)
            .Concat(Enum.GetValues<ParameterModifier>().Select(m => $"ParameterModifier.{m}"));
        problems.AddRange(Roster.TotalityProblems("TypeBodyStoreForms", formUniverse, TypeBodyStoreForms.Keys));
        problems.AddRange(Roster.ShapeProblems(TypeBodyStoreForms));
        problems.AddRange(Roster.TotalityProblems("N6TypeBodyStoreForm ← TypeBodyStoreForms", Enum.GetValues<N6TypeBodyStoreForm>(), Roster.ImageOf(TypeBodyStoreForms)));
        AssertNoProblems(problems, "every axis of the consumer product is the image of a compiler enumeration or a closed literal set");

        ApplyNarrowingsSites.Value.Should().HaveCount(4, "measured @ 25462ae26: the and / or right operands and the conditional's two branches");
        N6UseSites.Value.Should().HaveCount(14, "measured @ 25462ae26: fourteen Use calls, one per walker section");
    }

    /// <summary>Plan-4f7aad W6: <c>IsDeclaredImportStore</c> exempts one consumer over an import, the declared read, which writes nothing. Read is the only
    /// consumer generated over <see cref="BindingKind.ImportedName"/>, so a second one (a store that writes the source module) is red here until the
    /// exemption is re-read for it. In the pool, every declared consumer cell over an import is a read the predicate exempts, and axis 13's declared import
    /// stores (the positive control: the same family and outer) are still on <see cref="ImportWritesTheSource"/>'s axes.</summary>
    [Fact]
    public void N6Consumers_ReadIsTheOnlyConsumerOverAnImport()
    {
        N6ConsumerOuters[BindingKind.ImportedName].Image.Should().Equal(new[] { N6Consumer.Read },
            "IsDeclaredImportStore's consumer exemption names Read: a consumer over an import that stores writes the source module (ImportWritesTheSource)");

        var imported = GeneratedCells().Where(c => c.Family == Family.Store && c.Outer == BindingKind.ImportedName).ToList();
        var consumers = imported.Where(c => c.Key?.Route == "consumer").ToList();
        consumers.Select(c => c.Key!.Part<N6Consumer>()).Distinct().Should().Equal(new N6Consumer?[] { N6Consumer.Read },
            "the pool's consumer cells over an import are the roster's");
        var declared = consumers.Where(c => c.Tag == SharpyTag.MustRun && c.Rule == "N6").ToList();
        declared.Should().NotBeEmpty("the declared read over an import is generated (global x; print(x))");
        declared.Where(IsDeclaredImportStore).Select(c => c.Id).Should().BeEmpty("a declared read writes nothing");
        imported.Where(c => c.Key?.Route != "consumer").Count(IsDeclaredImportStore).Should().BePositive(
            "positive control: axis 13's declared stores over an import are on ImportWritesTheSource's axes");
    }

    /// <summary>The pool holds the consumer product, written here from literals, not the rosters again: the core values (the stage's first seven consumers,
    /// two module outers and the enclosing local, the nine first nearers, two narrowings) at every holder (the owner's Q3 answer, #2424 comment 7421509157);
    /// every value the closure added at the closure holders, over every value of the other axes. The count is a literal.</summary>
    [Fact]
    public void N6Consumers_ThePoolHoldsTheWholeProduct()
    {
        var problems = new List<string>();
        var pool = GeneratedCells().ToDictionary(c => c.Id, StringComparer.Ordinal);
        var owed = new HashSet<string>(StringComparer.Ordinal);
        void Owe(string id, SharpyTag tag, string rule, string? model = null)
        {
            if (!owed.Add(id))
                problems.Add($"{id} is owed twice");
            if (!pool.TryGetValue(id, out var cell))
                problems.Add($"{id} is owed by the consumer product and is not in the pool");
            else if (cell.Tag != tag || cell.Rule != rule || (model != null && cell.Model != model))
                problems.Add($"{id} is {cell.Tag} under {cell.Rule} modelling '{cell.Model}': the product owes {tag} under {rule}{(model == null ? "" : $" modelling '{model}'")}");
        }

        var holders = new[]
        {
            "FunctionBody", "NestedDefInFunction", "GeneratorBody", "MethodBody", "StaticMethodBody", "InitBody", "AccessorGetBody", "AccessorSetBody",
            "ModuleAccessorBody", "NestedClassMethodBody", "NestedDefInMethod",
        };
        var closure = new[] { "FunctionBody", "MethodBody" };
        var noModifiedParameter = new[] { "GeneratorBody", "AccessorGetBody", "AccessorSetBody", "ModuleAccessorBody" };
        var noParameter = new[] { "AccessorGetBody", "ModuleAccessorBody" };
        var coreConsumers = new[] { "Read", "Call", "Store", "Augmented", "ArgumentAfterStore", "SiblingRead" };
        var addedConsumers = new[] { "Walrus", "RefArgument", "LambdaBodyOperand", "PartialCall" };
        var coreNearers = new[] { "None", "Local", "OtherTypedLocal", "UnassignedLocal", "LocalDef", "LocalConst", "LocalLet", "InParameter" };
        var addedNearers = new[]
        {
            "LocalComputedConst", "Parameter", "ForTarget", "ExceptTarget", "WithTarget", "MatchCapture", "AsPatternCapture", "OutLetTarget", "RefParameter", "OutParameter",
        };
        var calls = new[] { "Call", "LambdaBodyCall", "PartialCall" };
        var moduleOuters = new (string Outer, string[] Consumers)[]
        {
            ("ModuleVar", coreConsumers.Concat(addedConsumers).ToArray()), ("ModuleProperty", coreConsumers.Concat(addedConsumers).ToArray()),
            ("ModuleDef", calls), ("ModuleClass", new[] { "Call" }), ("ModuleStruct", new[] { "Call" }), ("ImportedName", new[] { "Read" }),
        };
        foreach (var (outer, consumers) in moduleOuters)
            foreach (var consumer in consumers)
                foreach (var nearer in coreNearers.Concat(addedNearers))
                {
                    bool core = outer is "ModuleVar" or "ModuleProperty" && coreConsumers.Contains(consumer) && coreNearers.Contains(nearer);
                    foreach (var holder in core ? holders : closure)
                    {
                        if (nearer is "InParameter" or "RefParameter" or "OutParameter" && noModifiedParameter.Contains(holder) || nearer == "Parameter" && noParameter.Contains(holder))
                            continue;
                        string Id(string mark) => $"store/consumer/{consumer}/outer={outer}/{nearer}/{holder}/{mark}";
                        // The declared half: the declared binding answers, past every nearer binding.
                        if (consumer == "SiblingRead")
                        {
                            if (nearer != "LocalDef")
                                Owe(Id("global"), nearer == "UnassignedLocal" ? SharpyTag.MustRefuse : SharpyTag.MustRun,
                                    nearer switch { "None" => "N6", "UnassignedLocal" => "N5", _ => "N1-innermost" });
                        }
                        else if (consumer is "ArgumentAfterStore" or "RefArgument" && outer == "ModuleProperty")
                            Owe(Id("global"), SharpyTag.MustRefuse, "kind:SPY0389");
                        // The owner (#2424 comment 7430743614): `global` over a module class, struct or def is refused (SPY0623).
                        else if (outer is "ModuleDef" or "ModuleClass" or "ModuleStruct")
                            Owe(Id("global"), SharpyTag.MustRefuse, "N6-declaration");
                        else
                            Owe(Id("global"), SharpyTag.MustRun, "N6", (consumer, outer) switch
                            {
                                ("Read", "ImportedName") => "3.141592653589793\n3.141592653589793",
                                ("Read", _) => "5\n5",
                                ("Call" or "PartialCall", _) => "2\n2",
                                ("LambdaBodyOperand", _) => "6\n5",
                                ("Augmented", _) => "7\n7",
                                _ => "15\n15",
                            });
                        // The undeclared half, the positive control: the nearer binding answers.
                        if (consumer == "Read" && nearer != "LocalDef" || consumer == "Call" && outer is not ("ModuleClass" or "ModuleStruct") && nearer is "None" or "Local" or "LocalDef")
                            Owe(Id("no-decl"), nearer == "UnassignedLocal" ? SharpyTag.MustRefuse : SharpyTag.MustRun,
                                nearer switch { "None" => "N1", "UnassignedLocal" => "N5", _ => "N1-innermost" });
                    }
                }

        var enclosingConsumers = new[] { "Read", "Call", "Store", "Augmented", "ArgumentAfterStore" }.Concat(addedConsumers).ToArray();
        foreach (var (kind, consumers) in new[] { ("EnclosingLocal", enclosingConsumers), ("Parameter", enclosingConsumers), ("LocalDef", calls) })
            foreach (var consumer in consumers)
                foreach (var holder in kind == "EnclosingLocal" && coreConsumers.Contains(consumer) ? holders : closure)
                {
                    Owe($"store/consumer/{consumer}/outer={kind}/None/BoundBefore/{holder}/nonlocal", SharpyTag.MustRun, "N6");
                    if (kind != "Parameter")
                        Owe($"store/consumer/{consumer}/outer={kind}/None/BoundAfter/{holder}/nonlocal", SharpyTag.MustRefuse, "N6-declaration");
                    Owe($"store/consumer/{consumer}/outer={kind}/LaterLocal/BoundBefore/{holder}/nonlocal", SharpyTag.MustRefuse, "N6-declaration");
                }

        var narrowings = new[] { "IsNotNone", "Store", "IsNoneElse", "IsNoneReturn", "IsInstance", "NotIsInstanceElse", "NotIsInstanceReturn" };
        foreach (var (outer, mark) in new[] { ("ModuleVar", "global"), ("ModuleProperty", "global"), ("EnclosingLocal", "nonlocal") })
            foreach (var narrowing in narrowings)
                foreach (var position in new[] { "DeclaredBefore", "DeclaredAfter" })
                {
                    bool core = narrowing == "IsNotNone" && position == "DeclaredBefore"
                        || narrowing == "Store" && position == (outer == "EnclosingLocal" ? "DeclaredAfter" : "DeclaredBefore");
                    foreach (var holder in core ? holders : closure)
                        Owe($"store/consumer/Narrowing/outer={outer}/{narrowing}/{position}/{holder}/{mark}", SharpyTag.MustRun, "R-TA", "None");
                }
        // R-TA's positive control (M3): a binding no function declares narrows.
        foreach (var narrowing in narrowings)
            foreach (var holder in closure)
                Owe($"store/consumer/Narrowing/outer=LocalVar/{narrowing}/{holder}/control", SharpyTag.MustRun, "R-TA", "4");
        // F-C: the expression route at the closure holders; under `nonlocal` the declaring def precedes the reader.
        var routes = new[] { "AndRight", "OrRight", "TernaryThen", "TernaryElse" };
        foreach (var (outer, mark) in new[] { ("ModuleVar", "global"), ("ModuleProperty", "global"), ("EnclosingLocal", "nonlocal") })
            foreach (var narrowing in routes)
                foreach (var position in outer == "EnclosingLocal" ? new[] { "DeclaredBefore" } : new[] { "DeclaredBefore", "DeclaredAfter" })
                    foreach (var holder in closure)
                        Owe($"store/consumer/Narrowing/outer={outer}/{narrowing}/{position}/{holder}/{mark}", SharpyTag.MustRun, "R-TA", "None\nTrue");
        foreach (var narrowing in routes)
            foreach (var holder in closure)
                Owe($"store/consumer/Narrowing/outer=LocalVar/{narrowing}/{holder}/control", SharpyTag.MustRun, "R-TA", "4\nTrue");

        foreach (var id in pool.Keys.Where(id => id.StartsWith("store/consumer/", StringComparison.Ordinal) && !owed.Contains(id)))
            problems.Add($"{id} is in the pool and the consumer product does not owe it");

        // D8: CPython 3.15.2's table (measured): above or between declarations is its SyntaxError, after an adjacent repeat it runs.
        int positions = 0;
        foreach (var form in new[] { "Read", "Store", "Augmented", "SubscriptStore", "ForSubscriptTarget", "Walrus" })
            foreach (var position in new[] { "AboveDeclaration", "BetweenDeclarations", "AdjacentRepeat" })
                foreach (var keyword in new[] { "global", "nonlocal" })
                    foreach (var holder in closure)
                    {
                        var id = $"store/declaration-position/{form}/{position}/{holder}/{keyword}";
                        positions++;
                        if (!pool.TryGetValue(id, out var cell))
                            problems.Add($"{id} is owed by D8 and is not in the pool");
                        else if (position == "AdjacentRepeat" ? cell.Tag != SharpyTag.MustRun || cell.Rule != "N6" : cell.Tag != SharpyTag.MustRefuse || cell.Rule != "N6-declaration")
                            problems.Add($"{id} is {cell.Tag} under {cell.Rule}");
                    }
        if (pool.Keys.Count(id => id.StartsWith("store/declaration-position/", StringComparison.Ordinal)) != positions)
            problems.Add("the pool holds a declaration-position cell D8 does not owe");
        AssertNoProblems(problems, "every consumer of a declared name is generated over every outer, nearer binding, holder and declaration, or is out with its reason");

        positions.Should().Be(6 * 3 * 2 * 2);
        // Module core, per holder: 6 consumers × 2 outers × 8 nearers declared, less SiblingRead × LocalDef; undeclared Read (7) and Call (3); four holders
        // hold no `in` parameter (6 × 2 declared, 2 undeclared Read). Enclosing core: 5 consumers × 3 orders. Narrowing core: 3 outers × 2.
        owed.Should().HaveCount(
            /* module core */ 11 * (6 * 2 * 8 - 2 + 2 * 7 + 2 * 3) - 4 * (6 * 2 + 2)
            /* module closure, per closure holder */ + 2 * ModuleClosurePerHolder()
            /* enclosing core */ + 11 * 5 * 3
            /* enclosing closure */ + 2 * (4 * 3 + 9 * 2 + 3 * 3)
            /* narrowing */ + 11 * 3 * 2 + 2 * (3 * 7 * 2 - 3 * 2)
            /* narrowing control */ + 2 * 7
            /* expression-route narrowing (F-C): 4 routes × (2 module outers × 2 positions + the enclosing local), and its control */ + 2 * 4 * (2 * 2 + 1) + 2 * 4);

        static int ModuleClosurePerHolder()
        {
            // ModuleVar and ModuleProperty: the core consumers over the 10 added nearers (declared 6 × 10 less none; undeclared Read 10, Call 0), the added
            // consumers over all 18 nearers declared (4 × 18), undeclared none. W5 added two (the `ref` and `out` parameters).
            int varOrProperty = 6 * 10 + 10 + 4 * 18;
            // ModuleDef: 3 call consumers × 18 declared, undeclared Call over None, Local, LocalDef. ModuleClass / ModuleStruct: Call × 18 declared.
            // ImportedName: Read × 18 declared, undeclared over 17 (no LocalDef).
            return 2 * varOrProperty + (3 * 18 + 3) + 2 * 18 + (18 + 17);
        }
    }

    /// <summary>The review's R3: a consumer cell can fail only if reading the wrong binding prints another value. Over every nearer binding that holds a value, the
    /// holder's binding and the declared one print differently: SiblingRead's sibling (the holder's value against the module's just-stored
    /// <see cref="SiblingStoredValue"/>), a declared read and a declared call (the module's value against the holder's).</summary>
    [Fact]
    public void N6Consumers_AWrongBindingPrintsADifferentValue()
    {
        var problems = new List<string>();
        foreach (var nearer in Enum.GetValues<N6Nearer>().Where(n => n is not (N6Nearer.None or N6Nearer.UnassignedLocal or N6Nearer.LaterLocal)))
        {
            if (nearer != N6Nearer.LocalDef && NearerPrints(nearer, SiblingStoredValue, N6Callee.Value) == SiblingStoredValue)
                problems.Add($"SiblingRead over {nearer}: the holder's binding and the module's stored value both print {SiblingStoredValue}");
            foreach (var outer in new[] { BindingKind.ModuleVar, BindingKind.ModuleProperty })
                foreach (var consumer in new[] { N6Consumer.Read, N6Consumer.LambdaBodyOperand, N6Consumer.Call })
                {
                    var callee = CalleeOf(consumer);
                    if (callee == N6Callee.Value && nearer == N6Nearer.LocalDef)
                        continue;
                    var moduleValue = ModuleOuterOf(outer, consumer).Value;
                    if (NearerPrints(nearer, moduleValue, callee) == moduleValue)
                        problems.Add($"{consumer} over {outer} past {nearer}: the declared and the holder's binding both print {moduleValue}");
                }
        }
        AssertNoProblems(problems, "a consumer that reads the wrong binding prints a different value");
    }

    /// <summary>
    /// R-SY's hosts: <see cref="TypeBodyStoreHosts"/> and the store axis's <see cref="NameResolutionRosters.StoreBodies"/> partition <see cref="ReadPosition"/>, every
    /// position a store can come from is generated or out with its reason, and the pool holds host × nesting × target × form, written here from literals: R-SY's
    /// refusal, N6's in a lambda, SPY0389's for a property passed as an argument. The count is a literal.
    /// </summary>
    [Fact]
    public void TypeBodyStoreHosts_AreTotalOverTheReadPositions()
    {
        var problems = Roster.TotalityProblems("TypeBodyStoreHosts",
            Enum.GetValues<ReadPosition>().Except(NameResolutionRosters.StoreBodies.Keys), TypeBodyStoreHosts.Keys).ToList();
        problems.AddRange(Roster.ShapeProblems(TypeBodyStoreHosts));
        foreach (var p in NameResolutionRosters.StoreBodies.Keys.Intersect(TypeBodyStoreHosts.Keys))
            problems.Add($"TypeBodyStoreHosts: {p} is a body of the store axis too");

        var pool = GeneratedCells().ToDictionary(c => c.Id, StringComparer.Ordinal);
        var owed = new HashSet<string>(StringComparer.Ordinal);
        var nested = new[] { "StaticInitializer", "InstanceFieldInitializer" };
        var direct = new[]
        {
            "StaticInitializer", "InstanceFieldInitializer", "DataclassFieldInitializer", "DataclassInitFieldInitializer", "StructFieldInitializer",
            "StructInitFieldInitializer", "ConstInitializer", "StaticPropertyDefault", "InstancePropertyDefault", "ParameterDefault", "EnumMemberValue",
        };
        var ids = direct.Select(p => (Stem: $"store/type-body-store/{p}", Rule: "R-SY"))
            .Concat(nested.SelectMany(p => new[]
            {
                (Stem: $"store/type-body-store/{p}/ComprehensionIterable", Rule: "R-SY"),
                (Stem: $"store/type-body-store/{p}/ComprehensionElement", Rule: "R-SY"),
                (Stem: $"store/type-body-store/{p}/Lambda", Rule: "N6"),
            }));
        foreach (var (stem, rule) in ids)
            foreach (var form in new[] { "", "/OutArgument", "/RefArgument" })
                foreach (var target in new[] { "ModuleVar", "ModuleProperty" })
                {
                    var id = $"{stem}{form}/outer={target}";
                    var owes = form != "" && target == "ModuleProperty" ? "kind:SPY0389" : rule;
                    owed.Add(id);
                    if (!pool.TryGetValue(id, out var cell))
                        problems.Add($"{id} is owed by R-SY's hosts and is not in the pool");
                    else if (cell.Tag != SharpyTag.MustRefuse || cell.Rule != owes)
                        problems.Add($"{id} is {cell.Tag} under {cell.Rule}: the host owes MustRefuse under {owes}");
                }
        foreach (var id in pool.Keys.Where(id => id.StartsWith("store/type-body-store/", StringComparison.Ordinal) && !owed.Contains(id)))
            problems.Add($"{id} is in the pool and no host of R-SY owes it");
        AssertNoProblems(problems, "every position a store can come from is a store body, an initializer R-SY refuses, or out with its reason");

        TypeBodyStoreHosts.Where(e => e.Value.Excluded != null).Select(e => e.Key).Should().BeEquivalentTo(new[]
        {
            ReadPosition.ComprehensionIterable, ReadPosition.ComprehensionElement, ReadPosition.ModuleInitializer,
            ReadPosition.ModulePropertyInitializer, ReadPosition.TypeAliasTarget, ReadPosition.BaseList,
        });
        owed.Should().HaveCount((11 + 2 * 3) * 3 * 2);
    }
}
