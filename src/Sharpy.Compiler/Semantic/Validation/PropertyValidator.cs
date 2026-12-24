using Sharpy.Compiler.Analysis.ControlFlow;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Validates property declarations in classes and structs.
///
/// Rules (a property sharing its name with a field or method is not one of them: that is the member
/// seam's SPY0204 at the later declaration, NameResolver.TryDeclareMember — SPY0405/SPY0406 retired
/// into it, P21g D3, #2360):
/// 3. Cannot mix auto-property and function-style for the same name UNLESS complementary (SPY0407)
///    - auto + custom setter → allowed (auto defines backing field + getter)
///    - auto + custom getter → allowed (auto defines backing field + setter)
///    - auto + custom getter + custom setter → allowed (auto defines backing field only)
///    - auto + auto duplicate → still rejected
/// 4. 'property init' is only valid for auto-properties (SPY0408)
/// 5. @abstract properties must have ellipsis body (SPY0409)
/// 6. @final cannot be combined with @abstract or @virtual (SPY0410)
/// 7. @override property must have matching virtual/abstract base property (SPY0411)
/// 8. Init properties without defaults must be assigned in every constructor (SPY0426)
/// 9. An accessor's signature must be expressible as a C# accessor's (SPY0496): its parameter
///    list, and a setter's return annotation — <c>None</c> or nothing (#2370, R-JD)
/// </summary>
internal class PropertyValidator : SemanticValidatorBase
{
    public override string Name => "PropertyValidator";
    public override int Order => 410; // After control flow (400), before unused variables (420)

    private ICompilerLogger _logger = NullLogger.Instance;
    private SemanticContext _context = null!;

    public override void Validate(Module module, SemanticContext context)
    {
        using var orderProbe36 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:37");
        orderProbe36.At(38);
        _context = context;
        orderProbe36.At(39);
        _logger = context.Logger;
        orderProbe36.At(40);
        _logger.LogDebug("Starting property validation");

        orderProbe36.At(42);
        foreach (var stmt in module.Body)
        {
            ValidateTypeStatement(stmt);
        }

        orderProbe36.At(47);
        ValidateModuleProperties(module.Body);

        // Rule 9 runs over EVERY property, in whatever declares it. The rules above are container-
        // shaped — they compare a property against its type's fields and methods — but the shape of
        // an accessor's own parameter list is a property of the accessor alone, and it is wrong in
        // exactly the same way at module level and in an interface. Those two are unreachable from
        // the walk above: `Validate` dispatches only on class/struct/interface, so a module-level
        // PropertyDef is never visited at all, and the interface arm runs only the observer rule
        // (#1406).
        orderProbe36.At(56);
        foreach (var propDef in EnumerateAllProperties(module.Body))
        {
            using var orderProbe56 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:57");
            orderProbe56.At(58);
            ValidateAccessorParameterShape(propDef);
            orderProbe56.At(59);
            ValidateWriteAccessorReturn(propDef);
        }
    }

    /// <summary>
    /// Validates one type declaration's property rules, and recurses into the types nested inside
    /// it.
    ///
    /// <para>The recursion is new with #1461 and is the other half of that fix. Resolving a nested
    /// declaration through <c>NestedTypes</c> is worth nothing to a validator that never reaches a
    /// nested declaration, and this walk stopped at <c>module.Body</c>: every container-shaped
    /// property rule — mixed styles, backing-field collisions, override checks — was silently
    /// unenforced inside a nested class. Rule 9 already walked to any depth (it needs no symbol), so
    /// the two halves of this validator disagreed about how deep the module went.</para>
    /// </summary>
    private void ValidateTypeStatement(Statement stmt)
    {
        switch (stmt.UnwrapDecorated())
        {
            case ClassDef classDef:
                ValidateTypeBody(classDef, classDef.Name, classDef.Body);
                ValidateNestedTypes(classDef.Body);
                break;
            case StructDef structDef:
                ValidateTypeBody(structDef, structDef.Name, structDef.Body);
                ValidateNestedTypes(structDef.Body);
                break;
            case InterfaceDef interfaceDef:
                // Interfaces have no concrete accessors, so any observer on an interface
                // property is invalid (#416). The rest of PropertyValidator's rules do not
                // apply to interface members.
                foreach (var propDef in interfaceDef.Body.OfType<PropertyDef>())
                    ValidatePropertyObservers(interfaceDef.Name, propDef, isInterface: true);
                ValidateNestedTypes(interfaceDef.Body);
                break;
        }
    }

    private void ValidateNestedTypes(IReadOnlyList<Statement> body)
    {
        foreach (var member in body)
        {
            if (member.UnwrapDecorated() is ClassDef or StructDef or InterfaceDef)
                ValidateTypeStatement(member);
        }
    }

    /// <summary>
    /// Every <see cref="PropertyDef"/> the module declares, at any depth: module level, and inside
    /// classes, structs and interfaces including nested ones.
    /// </summary>
    private static IEnumerable<PropertyDef> EnumerateAllProperties(IEnumerable<Statement> body)
    {
        foreach (var stmt in body)
        {
            switch (stmt.UnwrapDecorated())
            {
                case PropertyDef propDef:
                    yield return propDef;
                    break;
                case ClassDef classDef:
                    foreach (var nested in EnumerateAllProperties(classDef.Body))
                        yield return nested;
                    break;
                case StructDef structDef:
                    foreach (var nested in EnumerateAllProperties(structDef.Body))
                        yield return nested;
                    break;
                case InterfaceDef interfaceDef:
                    foreach (var nested in EnumerateAllProperties(interfaceDef.Body))
                        yield return nested;
                    break;
            }
        }
    }

    /// <summary>
    /// Rule 9: a property accessor receives exactly the one value C# hands it — a setter or init
    /// accessor gets the implicit <c>value</c>, a getter gets nothing — so <c>self</c> plus at most
    /// one value parameter is the whole expressible shape, fixed by construction (#1406).
    ///
    /// <para>A variadic here is not merely unusable: it bound as its ELEMENT type, so a body
    /// treating it as a sequence was refused with a type error about the element that never
    /// mentioned the real mistake. #1292's array-wrap cannot fix it the way it fixed ordinary
    /// parameters, because no C# accessor has the <c>params T[]</c> backing to wrap onto — wrapping
    /// would type-check and then emit a length call against a single value. A getter's extra
    /// parameter has nowhere to bind at all and reached codegen as CS0103 behind SPY0908 (#1405).</para>
    /// </summary>
    private void ValidateAccessorParameterShape(PropertyDef propDef)
    {
        using var orderProbe147 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:148");
        orderProbe147.At(149);
        if (!propDef.IsFunctionStyle)
            return;

        orderProbe147.At(152);
        bool writesValue = propDef.Accessor is PropertyAccessor.Set or PropertyAccessor.Init;
        orderProbe147.At(153);
        var accessorWord = writesValue ? propDef.Accessor.ToString().ToLowerInvariant() : "get";
        orderProbe147.At(154);
        var valueParams = propDef.Parameters
            .Where(p => !string.Equals(p.Name, PythonNames.Self, StringComparison.OrdinalIgnoreCase))
            .ToList();

        orderProbe147.At(158);
        foreach (var param in valueParams)
        {
            using var orderProbe158 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:159");
            orderProbe158.At(160);
            if (!param.IsVariadic)
                continue;

            orderProbe158.At(163);
            AddError(_context,
                $"Variadic parameter '*{param.Name}' cannot appear in the '{accessorWord}' accessor of "
                + $"property '{propDef.Name}'. A property accessor receives exactly one value from C# "
                + "and has no argument list to vary — take a single 'list[T]' parameter instead, or "
                + "write a method if the caller really has several arguments to pass.",
                param.LineStart, param.ColumnStart,
                code: DiagnosticCodes.Validation.AccessorParameterNotExpressible,
                span: param.Span);
            orderProbe158.At(171);
            return;
        }

        // A getter has no incoming value, so any non-self parameter is unbindable. Reported on the
        // first one; naming them all would repeat one fact per parameter.
        orderProbe147.At(176);
        if (!writesValue && valueParams.Count > 0)
        {
            using var orderProbe176 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:177");
            orderProbe176.At(178);
            var extra = valueParams[0];
            orderProbe176.At(179);
            AddError(_context,
                $"Parameter '{extra.Name}' cannot appear in the 'get' accessor of property "
                + $"'{propDef.Name}'. A getter receives no value from C#, so there is nothing for the "
                + "name to denote — write a method if it needs an argument.",
                extra.LineStart, extra.ColumnStart,
                code: DiagnosticCodes.Validation.AccessorParameterNotExpressible,
                span: extra.Span);
            orderProbe176.At(186);
            return;
        }

        // More than one value parameter on a setter is the same rule's third face, but nothing in
        // the corpus reaches it and the parser may not admit it; left unreported rather than
        // guessed at.
    }

    /// <summary>
    /// Rule 9's return face (#2370, R-JD): a setter returns nothing to C#, so its return annotation
    /// is <c>None</c> or absent. The property's type is the value parameter's
    /// (<see cref="StatementExtensions.DeclaredTypeAnnotation(PropertyDef)"/>), so any other
    /// annotation is a type the accessor can never return — it was silently ignored. Reads the
    /// annotation as the checker resolved it in a return position, so an alias of <c>None</c> is
    /// <c>None</c>; an annotation that failed to resolve was already reported and is not reported
    /// again. (A function-style <c>init</c> accessor is SPY0408 and never reaches here meaningfully.)
    /// </summary>
    private void ValidateWriteAccessorReturn(PropertyDef propDef)
    {
        using var orderProbe203 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:204");
        orderProbe203.At(205);
        if (!propDef.IsFunctionStyle || propDef.Accessor != PropertyAccessor.Set || propDef.ReturnType is not { } annotation)
            return;

        orderProbe203.At(208);
        var resolved = _context.SemanticInfo.GetTypeAnnotation(annotation);
        orderProbe203.At(209);
        if (resolved is null or UnknownType or VoidType || _context.SemanticInfo.IsAnnotationErrorRecovery(annotation))
            return;

        orderProbe203.At(212);
        AddError(_context,
            $"The 'set' accessor of property '{propDef.Name}' returns nothing to C#, so its return "
            + $"annotation can only be 'None'; '{resolved.GetDisplayName()}' is never returned. The "
            + "property's type is the value parameter's — drop the return annotation, or write a "
            + "method if the operation must produce a value.",
            annotation.LineStart, annotation.ColumnStart,
            code: DiagnosticCodes.Validation.AccessorParameterNotExpressible,
            span: annotation.Span);
    }

    private void ValidateTypeBody(Statement declaration, string typeName, IReadOnlyList<Statement> body)
    {
        using var orderProbe222 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:223");
        // Collect fields and properties from the body
        orderProbe222.At(225);
        var fieldDecls = new List<VariableDeclaration>();
        orderProbe222.At(226);
        var propertyDefs = new List<PropertyDef>();

        orderProbe222.At(228);
        foreach (var member in body)
        {
            switch (member)
            {
                case VariableDeclaration varDecl:
                    fieldDecls.Add(varDecl);
                    break;
                case PropertyDef propDef:
                    propertyDefs.Add(propDef);
                    break;
            }
        }

        // Resolve the type symbol for override validation. Through NestedTypes, not by bare name:
        // a nested class's symbol is defined inside its enclosing class's scope, so the bare
        // lookup returned null and every symbol-dependent rule below silently did nothing (#1461).
        orderProbe222.At(244);
        var typeSymbol = _context.LookupDeclaredType(declaration, typeName);

        // Group properties by member key to detect mixed styles — a bare `area` and an explicit
        // `IShape.area` are two properties (R-JH, #2390). Only the halves the member seam ADMITTED:
        // a refused half already drew its SPY0204/SPY0617 and is not part of the property (#2075, D7).
        orderProbe222.At(249);
        var propertyGroups = new Dictionary<(string Name, string? ExplicitInterface), List<PropertyDef>>();
        orderProbe222.At(250);
        foreach (var propDef in propertyDefs)
        {
            using var orderProbe250 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:251");
            orderProbe250.At(252);
            if (typeSymbol?.RefusedDeclarations.Contains(propDef) == true)
                continue;
            orderProbe250.At(254);
            if (!propertyGroups.TryGetValue(propDef.MemberKey(), out var group))
            {
                using var orderProbe254 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:255");
                orderProbe254.At(256);
                group = new List<PropertyDef>();
                orderProbe254.At(257);
                propertyGroups[propDef.MemberKey()] = group;
            }
            orderProbe250.At(259);
            group.Add(propDef);
        }

        // Check each property definition
        orderProbe222.At(263);
        foreach (var propDef in propertyDefs)
        {
            using var orderProbe263 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:264");
            orderProbe263.At(265);
            ValidateInitOnlyFunctionStyle(typeName, propDef);
            orderProbe263.At(266);
            ValidateAbstractPropertyBody(typeName, propDef);
            orderProbe263.At(267);
            ValidateFinalNotWithAbstractOrVirtual(typeName, propDef);
            orderProbe263.At(268);
            ValidatePropertyOverride(declaration, typeName, propDef, typeSymbol);
            orderProbe263.At(269);
            ValidatePropertyObservers(typeName, propDef, isInterface: false);
        }

        // Check for mixed auto/function-style per property name
        orderProbe222.At(273);
        foreach (var ((propName, _), group) in propertyGroups)
        {
            using var orderProbe273 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:274");
            orderProbe273.At(275);
            ValidateMixedPropertyStyle(typeName, propName, group);
            orderProbe273.At(276);
            ValidateBackingFieldCollision($"in '{typeName}'", "self.", propName, group, fieldDecls);
        }

        // Check that init properties without defaults are assigned in constructors
        orderProbe222.At(280);
        ValidateInitPropertyAssignment(typeName, body, propertyDefs);

        // Check that @readonly properties are not assigned outside __init__
        orderProbe222.At(283);
        ValidateReadonlyPropertyAssignment(typeName, body, propertyDefs);
    }

    /// <summary>
    /// Rule 3: Cannot mix auto-property and function-style for the same name,
    /// UNLESS the function-style definitions are complementary custom accessors
    /// (e.g., auto + custom setter, auto + custom getter, auto + both custom).
    /// </summary>
    private void ValidateMixedPropertyStyle(string typeName, string propName, List<PropertyDef> group)
    {
        using var orderProbe291 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:292");
        orderProbe291.At(293);
        if (group.Count < 2)
            return;

        orderProbe291.At(296);
        if (ReportTwoDefaultedAutoHalves($"in '{typeName}'", propName, group))
            return;

        orderProbe291.At(299);
        var autoDefs = group.Where(p => !p.IsFunctionStyle).ToList();
        orderProbe291.At(300);
        var functionDefs = group.Where(p => p.IsFunctionStyle).ToList();

        orderProbe291.At(302);
        if (autoDefs.Count == 0 || functionDefs.Count == 0)
            return;

        // Multiple auto-property definitions for the same name is always invalid
        orderProbe291.At(306);
        if (autoDefs.Count > 1)
        {
            using var orderProbe306 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:307");
            orderProbe306.At(308);
            AddError(_context,
                $"Property '{propName}' in '{typeName}' has duplicate auto-property declarations",
                autoDefs[1].LineStart, autoDefs[1].ColumnStart,
                code: DiagnosticCodes.Validation.MixedAutoAndFunctionStyleProperty,
                span: autoDefs[1].Span);
            orderProbe306.At(313);
            return;
        }

        // Exactly one auto-property: function-style defs must be explicit get/set accessors
        // (not PropertyAccessor.None which means it's another auto-like definition)
        orderProbe291.At(318);
        foreach (var funcDef in functionDefs)
        {
            if (funcDef.Accessor != PropertyAccessor.Get && funcDef.Accessor != PropertyAccessor.Set)
            {
                using var orderProbe320 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:321");
                orderProbe320.At(322);
                AddError(_context,
                    $"Property '{propName}' in '{typeName}' cannot mix auto-property and function-style definitions",
                    funcDef.LineStart, funcDef.ColumnStart,
                    code: DiagnosticCodes.Validation.MixedAutoAndFunctionStyleProperty,
                    span: funcDef.Span);
                orderProbe320.At(327);
                return;
            }
        }

        // Check for duplicate accessors (e.g., two custom setters)
        orderProbe291.At(332);
        var customGetters = functionDefs.Count(p => p.Accessor == PropertyAccessor.Get);
        orderProbe291.At(333);
        var customSetters = functionDefs.Count(p => p.Accessor == PropertyAccessor.Set);

        orderProbe291.At(335);
        if (customGetters > 1 || customSetters > 1)
        {
            using var orderProbe335 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:336");
            orderProbe335.At(337);
            var duplicate = functionDefs.Last();
            orderProbe335.At(338);
            AddError(_context,
                $"Property '{propName}' in '{typeName}' cannot mix auto-property and function-style definitions",
                duplicate.LineStart, duplicate.ColumnStart,
                code: DiagnosticCodes.Validation.MixedAutoAndFunctionStyleProperty,
                span: duplicate.Span);
        }

        // Otherwise: auto + complementary custom accessors is allowed
    }

    /// <summary>
    /// Rule 3's split-auto face (<see cref="ReportTwoDefaultedAutoHalves"/>) at module level. A module's
    /// split accessors "are merged … following the same rules as class-level split accessors"
    /// (properties_function_style.md, Module-Level Properties), and the emitter merges them with the
    /// class-level arm (<c>GenerateModuleLevelProperty</c> → <c>GenerateGroupedProperty</c> →
    /// <c>GenerateSplitAutoProperty</c>), so two defaulted auto halves (<c>property get a: int = 5</c> +
    /// <c>property set a: int = 6</c>) emitted ONE initializer and silently dropped the other (P21h
    /// verify; owner ruling 2026-10-28 (a): refused, not dropped). Only that face: Rule 3's other faces
    /// (an auto half pair beside a function-style accessor, an accessor-less function-style half) run at
    /// module level as they did before — ledgered, not widened in a verify round. Only the halves the
    /// name binder admitted are judged — a refused half already drew its SPY0204.
    ///
    /// <para>Rule 3b runs here too (#2409, R-KB): a module's property group is emitted onto the module
    /// class by the same arms, so a form that synthesizes <c>_Name</c> collides with a module variable
    /// <c>_name</c> exactly as it does with a field — CS0102 behind SPY0908 while the class and struct
    /// hosts drew SPY0407.</para>
    /// </summary>
    private void ValidateModuleProperties(IReadOnlyList<Statement> body)
    {
        using var orderProbe365 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:366");
        orderProbe365.At(367);
        var moduleVariables = body.OfType<VariableDeclaration>().ToList();
        orderProbe365.At(368);
        var groups = new Dictionary<(string Name, string? ExplicitInterface), List<PropertyDef>>();
        orderProbe365.At(369);
        foreach (var propDef in body.OfType<PropertyDef>())
        {
            using var orderProbe369 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:370");
            orderProbe369.At(371);
            if (!groups.TryGetValue(propDef.MemberKey(), out var group))
            {
                using var orderProbe371 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:372");
                orderProbe371.At(373);
                group = new List<PropertyDef>();
                orderProbe371.At(374);
                groups[propDef.MemberKey()] = group;
            }
            orderProbe369.At(376);
            group.Add(propDef);
        }

        orderProbe365.At(379);
        foreach (var ((propName, _), halves) in groups)
        {
            using var orderProbe379 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:380");
            orderProbe379.At(381);
            var admitted = AdmittedModuleHalves(propName, halves);
            orderProbe379.At(382);
            ReportTwoDefaultedAutoHalves("at module level", propName, admitted);
            orderProbe379.At(383);
            ValidateBackingFieldCollision("at module level", "", propName, admitted, moduleVariables);
        }
    }

    /// <summary>
    /// Rule 3's split-auto face: split auto halves (<c>property get a: int = 5</c> + <c>property set a:
    /// int = 6</c>) are one auto property, and no C# auto property holds two initializers (#2382, owner
    /// ruling 2026-10-28 (a)) — SPY0407 at the later defaulted half. Shared by a type body and module
    /// level, which emit the group through the same arm.
    /// </summary>
    /// <param name="where">The host phrase after the property's name: <c>in 'C'</c> for a type body,
    /// <c>at module level</c> for a module's properties.</param>
    /// <returns>Whether it reported.</returns>
    private bool ReportTwoDefaultedAutoHalves(string where, string propName, List<PropertyDef> group)
    {
        using var orderProbe396 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:397");
        orderProbe396.At(398);
        if (group.Any(p => p.IsFunctionStyle))
            return false;

        orderProbe396.At(401);
        var defaultedAutoDefs = group.Where(p => p.DefaultValue != null).ToList();
        orderProbe396.At(402);
        if (defaultedAutoDefs.Count < 2)
            return false;

        orderProbe396.At(405);
        AddError(_context,
            $"Property '{propName}' {where} has duplicate auto-property declarations: two auto halves carry a default; keep one",
            defaultedAutoDefs[1].LineStart, defaultedAutoDefs[1].ColumnStart,
            code: DiagnosticCodes.Validation.MixedAutoAndFunctionStyleProperty,
            span: defaultedAutoDefs[1].Span);
        orderProbe396.At(410);
        return true;
    }

    /// <summary>
    /// The halves of one module property name that NameResolver.ResolveModulePropertyDeclaration
    /// admitted, replayed with its own <see cref="NameResolver.AccessorDeclarations"/> rule in source
    /// order: the first half defined the module property symbol (else another binding owns the name and
    /// every half was refused), and a later half merges only when <c>Admits</c> its form. A type body
    /// records its refused halves (<see cref="TypeSymbol.RefusedDeclarations"/>); module level has no
    /// owning type symbol to carry that set.
    /// </summary>
    private List<PropertyDef> AdmittedModuleHalves(string propName, List<PropertyDef> halves)
    {
        using var orderProbe421 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:422");
        orderProbe421.At(423);
        if (_context.SymbolTable.Lookup(propName) is not VariableSymbol { IsModuleProperty: true } symbol
            || symbol.DeclarationSpan != halves[0].Span)
            return new List<PropertyDef>();

        orderProbe421.At(427);
        var admitted = new List<PropertyDef> { halves[0] };
        orderProbe421.At(428);
        var accessors = new NameResolver.AccessorDeclarations(isEvent: false, halves[0].LineStart);
        orderProbe421.At(429);
        accessors.Add(NameResolver.AccessorDeclarations.FormOf(halves[0]));
        orderProbe421.At(430);
        foreach (var half in halves.Skip(1))
        {
            using var orderProbe430 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:431");
            orderProbe430.At(432);
            var form = NameResolver.AccessorDeclarations.FormOf(half);
            orderProbe430.At(433);
            if (!accessors.Admits(form))
                continue;
            orderProbe430.At(435);
            accessors.Add(form);
            orderProbe430.At(436);
            admitted.Add(half);
        }
        orderProbe421.At(438);
        return admitted;
    }

    /// <summary>
    /// Rule 3b: a property form that synthesizes a NAMED backing field needs that name to be free.
    /// The spec's own function-style-setter example declares <c>_celsius</c> beside a
    /// <c>celsius</c> auto getter and hits CS0102/CS0229 on the duplicate <c>_Celsius</c> (#1307) —
    /// the storage is what the form supplies, so declaring it again is the error.
    ///
    /// <para>THREE forms synthesize that field, and this check used to know about one. All spell it
    /// <c>"_" + NameCasing.ResolveField(def.Name, def.IsNameBacktickEscaped)</c>: the mixed
    /// auto/function-style form (<c>GenerateMixedAutoCustomProperty</c>), the OBSERVER form
    /// (<c>GenerateObserverProperty</c>, #416) and the lone auto SET half (<c>GenerateAutoProperty</c>:
    /// C# has no set-only auto property, so its storage is a named field, #2395). An observer property is a pure auto-property — no
    /// function-style def in its group — so the old guard returned before looking at the field list
    /// while the emitter went on writing the field, and the collision came back as CS0102 behind
    /// SPY0908 where its mixed-form twin drew this clean SPY0407 (#1456).</para>
    ///
    /// <para>The predicate is therefore "does this group synthesize a named backing field", asked of
    /// the emitter's three forms, rather than the shape of one of them. Any other pure auto-property
    /// still gets C#'s compiler-generated field and is still not this rule's business.</para>
    ///
    /// <para>Mutation-tested: reverting the guard to <c>!group.Any(p => p.IsFunctionStyle)</c> turns
    /// <c>experimental/property_observers_backing_field_collision_1456</c> red.</para>
    ///
    /// <para>Every host that emits these forms runs it: a type body against its fields, and module
    /// level against its module variables (#2409) — the module class holds both.</para>
    /// </summary>
    /// <param name="where">The host phrase after the property's name: <c>in 'C'</c> or <c>at module level</c>.</param>
    /// <param name="receiver">How an accessor body spells the field: <c>self.</c> in a type, nothing at module level.</param>
    private void ValidateBackingFieldCollision(string where, string receiver, string propName,
        List<PropertyDef> group, List<VariableDeclaration> fieldDecls)
    {
        using var orderProbe469 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:470");
        orderProbe469.At(471);
        var autoDef = group.FirstOrDefault(p => !p.IsFunctionStyle);
        orderProbe469.At(472);
        if (autoDef == null)
            return;

        orderProbe469.At(475);
        var isMixedForm = group.Any(p => p.IsFunctionStyle);
        orderProbe469.At(476);
        var isObserverForm = group.Any(p => !p.IsFunctionStyle && p.Observers.Length > 0);
        // An abstract lone set half declares no storage (`abstract T Name { set; }`), so no field to collide with.
        orderProbe469.At(478);
        var isLoneAutoSetter = group.Count == 1 && autoDef.Accessor == PropertyAccessor.Set
            && !autoDef.Decorators.Any(d => !d.IsBracketAttribute && d.Name == DecoratorNames.Abstract);
        orderProbe469.At(480);
        if (!isMixedForm && !isObserverForm && !isLoneAutoSetter)
            return;

        orderProbe469.At(483);
        var backingField = "_" + NameCasing.ResolveField(autoDef.Name, autoDef.IsNameBacktickEscaped);
        orderProbe469.At(484);
        var collision = fieldDecls.FirstOrDefault(f =>
            NameCasing.ResolveField(f.Name, f.IsNameBacktickEscaped) == backingField);
        orderProbe469.At(486);
        if (collision == null)
            return;

        // The mixed form is named by what it mixes; the observer form is named by its observers.
        // All three supply the storage, so the remedy is the same sentence — except that a
        // write-only property has no accessor body to go on writing the field.
        orderProbe469.At(492);
        var supplier = isMixedForm
            ? "The mixed auto/function-style form supplies the storage"
            : isObserverForm
                ? "An observed property supplies the storage"
                : "A write-only auto-property supplies the storage";
        orderProbe469.At(497);
        var remedy = isMixedForm || isObserverForm
            ? $"('property {propName}: ... = ...'); the accessors go on writing '{receiver}{collision.Name}'"
            : $"('property set {propName}: ... = ...')";

        orderProbe469.At(501);
        AddError(_context,
            $"Property '{propName}' {where} synthesizes the backing field '{backingField}', "
            + $"which the declared field '{collision.Name}' already occupies. {supplier} — drop the "
            + $"field declaration and move its default onto the property {remedy}",
            collision.LineStart, collision.ColumnStart,
            code: DiagnosticCodes.Validation.MixedAutoAndFunctionStyleProperty,
            span: collision.Span);
    }

    /// <summary>
    /// Rule 4: 'property init' is only valid for auto-properties.
    /// </summary>
    private void ValidateInitOnlyFunctionStyle(string typeName, PropertyDef propDef)
    {
        if (propDef.Accessor == PropertyAccessor.Init && propDef.IsFunctionStyle)
        {
            AddError(_context,
                $"'property init' for '{propDef.Name}' in '{typeName}' is only valid for auto-properties, not function-style",
                propDef.LineStart, propDef.ColumnStart,
                code: DiagnosticCodes.Validation.InitOnlyFunctionStyleProperty,
                span: propDef.Span);
        }
    }

    /// <summary>
    /// Rule 5: @abstract properties must have ellipsis body.
    /// An abstract function-style property body must be exactly one statement
    /// that is either an ellipsis literal or a pass statement.
    /// </summary>
    private void ValidateAbstractPropertyBody(string typeName, PropertyDef propDef)
    {
        using var orderProbe530 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:531");
        orderProbe530.At(532);
        bool isAbstract = Shared.MemberClassification.HasAbstractDecorator(propDef.Decorators);
        orderProbe530.At(533);
        if (!isAbstract || !propDef.IsFunctionStyle)
            return;

        orderProbe530.At(536);
        bool isEllipsisBody = AstHelper.IsAbstractStubBody(propDef.Body);

        orderProbe530.At(538);
        if (!isEllipsisBody)
        {
            AddError(_context,
                $"@abstract property '{propDef.Name}' in '{typeName}' must have '...' (ellipsis) body",
                propDef.LineStart, propDef.ColumnStart,
                code: DiagnosticCodes.Validation.AbstractPropertyMustHaveEllipsisBody,
                span: propDef.Span);
        }
    }

    /// <summary>
    /// Rule 6: @final cannot be combined with @abstract or @virtual.
    /// </summary>
    private void ValidateFinalNotWithAbstractOrVirtual(string typeName, PropertyDef propDef)
    {
        using var orderProbe551 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:552");
        orderProbe551.At(553);
        bool isFinal = propDef.Decorators.Any(d => d.Name == DecoratorNames.Final);
        orderProbe551.At(554);
        if (!isFinal)
            return;

        orderProbe551.At(557);
        bool isAbstract = Shared.MemberClassification.HasAbstractDecorator(propDef.Decorators);
        orderProbe551.At(558);
        bool isVirtual = propDef.Decorators.Any(d => d.Name == DecoratorNames.Virtual);

        orderProbe551.At(560);
        if (isAbstract)
        {
            AddError(_context,
                $"Property '{propDef.Name}' in '{typeName}' cannot be both @final and @abstract",
                propDef.LineStart, propDef.ColumnStart,
                code: DiagnosticCodes.Validation.FinalWithAbstractOrVirtual,
                span: propDef.Span);
        }

        orderProbe551.At(569);
        if (isVirtual)
        {
            AddError(_context,
                $"Property '{propDef.Name}' in '{typeName}' cannot be both @final and @virtual",
                propDef.LineStart, propDef.ColumnStart,
                code: DiagnosticCodes.Validation.FinalWithAbstractOrVirtual,
                span: propDef.Span);
        }
    }

    /// <summary>
    /// Rule 7: @override property must have a matching virtual/abstract property in the base class
    /// with a compatible (covariant) return type.
    /// </summary>
    private void ValidatePropertyOverride(
        Statement declaration, string typeName, PropertyDef propDef, TypeSymbol? typeSymbol)
    {
        using var orderProbe584 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:585");
        orderProbe584.At(586);
        bool isOverride = propDef.Decorators.Any(d => d.Name == DecoratorNames.Override);
        orderProbe584.At(587);
        if (!isOverride || typeSymbol == null)
            return;

        orderProbe584.At(590);
        var baseType = typeSymbol.BaseType;
        orderProbe584.At(591);
        if (baseType == null)
        {
            using var orderProbe591 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:592");
            orderProbe591.At(593);
            AddError(_context,
                $"Property '{propDef.Name}' in '{typeName}' is marked @override but the class has no base class",
                propDef.LineStart, propDef.ColumnStart,
                code: DiagnosticCodes.Validation.InvalidPropertyOverride,
                span: propDef.Span);
            orderProbe591.At(598);
            return;
        }

        orderProbe584.At(601);
        var (baseProp, baseOwner) = TypeHierarchyService.FindProperty(baseType, propDef.Name);
        orderProbe584.At(602);
        if (baseProp == null)
        {
            using var orderProbe602 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:603");
            orderProbe602.At(604);
            AddError(_context,
                $"Property '{propDef.Name}' in '{typeName}' is marked @override but no matching property exists in base class '{baseType.Name}'",
                propDef.LineStart, propDef.ColumnStart,
                code: DiagnosticCodes.Validation.InvalidPropertyOverride,
                span: propDef.Span);
            orderProbe602.At(609);
            return;
        }

        orderProbe584.At(612);
        if (!baseProp.IsVirtual && !baseProp.IsAbstract && !baseProp.IsOverride)
        {
            using var orderProbe612 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:613");
            orderProbe612.At(614);
            AddError(_context,
                $"Cannot override property '{propDef.Name}' because the base class property in '{baseType.Name}' is not marked @virtual or @abstract",
                propDef.LineStart, propDef.ColumnStart,
                code: DiagnosticCodes.Validation.InvalidPropertyOverride,
                span: propDef.Span);
            orderProbe612.At(619);
            return;
        }

        // A property is named by the method rule (NameCasing.ResolveMethod), so a mixed-escape
        // override emits a different C# name than the property it overrides — refused by name, as the
        // method twin is (SPY0248), rather than as CS0115 behind SPY0908 (#2033).
        orderProbe584.At(625);
        if (baseOwner?.ClrType == null
            && Shared.MemberClassification.MethodSpellingsDiffer(
                propDef.Name, baseProp.IsNameBacktickEscaped, propDef.IsNameBacktickEscaped))
        {
            using var orderProbe627 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:628");
            orderProbe627.At(629);
            AddError(_context,
                $"Property {Shared.MemberClassification.Spelling(propDef.Name, propDef.IsNameBacktickEscaped)} "
                + $"overrides '{baseOwner?.Name}.{propDef.Name}', which is declared as "
                + $"{Shared.MemberClassification.Spelling(baseProp.Name, baseProp.IsNameBacktickEscaped)}; "
                + "implement it with the same spelling",
                propDef.LineStart, propDef.ColumnStart,
                code: DiagnosticCodes.Validation.InvalidPropertyOverride,
                span: propDef.Span);
            orderProbe627.At(637);
            return;
        }

        // Check covariant return type: the derived property type must be assignable to the base property type
        orderProbe584.At(641);
        var derivedPropSymbol = typeSymbol.FindProperty(propDef.Name, propDef.ExplicitInterface);
        orderProbe584.At(642);
        if (derivedPropSymbol != null && baseProp.Type is not UnknownType && derivedPropSymbol.Type is not UnknownType)
        {
            if (!derivedPropSymbol.Type.IsAssignableTo(baseProp.Type))
            {
                AddError(_context,
                    $"Property '{propDef.Name}' in '{typeName}' has type '{derivedPropSymbol.Type.GetDisplayName()}' which is not compatible with base property type '{baseProp.Type.GetDisplayName()}'",
                    propDef.LineStart, propDef.ColumnStart,
                    code: DiagnosticCodes.Validation.InvalidPropertyOverride,
                    span: propDef.Span);
            }
        }
    }

    /// <summary>
    /// Rule 9 (#416): 'before_set'/'after_set' observers are only valid on a settable
    /// auto-property. Rejects observers on function-style, @abstract, @override, interface,
    /// @readonly / get-only / init-only targets (SPY0490), and rejects a duplicate observer of
    /// the same kind (SPY0491).
    /// </summary>
    private void ValidatePropertyObservers(string typeName, PropertyDef propDef, bool isInterface)
    {
        using var orderProbe661 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:662");
        orderProbe661.At(663);
        if (propDef.Observers.IsEmpty)
            return;

        orderProbe661.At(666);
        var firstObserver = propDef.Observers[0];
        orderProbe661.At(667);
        string? invalidReason = DetermineObserverTargetError(propDef, isInterface);
        orderProbe661.At(668);
        if (invalidReason != null)
        {
            AddError(_context,
                $"Property observers on '{propDef.Name}' in '{typeName}' are only valid on a settable " +
                $"auto-property, but this is {invalidReason}",
                firstObserver.LineStart, firstObserver.ColumnStart,
                code: DiagnosticCodes.Validation.PropertyObserverInvalidTarget,
                span: firstObserver.Span ?? propDef.Span);
        }

        // Each observer kind may appear at most once.
        orderProbe661.At(679);
        bool seenBeforeSet = false;
        orderProbe661.At(680);
        bool seenAfterSet = false;
        orderProbe661.At(681);
        foreach (var observer in propDef.Observers)
        {
            using var orderProbe681 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:682");
            orderProbe681.At(683);
            bool duplicate = observer.Kind == ObserverKind.BeforeSet ? seenBeforeSet : seenAfterSet;
            orderProbe681.At(684);
            if (duplicate)
            {
                using var orderProbe684 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:685");
                orderProbe684.At(686);
                var keyword = observer.Kind == ObserverKind.BeforeSet ? "before_set" : "after_set";
                orderProbe684.At(687);
                AddError(_context,
                    $"Property '{propDef.Name}' in '{typeName}' has more than one '{keyword}' observer",
                    observer.LineStart, observer.ColumnStart,
                    code: DiagnosticCodes.Validation.DuplicatePropertyObserver,
                    span: observer.Span ?? propDef.Span);
            }

            orderProbe681.At(694);
            if (observer.Kind == ObserverKind.BeforeSet)
                seenBeforeSet = true;
            else
                seenAfterSet = true;
        }
    }

    /// <summary>
    /// Returns a user-facing noun phrase describing why <paramref name="propDef"/> cannot carry
    /// observers, or null if it is a valid (settable auto-property) target.
    /// </summary>
    private static string? DetermineObserverTargetError(PropertyDef propDef, bool isInterface)
    {
        using var orderProbe705 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:706");
        orderProbe705.At(707);
        if (isInterface)
            return "an interface property";
        orderProbe705.At(709);
        if (propDef.IsFunctionStyle)
            return "a function-style property";
        orderProbe705.At(711);
        if (Shared.MemberClassification.HasAbstractDecorator(propDef.Decorators))
            return "an @abstract property";
        orderProbe705.At(713);
        if (propDef.Decorators.Any(d => d.Name == DecoratorNames.Override))
            return "an @override property";
        orderProbe705.At(715);
        if (propDef.Decorators.Any(d => d.Name == DecoratorNames.Readonly))
            return "a @readonly property (no setter)";
        orderProbe705.At(717);
        return propDef.Accessor switch
        {
            PropertyAccessor.Get => "a get-only property (no setter)",
            PropertyAccessor.Init => "an init-only property (no setter)",
            PropertyAccessor.Set => "a set-only property (no standard get/set accessor)",
            _ => null,
        };
    }

    /// <summary>
    /// Rule 8: Init properties without defaults must be assigned in every constructor.
    /// </summary>
    private void ValidateInitPropertyAssignment(string typeName, IReadOnlyList<Statement> body, List<PropertyDef> propertyDefs)
    {
        using var orderProbe729 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:730");
        // Collect init properties without defaults
        orderProbe729.At(732);
        var initPropsWithoutDefaults = propertyDefs
            .Where(p => p.Accessor == PropertyAccessor.Init && !p.IsFunctionStyle && p.DefaultValue == null)
            .ToList();

        orderProbe729.At(736);
        if (initPropsWithoutDefaults.Count == 0)
            return;

        // Find all __init__ methods (constructors)
        orderProbe729.At(740);
        var initMethods = body.OfType<FunctionDef>().Where(f => f.Name == DunderNames.Init).ToList();

        orderProbe729.At(742);
        if (initMethods.Count == 0)
        {
            using var orderProbe742 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:743");
            // No constructor at all — all init properties without defaults are unassigned
            orderProbe742.At(745);
            foreach (var prop in initPropsWithoutDefaults)
            {
                AddError(_context,
                    $"Init property '{prop.Name}' in '{typeName}' must be assigned in every constructor",
                    prop.LineStart, prop.ColumnStart,
                    code: DiagnosticCodes.Validation.InitPropertyNotAssigned,
                    span: prop.Span);
            }
            orderProbe742.At(753);
            return;
        }

        // Check each constructor
        orderProbe729.At(757);
        var propNames = initPropsWithoutDefaults.Select(p => p.Name).ToList();
        orderProbe729.At(758);
        foreach (var initMethod in initMethods)
        {
            using var orderProbe758 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:759");
            orderProbe758.At(760);
            var assignedNames = CollectGuaranteedSelfAssignments(initMethod, propNames, _context.ControlFlowGraphs);
            orderProbe758.At(761);
            foreach (var prop in initPropsWithoutDefaults)
            {
                if (!assignedNames.Contains(prop.Name))
                {
                    AddError(_context,
                        $"Init property '{prop.Name}' in '{typeName}' must be assigned in every constructor",
                        initMethod.LineStart, initMethod.ColumnStart,
                        code: DiagnosticCodes.Validation.InitPropertyNotAssigned,
                        span: initMethod.Span);
                }
            }
        }
    }

    /// <summary>
    /// Collects names of members that are guaranteed to be assigned via self.{name} = ...
    /// on all paths through the method body, using CFG-based forward "must-assign" analysis.
    /// </summary>
    private static HashSet<string> CollectGuaranteedSelfAssignments(
        FunctionDef initMethod,
        IReadOnlyCollection<string> allProperties,
        ControlFlowGraphCache cfgCache)
    {
        using var orderProbe782 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:783");
        // Key on the FunctionDef so this graph is shared with ControlFlowValidator/StructRulesValidator.
        orderProbe782.At(785);
        var cfg = cfgCache.GetOrBuild(initMethod);

        orderProbe782.At(787);
        var rpo = cfg.GetReversePostOrder();

        // For each block, compute which self.{name} assignments it contains
        orderProbe782.At(790);
        var blockAssignments = new Dictionary<BasicBlock, HashSet<string>>();
        orderProbe782.At(791);
        foreach (var block in cfg.Blocks)
        {
            using var orderProbe791 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:792");
            orderProbe791.At(793);
            var assigns = new HashSet<string>();
            orderProbe791.At(794);
            foreach (var stmt in block.Statements)
            {
                if (stmt is Assignment { Operator: AssignmentOperator.Assign, Target: MemberAccess { Object: Identifier { Name: "self" }, Member: var member } })
                {
                    assigns.Add(member);
                }
            }
            orderProbe791.At(801);
            blockAssignments[block] = assigns;
        }

        // Forward "must-assign" dataflow analysis using worklist algorithm
        // mustAssignIn[block] = intersection of:
        //   - mustAssignOut[pred] for normal predecessors
        //   - mustAssignIn[pred] for exception predecessors (conservative: assumes no
        //     statements in the excepting block completed)
        // mustAssignOut[block] = mustAssignIn[block] union blockAssignments[block]
        orderProbe782.At(810);
        var mustAssignIn = new Dictionary<BasicBlock, HashSet<string>>();
        orderProbe782.At(811);
        var mustAssignOut = new Dictionary<BasicBlock, HashSet<string>>();
        // Optimistic initialization for forward must-analysis: non-entry blocks start as
        // "all properties assigned." Intersection with predecessors drains any overestimates
        // during worklist iteration. This produces the same fixpoint as empty initialization
        // but converges faster on straight-line constructors (the common case).
        // NOTE: This pattern is correct for must-analysis (intersection) but would be wrong
        // for may-analysis (union), where blocks must start empty.
        orderProbe782.At(818);
        var universalSet = new HashSet<string>(allProperties);
        orderProbe782.At(819);
        foreach (var block in cfg.Blocks)
        {
            if (block == cfg.Entry)
            {
                using var orderProbe821 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:822");
                orderProbe821.At(823);
                mustAssignIn[block] = new HashSet<string>();
                orderProbe821.At(824);
                mustAssignOut[block] = new HashSet<string>();
            }
            else
            {
                using var orderProbe826 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:827");
                orderProbe826.At(828);
                mustAssignIn[block] = new HashSet<string>(universalSet);
                orderProbe826.At(829);
                mustAssignOut[block] = new HashSet<string>(universalSet);
            }
        }

        orderProbe782.At(833);
        var changed = true;
        orderProbe782.At(834);
        while (changed)
        {
            using var orderProbe834 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:835");
            orderProbe834.At(836);
            changed = false;
            orderProbe834.At(837);
            foreach (var block in rpo)
            {
                using var orderProbe837 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:838");
                orderProbe837.At(839);
                if (block == cfg.Entry)
                    continue;

                // Compute mustIn as intersection of all predecessor contributions
                orderProbe837.At(843);
                HashSet<string>? computedIn = null;

                // Normal predecessors: use their output (assignments completed)
                orderProbe837.At(846);
                foreach (var pred in block.Predecessors)
                {
                    if (computedIn == null)
                        computedIn = new HashSet<string>(mustAssignOut[pred]);
                    else
                        computedIn.IntersectWith(mustAssignOut[pred]);
                }

                // Exception predecessors: use their input (conservative — exception may
                // have occurred before any statement in the predecessor completed)
                orderProbe837.At(856);
                foreach (var pred in block.ExceptionPredecessors)
                {
                    if (computedIn == null)
                        computedIn = new HashSet<string>(mustAssignIn[pred]);
                    else
                        computedIn.IntersectWith(mustAssignIn[pred]);
                }

                orderProbe837.At(864);
                computedIn ??= new HashSet<string>();

                // mustAssignOut = mustIn union block's own assignments
                orderProbe837.At(867);
                var newOut = new HashSet<string>(computedIn);
                orderProbe837.At(868);
                newOut.UnionWith(blockAssignments[block]);

                orderProbe837.At(870);
                if (!computedIn.SetEquals(mustAssignIn[block]) || !newOut.SetEquals(mustAssignOut[block]))
                {
                    using var orderProbe870 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:871");
                    orderProbe870.At(872);
                    mustAssignIn[block] = computedIn;
                    orderProbe870.At(873);
                    mustAssignOut[block] = newOut;
                    orderProbe870.At(874);
                    changed = true;
                }
            }
        }

        orderProbe782.At(879);
        return mustAssignOut[cfg.Exit];
    }

    private void ValidateReadonlyPropertyAssignment(string typeName, IReadOnlyList<Statement> body, List<PropertyDef> propertyDefs)
    {
        using var orderProbe882 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:883");
        orderProbe882.At(884);
        var readonlyProps = new HashSet<string>(
            propertyDefs
                .Where(p => p.Decorators.Any(d => d.Name == DecoratorNames.Readonly))
                .Select(p => p.Name));

        orderProbe882.At(889);
        if (readonlyProps.Count == 0)
            return;

        orderProbe882.At(892);
        foreach (var member in body)
        {
            using var orderProbe892 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:893");
            orderProbe892.At(894);
            if (member is not FunctionDef method || method.Name == DunderNames.Init)
                continue;

            orderProbe892.At(897);
            WalkForReadonlyAssignments(typeName, method.Body, readonlyProps);
        }
    }

    private void WalkForReadonlyAssignments(string typeName, IReadOnlyList<Statement> statements, HashSet<string> readonlyProps)
    {
        foreach (var stmt in statements)
        {
            using var orderProbe903 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("PropertyValidator.cs:904");
            orderProbe903.At(905);
            if (stmt is Assignment { Target: MemberAccess { Object: Identifier { Name: "self" }, Member: var member } } assign
                && readonlyProps.Contains(member))
            {
                AddError(_context,
                    $"Cannot assign to @readonly property '{member}' outside of __init__",
                    assign.LineStart, assign.ColumnStart,
                    code: DiagnosticCodes.Validation.ReadonlyPropertyAssignment,
                    span: assign.Span);
            }

            orderProbe903.At(915);
            foreach (var child in GetChildStatements(stmt))
            {
                WalkForReadonlyAssignments(typeName, child, readonlyProps);
            }
        }
    }

    private static IEnumerable<IReadOnlyList<Statement>> GetChildStatements(Statement stmt)
    {
        switch (stmt)
        {
            case IfStatement ifStmt:
                yield return ifStmt.ThenBody;
                foreach (var elif in ifStmt.ElifClauses)
                    yield return elif.Body;
                if (ifStmt.ElseBody.Length > 0)
                    yield return ifStmt.ElseBody;
                break;
            case ForStatement forStmt:
                yield return forStmt.Body;
                break;
            case WhileStatement whileStmt:
                yield return whileStmt.Body;
                break;
            case TryStatement tryStmt:
                yield return tryStmt.Body;
                foreach (var handler in tryStmt.Handlers)
                    yield return handler.Body;
                if (tryStmt.FinallyBody.Length > 0)
                    yield return tryStmt.FinallyBody;
                if (tryStmt.ElseBody.Length > 0)
                    yield return tryStmt.ElseBody;
                break;
            case WithStatement withStmt:
                yield return withStmt.Body;
                break;
            case MatchStatement matchStmt:
                foreach (var matchCase in matchStmt.Cases)
                    yield return matchCase.Body;
                break;
            case DeferStatement deferStmt:
                yield return deferStmt.Body;
                break;
            case DecoratedStatement decorated:
                // @suppress wrapper (#1024): suppression is warning-only metadata; the readonly
                // assignment *error* inside must still be found (errors are never suppressible).
                yield return new[] { decorated.Statement };
                break;
            default:
                // walker-default-contract: any kind not listed above is deliberately ignored by
                // this walker (rostered in DispatchSiteInventoryTests).
                break;
        }
    }
}
