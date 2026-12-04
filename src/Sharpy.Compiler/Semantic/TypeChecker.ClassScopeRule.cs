using System.Collections.Immutable;
using System.Diagnostics;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Shared;
using Sharpy.Compiler.Text;

// A switch over ClassBodyReadPosition in this file names every position and has no default arm (plan-777361 D4), so a
// position the enum gains is CS8509 here, an error under warnings-as-errors, until its arm is written. CS8524 is the same
// check for an UNNAMED value (a cast integer), which no classifier produces.
#pragma warning disable CS8524

namespace Sharpy.Compiler.Semantic;

/// <summary>
/// TypeChecker partial class: the consumers of Python's class-scope rule (#1786, R-Y; #1803, R-AA).
/// </summary>
/// <remarks>
/// The rule itself lives in <see cref="Scope.ResolveName"/>: a variable declared in a class or
/// struct body is not bound by its bare name from inside a function-like scope nested in that body.
/// This file holds what the type checker does with the crossing the walk reports — one description
/// of the member, one refusal for every STORE form, one steer for the READ — so a sixth store form
/// cannot arrive with its own wording or, as the walrus and tuple-element forms did, with no
/// refusal at all. R-AA (#1803) made the description the ONE membership predicate for both sides:
/// a name is a member of the enclosing type whether its body declares it or a base's does, and
/// whether it is a field or a property, so the store refusal and the read steer cannot disagree
/// about which names are members. The predicate lives in <see cref="TypeBodyMembership"/>, which
/// <c>ConstantPositionValidator</c> asks too.
/// <para>
/// P21h D8 (R-JJ, #2384) adds the class-body READ from a position that is not a method body: a
/// field initializer, a property default, a <c>const</c> initializer, a parameter default. One
/// classifier (<see cref="ClassifyClassBodyReadPosition"/>), one admission table
/// (<see cref="ClassBodyReadAdmits"/>, the measured C# rule) and one steer per position
/// (<see cref="DescribeClassBodySiblingRefusal"/>), reached from <c>CheckIdentifier</c> through
/// <see cref="TryResolveClassBodySiblingRead"/>.
/// </para>
/// </remarks>
internal partial class TypeChecker
{
    /// <summary>
    /// The syntactic form of a bare store, used only to name the write in the refusal.
    /// </summary>
    private enum BareStoreForm
    {
        Plain,
        Augmented,
        Walrus,
        TupleElement,
        CoalesceAssign,
    }

    /// <summary>
    /// Describes the enclosing-type member a bare name denotes, or null when it denotes none. This
    /// is the ONE membership predicate: the store refusal and the read steer both ask it, so the
    /// set of names one side treats as members is the set the other side does (R-AA, #1803).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The scope walk answers WHETHER a bare name is a member the reader cannot reach; the owning
    /// TYPE SYMBOL answers what kind of member it is. Both are needed, and neither alone is
    /// enough. The walk sees only what a class body's scope holds, and the symbols the checker
    /// re-declares there carry no <c>@static</c> — so a static field read through the crossing
    /// would be steered to <c>self.count</c>, which does not compile. The type symbol sees
    /// <c>@static</c>, <c>const</c>, INHERITED fields and properties (properties live on the type,
    /// never in the class scope) — but not which of them a bare name at this point could have
    /// reached.
    /// </para>
    /// <para>
    /// Owners are tried innermost first: the enclosing type and its bases (whose instance members
    /// <c>self.</c> reaches), then the outer type whose body the walk crossed — a nested class's
    /// method naming the OUTER class's instance field, where neither <c>self.v</c> nor
    /// <c>Outer.v</c> compiles and the honest answer is the explanation with no steer.
    /// </para>
    /// </remarks>
    private TypeBodyMember? DescribeCrossedClassMember(string name)
    {
        var resolution = _symbolTable.Resolve(name);

        // The name binds. Whether it ALSO crossed a class member is the emitter's problem
        // (SemanticInfo.SetModuleAccessCrossesClassMember), not a diagnostic.
        if (resolution.Bound != null)
            return null;

        if (TypeBodyMembership.FindMember(_currentClass, name, SelfIsInScope()) is { } own)
            return own;

        if (resolution.CrossedMemberOwner is { } ownerName
            && _symbolTable.LookupType(ownerName) is { } ownerType
            && TypeBodyMembership.DescribeMemberOf(ownerType, name, reachableThroughSelf: false, isInherited: false)
                is { } outer)
        {
            return outer;
        }

        // The walk crossed a class-body name no type symbol claims (a synthesized member, or a
        // type whose symbol is not reachable by name from here). Say what happened; offer nothing,
        // because nothing is known to compile.
        return resolution.CrossedMember == null
            ? null
            : new TypeBodyMember(
                name, resolution.CrossedMemberOwner ?? "the enclosing type", TypeBodyMemberKind.Field,
                IsConstant: false, IsStatic: false, ReachableThroughSelf: false,
                IsInherited: false, CSharpName: name, Symbol: resolution.CrossedMember,
                Type: SemanticType.Unknown);
    }

    /// <summary>
    /// Whether a <c>self</c> parameter is bound in the current scope chain. Asked of the chain
    /// rather than of a "is this a static method" flag so every host answers for itself — a lambda
    /// inside an instance method has one, a lambda in a class-field initializer does not.
    /// </summary>
    private bool SelfIsInScope()
        => _symbolTable.Lookup(PythonNames.Self, searchParents: true) is VariableSymbol;

    /// <summary>
    /// Records the module-shadow crossing for <paramref name="node"/> when the bare
    /// <paramref name="name"/> reaches a MODULE-level variable past a class or struct body that
    /// declares the same name (#1786, R-Y).
    /// </summary>
    /// <remarks>
    /// The binding is correct — Python resolves the module variable too, and Sharpy's
    /// write-through rule (variable_scoping.md, Write-Through Assignment) makes a bare store reach
    /// that same module slot. The EMISSION is not: a bare name in the generated C# method body
    /// binds the field, so a read printed the field's value and a store wrote the field's storage.
    /// ONE recording point for every position — the read, all four store forms — because the
    /// emitter needs the same qualification at each of them and a position that forgets to record
    /// is silently wrong rather than loud.
    /// </remarks>
    private void RecordModuleAccessCrossingClassMember(string name, Expression node)
    {
        if (_symbolTable.Resolve(name) is
            { Bound: VariableSymbol, CrossedMember: not null, DeclaringScope: { } declaringScope }
            && SymbolTable.ClassifyScope(declaringScope.Name) == SymbolTable.ScopeKind.Module)
        {
            _semanticInfo.SetModuleAccessCrossesClassMember(node);
        }
    }

    /// <summary>
    /// The C# position a bare class-body read lands in (P21h D8, R-JJ): what C# resolves there is
    /// what Sharpy resolves there (<see cref="ClassBodyReadAdmits"/>).
    /// </summary>
    private enum ClassBodyReadPosition
    {
        /// <summary>A method, accessor, observer or nested <c>def</c> body: no sibling by bare name (#1786, R-Y).</summary>
        MethodBody,

        /// <summary>The body of a lambda that stands in a class-level initializer, default or argument, with no method
        /// between it and the type body: no sibling by bare name (plan-777361 D4, N1). Its parameter defaults are not its
        /// body: they are the position the lambda stands in (owner's ruling 19).</summary>
        LambdaBody,

        /// <summary>The body of a comprehension that stands in a class-level initializer, default or argument — all of it
        /// but its first iterable, which python evaluates where the comprehension stands: no sibling by bare name
        /// (plan-777361 D4, N1).</summary>
        ComprehensionBody,

        /// <summary>A nested type's body, read from for a member of a type that encloses it: no enclosing type's member by
        /// bare name, as python's class bodies do not nest (plan-777361 D4, R-KG). Never the position of a member of the
        /// nested type itself, which its own body reads by the class-body rule (D3).</summary>
        NestedTypeBody,

        /// <summary>A plain class's instance field initializer, or an instance property's default in
        /// any host — a C# instance initializer (CS0236 for an instance member).</summary>
        InstanceInitializer,

        /// <summary>A <c>@static</c> field's initializer or a <c>@static</c> property's default — a C#
        /// static initializer.</summary>
        StaticInitializer,

        /// <summary>A <c>const</c> member's initializer. One that is not a compile-time constant is
        /// emitted <c>static readonly</c> (<c>ConstEligibility</c>), so it is a C# static initializer
        /// too; one that is, reads only constants anyway.</summary>
        ConstInitializer,

        /// <summary>A method's parameter default, or an instance FIELD's initializer in a struct or a
        /// <c>@dataclass</c> whose constructor is synthesized — that initializer is the synthesized
        /// constructor's parameter default (CS1736 for anything but a constant).</summary>
        ParameterDefault,
    }

    /// <summary>The declaring slot a refusal names; the position alone does not say whether an
    /// instance initializer is a field's or a property's.</summary>
    private enum ClassBodyReadSlot
    {
        Body,
        Field,
        Property,
        Const,
        Parameter,
        SynthesizedConstructorField,

        /// <summary>A bracket attribute's argument on a member of the type body (plan-777361 D8): a C# attribute
        /// argument, a constant position as a parameter default is.</summary>
        AttributeArgument,
    }

    /// <summary>
    /// The declaration a class-body read sits in: its classified position, its slot, its name (the
    /// field, property or parameter a steer assigns), and the type-body statement that declares it
    /// (the field, the property half, the method whose signature holds the default) — what the order
    /// rule compares a sibling's declaration against (D3).
    /// </summary>
    private readonly record struct ClassBodyReader(
        ClassBodyReadPosition Position, ClassBodyReadSlot Slot, string Name, Node? Declaration);

    private static readonly ClassBodyReader MethodBodyReader =
        new(ClassBodyReadPosition.MethodBody, ClassBodyReadSlot.Body, string.Empty, Declaration: null);

    /// <summary>
    /// The body of the type the checker is checking (class, struct, interface or union), set beside
    /// <see cref="_currentClass"/>: where the order rule finds a sibling's declaration (D3).
    /// </summary>
    private ImmutableArray<Statement> _currentTypeBody;

    /// <summary>
    /// The class-body declaration whose initializer, default or parameter default is being checked,
    /// set around exactly that check: a field's or const's initializer (<c>CheckVariableDeclaration</c>,
    /// under its <c>initializer:</c> scope), a property's default (<c>CheckClassProperty</c>) and an
    /// eager parameter default (<c>RegisterFunctionParameters</c>). A property default and a
    /// parameter default are checked under the CLASS scope — no <c>initializer:</c> scope is pushed
    /// for either — so this is the ONLY input that tells them apart from any other class-body
    /// expression.
    /// </summary>
    private ClassBodyReader? _initializerOwner;

    /// <summary>
    /// The reader of a field or const initializer in the current type body. The host route is the
    /// one fact the position does not carry by itself: an instance field of a struct or a
    /// <c>@dataclass</c> with no explicit <c>__init__</c> is emitted as the synthesized
    /// constructor's PARAMETER DEFAULT (<c>StructConstructorRoster</c>,
    /// <c>IsSynthesizedConstructorField</c>), so it reads what a parameter default reads; the same
    /// predicate <c>ConstantPositionValidator</c> validates that slot by. Everything else classifies
    /// by position alone.
    /// </summary>
    private ClassBodyReader FieldInitializerReader(VariableDeclaration varDecl, TypeSymbol owner)
    {
        if (varDecl.IsConst)
            return new(ClassBodyReadPosition.ConstInitializer, ClassBodyReadSlot.Const, varDecl.Name, varDecl);
        if (!MemberClassification.IsInstanceField(varDecl))
            return new(ClassBodyReadPosition.StaticInitializer, ClassBodyReadSlot.Field, varDecl.Name, varDecl);

        // An explicit __init__ suppresses both syntheses; then the field keeps its own initializer.
        // NameResolver puts a declared __init__ in Methods; DataclassSynthesis adds its synthesized
        // one to Constructors only.
        bool synthesizedConstructorOwnsDefault = (owner.TypeKind == TypeKind.Struct || owner.IsDataclass)
            && !owner.Methods.Any(m => m.Name == DunderNames.Init);
        return synthesizedConstructorOwnsDefault
            ? new(ClassBodyReadPosition.ParameterDefault, ClassBodyReadSlot.SynthesizedConstructorField, varDecl.Name, varDecl)
            : new(ClassBodyReadPosition.InstanceInitializer, ClassBodyReadSlot.Field, varDecl.Name, varDecl);
    }

    /// <summary>The reader of a class property's default: instance or <c>@static</c> by the
    /// declaration's own decorator, a C# property initializer in every host (#1938).</summary>
    private static ClassBodyReader PropertyDefaultReader(PropertyDef propDef)
        => new(propDef.Decorators.Any(d => d.Name == DecoratorNames.Static)
                ? ClassBodyReadPosition.StaticInitializer
                : ClassBodyReadPosition.InstanceInitializer,
            ClassBodyReadSlot.Property, propDef.Name, propDef);

    /// <summary>The reader of an eager parameter default; its declaration is the method, whose
    /// signature is evaluated where the method is declared.</summary>
    private static ClassBodyReader ParameterDefaultReader(Parameter param, FunctionDef function)
        => new(ClassBodyReadPosition.ParameterDefault, ClassBodyReadSlot.Parameter, param.Name, function);

    /// <summary>The reader of a bracket attribute's argument on a member of the type body (plan-777361 D8): a C#
    /// constant position, read where the member is declared, so its declaration is the member. C# resolves there what
    /// it resolves in a parameter default: a <c>const</c>, and a <c>@static</c> member the constant position then
    /// refuses.</summary>
    private static ClassBodyReader AttributeArgumentReader(Statement member)
        => new(ClassBodyReadPosition.ParameterDefault, ClassBodyReadSlot.AttributeArgument, string.Empty, member);

    /// <summary>
    /// The ONE position classifier (D8; plan-777361 D4): every scope between the read and the innermost type body is
    /// classified, with no default arm. A function-like scope other than a lambda is a method body, which decides at
    /// once; a lambda's body and a comprehension's body (<see cref="Scope.IsComprehensionBody"/>) are bodies of their
    /// own, a lambda outranking a comprehension it holds or stands in; a block or a transparent scope is no boundary.
    /// With no body between them, an <c>initializer:</c> scope or the type body itself is the declaration
    /// <see cref="_initializerOwner"/> names. Null for any other class-body expression (a decorator argument), outside
    /// a type, and for a scope no family claims (<c>ScopeKindRosterTests</c> is what goes red for one). The nested
    /// type's body is the position of a read of an ENCLOSING type's member (<see cref="NestedTypeBodyReader"/>, decided by
    /// <see cref="ResolveBodyRead"/>), never of the reader type's own.
    /// </summary>
    private ClassBodyReader? ClassifyClassBodyReadPosition()
    {
        // The body between the read and the type body, if any: a lambda's outranks a comprehension's.
        ClassBodyReader? body = null;
        for (var scope = _symbolTable.CurrentScope; scope != null; scope = scope.Parent)
        {
            switch (scope.Kind)
            {
                case SymbolTable.ScopeKind.Block:
                    if (scope.IsComprehensionBody && body != LambdaBodyReader)
                        body = ComprehensionBodyReader;
                    continue;
                case SymbolTable.ScopeKind.Transparent:
                    continue;
                case SymbolTable.ScopeKind.FunctionLike when scope.Name == LambdaScopeName:
                    body = LambdaBodyReader;
                    continue;
                case SymbolTable.ScopeKind.FunctionLike:
                    return MethodBodyReader;
                case SymbolTable.ScopeKind.InitializerHost:
                    Debug.Assert(_currentClass == null || _initializerOwner != null,
                        "an initializer: scope inside a type body is pushed only by CheckVariableDeclaration, "
                        + "which names its owner — a new push site must name one too");
                    return body ?? _initializerOwner;
                case SymbolTable.ScopeKind.TypeBody:
                    return body ?? _initializerOwner;
                case SymbolTable.ScopeKind.Module:
                    return null;
                case null:
                    return null;
            }
        }

        return null;
    }

    /// <summary>The scope name <see cref="CheckLambda"/> enters, which <see cref="SymbolTable.ClassifyScope"/> classifies
    /// function-like.</summary>
    private const string LambdaScopeName = "lambda";

    /// <summary>The reader of a read from a lambda's body in a class-level initializer (plan-777361 D4).</summary>
    private static readonly ClassBodyReader LambdaBodyReader =
        new(ClassBodyReadPosition.LambdaBody, ClassBodyReadSlot.Body, string.Empty, Declaration: null);

    /// <summary>The reader of a read from a comprehension's body (all of it but its first iterable) in a class-level
    /// initializer (plan-777361 D4).</summary>
    private static readonly ClassBodyReader ComprehensionBodyReader =
        new(ClassBodyReadPosition.ComprehensionBody, ClassBodyReadSlot.Body, string.Empty, Declaration: null);

    /// <summary>The reader of a read from a nested type's body for a member of a type that encloses it (plan-777361 D4).</summary>
    private static readonly ClassBodyReader NestedTypeBodyReader =
        new(ClassBodyReadPosition.NestedTypeBody, ClassBodyReadSlot.Body, string.Empty, Declaration: null);

    /// <summary>Whether a position is a body that does not see the type body's names by bare name: the walk
    /// (<see cref="Scope.ResolveName"/>) crosses the type body from it, so what it bound is the read's (R-Y).</summary>
    private static bool IsBodyPosition(ClassBodyReadPosition position) => position switch
    {
        ClassBodyReadPosition.MethodBody => true,
        ClassBodyReadPosition.LambdaBody => true,
        ClassBodyReadPosition.ComprehensionBody => true,
        ClassBodyReadPosition.NestedTypeBody => true,
        ClassBodyReadPosition.InstanceInitializer => false,
        ClassBodyReadPosition.StaticInitializer => false,
        ClassBodyReadPosition.ConstInitializer => false,
        ClassBodyReadPosition.ParameterDefault => false,
    };

    /// <summary>
    /// The ONE admission table (D8): the measured C# rule. An instance, static or const initializer
    /// resolves a <c>const</c> and a <c>@static</c> field, property or method; a parameter default
    /// only a <c>const</c> (CS1736 for the rest); a method body nothing (#1786).
    /// </summary>
    private static bool ClassBodyReadAdmits(ClassBodyReadPosition position, TypeBodyMember member)
        => position switch
        {
            ClassBodyReadPosition.InstanceInitializer
                or ClassBodyReadPosition.StaticInitializer
                or ClassBodyReadPosition.ConstInitializer =>
                member.IsConstant || (member.IsStatic && member.Kind != TypeBodyMemberKind.Event),
            ClassBodyReadPosition.ParameterDefault => member.IsConstant,
            _ => false,
        };

    /// <summary>
    /// Resolves a bare read by the position it sits in, in or under a type body (P21h D8; plan-777361 D3, D4), or
    /// returns null when the read is not one — outside a type, or a name a scope INSIDE the position binds (a
    /// comprehension variable, a lambda parameter).
    /// <list type="bullet">
    /// <item>A body between the read and the type body — a method's, a lambda's, a comprehension's (D4): the walk
    /// crossed the type body, so what it bound is the read's (R-Y), and a member it would have found is one SPY0200
    /// naming the body (<see cref="ResolveBodyRead"/>).</item>
    /// <item>A name no member of this type declares: a nested type's body reading an enclosing type's member, decided
    /// as a body read (<see cref="NestedTypeBodyReader"/>).</item>
    /// <item>A member this type body declares: the class-body rule (plan-777361 D3,
    /// <see cref="ResolveClassBodySiblingRead"/>) — N2's SPY0619 at or after the reader under an outer
    /// binding; otherwise the member, where the position reaches its level (a <c>@static</c> member in a
    /// parameter default binds for SPY0401 to judge); otherwise ONE SPY0200 whose steer names the position,
    /// marked as error recovery so nothing downstream reports the read again.</item>
    /// <item>An inherited member: owner ruling R1 (b).</item>
    /// </list>
    /// </summary>
    private SemanticType? TryResolveClassBodySiblingRead(Identifier id, Symbol? bound)
    {
        if (ClassifyClassBodyReadPosition() is not { } reader)
            return null;

        // A body between the read and the type body — a method's, a lambda's, a comprehension's (plan-777361 D4): the
        // walk crossed the type body, so what it bound is the read's (R-Y), and a member it would have found is one
        // SPY0200 naming the body. The crossing needs no enclosing-type symbol of its own: the walk names the type whose
        // body it crossed (DescribeCrossedClassMember).
        if (IsBodyPosition(reader.Position))
            return ResolveBodyRead(id, bound, reader);

        if (_currentClass == null)
            return null;

        // A name a scope INSIDE the position binds — a comprehension variable, a lambda parameter of
        // the initializer — keeps its own meaning. Any other binding (the type body's own, a module
        // variable, an outer type's member) is decided against a member of this type of the same name
        // by the class-body rule (D3): an earlier member outranks it, a member at or after the reader is
        // N2's refusal. Method bodies keep the class-scope rule (#1786): the walk there never binds the
        // type body.
        if (bound != null && IsBoundInsideTheReadPosition(id.Name, bound))
            return null;

        if (TypeBodyMembership.FindMember(_currentClass, id.Name, reachableThroughSelf: true) is not { } member)
            return ResolveBodyRead(id, bound, NestedTypeBodyReader);

        // An INHERITED member is never read by bare name outside a method (owner ruling R1 (b),
        // 2026-10-29): the class-body rule (D3) decides only the members THIS type body declares. Under an outer binding of the name the outer binding is what the read finds,
        // as python3 and 9aae96977 read it (`unit = 9` at module level, `Base` declaring
        // `@static unit = 3`, `class Child(Base): a: int = unit` prints 9). With no outer binding the
        // read is ONE SPY0200 naming the position and the declaring class — never an admission, and
        // never SPY0401 beside it (the refusal is error recovery, which ConstantPositionValidator
        // skips). An inherited instance member keeps the kind refusal below, whose steer is 'self.'.
        if (member.IsInherited)
        {
            if (bound != null)
                return null;
            if (member.IsStatic || member.IsConstant)
            {
                AddError(DescribeInheritedMemberRefusal(reader, member, id),
                    id.LineStart, id.ColumnStart,
                    code: DiagnosticCodes.Semantic.UndefinedVariable,
                    span: id.Span);
                MarkExpressionAsErrorRecovery(id,
                    ErrorRecoveryReason.AlreadyReported(
                        "an inherited member read by bare name outside a method (SPY0200, owner ruling R1 (b))"));
                return SemanticType.Unknown;
            }
        }

        if (!ResolveClassBodySiblingRead(id, reader, member))
            return SemanticType.Unknown;

        // A nested type the rule admits is the type the walk bound (C#'s nested-type binding, Q-T5 (a)): the
        // ordinary path types a type reference and records it as one, so nothing here re-spells it.
        if (member.Kind == TypeBodyMemberKind.NestedType)
            return null;

        // The emitter writes the member's C# name bare — what C# resolves in this position — rather
        // than looking up a local the read does not have (SemanticInfo.MergeFrom carries it to the
        // project's merged info).
        _semanticInfo.SetClassBodySiblingRead(id, new ClassBodySiblingRead(member.OwnerName, member.CSharpName));

        SemanticType type;
        switch (member.Symbol)
        {
            case VariableSymbol field:
                // The binding the type body made, when it made one (the symbol every other read of
                // the field records); the type's own field symbol for a forward read, and for a read
                // whose name an outer binding also holds — an earlier member outranks it (D3).
                var fieldSymbol = bound is VariableSymbol typeBodyBinding && IsBoundInTypeBody(id.Name, bound)
                    ? typeBodyBinding
                    : field;
                _semanticInfo.SetIdentifierSymbol(id, fieldSymbol);
                type = GetVariableType(fieldSymbol);
                // A forward read of an unannotated member finds no typed binding yet: the member's own symbol is the
                // one its first read checks (plan-777361 D2), and that check types the declaration's binding, which
                // is the type an earlier read finds. So a forward read is typed as an earlier one is.
                if (type is UnknownType)
                {
                    type = GetVariableType(field);
                    if (type is UnknownType
                        && FirstDeclarationOf(member.Name) is VariableDeclaration declaration
                        && _semanticInfo.GetDeclarationSymbol(declaration) is VariableSymbol declared)
                    {
                        type = GetVariableType(declared);
                    }
                }

                break;
            case FunctionSymbol method:
                _semanticInfo.SetIdentifierSymbol(id, method);
                type = member.Type;
                break;
            default:
                type = member.Type;
                break;
        }

        if (type is LiteralStringType)
            _semanticInfo.SetLiteralDerived(id);
        return type;
    }

    /// <summary>
    /// Whether <paramref name="bound"/>, the binding a bare <paramref name="name"/> found, lives in
    /// a scope between the read and the type body — a comprehension or lambda of the initializer,
    /// or the initializer's own scope — rather than in the type body or outside it.
    /// </summary>
    private bool IsBoundInsideTheReadPosition(string name, Symbol bound)
    {
        if (_symbolTable.Resolve(name) is not { DeclaringScope: { } declaringScope } resolution
            || !ReferenceEquals(resolution.Bound, bound))
        {
            // The spelling resolved to something the walk did not bind (a builtin a bare spelling
            // falls back to): it is outside the type body.
            return false;
        }

        for (var scope = _symbolTable.CurrentScope; scope != null; scope = scope.Parent)
        {
            if (scope.Kind == SymbolTable.ScopeKind.TypeBody)
                return false;
            if (ReferenceEquals(scope, declaringScope))
                return true;
        }

        return false;
    }

    /// <summary>Whether a scope outside the type body being checked binds <paramref name="name"/> — the
    /// module, an enclosing function, a builtin — whatever the type body itself binds: the binding python's
    /// class body reads before the class binds the name. An enclosing TYPE body's binding is none: python's
    /// class bodies do not nest, so a nested type's body never reads it (P78 review F4; `class Outer: k = 1;
    /// class Inner: a = k + 1; k = 5` is NameError in python, and Inner reads its own k forward, as a
    /// top-level class does). <see cref="Scope.IsBoundOutsideTypeBodies"/> is the one predicate, shared with
    /// the walk's yield (F1).</summary>
    private bool IsBoundOutsideTheTypeBody(string name)
    {
        for (var scope = _symbolTable.CurrentScope; scope != null; scope = scope.Parent)
        {
            if (scope.Kind != SymbolTable.ScopeKind.TypeBody)
                continue;
            return scope.Parent?.IsBoundOutsideTypeBodies(name) == true
                || _symbolTable.BuiltinRegistry.GetFunction(name) != null
                || _symbolTable.BuiltinRegistry.GetType(name) != null;
        }

        return false;
    }

    /// <summary>Whether <paramref name="bound"/> is a binding of the type body itself.</summary>
    private bool IsBoundInTypeBody(string name, Symbol bound)
        => _symbolTable.Resolve(name) is { DeclaringScope: { } declaringScope } resolution
            && ReferenceEquals(resolution.Bound, bound)
            && SymbolTable.ClassifyScope(declaringScope.Name) == SymbolTable.ScopeKind.TypeBody;

    /// <summary>
    /// The class-body rule (plan-777361 D3; N1, N2, N4, N7) for a bare read of a member the current type body declares,
    /// from a position outside a method body. Four facts decide it: the member's level (type or instance), its order
    /// against the reader, whether a binding outside the type body holds the name, and the position.
    /// <list type="bullet">
    /// <item>At or after the reader (a self read is AT its own declaration) while an outer binding holds the name: N2,
    /// one SPY0619 whatever the member's kind and the position — python's top-to-bottom reading finds the outer binding,
    /// scope finds the member. Judged before the kind refusal and the constant position.</item>
    /// <item>Otherwise the member, earlier or forward (N3 initializes it first; a self read is the cycle graph's), where
    /// the position reaches its level: an instance member keeps its kind refusal and never yields to an outer binding,
    /// and a parameter default binds a <c>@static</c> member for the constant position (SPY0401) to judge.</item>
    /// </list>
    /// The verdict reads no <c>IsConstant</c>, no compile-time fact and no spelling: a <c>const</c> is ordered as every
    /// member is (N4). Returns false when the read was refused (and reported); true when it binds the member.
    /// </summary>
    private bool ResolveClassBodySiblingRead(Identifier id, ClassBodyReader reader, TypeBodyMember member)
    {
        if (OrderAgainstReader(member, reader) is >= 0 and var order && IsBoundOutsideTheTypeBody(id.Name))
        {
            AddError(DescribeOrderScopeAmbiguity(reader, member, id, isSelfRead: order == 0),
                id.LineStart, id.ColumnStart,
                code: DiagnosticCodes.SemanticOverflow.OrderScopeAmbiguousRead,
                span: id.Span);
            MarkExpressionAsErrorRecovery(id,
                ErrorRecoveryReason.AlreadyReported(
                    "a class-body member at or after its reader under an outer binding of its name (SPY0619, N2)"));
            return false;
        }

        if (ClassBodyReadReaches(reader.Position, member))
            return true;

        ReportClassBodySiblingKindRefusal(id, reader, member);
        return false;
    }

    /// <summary>Whether a position reaches a member of this level: the admission table, and a <c>@static</c> member in a
    /// parameter default, which binds as C# binds it before CS1736 so the constant position (SPY0401) is its verdict.</summary>
    private static bool ClassBodyReadReaches(ClassBodyReadPosition position, TypeBodyMember member)
        => ClassBodyReadAdmits(position, member)
            || (position == ClassBodyReadPosition.ParameterDefault && member.IsStatic && member.Kind != TypeBodyMemberKind.Event);

    private void ReportClassBodySiblingKindRefusal(Identifier id, ClassBodyReader reader, TypeBodyMember member)
    {
        AddError(DescribeClassBodySiblingRefusal(reader, member, id),
            id.LineStart, id.ColumnStart,
            code: DiagnosticCodes.Semantic.UndefinedVariable,
            span: id.Span);
        MarkExpressionAsErrorRecovery(id,
            ErrorRecoveryReason.AlreadyReported(
                "a class-body sibling the read's position cannot reach (SPY0200, R-JJ)"));
    }

    /// <summary>A member kind as a class-body refusal names it: property, event, method, else attribute.</summary>
    private static string MemberKindNoun(TypeBodyMemberKind kind) => kind switch
    {
        TypeBodyMemberKind.Property => "property",
        TypeBodyMemberKind.Event => "event",
        TypeBodyMemberKind.Method => "method",
        _ => "attribute",
    };

    /// <summary>What a class-body refusal calls <paramref name="member"/>: a <c>'const'</c>, a nested type, or its
    /// <paramref name="level"/> and kind (<see cref="MemberKindNoun"/>).</summary>
    private static string MemberNoun(TypeBodyMember member, string level)
        => member.IsConstant ? "'const'"
            : member.Kind == TypeBodyMemberKind.NestedType ? "nested type"
            : $"{level} {MemberKindNoun(member.Kind)}";

    /// <summary>
    /// The SPY0619 text (N2): the position, both readings — python's (the binding outside the class, which the class body
    /// has not shadowed yet) and scope's (the member, at or after the reader, or the reader itself) — and the qualified
    /// spelling of the member where one compiles.
    /// </summary>
    private string DescribeOrderScopeAmbiguity(ClassBodyReader reader, TypeBodyMember member, Identifier id, bool isSelfRead)
    {
        var name = member.Name;
        var owner = member.OwnerName;
        var phrase = ReadPositionPhrase(reader);
        var noun = MemberNoun(member, member.IsStatic ? "'@static'" : "instance");
        var readerName = reader.Declaration is { } declaration && TypeBodyMembership.DeclaredMemberName(declaration) is { } declared
            ? declared
            : reader.Name;
        var scope = isSelfRead
            ? $"'{owner}.{name}' is the {noun} whose declaration holds the read, so the read is of itself"
            : $"'{owner}.{name}' is {(member.IsStatic ? "a" : "an")} {noun} {DeclaredLaterPhrase} than '{readerName}'";
        // A self read through the type name reads the member being initialized, a cycle: it is no steer.
        var steer = member.TypeNameAccess is null || isSelfRead
            ? "Qualify the outer name, or rename one of them"
            : $"Write '{(member.Kind == TypeBodyMemberKind.Method ? $"{owner}.{CallAsWritten(id, name)}" : member.TypeNameAccess)}' to read "
                + "the member, qualify the outer name, or rename one of them";
        return OrderScopeAmbiguityText(name, phrase, scope, $"a '{name}' outside the class", $"the outer '{name}'", "the class body", "the member", steer);
    }

    /// <summary>Where <paramref name="member"/>'s declaration stands against the reader's in the current
    /// type body, under the one anchor rule: 0 for the same anchor (a self read), positive when the
    /// member is declared after the reader, negative before; null when the body does not declare the
    /// member (inherited, synthesized) or the reader has no declaration.</summary>
    private int? OrderAgainstReader(TypeBodyMember member, ClassBodyReader reader)
    {
        if (member.IsInherited || reader.Declaration is not { } readerDeclaration || _currentTypeBody.IsDefault)
            return null;

        // Both sides are anchored where the emitter places them: a split property is emitted as ONE
        // C# property at its FIRST half (RoslynEmitter.ClassMembers groups the halves in first-seen
        // order), so a default carried by a later half runs where the first half stands — the reader
        // as much as the sibling (P21h verify C2: `@static property get a`, `@static property sp = 4`,
        // `@static property set a = sp` reads 0 in C#).
        var readerAnchor = readerDeclaration is PropertyDef
            ? FirstDeclarationOf(TypeBodyMembership.DeclaredMemberName(readerDeclaration)) ?? readerDeclaration
            : readerDeclaration;
        if (FirstDeclarationOf(member.Name) is not { } memberAnchor)
            return null;

        return ReferenceEquals(memberAnchor, readerAnchor)
            ? 0
            : (memberAnchor.LineStart, memberAnchor.ColumnStart).CompareTo(
                (readerAnchor.LineStart, readerAnchor.ColumnStart));
    }

    /// <summary>The first declaration of <paramref name="name"/> in the current type body — the
    /// shared anchor rule (<see cref="TypeBodyMembership.FirstDeclarationOf"/>).</summary>
    private Node? FirstDeclarationOf(string? name)
        => TypeBodyMembership.FirstDeclarationOf(_currentTypeBody, name);

    /// <summary>The position phrase a refusal names — one per position, and no other's.</summary>
    private static string ReadPositionPhrase(ClassBodyReader reader) => reader.Position switch
    {
        ClassBodyReadPosition.InstanceInitializer when reader.Slot == ClassBodyReadSlot.Property => "a property default",
        ClassBodyReadPosition.InstanceInitializer => "a field initializer",
        ClassBodyReadPosition.StaticInitializer => "a '@static' initializer",
        ClassBodyReadPosition.ConstInitializer => "a 'const' initializer",
        ClassBodyReadPosition.ParameterDefault when reader.Slot == ClassBodyReadSlot.AttributeArgument => "an attribute argument",
        ClassBodyReadPosition.ParameterDefault => "a parameter default",
        ClassBodyReadPosition.MethodBody => MethodBodyPhrase,
        ClassBodyReadPosition.LambdaBody => LambdaBodyPhrase,
        ClassBodyReadPosition.ComprehensionBody => ComprehensionBodyPhrase,
        ClassBodyReadPosition.NestedTypeBody => NestedTypeBodyPhrase,
    };

    /// <summary>The phrase of a method body (#1786's text, unchanged).</summary>
    internal const string MethodBodyPhrase = "inside methods";

    /// <summary>The phrase of a lambda's body in a class-level expression (plan-777361 D4).</summary>
    internal const string LambdaBodyPhrase = "inside a lambda's body";

    /// <summary>The phrase of a comprehension's body in a class-level expression (plan-777361 D4).</summary>
    internal const string ComprehensionBodyPhrase = "inside a comprehension's body";

    /// <summary>The phrase of a nested type's body, read from for an enclosing type's member (plan-777361 D4, R-KG).</summary>
    internal const string NestedTypeBodyPhrase = "inside a nested type's body";

    /// <summary>
    /// A bare read from a body that does not see a type body's names (plan-777361 D4; #1786, R-Y): a method's, a lambda's
    /// or a comprehension's between the read and the type body, or a nested type's body read from for an enclosing type's
    /// member. The walk (<see cref="Scope.ResolveName"/>) crossed the type body, so a name it bound — an outer binding, a
    /// type parameter, or a type or alias the type body declares when no outer scope binds the name (lead ruling (d)) —
    /// is the read's, and null is returned for the ordinary path to type it. A name it did not bind that a type body would have answered is ONE SPY0200 naming the body and the member,
    /// with the spelling that compiles; null for any other unbound name, which the ordinary path reports.
    /// </summary>
    private SemanticType? ResolveBodyRead(Identifier id, Symbol? bound, ClassBodyReader reader)
    {
        if (bound != null || DescribeHiddenMemberRead(id.Name, reader) is not { } tail)
            return null;

        AddError(
            $"Undefined identifier '{id.Name}'" + tail,
            id.LineStart, id.ColumnStart,
            code: DiagnosticCodes.Semantic.UndefinedVariable,
            span: id.Span);
        MarkExpressionAsErrorRecovery(id,
            ErrorRecoveryReason.AlreadyReported(
                "a class-body name read by bare name from a body that does not see it (SPY0200, R-Y, plan-777361 D4)"));
        return SemanticType.Unknown;
    }

    /// <summary>
    /// The tail of the SPY0200 text for a bare read, from <paramref name="reader"/>'s position, of a member a type body declares,
    /// or null when no type body the read stands in declares it: the reader type's own members and its bases' first (the
    /// walk's crossing, <see cref="DescribeCrossedClassMember"/>), then each enclosing type's, innermost first. Never
    /// offers a spelling that does not compile: an enclosing type's instance member has none.
    /// </summary>
    private string? DescribeHiddenMemberRead(string name, ClassBodyReader reader)
    {
        var member = reader.Position == ClassBodyReadPosition.NestedTypeBody ? null : DescribeCrossedClassMember(name);
        for (var enclosing = _currentClass?.DeclaringType; member == null && enclosing != null; enclosing = enclosing.DeclaringType)
            member = TypeBodyMembership.FindMember(enclosing, name, reachableThroughSelf: false);
        if (member == null)
            return null;

        var explanation =
            $". '{name}' is a class attribute of '{member.OwnerName}' — class-body names are not "
            + $"visible by bare name {ReadPositionPhrase(reader)}";

        var steers = new List<string>();
        if (member.SelfAccess != null)
            steers.Add($"'{member.SelfAccess}'");
        if (member.TypeNameAccess != null)
            steers.Add($"'{member.TypeNameAccess}'");

        return steers.Count == 0
            ? explanation
            : explanation + $". Use {string.Join(" or ", steers)} to access it";
    }

    /// <summary>
    /// The SPY0200 text for an inherited <c>const</c> or <c>@static</c> member read by bare name
    /// outside a method with no outer binding of its name (owner ruling R1 (b), 2026-10-29): the
    /// position, the inheritance, and the declaring class's spelling, which is what compiles.
    /// </summary>
    private string DescribeInheritedMemberRefusal(ClassBodyReader reader, TypeBodyMember member, Identifier id)
    {
        var phrase = ReadPositionPhrase(reader);
        var noun = MemberNoun(member, "'@static'");
        var spelling = member.Kind == TypeBodyMemberKind.Method
            ? $"{member.OwnerName}.{CallAsWritten(id, member.Name)}"
            : $"{member.OwnerName}.{member.Name}";
        var message = $"Undefined identifier '{member.Name}' in {phrase}. '{member.Name}' is a {noun} inherited from "
            + $"'{member.OwnerName}' — outside a method a bare name reads only a member '{_currentClass?.Name}' "
            + "declares itself, so an inherited member is named through its class";

        // In a parameter default the class-qualified spelling of a non-const member is SPY0401 in its
        // turn, so it is named as what it is rather than offered as the fix.
        return reader.Position == ClassBodyReadPosition.ParameterDefault && !member.IsConstant
            ? message + $" ('{spelling}'), but {phrase} must be a compile-time constant (a 'const'), "
                + $"which '{spelling}' is not"
            : message + $". Use '{spelling}'";
    }

    /// <summary>
    /// The call a refused method read is the callee of, spelled as written (<c>scale(3)</c>,
    /// <c>scale(x=4)</c>), so the steer moves the whole call behind <c>self.</c>; the bare
    /// <paramref name="name"/> followed by <c>()</c> when the read is not a callee.
    /// </summary>
    private string CallAsWritten(Identifier id, string name)
        => _currentCall is { } call && ReferenceEquals(UnwrapParenthesized(call.Function), id)
            ? Pretty.Unparser.Unparse(call)
            : $"{name}()";

    /// <summary>
    /// The call whose callee <see cref="CheckFunctionCallCore"/> is checking — paired with
    /// <c>_currentCallCallee</c> — so a refusal of the callee can spell the call it heads.
    /// </summary>
    private FunctionCall? _currentCall;

    /// <summary>The phrase N2's SPY0619 carries for a declaration at or after the reader, in a type body
    /// (<see cref="DescribeOrderScopeAmbiguity"/>) and at module level (D6).</summary>
    internal const string DeclaredLaterPhrase = "declared later";

    /// <summary>
    /// The SPY0200 text for a sibling the read's position refuses: the position's phrase, what the
    /// member is, what the position may read, and — for an instance member — where the read
    /// belongs instead. Each position names ONE phrase ("field initializer", "property default",
    /// "'@static' initializer", "'const' initializer", "parameter default") and no other's.
    /// </summary>
    private string DescribeClassBodySiblingRefusal(ClassBodyReader reader, TypeBodyMember member, Identifier id)
    {
        var name = member.Name;
        var owner = member.OwnerName;
        var level = member.IsStatic ? "'@static'" : "instance";
        var what = $"'{name}' is {(member.IsStatic ? "a" : "an")} {level} {MemberKindNoun(member.Kind)} of '{owner}'";
        var reachable = $"a 'const' or '@static' member of '{owner}'";
        var selfRead = member.IsStatic ? null
            : member.Kind == TypeBodyMemberKind.Method ? $"self.{CallAsWritten(id, name)}" : $"self.{name}";

        string Steer(string clause) => selfRead == null ? string.Empty : clause;

        return reader.Position switch
        {
            ClassBodyReadPosition.InstanceInitializer when reader.Slot == ClassBodyReadSlot.Property =>
                $"Undefined identifier '{name}' in a property default. {what} — a property default runs before "
                + $"any instance exists, so it may read only {reachable}"
                + Steer($". Assign '{reader.Name}' in '__init__' with 'self.{reader.Name} = {selfRead}'"),
            ClassBodyReadPosition.InstanceInitializer =>
                $"Undefined identifier '{name}' in a field initializer. {what} — a field initializer runs before "
                + $"any instance exists, so it may read only {reachable}"
                + Steer($". Initialize '{reader.Name}' in '__init__' with 'self.{reader.Name} = {selfRead}'"),
            ClassBodyReadPosition.StaticInitializer =>
                $"Undefined identifier '{name}' in a '@static' initializer. {what} — a '@static' initializer runs "
                + $"once for the type, with no instance, so it may read only {reachable}",
            ClassBodyReadPosition.ConstInitializer =>
                $"Undefined identifier '{name}' in a 'const' initializer. {what} — a 'const' initializer that is not "
                + $"a compile-time constant runs as a 'static readonly' initializer, with no instance, so it may "
                + $"read only {reachable}",
            _ when reader.Slot == ClassBodyReadSlot.SynthesizedConstructorField =>
                $"Undefined identifier '{name}' in a parameter default. {what} — the default of instance field "
                + $"'{reader.Name}' in {(_currentClass?.TypeKind == TypeKind.Struct ? "struct" : "dataclass")} "
                + $"'{_currentClass?.Name}' is its synthesized constructor's parameter default, which must be a "
                + $"compile-time constant (a 'const' of '{owner}')"
                + Steer($". Assign 'self.{reader.Name} = {selfRead}' in "
                    + $"'{(_currentClass?.TypeKind == TypeKind.Struct ? DunderNames.Init : DunderNames.PostInit)}' instead"),
            _ when reader.Slot == ClassBodyReadSlot.AttributeArgument =>
                $"Undefined identifier '{name}' in an attribute argument. {what} — an attribute argument must be a "
                + $"compile-time constant (a 'const' of '{owner}')",
            _ =>
                $"Undefined identifier '{name}' in a parameter default. {what} — a parameter default must be a "
                + $"compile-time constant (a 'const' of '{owner}')"
                + Steer($". Default '{reader.Name}' to None and read '{selfRead}' in the body"),
        };
    }

    /// <summary>
    /// Refuses a bare STORE whose target names an enclosing type's member (R-Y, R-AA), and reports
    /// true when it did. Asked by the one bare-store seam (<see cref="TryRefuseStore"/>) for every
    /// store form — plain, augmented, <c>??=</c>, walrus and tuple element — before the target is
    /// otherwise resolved, so the write is refused by name
    /// rather than being reported as an unresolved READ (augmented, <c>??=</c>) or silently
    /// declaring a fresh local (walrus, tuple element). Every member the description names is
    /// refused: own or inherited, field or property (#1803).
    /// </summary>
    /// <param name="bindingNode">
    /// The node consumers ask "did this store declare a local?" of — the target identifier for
    /// the plain and tuple-element forms, the walrus expression itself. The refused store is
    /// recorded there as <see cref="TargetBindingKind.Rebinds"/>: it names a MEMBER, never a fresh
    /// local, so the unused-variable validator must not add "'v' is assigned but never used" under
    /// the refusal (it did, at fa0c9e39a, for every store form that would have declared one), the
    /// outline must not list it as a declaration, and no consumer has to know the rule exists.
    /// </param>
    private bool TryRefuseBareClassAttributeStore(
        string targetName, Node bindingNode, BareStoreForm form, int line, int column, TextSpan? span)
    {
        // The store set is fields and properties (#1803; lead ruling (a), 2026-10-28), and methods, in
        // every bare form (R-LH, plan-074752 D4). The ONE membership predicate also names events
        // (P21h D8, for the read steer), and this refusal filters on the member's KIND: an event is not
        // storage, so a bare store of its name in a method body declares a local, as C# and Python do.
        var member = DescribeCrossedClassMember(targetName);
        var write = form switch
        {
            BareStoreForm.Plain => "Cannot assign to",
            BareStoreForm.Augmented => "Cannot augment-assign to",
            BareStoreForm.Walrus => "Cannot bind with ':=' to",
            BareStoreForm.TupleElement => "Cannot unpack into",
            BareStoreForm.CoalesceAssign => "Cannot assign with '??=' to",
            _ => "Cannot assign to",
        };

        // R-LH: one verdict per member kind, in every store form the field arm refuses (plain, augmented, `??=`,
        // walrus, tuple and star element). An `out x` / `ref x` operand never reaches this rule: the seam asks it for
        // the bare forms only, and the operand's read is refused first (SPY0200), for a method as for a field.
        if (member is { Kind: TypeBodyMemberKind.Method } method)
        {
            _semanticInfo.SetTargetBinding(bindingNode, new TargetBinding(TargetBindingKind.Rebinds));
            AddError(
                $"{write} {(method.IsInherited ? "inherited " : string.Empty)}method '{targetName}' by bare name — "
                + "a method is not storage, and class-body names are not visible inside methods (R-LH). "
                + $"Use 'let {targetName} = ...' to declare a new local",
                line, column, code: DiagnosticCodes.SemanticOverflow.ClassAttributeBareStore, span: span);
            return true;
        }

        if (member is not { Kind: TypeBodyMemberKind.Field or TypeBodyMemberKind.Property })
            return false;

        _semanticInfo.SetTargetBinding(bindingNode, new TargetBinding(TargetBindingKind.Rebinds));

        var kind = (member.IsInherited ? "inherited " : string.Empty)
            + (member.IsConstant ? "class constant" : "class attribute");
        var message =
            $"{write} {kind} '{targetName}' by bare name — class-body names are not visible "
            + "inside methods";

        var steers = new List<string>();

        // A const cannot be assigned through ANY spelling, so the member steers are omitted rather
        // than pointing at 'C.K = ...', which is CS0131. Saying it is a constant keeps the
        // assign-to-a-constant meaning the plain refusal used to carry (SPY0225).
        if (member.IsConstant)
        {
            message += $"; '{member.OwnerName}.{targetName}' is a constant and cannot be assigned";
        }
        else
        {
            if (member.SelfAccess != null)
                steers.Add($"'{member.SelfAccess} = ...' for the instance attribute");
            if (member.TypeNameAccess != null)
                steers.Add($"'{member.TypeNameAccess} = ...' for the class attribute");
        }

        // `let` is the explicit new-local spelling (#1974); the annotated shadow stays second until
        // Stage 2 retires it as a declaration trigger.
        steers.Add($"'let {targetName} = ...' to declare a new local");
        steers.Add($"'{targetName}: <type> = ...' to declare a shadowing local");
        message += $". Use {string.Join(", or ", steers)}";

        AddError(message, line, column,
            code: DiagnosticCodes.SemanticOverflow.ClassAttributeBareStore, span: span);
        return true;
    }
}
