using System.Collections.Immutable;
using System.IO;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Semantic.Registry;
using Sharpy.Compiler.Shared;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace Sharpy.Compiler.CodeGen;

/// <summary>
/// RoslynEmitter partial class: Constructor generation
/// </summary>
internal partial class RoslynEmitter
{
    private ConstructorDeclarationSyntax GenerateConstructor(
        FunctionDef func,
        string className,
        Dictionary<string, string> fieldMapping,
        Dictionary<string, TypeAnnotation> fieldTypeMapping)
    {
        // Clear declared variables and version tracking for new method scope
        ResetMethodScope();

        // Pre-scan the constructor body to collect all variable names that will be declared.
        // This enables us to avoid generating versioned names (x_1, x_2) that collide
        // with user-declared variables.

        // Process decorators to determine modifiers
        var modifiers = GenerateMethodModifiers(MemberAccessKeyword(func), func.Decorators);

        // Generate parameters with type annotations, skipping 'self' parameter
        // Reorder for C# compliance (required before optional, params last)
        var filteredParams = func.Parameters
            .Where(p => !string.Equals(p.Name, PythonNames.Self, StringComparison.OrdinalIgnoreCase));
        var orderedParams = ReorderParametersForCSharp(filteredParams);
        var parameters = orderedParams
            .Select(GenerateParameter)
            .ToArray();

        // Create a mapping of parameter names (original) to their mangled names
        var parameterMapping = func.Parameters
            .Where(p => !string.Equals(p.Name, PythonNames.Self, StringComparison.OrdinalIgnoreCase))
            .ToDictionary(
                p => p.Name,
                p => ParameterCSharpName(p));

        // Track parameters as declared variables
        foreach (var param in func.Parameters)
        {
            if (string.Equals(param.Name, PythonNames.Self, StringComparison.OrdinalIgnoreCase))
                continue;
            var paramName = ParameterCSharpName(param);
            // Also track in version map so assignments to parameters work correctly
            var baseName = ParameterCSharpName(param);
        }

        // Find the first top-level super().__init__() / self.__init__() statement and convert it to
        // the constructor initializer (: base(...) / : this(...)). The classification is the shared
        // AstHelper authority the checker also uses: grouping is transparent (#1147, #1170, #1197),
        // and the checker refuses any statement ahead of the call (it would run after the hoisted
        // initializer, SPY0292), so for an accepted program nothing the body runs is ahead of the
        // call — only `global` / `nonlocal` declarations, which emit nothing (plan-074752 D1), may be:
        // both sides read AstHelper.CountStatementsRunAheadOfConstructorInitializer. A statement it
        // counts reaching here means the checker let a reordering through: fail loudly rather than
        // emit statements that run after the initializer they were written before.
        ConstructorInitializerSyntax? constructorInitializer = null;
        List<OutCommit>? initializerCommits = null;
        int initializerCallIndex = Shared.AstHelper.FindConstructorInitializerIndex(func.Body);
        int statementsRunAhead = Shared.AstHelper.CountStatementsRunAheadOfConstructorInitializer(func.Body, initializerCallIndex);
        if (statementsRunAhead > 0)
        {
            throw new InternalCompilerErrorException("RoslynEmitter",
                $"constructor chaining call at body index {initializerCallIndex} reached the emitter behind "
                + $"{statementsRunAhead} statement(s) it would run ahead of; the checker refuses them (SPY0292, #2507)",
                func.Body[initializerCallIndex]);
        }

        if (initializerCallIndex >= 0
            && Shared.AstHelper.TryGetConstructorInitializerCall(
                func.Body[initializerCallIndex], out var initCall, out var chainsToBase))
        {
            // Route through the regular call-argument pipeline so keyword arguments
            // (FunctionCall.KeywordArguments) reach the chained constructor instead of being
            // silently dropped (#906). Resolve the target constructor symbol when available for
            // correct reordering; otherwise the pipeline falls back to positional + C# named
            // arguments so nothing is lost.
            // The chaining call is a call like any other: an `out` operand on a Guarded value is
            // committed by the one commit seam (plan-775c50 D4). It is its own statement, so its
            // commits open the body, after the chained constructor returns; an initializer's
            // expression variable (`out var __spillK`) is in scope there.
            ArgumentSyntax[] initArgs = System.Array.Empty<ArgumentSyntax>();
            var savedStatementCall = _statementCall;
            _statementCall = initCall;
            try
            {
                GenerateCallWithOutCommits(initCall, () =>
                {
                    initArgs = GenerateReorderedCallArguments(
                        initCall, _context.SemanticInfo?.GetCallTarget(initCall));
                    return InvocationExpression(BaseExpression()).WithArgumentList(ArgumentList(SeparatedList(initArgs)));
                });
            }
            finally
            {
                _statementCall = savedStatementCall;
            }
            initializerCommits = TakeVoidCallCommits();
            if (initializerCommits?.Any(c => c.IsAsync) ?? false)
                throw new InternalCompilerErrorException("RoslynEmitter",
                    "a constructor initializer's `out` operand carries an `async def` body's fact (plan-775c50 D6)", initCall);
            constructorInitializer = ConstructorInitializer(
                chainsToBase ? SyntaxKind.BaseConstructorInitializer : SyntaxKind.ThisConstructorInitializer,
                ArgumentList(SeparatedList(initArgs)));
        }

        // The initializer call, when present, is hoisted: skip it, at its own index, in the body (the
        // declarations ahead of it emit nothing).
        var hoistedCallIndex = constructorInitializer != null ? initializerCallIndex : -1;

        // Generate constructor body.
        // In Python __init__, assignments like self.name = name set instance fields;
        // in C# these become this.Name = name in the constructor body.
        //
        // The body is routed through GenerateSuite so a `defer` in the constructor wraps the
        // remainder of the body in try/finally (#1065). The per-statement special-casing
        // (self.field → this.Field mapping, collection-literal target-type context,
        // Optional-delegate conversion) is threaded in as the suite's statement generator so it
        // survives the defer split.
        List<StatementSyntax> GenerateConstructorBodyStatement(Statement stmt)
        {
            // @suppress wrapper (#1024): decorators are compile-time-only; the inner
            // statement must still get the constructor's field-assignment conversion.
            if (stmt is DecoratedStatement decorated)
                stmt = decorated.Statement;

            // Convert self.field = value to this.Field = value (capitalized). Plain `=` only: an
            // augmented `self.<m> op= v` means `self.<m> = self.<m> op v` and falls through to
            // GenerateBodyStatements → GenerateAssignment's member arm, the path a nested block and a
            // method body take (operator, in-place collection mutator, `??=`, event subscription).
            // Intercepting every operator here emitted `this.M = v`, dropping the read and the
            // operator (#2439).
            if (stmt is Assignment assign &&
                assign.Operator == AssignmentOperator.Assign &&
                assign.Target is MemberAccess memberAccess &&
                memberAccess.Object is Identifier id &&
                string.Equals(id.Name, PythonNames.Self, StringComparison.OrdinalIgnoreCase))
            {
                // A comprehension/generator/lambda/walrus on the right-hand side hoists under its
                // own scope sink so it has somewhere to land — flushed as a prologue ahead of the
                // assignment itself, not an IIFE, since this arm already produces a statement list
                // (#1685). See FlushIntoStatement.
                return FlushIntoStatement(() =>
                {
                    // Look up the field name from the field mapping to ensure consistency
                    // For fields not in mapping (inherited fields), use PascalCase to match
                    // the convention used by GenerateField
                    string fieldName = fieldMapping.TryGetValue(memberAccess.Member, out var mappedFieldName)
                        ? mappedFieldName
                        : NameCasing.ResolveField(memberAccess.Member, false);

                    // Generate: this.Field = value;
                    var thisAccess = MemberAccessExpression(
                        SyntaxKind.SimpleMemberAccessExpression,
                        ThisExpression(),
                        EscapedIdentifierName(fieldName));

                    // For the right-hand side, check if it's an identifier that matches a parameter
                    ExpressionSyntax assignValue;
                    if (assign.Value is Identifier valueId && parameterMapping.TryGetValue(valueId.Name, out var mappedName))
                    {
                        assignValue = EscapedIdentifierName(mappedName);
                    }
                    else
                    {
                        var hasFieldType = fieldTypeMapping.TryGetValue(memberAccess.Member, out var fieldType);
                        // `self.field = None` for an Optional<T> field → Optional<T>.None.
                        assignValue = (hasFieldType
                                ? GenerateExpression(assign.Value)
                                : null)
                            ?? GenerateExpression(assign.Value);

                        // Method group → Optional<delegate> field needs an explicit delegate cast
                        assignValue = ApplyOptionalDelegateConversion(
                            assign.Value, assignValue, GetExpressionSemanticType(assign.Target));
                    }

                    var selfAssign = ExpressionStatement(
                        AssignmentExpression(
                            SyntaxKind.SimpleAssignmentExpression,
                            thisAccess,
                            assignValue));
                    return AttachLineDirective(selfAssign, stmt);
                });
            }

            // Other statements, generate normally
            return GenerateBodyStatements(stmt);
        }

        var constructorBody = new List<Statement>();
        for (int i = 0; i < func.Body.Length; i++)
        {
            if (i != hoistedCallIndex)
                constructorBody.Add(func.Body[i]);
        }

        var bodyStatements = GenerateSuite(constructorBody, GenerateConstructorBodyStatement);
        if (initializerCommits != null)
            bodyStatements.InsertRange(0, initializerCommits.Select(VoidCommit));

        var body = AttachLineDirectiveToBlock(Block(bodyStatements), func.LineStart);

        var constructor = ConstructorDeclaration(EscapedIdentifier(className))
            .WithModifiers(modifiers)
            .WithParameterList(ParameterList(SeparatedList(parameters)))
            .WithBody(body);

        // Add C# attributes from unknown decorators
        var ctorAttributes = GenerateAttributeListsFromDecorators(func.Decorators);
        if (ctorAttributes.Count > 0)
        {
            constructor = constructor.WithAttributeLists(ctorAttributes);
        }

        // Add constructor initializer if present (: base(...) or : this(...))
        if (constructorInitializer != null)
        {
            constructor = constructor.WithInitializer(constructorInitializer);
        }

        // Add XML documentation from docstring if present
        if (!string.IsNullOrEmpty(func.DocString))
        {
            constructor = constructor.WithLeadingTrivia(GenerateXmlDocComment(func.DocString));
        }

        return constructor;
    }

    /// <summary>
    /// Whether <paramref name="decl"/> is an INSTANCE field of the type being emitted, and so a
    /// member of the synthesized struct constructor's roster: a parameter, an assignment in the
    /// parameterless body, an assignment in the parameter body, and a vote in the caller's
    /// "does this struct need a constructor at all" gate. One predicate for all four reads.
    ///
    /// <para>Critical Rule 2: the answer comes ONLY from materialized facts — the field symbol's
    /// <see cref="Semantic.VariableSymbol.IsStatic"/> and its
    /// <see cref="Semantic.CodeGenInfo.IsConstant"/>. The emitter does not read the AST's decorator
    /// list or its <c>IsConst</c> flag; the semantic side's own copy of this rule is
    /// <c>MemberClassification.IsInstanceField</c>. A declaration with no field symbol is not a
    /// field of this type, so it is not on the roster.</para>
    /// </summary>
    private bool IsSynthesizedConstructorField(VariableDeclaration decl)
    {
        var fieldSymbol = _currentTypeSymbol?.Fields.FirstOrDefault(f => f.Name == decl.Name);
        if (fieldSymbol == null || fieldSymbol.IsStatic)
            return false;

        return GetCodeGenInfo(fieldSymbol)?.IsConstant != true;
    }

    /// <summary>
    /// The ONE per-instance field-default arm (#1684 R-A, #1901), shared by the synthesized
    /// <c>@dataclass</c> constructor and the struct auto-constructor, positional and keyword paths
    /// alike:
    /// <code>
    /// if (param is null) { &lt;hoisted&gt;; this.Prop = &lt;default&gt;; } else { this.Prop = param; }
    /// </code>
    /// </summary>
    /// <remarks>
    /// <para>R-A's semantics are python3's <c>field(default_factory=…)</c>: the default expression is
    /// evaluated exactly ONCE and only on the construction path where the argument is absent — zero
    /// times when the caller supplies one. The previous shape, <c>this.Prop = param ?? &lt;default&gt;</c>
    /// with the default's hoisted statements flushed FLAT ahead of it, evaluated a comprehension or
    /// walrus default on EVERY path, so <c>Bag([9])</c> ran the default's side effects and threw the
    /// result away. Both hosts route here so there is one answer, and the <c>if</c>'s absent arm owns
    /// a hoist sink (<see cref="WithScopeSink"/>), which is what makes the hoisted statements land
    /// inside the branch that evaluates them instead of above the whole assignment.</para>
    /// <para>The test is <c>is null</c>, not <c>== null</c>: a user type reachable in this position
    /// may overload <c>operator ==</c>, and the pattern test cannot be intercepted.</para>
    /// <para>The caller places this statement where the field assignment belongs — before
    /// <c>PostInit()</c> for a dataclass (R-AV ordering).</para>
    /// </remarks>
    private StatementSyntax GeneratePerInstanceDefaultAssignment(
        Expression defaultValue,
        string propName,
        string paramName)
    {
        ExpressionSyntax defaultExpr = null!;
        var hoisted = WithScopeSink(() => defaultExpr = GenerateExpression(defaultValue));

        ExpressionStatementSyntax AssignProperty(ExpressionSyntax value) =>
            ExpressionStatement(
                AssignmentExpression(
                    SyntaxKind.SimpleAssignmentExpression,
                    MemberAccessExpression(
                        SyntaxKind.SimpleMemberAccessExpression,
                        ThisExpression(),
                        IdentifierName(propName)),
                    value));

        return IfStatement(
            IsPatternExpression(
                EscapedIdentifierName(paramName),
                ConstantPattern(LiteralExpression(SyntaxKind.NullLiteralExpression))),
            Block(hoisted.Append(AssignProperty(defaultExpr))),
            ElseClause(Block(AssignProperty(EscapedIdentifierName(paramName)))));
    }

    /// <summary>
    /// Whether <paramref name="prop"/> is a member of the synthesized struct constructor's roster,
    /// exactly like a defaulted instance field (#1938): an optional parameter, an assignment in both
    /// constructor bodies, and a vote in the "does this struct need a constructor" gate. Before, the
    /// roster saw fields only, so <c>struct H: property x: int = 3</c> emitted a property
    /// initializer with no declared constructor (CS8983 behind SPY0908) and <c>H(x=5)</c> had no
    /// parameter. Read from the materialized <see cref="Semantic.PropertySymbol.IsConstructorParameter"/>
    /// (Rule 2), never re-derived from the AST.
    /// </summary>
    private bool IsSynthesizedConstructorProperty(PropertyDef prop)
        => _currentTypeSymbol?.FindProperty(prop.Name, prop.ExplicitInterface) is { IsConstructorParameter: true };

    /// <summary>
    /// Whether the struct has an instance auto-property whose initializer is NOT a roster member
    /// (its default is not a constant parameter default): C# still requires a declared constructor
    /// beside it (CS8983), and <c>H()</c> must run that initializer — so the explicit parameterless
    /// constructor is emitted for it too (#1938; the spec's "an implicit parameterless constructor
    /// always exists").
    /// </summary>
    private bool HasInitializerOnlyInstanceProperty(IReadOnlyList<Statement> body)
        => GroupPropertiesByName(body).Values.Select(RosterHalf).Any(p => p is { DefaultValue: not null }
            && !IsSynthesizedConstructorProperty(p)
            && _currentTypeSymbol?.FindProperty(p.Name, p.ExplicitInterface) is { IsStatic: false });

    /// <summary>
    /// The ONE declaration of a property name that speaks for it in the synthesized struct
    /// constructor: its auto half carrying the default, else its first auto half. A function-style
    /// half never does — it has no default, and its setter's missing <c>Type</c> was the
    /// <c>object</c> of #2021's <c>S(object size, int size = 0)</c>; admitting every half of a merged
    /// name declared the parameter once per half (CS0100, #2382).
    /// </summary>
    private static PropertyDef? RosterHalf(List<PropertyDef> propGroup)
        => propGroup.FirstOrDefault(p => !p.IsFunctionStyle && p.DefaultValue != null)
            ?? propGroup.FirstOrDefault(p => !p.IsFunctionStyle);

    /// <summary>One member of the synthesized struct constructor's roster: its source name (the
    /// parameter), annotation, default, the emitted member the DEFAULT is stored to (the parameterless
    /// constructor), the emitted member the parameterized constructor assigns EVERY value it receives
    /// through — an omitted argument's default included, as Python's <c>__init__</c> runs its setter
    /// (owner ruling Q3 (a), 2026-10-29) — and the per-instance-default fact. The two names differ
    /// only for a property with a function-style setter (owner ruling Q3 (b), 2026-10-29).</summary>
    private sealed record StructConstructorMember(
        string Name,
        TypeAnnotation? Type,
        Expression? Default,
        string CSharpName,
        string ArgumentTargetName,
        bool RequiresPerInstanceDefault);

    /// <summary>
    /// The ONE roster of the synthesized struct constructor, in body order: every instance field
    /// (<see cref="IsSynthesizedConstructorField"/>) and, once per property NAME
    /// (<see cref="GroupPropertiesByName"/>), the defaulted instance auto half
    /// (<see cref="RosterHalf"/>, <see cref="IsSynthesizedConstructorProperty"/>, #1938, #2382). The
    /// gate in <c>GenerateClassMembers</c> and both synthesized constructors read this list.
    /// </summary>
    private List<StructConstructorMember> StructConstructorRoster(IReadOnlyList<Statement> body)
    {
        var roster = new List<StructConstructorMember>();
        var propertyGroups = GroupPropertiesByName(body);
        var rosterHalves = new HashSet<PropertyDef?>(
            propertyGroups.Values.Select(RosterHalf), ReferenceEqualityComparer.Instance);
        foreach (var stmt in body)
        {
            switch (stmt)
            {
                case VariableDeclaration fieldDecl when IsSynthesizedConstructorField(fieldDecl):
                    var fieldSymbol = _currentTypeSymbol?.Fields.FirstOrDefault(f => f.Name == fieldDecl.Name);
                    var fieldInfo = fieldSymbol != null ? GetCodeGenInfo(fieldSymbol) : null;
                    var fieldName = fieldInfo?.CSharpName ?? NameCasing.ResolveField(fieldDecl.Name, fieldDecl.IsNameBacktickEscaped);
                    roster.Add(new StructConstructorMember(
                        fieldDecl.Name,
                        fieldDecl.Type,
                        fieldDecl.InitialValue,
                        fieldName,
                        fieldName,
                        fieldInfo?.RequiresPerInstanceDefault == true));
                    break;

                case PropertyDef prop when rosterHalves.Contains(prop) && IsSynthesizedConstructorProperty(prop):
                    // A property is a roster member only when its default is a literal, a signed
                    // literal or None (CodeGenInfoComputer.MarkStructConstructorProperty), so it never
                    // needs the per-instance lowering; any other default keeps its property initializer
                    // beside the explicit parameterless constructor (#1938,
                    // HasInitializerOnlyInstanceProperty). Beside a function-style accessor the
                    // auto half's storage is the mixed arm's backing field: the DEFAULT is stored to
                    // it, as that field's initializer does in a class — no accessor runs at
                    // construction (lead ruling (a), 2026-10-28; #2382, #2021) — while every value the
                    // PARAMETERIZED constructor receives, an omitted argument's default included, goes
                    // through a function-style setter, so its validation runs (owner rulings Q3 (b) and
                    // (a), 2026-10-29). Without a function-style setter there is nothing to run, and a
                    // get-only property cannot be assigned (CS0200).
                    var group = propertyGroups[prop.MemberKey()];
                    var propertyName = NameCasing.ResolveMethod(prop.Name, prop.IsNameBacktickEscaped);
                    var storageName = group.Any(p => p.IsFunctionStyle) ? PropertyBackingFieldName(prop) : propertyName;
                    roster.Add(new StructConstructorMember(
                        prop.Name,
                        prop.Type,
                        prop.DefaultValue,
                        storageName,
                        group.Any(p => p.IsFunctionStyle && p.Accessor == PropertyAccessor.Set) ? propertyName : storageName,
                        RequiresPerInstanceDefault: false));
                    break;
            }
        }

        return roster;
    }

    private List<ConstructorDeclarationSyntax> GenerateStructAutoConstructors(
        string className,
        IReadOnlyList<Statement> body)
    {
        var constructors = new List<ConstructorDeclarationSyntax>();

        // The roster in body order (consts and @static excluded; defaulted auto-properties included)
        var fieldDecls = StructConstructorRoster(body);

        // Partition into required (no default) and optional (with default), preserving order within each group
        var requiredFields = fieldDecls.Where(f => f.Default == null).ToList();
        var optionalFields = fieldDecls.Where(f => f.Default != null).ToList();
        var orderedFields = requiredFields.Concat(optionalFields).ToList();

        // When all fields have defaults, generate an explicit parameterless constructor.
        // Without this, `new T()` on a struct uses zero-initialization and skips
        // the constructor whose parameters all happen to be optional. An initializer-only
        // property needs it too (CS8983; its initializer runs in the empty-bodied constructor).
        if (requiredFields.Count == 0 && (optionalFields.Count > 0 || HasInitializerOnlyInstanceProperty(body)))
        {
            var parameterlessStatements = new List<StatementSyntax>();
            foreach (var fieldDecl in optionalFields)
            {
                var propName = fieldDecl.CSharpName;

                // A comprehension/generator/lambda/walrus in the default hoists under its own scope
                // sink so it has somewhere to land — flushed as a prologue ahead of the assignment
                // (#1685). See FlushIntoStatement. Each call to this parameterless constructor
                // re-evaluates the default fresh, so this arm is already per-instance-correct with no
                // sentinel needed (R-A) — only the hoist-sink safety is new here.
                parameterlessStatements.AddRange(FlushIntoStatement(() =>
                {
                    var defaultExpr = GenerateExpression(fieldDecl.Default!);
                    return ExpressionStatement(
                        AssignmentExpression(
                            SyntaxKind.SimpleAssignmentExpression,
                            MemberAccessExpression(
                                SyntaxKind.SimpleMemberAccessExpression,
                                ThisExpression(),
                                IdentifierName(propName)),
                            defaultExpr));
                }));
            }

            constructors.Add(ConstructorDeclaration(EscapedIdentifier(className))
                .WithModifiers(TokenList(Token(SyntaxKind.PublicKeyword)))
                .WithParameterList(ParameterList())
                .WithBody(Block(parameterlessStatements)));
        }

        // Build the main constructor with parameters
        var parameters = new List<ParameterSyntax>();
        foreach (var fieldDecl in orderedFields)
        {
            var paramName = fieldDecl.Name;
            TypeSyntax paramType = fieldDecl.Type != null
                ? _typeMapper.MapType(fieldDecl.Type)
                : PredefinedType(Token(SyntaxKind.ObjectKeyword));

            bool requiresPerInstanceDefault = fieldDecl.RequiresPerInstanceDefault;

            ParameterSyntax param;
            if (requiresPerInstanceDefault)
            {
                // R-A / Design Decision 2 (#1684): a mutable-collection field default is a
                // per-instance initializer, never a C# default-parameter value (GenerateParameterDefault
                // would emit an invalid non-constant default, CS1736). Sentinel: T? name = null — the
                // sentinel is unobservable from Sharpy because RequiresPerInstanceDefault is true only
                // for a non-nullable field (a nullable/Optional field keeps the SPY0400 refusal).
                param = Parameter(EscapedIdentifier(paramName))
                    .WithType(NullableType(paramType))
                    .WithDefault(EqualsValueClause(LiteralExpression(SyntaxKind.NullLiteralExpression)));
            }
            else
            {
                param = Parameter(EscapedIdentifier(paramName)).WithType(paramType);

                // Add default value if present
                if (fieldDecl.Default != null)
                {
                    param = param.WithDefault(GenerateParameterDefault(
                        fieldDecl.Default,
                        fieldDecl.Type is { IsOptional: true }));
                }
            }

            parameters.Add(param);
        }

        // Build constructor body: assign all fields
        var statements = new List<StatementSyntax>();
        foreach (var fieldDecl in orderedFields)
        {
            var propName = fieldDecl.ArgumentTargetName;
            var paramName = fieldDecl.Name;

            if (fieldDecl.RequiresPerInstanceDefault)
            {
                // The default evaluates only on the absent-argument path (#1684 R-A, #1901) —
                // one shared arm with the dataclass host.
                statements.Add(GeneratePerInstanceDefaultAssignment(
                    fieldDecl.Default!, propName, paramName));
            }
            else
            {
                statements.Add(ExpressionStatement(
                    AssignmentExpression(
                        SyntaxKind.SimpleAssignmentExpression,
                        MemberAccessExpression(
                            SyntaxKind.SimpleMemberAccessExpression,
                            ThisExpression(),
                            IdentifierName(propName)),
                        EscapedIdentifierName(paramName))));
            }
        }

        // Only add the parameterized constructor if it has at least one parameter
        // (avoids duplicate when parameterless was already generated above)
        if (orderedFields.Count > 0)
        {
            constructors.Add(ConstructorDeclaration(EscapedIdentifier(className))
                .WithModifiers(TokenList(Token(SyntaxKind.PublicKeyword)))
                .WithParameterList(ParameterList(SeparatedList(parameters)))
                .WithBody(Block(statements)));
        }

        return constructors;
    }

    /// <summary>
    /// Generates forwarding constructors for a class that doesn't define __init__
    /// but inherits from a class that has constructors with parameters.
    /// C# doesn't inherit constructors, so we must explicitly forward them.
    /// Walks up the inheritance chain to find the nearest ancestor with __init__.
    /// </summary>
    private List<MemberDeclarationSyntax> GenerateForwardingConstructors(string className)
    {
        // The forwarders' SIGNATURES are a semantic decision, materialized per derived class on
        // CodeGenInfo (#1408): the ancestor's Constructors carry the base's OPEN parameter types
        // (`List[T].List(IEnumerable[T])` is one shared FunctionSymbol across every instantiation), so
        // emitting them verbatim put a `Sharpy.List<T>` into a class with no `T`. Substituting here
        // would make the emitter decide a type, which Rule 2 forbids; it reads the frozen fact instead.
        //
        // MaterializeCodeGenInfo folds bridge tables into the binding entry (#1633),
        // so GetCodeGenInfo returns the bridged record with ForwardingConstructors.
        if (_currentTypeSymbol is { } cts && GetCodeGenInfo(cts)?.ForwardingConstructors is { } substituted)
        {
            return GenerateForwardersFrom(className, substituted);
        }

        // No materialized fact — the base chain's arguments could not be read, so there is nothing to
        // substitute and the ancestor's own signatures are the only answer available (#1287 DD2).
        // Walk up the inheritance chain to the nearest ancestor with __init__.
        // Use SemanticBinding first (consistent with base list generation at line 1194)
        var ancestor = _currentTypeSymbol is not null
            ? _context.SemanticBinding.GetBaseType(_currentTypeSymbol) ?? _currentTypeSymbol.BaseType
            : null;
        while (ancestor != null)
        {
            if (ancestor.Constructors.Count > 0)
                return GenerateForwardersFrom(className, ancestor.Constructors);

            ancestor = _context.SemanticBinding.GetBaseType(ancestor) ?? ancestor.BaseType;
        }

        return new List<MemberDeclarationSyntax>();
    }

    /// <summary>
    /// Emits one forwarding constructor per entry of <paramref name="inheritedConstructors"/>, whose
    /// parameter types are taken verbatim.
    /// </summary>
    private List<MemberDeclarationSyntax> GenerateForwardersFrom(
        string className, IReadOnlyList<FunctionSymbol> inheritedConstructors)
    {
        var constructors = new List<MemberDeclarationSyntax>();

        // A parameterless base constructor needs a forwarder only when some OTHER forwarder
        // is emitted. C# supplies an implicit `E()` for a class that declares no constructor
        // at all, so emitting one where it is the only forwarder would be noise — but the
        // moment any parameterised forwarder is declared, the implicit one is gone, and
        // `E()` stops compiling. That is the shape #1408 reported as a dropped 0-arg
        // overload, and it is the reason `raise E()` must be re-checked whenever `raise
        // E('boom')` is fixed (#1367): the two are one decision, not two.
        var forwardable = inheritedConstructors
            .Select(m => (Method: m, NonSelf: m.Parameters
                .Where(p => !string.Equals(p.Name, PythonNames.Self, StringComparison.OrdinalIgnoreCase))
                .ToList()))
            .ToList();
        var emitsParameterised = forwardable.Any(f => f.NonSelf.Count > 0);

        foreach (var (_, nonSelfParams) in forwardable)
        {
            if (nonSelfParams.Count == 0 && !emitsParameterised)
                continue;

            // Reorder for C# compliance (required before optional, params last)
            var orderedNonSelfParams = ReorderParameterSymbolsForCSharp(nonSelfParams);

            // Generate parameter list from semantic ParameterSymbol data
            var parameters = orderedNonSelfParams.Select(p =>
            {
                var paramName = ParameterCSharpName(p);
                var paramType = p.Type is not null and not UnknownType
                    ? _typeMapper.MapSemanticType(p.Type)
                    : PredefinedType(Token(SyntaxKind.ObjectKeyword));

                // For variadic parameters, wrap the element type in an array
                if (p.IsVariadic)
                {
                    paramType = VariadicArrayType(paramType);
                }

                var paramSyntax = Parameter(EscapedIdentifier(paramName)).WithType(paramType);

                // For variadic parameters, add the 'params' modifier
                if (p.IsVariadic)
                {
                    paramSyntax = paramSyntax.WithModifiers(TokenList(Token(SyntaxKind.ParamsKeyword)));
                }

                // Handle default values
                if (p.DefaultValue != null)
                {
                    paramSyntax = paramSyntax.WithDefault(GenerateParameterDefault(
                        p.DefaultValue,
                        p.Type is Semantic.OptionalType));
                }

                return paramSyntax;
            }).ToArray();

            // Generate base constructor call arguments (same reordered order)
            var baseArgs = orderedNonSelfParams.Select(p =>
            {
                var paramName = ParameterCSharpName(p);
                return Argument(EscapedIdentifierName(paramName));
            }).ToArray();

            var ctor = ConstructorDeclaration(EscapedIdentifier(className))
                .WithModifiers(TokenList(Token(SyntaxKind.PublicKeyword)))
                .WithParameterList(ParameterList(SeparatedList(parameters)))
                .WithInitializer(ConstructorInitializer(
                    SyntaxKind.BaseConstructorInitializer,
                    ArgumentList(SeparatedList(baseArgs))))
                .WithBody(Block());

            constructors.Add(ctor);
        }

        return constructors;
    }

}
