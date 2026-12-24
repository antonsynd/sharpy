using Sharpy.Compiler.Analysis.ControlFlow;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Validates struct-specific rules:
/// - All struct constructors must initialize all fields (fields with defaults are exempt)
/// - Non-default fields must precede fields with defaults in declaration order
/// - No struct holds itself by value through its field graph (SPY0616, #2354)
/// </summary>
internal class StructRulesValidator : ValidatingAstWalker
{
    public override string Name => "StructRulesValidator";
    public override int Order => 145;

    private ICompilerLogger _logger = NullLogger.Instance;

    public override void Validate(Module module, SemanticContext context)
    {
        using var orderProbe22 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("StructRulesValidator.cs:23");
        orderProbe22.At(24);
        _logger = context.Logger;
        orderProbe22.At(25);
        base.Validate(module, context);
    }

    public override void VisitStructDef(StructDef node)
    {
        using var orderProbe28 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("StructRulesValidator.cs:29");
        orderProbe28.At(30);
        var structSymbol = Context.LookupDeclaredType(node, node.Name);
        orderProbe28.At(31);
        if (structSymbol != null)
        {
            using var orderProbe31 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("StructRulesValidator.cs:32");
            orderProbe31.At(33);
            ValidateStructFieldOrdering(structSymbol, node);
            orderProbe31.At(34);
            ValidateStructRules(structSymbol, node);
            orderProbe31.At(35);
            ValidateStructLayoutIsAcyclic(structSymbol, node);
        }
        orderProbe28.At(37);
        base.VisitStructDef(node);
    }

    /// <summary>
    /// Validates that non-default fields precede fields with defaults in declaration order.
    /// </summary>
    private void ValidateStructFieldOrdering(TypeSymbol structSymbol, StructDef structDef)
    {
        using var orderProbe43 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("StructRulesValidator.cs:44");
        orderProbe43.At(45);
        bool seenDefault = false;

        orderProbe43.At(47);
        foreach (var stmt in structDef.Body)
        {
            using var orderProbe47 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("StructRulesValidator.cs:48");
            orderProbe47.At(49);
            if (stmt is not VariableDeclaration varDecl)
                continue;

            // Class-level storage (a `const`, a `@static` field) is not an instance field, so it
            // is neither ordered nor defaulted-ness-checked. A `const` always carries an
            // initializer, so counting it as "a field with a default" made every instance field
            // declared after it SPY0435 (#1794).
            orderProbe47.At(56);
            if (!MemberClassification.IsInstanceField(varDecl))
                continue;

            orderProbe47.At(59);
            bool hasDefault = varDecl.InitialValue != null;

            orderProbe47.At(61);
            if (!hasDefault && seenDefault)
            {
                AddError(
                    $"Non-default field '{varDecl.Name}' in struct '{structSymbol.Name}' " +
                    "cannot follow a field with a default value.",
                    varDecl.LineStart,
                    varDecl.ColumnStart,
                    code: DiagnosticCodes.Validation.StructFieldOrdering,
                    span: varDecl.Span);
            }

            orderProbe47.At(72);
            if (hasDefault)
                seenDefault = true;
        }
    }

    /// <summary>
    /// A struct's layout is finite only when no instance field holds the struct itself BY VALUE,
    /// however many value types lie in between (Roslyn's CS0523, which used to surface as SPY0908).
    /// Each instance field is walked through the types a value holds inline — user structs (their
    /// instance fields, with a generic struct's type arguments substituted), tuples, <c>T?</c>
    /// (<c>Optional&lt;T&gt;</c>), <c>T | None</c> over a value type, and <c>Result[T, E]</c> — and a
    /// field whose walk reaches this struct's definition again starts a cycle. Reference types
    /// (classes, collections, <c>str</c>) end the walk: they hold a reference, not the value.
    /// </summary>
    private void ValidateStructLayoutIsAcyclic(TypeSymbol structSymbol, StructDef structDef)
    {
        foreach (var stmt in structDef.Body)
        {
            using var orderProbe88 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("StructRulesValidator.cs:89");
            orderProbe88.At(90);
            if (stmt is not VariableDeclaration varDecl || !MemberClassification.IsInstanceField(varDecl))
                continue;
            orderProbe88.At(92);
            var field = structSymbol.Fields.FirstOrDefault(f => f.Name == varDecl.Name);
            orderProbe88.At(93);
            if (field == null)
                continue;

            orderProbe88.At(96);
            var chain = new List<string> { $"{structSymbol.Name}.{field.Name}" };
            orderProbe88.At(97);
            var visited = new HashSet<TypeSymbol>(ReferenceEqualityComparer.Instance);
            orderProbe88.At(98);
            if (!HoldsByValue(FieldType(field), structSymbol, visited, chain))
                continue;

            orderProbe88.At(101);
            AddError(
                $"Struct '{structSymbol.Name}' contains itself by value through field '{field.Name}' " +
                $"({string.Join(" -> ", chain)} -> {structSymbol.Name}); store a reference type such as " +
                $"'list[{structSymbol.Name}]' or make '{structSymbol.Name}' a class",
                varDecl.LineStart,
                varDecl.ColumnStart,
                code: DiagnosticCodes.SemanticOverflow.StructLayoutCycle,
                span: varDecl.Span);
        }
    }

    /// <summary>
    /// Whether a value of <paramref name="type"/> holds <paramref name="origin"/> inline. Appends the
    /// fields walked through to <paramref name="chain"/> when it does; <paramref name="visited"/>
    /// stops a cycle that does not pass through <paramref name="origin"/> (reported at its own
    /// structs).
    /// </summary>
    private bool HoldsByValue(SemanticType type, TypeSymbol origin, HashSet<TypeSymbol> visited, List<string> chain)
    {
        switch (type)
        {
            case TupleType tuple:
                return tuple.ElementTypes.Any(e => HoldsByValue(e, origin, visited, chain));
            case OptionalType optional:
                // Optional<T> is a struct holding its T.
                return HoldsByValue(optional.UnderlyingType, origin, visited, chain);
            case NullableType nullable when nullable.UnderlyingType.IsValueType:
                // Nullable<T> over a value type holds the T; over a reference type it is the reference.
                return HoldsByValue(nullable.UnderlyingType, origin, visited, chain);
            case ResultType result:
                // Result<T, E> is a struct holding both its T and its E.
                return HoldsByValue(result.OkType, origin, visited, chain)
                    || HoldsByValue(result.ErrorType, origin, visited, chain);
            case UserDefinedType { Symbol: { TypeKind: TypeKind.Struct } symbol }:
                return StructHolds(symbol, new Dictionary<string, SemanticType>(), origin, visited, chain);
            case GenericType { GenericDefinition: { TypeKind: TypeKind.Struct } definition } generic:
                var substitution = new Dictionary<string, SemanticType>();
                for (int i = 0; i < definition.TypeParameters.Count && i < generic.TypeArguments.Count; i++)
                    substitution[definition.TypeParameters[i].Name] = generic.TypeArguments[i];
                return StructHolds(definition, substitution, origin, visited, chain);
            default:
                return false;
        }
    }

    private bool StructHolds(
        TypeSymbol structSymbol, Dictionary<string, SemanticType> substitution,
        TypeSymbol origin, HashSet<TypeSymbol> visited, List<string> chain)
    {
        using var orderProbe148 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("StructRulesValidator.cs:149");
        orderProbe148.At(150);
        if (ReferenceEquals(structSymbol, origin))
            return true;
        orderProbe148.At(152);
        if (!visited.Add(structSymbol))
            return false;

        orderProbe148.At(155);
        foreach (var field in structSymbol.Fields)
        {
            using var orderProbe155 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("StructRulesValidator.cs:156");
            orderProbe155.At(157);
            if (field.IsStatic || field.IsConstant)
                continue;
            orderProbe155.At(159);
            chain.Add($"{structSymbol.Name}.{field.Name}");
            orderProbe155.At(160);
            if (HoldsByValue(TypeSubstitution.Apply(FieldType(field), substitution), origin, visited, chain))
                return true;
            orderProbe155.At(162);
            chain.RemoveAt(chain.Count - 1);
        }

        orderProbe148.At(165);
        return false;
    }

    private SemanticType FieldType(VariableSymbol field)
    {
        using var orderProbe168 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("StructRulesValidator.cs:169");
        orderProbe168.At(170);
        var type = Context.SemanticBinding.GetVariableType(field);
        orderProbe168.At(171);
        return type is UnknownType ? field.Type : type;
    }

    private void ValidateStructRules(TypeSymbol structSymbol, StructDef structDef)
    {
        using var orderProbe174 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("StructRulesValidator.cs:175");
        orderProbe174.At(176);
        _logger.LogDebug($"Validating struct-specific rules for '{structSymbol.Name}'");

        orderProbe174.At(178);
        if (structSymbol.Constructors.Count > 0)
        {
            foreach (var constructor in structSymbol.Constructors)
            {
                ValidateStructConstructorInitializesAllFields(structSymbol, constructor, structDef);
            }
        }
    }

    private void ValidateStructConstructorInitializesAllFields(
        TypeSymbol structSymbol,
        FunctionSymbol constructor,
        StructDef structDef)
    {
        using var orderProbe190 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("StructRulesValidator.cs:191");
        orderProbe190.At(192);
        var constructorDef = structDef.Body
            .OfType<FunctionDef>()
            .FirstOrDefault(f => f.Name == DunderNames.Init && f.LineStart == constructor.DeclarationLine);

        orderProbe190.At(196);
        if (constructorDef == null)
            return;

        orderProbe190.At(199);
        var cfg = Context.ControlFlowGraphs.GetOrBuild(constructorDef);
        orderProbe190.At(200);
        var definitelyAssigned = DefiniteFieldAssignmentAnalysis.FindDefinitelyAssignedFields(cfg);

        // Collect the names of fields that have default values in their declaration, and the
        // class-level storage an explicit __init__ never assigns (`const`, `@static`).
        orderProbe190.At(204);
        var fieldsWithDefaults = new HashSet<string>();
        orderProbe190.At(205);
        var nonInstanceFields = new HashSet<string>();
        orderProbe190.At(206);
        foreach (var stmt in structDef.Body)
        {
            using var orderProbe206 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("StructRulesValidator.cs:207");
            orderProbe206.At(208);
            if (stmt is not VariableDeclaration varDecl)
                continue;
            orderProbe206.At(210);
            if (!MemberClassification.IsInstanceField(varDecl))
            {
                using var orderProbe210 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("StructRulesValidator.cs:211");
                orderProbe210.At(212);
                nonInstanceFields.Add(varDecl.Name);
                orderProbe210.At(213);
                continue;
            }
            orderProbe206.At(215);
            if (varDecl.InitialValue != null)
                fieldsWithDefaults.Add(varDecl.Name);
        }

        // Fields with defaults are exempt from the "must initialize" check; so is class-level
        // storage, which the constructor has nothing to assign (#1794).
        orderProbe190.At(221);
        var uninitializedFields = structSymbol.Fields
            .Where(f => !definitelyAssigned.Contains(f.Name)
                && !fieldsWithDefaults.Contains(f.Name)
                && !nonInstanceFields.Contains(f.Name))
            .ToList();

        orderProbe190.At(227);
        if (uninitializedFields.Count > 0)
        {
            using var orderProbe227 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("StructRulesValidator.cs:228");
            orderProbe227.At(229);
            var fieldNames = string.Join(", ", uninitializedFields.Select(f => $"'{f.Name}'"));
            orderProbe227.At(230);
            AddError(
                $"Struct '{structSymbol.Name}' constructor must initialize all fields. " +
                $"Missing initialization for: {fieldNames}",
                constructorDef.LineStart,
                constructorDef.ColumnStart,
                code: DiagnosticCodes.Semantic.UninitializedStructField,
                span: constructorDef.Span);
        }
    }
}
