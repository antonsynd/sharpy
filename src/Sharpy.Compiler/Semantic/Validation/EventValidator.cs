using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Validates event declarations in classes and structs.
///
/// Rules:
/// 1. Function-style event must have both add and remove accessors (SPY0420)
/// (an event sharing its name with a field or method is the member seam's SPY0204 at the later
/// declaration, NameResolver.TryDeclareMember — SPY0421/SPY0422 retired into it, P21g D3, #2360)
/// 4. @abstract event must have ellipsis body (SPY0423)
/// 5. @final cannot be combined with @abstract or @virtual (SPY0410, reuses property code)
/// 6. @override event must have matching virtual/abstract base event (future)
/// 7. An accessor's parameter list must be expressible as a C# accessor's (SPY0496)
/// </summary>
internal class EventValidator : SemanticValidatorBase
{
    public override string Name => "EventValidator";
    public override int Order => 412; // Between PropertyValidator (410) and VarianceValidator (415)

    private ICompilerLogger _logger = NullLogger.Instance;
    private SemanticContext _context = null!;

    public override void Validate(Module module, SemanticContext context)
    {
        using var orderProbe28 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EventValidator.cs:29");
        orderProbe28.At(30);
        _context = context;
        orderProbe28.At(31);
        _logger = context.Logger;
        orderProbe28.At(32);
        _logger.LogDebug("Starting event validation");

        orderProbe28.At(34);
        foreach (var stmt in module.Body)
        {
            ValidateTypeStatement(stmt);
        }

        // Rule 7 runs over every event regardless of what declares it — see the twin in
        // PropertyValidator. An event accessor receives exactly the one handler C# hands it as the
        // implicit `value`, so it has no argument list to vary (#1406).
        orderProbe28.At(42);
        foreach (var eventDef in EnumerateAllEvents(module.Body))
            ValidateAccessorParameterShape(eventDef);
    }

    /// <summary>Every <see cref="EventDef"/> the module declares, at any nesting depth.</summary>
    private static IEnumerable<EventDef> EnumerateAllEvents(IEnumerable<Statement> body)
    {
        foreach (var stmt in body)
        {
            switch (stmt.UnwrapDecorated())
            {
                case EventDef eventDef:
                    yield return eventDef;
                    break;
                case ClassDef classDef:
                    foreach (var nested in EnumerateAllEvents(classDef.Body))
                        yield return nested;
                    break;
                case StructDef structDef:
                    foreach (var nested in EnumerateAllEvents(structDef.Body))
                        yield return nested;
                    break;
                case InterfaceDef interfaceDef:
                    foreach (var nested in EnumerateAllEvents(interfaceDef.Body))
                        yield return nested;
                    break;
            }
        }
    }

    /// <summary>
    /// Rule 7: an event accessor receives exactly one handler, as C#'s implicit <c>value</c>, so
    /// <c>self</c> plus one handler parameter is the whole expressible shape (#1406). A variadic
    /// bound as its ELEMENT type, so a body treating it as a sequence was refused with a type error
    /// about the delegate rather than about the declaration; wrapping it as an array — #1292's fix
    /// for ordinary parameters — would type-check and then emit a length call against a single
    /// delegate, because a C# event accessor has no <c>params T[]</c> backing to wrap onto.
    /// </summary>
    private void ValidateAccessorParameterShape(EventDef eventDef)
    {
        using var orderProbe80 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EventValidator.cs:81");
        orderProbe80.At(82);
        if (!eventDef.IsFunctionStyle)
            return;

        orderProbe80.At(85);
        var accessorWord = eventDef.Accessor == EventAccessor.Remove ? "remove" : "add";

        orderProbe80.At(87);
        foreach (var param in eventDef.Parameters)
        {
            using var orderProbe87 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EventValidator.cs:88");
            orderProbe87.At(89);
            if (string.Equals(param.Name, PythonNames.Self, StringComparison.OrdinalIgnoreCase))
                continue;
            orderProbe87.At(91);
            if (!param.IsVariadic)
                continue;

            orderProbe87.At(94);
            AddError(_context,
                $"Variadic parameter '*{param.Name}' cannot appear in the '{accessorWord}' accessor of "
                + $"event '{eventDef.Name}'. An event accessor receives exactly one handler from C# "
                + "and has no argument list to vary — take a single handler parameter, and let the "
                + "caller subscribe more than once.",
                param.LineStart, param.ColumnStart,
                code: DiagnosticCodes.Validation.AccessorParameterNotExpressible,
                span: param.Span);
            orderProbe87.At(102);
            return;
        }
    }

    /// <summary>
    /// Validates one type declaration and, recursively, the types NESTED inside it. Nested types were
    /// never event-validated at all before — this walked <c>module.Body</c> only — so an unpaired
    /// accessor or an abstractness disagreement inside a nested class reached codegen unreported.
    /// Mirrors <c>AbstractMemberValidator.ValidateClass</c>, which already recurses.
    /// </summary>
    /// <param name="ownerSymbol">
    /// The declaring type's symbol. Threaded rather than looked up by name because a NESTED type's
    /// symbol lives in its enclosing type's scope, where the global <c>LookupType</c> cannot see it
    /// (#1371); without this the owner would read as non-abstract and every implicit-stub verdict
    /// inside a nested type would be wrong.
    /// </param>
    /// <summary>
    /// Validates one type declaration and every type nested inside it.
    ///
    /// <para>This validator used to thread the enclosing symbol down the recursion and walk
    /// <c>NestedTypes</c> by hand — the right answer, arrived at independently, in one validator out
    /// of thirteen. It now asks <see cref="SemanticContext.LookupDeclaredType"/>, which is that same
    /// walk shared by all of them (#1461). The hand-rolled copy is deleted rather than left beside
    /// the shared one: two spellings of the same resolution is how the answers drift apart.</para>
    /// </summary>
    private void ValidateTypeStatement(Statement stmt)
    {
        switch (stmt)
        {
            case ClassDef classDef:
                ValidateTypeBody(classDef.Name, classDef.Body,
                    _context.LookupDeclaredType(classDef, classDef.Name));
                ValidateNestedTypes(classDef.Body);
                break;
            case StructDef structDef:
                ValidateTypeBody(structDef.Name, structDef.Body,
                    _context.LookupDeclaredType(structDef, structDef.Name));
                ValidateNestedTypes(structDef.Body);
                break;
            case InterfaceDef interfaceDef:
                ValidateInterfaceEvents(interfaceDef.Name, interfaceDef.Body);
                ValidateNestedTypes(interfaceDef.Body);
                break;
            default:
                // walker-default-contract: any kind not listed above is deliberately ignored by
                // this walker (rostered in DispatchSiteInventoryTests).
                break;
        }
    }

    private void ValidateNestedTypes(IReadOnlyList<Statement> body)
    {
        foreach (var member in body)
        {
            if (TypeStatementName(member) != null)
                ValidateTypeStatement(member);
        }
    }

    private static string? TypeStatementName(Statement stmt) => stmt switch
    {
        ClassDef c => c.Name,
        StructDef s => s.Name,
        InterfaceDef i => i.Name,
        _ => null
    };

    private void ValidateTypeBody(string typeName, IReadOnlyList<Statement> body, TypeSymbol? ownerSymbol)
    {
        using var orderProbe169 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EventValidator.cs:170");
        // Collect events from the body
        orderProbe169.At(172);
        var eventDefs = new List<EventDef>();

        orderProbe169.At(174);
        foreach (var member in body)
        {
            switch (member)
            {
                case EventDef eventDef:
                    eventDefs.Add(eventDef);
                    break;
            }
        }

        // Group events by name to detect unpaired accessors
        orderProbe169.At(185);
        var eventGroups = new Dictionary<string, List<EventDef>>();
        orderProbe169.At(186);
        foreach (var eventDef in eventDefs)
        {
            using var orderProbe186 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EventValidator.cs:187");
            orderProbe186.At(188);
            if (!eventGroups.TryGetValue(eventDef.Name, out var group))
            {
                using var orderProbe188 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EventValidator.cs:189");
                orderProbe188.At(190);
                group = new List<EventDef>();
                orderProbe188.At(191);
                eventGroups[eventDef.Name] = group;
            }
            orderProbe186.At(193);
            group.Add(eventDef);
        }

        // Check each event definition
        orderProbe169.At(197);
        foreach (var eventDef in eventDefs)
        {
            using var orderProbe197 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EventValidator.cs:198");
            orderProbe197.At(199);
            ValidateAbstractEventBody(typeName, eventDef);
            orderProbe197.At(200);
            ValidateFinalNotWithAbstractOrVirtual(typeName, eventDef);
            orderProbe197.At(201);
            ValidateMixedEscapeOverride(eventDef, ownerSymbol);
        }

        // Check for unpaired function-style accessors and abstractness agreement
        orderProbe169.At(205);
        foreach (var (eventName, group) in eventGroups)
        {
            using var orderProbe205 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EventValidator.cs:206");
            orderProbe205.At(207);
            ValidateUnpairedAccessors(typeName, eventName, group);
            orderProbe205.At(208);
            ValidateAccessorAbstractnessAgreement(typeName, eventName, group, ownerSymbol);
        }
    }

    /// <summary>
    /// An event is named by the method rule (<c>NameCasing.ResolveMethod</c>), so a mixed-escape
    /// <c>@override</c> emits a different C# name than the event it overrides: refused by name, as the
    /// method twin is (SPY0248), rather than as CS0115 behind SPY0908 (#2033).
    /// </summary>
    private void ValidateMixedEscapeOverride(EventDef eventDef, TypeSymbol? ownerSymbol)
    {
        using var orderProbe217 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EventValidator.cs:218");
        orderProbe217.At(219);
        if (ownerSymbol == null || !eventDef.Decorators.Any(d => d.Name == DecoratorNames.Override))
            return;

        orderProbe217.At(222);
        foreach (var baseType in TypeHierarchyService.GetAllBaseTypes(ownerSymbol, _context.SemanticBinding))
        {
            using var orderProbe222 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EventValidator.cs:223");
            orderProbe222.At(224);
            var baseEvent = baseType.Events.FirstOrDefault(e => e.Name == eventDef.Name);
            orderProbe222.At(225);
            if (baseEvent == null)
                continue;

            orderProbe222.At(228);
            if (baseType.ClrType == null
                && MemberClassification.MethodSpellingsDiffer(
                    eventDef.Name, baseEvent.IsNameBacktickEscaped, eventDef.IsNameBacktickEscaped))
            {
                AddError(_context,
                    $"Event {MemberClassification.Spelling(eventDef.Name, eventDef.IsNameBacktickEscaped)} "
                    + $"overrides '{baseType.Name}.{eventDef.Name}', which is declared as "
                    + $"{MemberClassification.Spelling(baseEvent.Name, baseEvent.IsNameBacktickEscaped)}; "
                    + "implement it with the same spelling",
                    eventDef.LineStart, eventDef.ColumnStart,
                    code: DiagnosticCodes.Semantic.InvalidOverride,
                    span: eventDef.Span);
            }
            orderProbe222.At(241);
            return;
        }
    }

    private void ValidateInterfaceEvents(string typeName, IReadOnlyList<Statement> body)
    {
        using var orderProbe245 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EventValidator.cs:246");
        orderProbe245.At(247);
        var eventDefs = new List<EventDef>();
        orderProbe245.At(248);
        var eventGroups = new Dictionary<string, List<EventDef>>();

        orderProbe245.At(250);
        foreach (var member in body)
        {
            switch (member)
            {
                case EventDef eventDef:
                    eventDefs.Add(eventDef);
                    if (!eventGroups.TryGetValue(eventDef.Name, out var group))
                    {
                        using var orderProbe256 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EventValidator.cs:257");
                        orderProbe256.At(258);
                        group = new List<EventDef>();
                        orderProbe256.At(259);
                        eventGroups[eventDef.Name] = group;
                    }
                    group.Add(eventDef);
                    break;
            }
        }

        orderProbe245.At(266);
        foreach (var eventDef in eventDefs)
        {
            ValidateAbstractEventBody(typeName, eventDef);
        }

        orderProbe245.At(271);
        foreach (var (eventName, group) in eventGroups)
        {
            ValidateUnpairedAccessors(typeName, eventName, group);
        }
    }

    /// <summary>
    /// Rule 1: Function-style events must have both add and remove accessors.
    /// </summary>
    private void ValidateUnpairedAccessors(string typeName, string eventName, List<EventDef> group)
    {
        using var orderProbe280 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EventValidator.cs:281");
        // Only applies to function-style events
        orderProbe280.At(283);
        if (!group.Any(e => e.IsFunctionStyle))
            return;

        orderProbe280.At(286);
        bool hasAdd = group.Any(e => e.Accessor == EventAccessor.Add);
        orderProbe280.At(287);
        bool hasRemove = group.Any(e => e.Accessor == EventAccessor.Remove);

        orderProbe280.At(289);
        if (hasAdd && !hasRemove)
        {
            using var orderProbe289 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EventValidator.cs:290");
            orderProbe289.At(291);
            var addDef = group.First(e => e.Accessor == EventAccessor.Add);
            orderProbe289.At(292);
            AddError(_context,
                $"Event '{eventName}' in '{typeName}' has an 'event add' accessor but no matching 'event remove'",
                addDef.LineStart, addDef.ColumnStart,
                code: DiagnosticCodes.Validation.UnpairedEventAccessor,
                span: addDef.Span);
        }
        else if (hasRemove && !hasAdd)
        {
            using var orderProbe298 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EventValidator.cs:299");
            orderProbe298.At(300);
            var removeDef = group.First(e => e.Accessor == EventAccessor.Remove);
            orderProbe298.At(301);
            AddError(_context,
                $"Event '{eventName}' in '{typeName}' has an 'event remove' accessor but no matching 'event add'",
                removeDef.LineStart, removeDef.ColumnStart,
                code: DiagnosticCodes.Validation.UnpairedEventAccessor,
                span: removeDef.Span);
        }
    }

    /// <summary>
    /// Rule 4: @abstract event with function-style body must have ellipsis/pass.
    /// Auto-events that are abstract have no body, so this only applies to function-style.
    /// </summary>
    private void ValidateAbstractEventBody(string typeName, EventDef eventDef)
    {
        using var orderProbe313 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EventValidator.cs:314");
        orderProbe313.At(315);
        bool isAbstract = Shared.MemberClassification.HasAbstractDecorator(eventDef.Decorators);
        orderProbe313.At(316);
        if (!isAbstract || !eventDef.IsFunctionStyle)
            return;

        orderProbe313.At(319);
        bool isEllipsisBody = AstHelper.IsAbstractStubBody(eventDef.Body);

        orderProbe313.At(321);
        if (!isEllipsisBody)
        {
            AddError(_context,
                $"@abstract event '{eventDef.Name}' in '{typeName}' must have '...' (ellipsis) body",
                eventDef.LineStart, eventDef.ColumnStart,
                code: DiagnosticCodes.Validation.AbstractEventWithBody,
                span: eventDef.Span);
        }
    }

    /// <summary>
    /// Rule 5: @final cannot be combined with @abstract or @virtual.
    /// </summary>
    private void ValidateFinalNotWithAbstractOrVirtual(string typeName, EventDef eventDef)
    {
        using var orderProbe334 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EventValidator.cs:335");
        orderProbe334.At(336);
        bool isFinal = eventDef.Decorators.Any(d => d.Name == DecoratorNames.Final);
        orderProbe334.At(337);
        if (!isFinal)
            return;

        orderProbe334.At(340);
        bool isAbstract = Shared.MemberClassification.HasAbstractDecorator(eventDef.Decorators);
        orderProbe334.At(341);
        bool isVirtual = eventDef.Decorators.Any(d => d.Name == DecoratorNames.Virtual);

        orderProbe334.At(343);
        if (isAbstract)
        {
            AddError(_context,
                $"Event '{eventDef.Name}' in '{typeName}' cannot be both @final and @abstract",
                eventDef.LineStart, eventDef.ColumnStart,
                code: DiagnosticCodes.Validation.FinalWithAbstractOrVirtual,
                span: eventDef.Span);
        }

        orderProbe334.At(352);
        if (isVirtual)
        {
            AddError(_context,
                $"Event '{eventDef.Name}' in '{typeName}' cannot be both @final and @virtual",
                eventDef.LineStart, eventDef.ColumnStart,
                code: DiagnosticCodes.Validation.FinalWithAbstractOrVirtual,
                span: eventDef.Span);
        }
    }

    /// <summary>
    /// Rule 6: All function-style accessors of one event must agree about abstractness (#1264).
    /// </summary>
    private void ValidateAccessorAbstractnessAgreement(
        string typeName, string eventName, List<EventDef> group, TypeSymbol? ownerSymbol)
    {
        using var orderProbe366 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EventValidator.cs:367");
        orderProbe366.At(368);
        if (group.Count < 2 || !group.Any(e => e.IsFunctionStyle))
            return;

        orderProbe366.At(371);
        bool ownerIsAbstract = ownerSymbol?.IsAbstract == true;

        orderProbe366.At(373);
        bool hasAbstract = false;
        orderProbe366.At(374);
        bool hasConcrete = false;
        orderProbe366.At(375);
        foreach (var eventDef in group)
        {
            using var orderProbe375 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EventValidator.cs:376");
            orderProbe375.At(377);
            bool isAbstract = Shared.MemberClassification.IsAbstract(
                eventDef, ownerSymbol?.TypeKind ?? TypeKind.Class, ownerIsAbstract);
            orderProbe375.At(379);
            if (isAbstract)
                hasAbstract = true;
            else
                hasConcrete = true;
        }

        orderProbe366.At(385);
        if (hasAbstract && hasConcrete)
        {
            using var orderProbe385 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EventValidator.cs:386");
            orderProbe385.At(387);
            var first = group[0];
            orderProbe385.At(388);
            AddError(_context,
                $"Event '{eventName}' in '{typeName}' has accessors that disagree about abstractness — "
                + "all accessors must be abstract or all must be concrete",
                first.LineStart, first.ColumnStart,
                code: DiagnosticCodes.Validation.EventAccessorAbstractnessDisagreement,
                span: first.Span);
        }
    }
}
