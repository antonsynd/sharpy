using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Parser.Ast;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Validates source generator declarations and usage.
///
/// Source generators are classes that extend Sharpy's <c>SourceGenerator</c>
/// runtime base type and are invoked via a bracket-attribute decorator
/// (e.g., <c>@[GenerateEquals]</c>) at compile time. This validator enforces:
///
/// <list type="bullet">
///   <item>A generator class must declare exactly one <c>generate</c> method
///         with the signature <c>(self, context: GeneratorContext) -> GeneratorOutput</c>
///         (SPY0445).</item>
///   <item>A generator class must not be abstract — it is instantiated at
///         compile time and cannot be left without an implementation (SPY0446).</item>
///   <item>A generator bracket attribute cannot decorate another source
///         generator class (SPY0553 — cycle).</item>
///   <item>A generator bracket attribute may only target classes, functions,
///         or structs (SPY0447).</item>
/// </list>
///
/// This validator runs at Order 65, after <see cref="DecoratorValidator"/>
/// (Order 60) and <see cref="BodylessSyntaxValidator"/> (Order 62), but well
/// before type checking-dependent validators. It needs access to
/// <see cref="SemanticInfo.GetAllGeneratorBindings"/>, which is populated by
/// <c>TypeChecker.DetectGeneratorAttributes</c>; the bindings exist as soon
/// as inheritance has been resolved (so <see cref="TypeSymbol.IsSourceGenerator"/>
/// is set on the relevant types).
/// </summary>
internal sealed class SourceGeneratorValidator : SemanticValidatorBase
{
    public override string Name => "SourceGeneratorValidator";

    // Runs after DecoratorValidator (60) and BodylessSyntaxValidator (62).
    // Other generator-related validation (signature on the SourceGenerator
    // base class) does not need to wait for type checking.
    public override int Order => 65;

    private const string GenerateMethodName = "generate";
    private const string GeneratorContextTypeName = "GeneratorContext";
    private const string GeneratorOutputTypeName = "GeneratorOutput";
    private const string SelfParameterName = "self";

    private ICompilerLogger _logger = NullLogger.Instance;

    public override void Validate(Module module, SemanticContext context)
    {
        using var orderProbe50 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SourceGeneratorValidator.cs:51");
        orderProbe50.At(52);
        _logger = context.Logger;
        orderProbe50.At(53);
        _logger.LogDebug("Starting source generator validation");

        orderProbe50.At(55);
        ValidateGeneratorClasses(module, context);
        orderProbe50.At(56);
        ValidateGeneratorBindings(context);
    }

    /// <summary>
    /// Walks class declarations at any nesting depth and validates the shape of each source
    /// generator class (signature + non-abstract).
    ///
    /// <para>Nested declarations joined the walk with #1461, together with the nested-aware symbol
    /// resolution they need: a nested generator class resolved to null by bare name, so its shape
    /// went unvalidated whether or not the walk reached it.</para>
    /// </summary>
    private void ValidateGeneratorClasses(Module module, SemanticContext context)
        => ValidateGeneratorClasses(module.Body, context);

    private void ValidateGeneratorClasses(IReadOnlyList<Statement> body, SemanticContext context)
    {
        foreach (var stmt in body)
        {
            using var orderProbe72 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SourceGeneratorValidator.cs:73");
            orderProbe72.At(74);
            if (stmt.UnwrapDecorated() is not ClassDef classDef)
                continue;

            orderProbe72.At(77);
            var typeSymbol = context.LookupDeclaredType(classDef, classDef.Name);
            orderProbe72.At(78);
            if (typeSymbol is not null && typeSymbol.IsSourceGenerator)
            {
                using var orderProbe78 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SourceGeneratorValidator.cs:79");
                orderProbe78.At(80);
                ValidateGeneratorIsNotAbstract(classDef, typeSymbol, context);
                orderProbe78.At(81);
                ValidateGeneratorMethod(classDef, typeSymbol, context);
            }

            orderProbe72.At(84);
            ValidateGeneratorClasses(classDef.Body, context);
        }
    }

    /// <summary>
    /// Validates that the generator class is not @abstract.
    /// </summary>
    private void ValidateGeneratorIsNotAbstract(
        ClassDef classDef,
        TypeSymbol typeSymbol,
        SemanticContext context)
    {
        using var orderProbe94 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SourceGeneratorValidator.cs:95");
        orderProbe94.At(96);
        if (!typeSymbol.IsAbstract)
            return;

        orderProbe94.At(99);
        AddError(
            context,
            $"Source generator class '{typeSymbol.Name}' cannot be abstract. " +
            "Generators are instantiated at compile time and must be concrete.",
            classDef.NameLineStart != 0 ? classDef.NameLineStart : classDef.LineStart,
            classDef.NameColumnStart != 0 ? classDef.NameColumnStart : classDef.ColumnStart,
            code: DiagnosticCodes.Validation.AbstractGenerator,
            span: classDef.Span);
    }

    /// <summary>
    /// Validates that the generator class declares exactly one method named
    /// <c>generate</c> with the expected signature.
    /// </summary>
    private void ValidateGeneratorMethod(
        ClassDef classDef,
        TypeSymbol typeSymbol,
        SemanticContext context)
    {
        using var orderProbe116 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SourceGeneratorValidator.cs:117");
        orderProbe116.At(118);
        var generateMethods = classDef.Body
            .OfType<FunctionDef>()
            .Where(f => f.Name == GenerateMethodName)
            .ToList();

        orderProbe116.At(123);
        if (generateMethods.Count == 0)
        {
            using var orderProbe123 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SourceGeneratorValidator.cs:124");
            orderProbe123.At(125);
            AddError(
                context,
                $"Source generator class '{typeSymbol.Name}' must declare a 'generate' method " +
                $"with the signature '(self, context: {GeneratorContextTypeName}) -> {GeneratorOutputTypeName}'.",
                classDef.NameLineStart != 0 ? classDef.NameLineStart : classDef.LineStart,
                classDef.NameColumnStart != 0 ? classDef.NameColumnStart : classDef.ColumnStart,
                code: DiagnosticCodes.Validation.InvalidGeneratorSignature,
                span: classDef.Span);
            orderProbe123.At(133);
            return;
        }

        orderProbe116.At(136);
        if (generateMethods.Count > 1)
        {
            using var orderProbe136 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SourceGeneratorValidator.cs:137");
            // Overloads of 'generate' are not supported — pick the second
            // occurrence as the offending location.
            orderProbe136.At(140);
            var duplicate = generateMethods[1];
            orderProbe136.At(141);
            AddError(
                context,
                $"Source generator class '{typeSymbol.Name}' must declare exactly one 'generate' method; " +
                $"found {generateMethods.Count} overloads.",
                duplicate.NameLineStart != 0 ? duplicate.NameLineStart : duplicate.LineStart,
                duplicate.NameColumnStart != 0 ? duplicate.NameColumnStart : duplicate.ColumnStart,
                code: DiagnosticCodes.Validation.InvalidGeneratorSignature,
                span: duplicate.Span);
            orderProbe136.At(149);
            return;
        }

        orderProbe116.At(152);
        ValidateGenerateSignature(generateMethods[0], typeSymbol, context);
    }

    /// <summary>
    /// Validates the signature of a single <c>generate</c> method.
    /// Expected: <c>(self, context: GeneratorContext) -> GeneratorOutput</c>.
    /// Untyped parameters are allowed (they default to the expected types);
    /// explicit annotations that disagree are reported.
    /// </summary>
    private void ValidateGenerateSignature(
        FunctionDef funcDef,
        TypeSymbol typeSymbol,
        SemanticContext context)
    {
        using var orderProbe164 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SourceGeneratorValidator.cs:165");
        orderProbe164.At(166);
        var paramCount = funcDef.Parameters.Length;
        orderProbe164.At(167);
        if (paramCount != 2)
        {
            using var orderProbe167 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SourceGeneratorValidator.cs:168");
            orderProbe167.At(169);
            AddError(
                context,
                $"'generate' method on source generator '{typeSymbol.Name}' must have exactly " +
                $"2 parameters '(self, context: {GeneratorContextTypeName})', got {paramCount}.",
                funcDef.NameLineStart != 0 ? funcDef.NameLineStart : funcDef.LineStart,
                funcDef.NameColumnStart != 0 ? funcDef.NameColumnStart : funcDef.ColumnStart,
                code: DiagnosticCodes.Validation.InvalidGeneratorSignature,
                span: funcDef.Span);
            orderProbe167.At(177);
            return;
        }

        orderProbe164.At(180);
        var selfParam = funcDef.Parameters[0];
        orderProbe164.At(181);
        if (selfParam.Name != SelfParameterName)
        {
            AddError(
                context,
                $"First parameter of 'generate' on source generator '{typeSymbol.Name}' must be " +
                $"'self', got '{selfParam.Name}'.",
                selfParam.LineStart, selfParam.ColumnStart,
                code: DiagnosticCodes.Validation.InvalidGeneratorSignature,
                span: selfParam.Span ?? funcDef.Span);
        }

        orderProbe164.At(192);
        var contextParam = funcDef.Parameters[1];
        orderProbe164.At(193);
        if (contextParam.Type != null && !IsTypeAnnotationName(contextParam.Type, GeneratorContextTypeName))
        {
            AddError(
                context,
                $"Parameter '{contextParam.Name}' of 'generate' on source generator '{typeSymbol.Name}' must be " +
                $"of type '{GeneratorContextTypeName}', got '{TypeAnnotationHelper.GetName(contextParam.Type)}'.",
                contextParam.LineStart, contextParam.ColumnStart,
                code: DiagnosticCodes.Validation.InvalidGeneratorSignature,
                span: contextParam.Span ?? funcDef.Span);
        }

        orderProbe164.At(204);
        if (funcDef.ReturnType != null && !IsTypeAnnotationName(funcDef.ReturnType, GeneratorOutputTypeName))
        {
            AddError(
                context,
                $"'generate' method on source generator '{typeSymbol.Name}' must return " +
                $"'{GeneratorOutputTypeName}', got '{TypeAnnotationHelper.GetName(funcDef.ReturnType)}'.",
                funcDef.NameLineStart != 0 ? funcDef.NameLineStart : funcDef.LineStart,
                funcDef.NameColumnStart != 0 ? funcDef.NameColumnStart : funcDef.ColumnStart,
                code: DiagnosticCodes.Validation.InvalidGeneratorSignature,
                span: funcDef.Span);
        }
    }

    /// <summary>
    /// Walks each recorded generator binding and validates its target —
    /// detecting cycles (SPY0553) and invalid targets (SPY0447).
    /// </summary>
    private void ValidateGeneratorBindings(SemanticContext context)
    {
        foreach (var (declaration, bindings) in context.SemanticInfo.GetAllGeneratorBindings())
        {
            foreach (var binding in bindings)
            {
                using var orderProbe225 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SourceGeneratorValidator.cs:226");
                orderProbe225.At(227);
                ValidateBindingTarget(declaration, binding, context);
                orderProbe225.At(228);
                ValidateBindingNotOnAnotherGenerator(declaration, binding, context);
            }
        }
    }

    /// <summary>
    /// A generator bracket attribute is only valid on a class, function, or
    /// struct declaration. Anything else is rejected with SPY0447.
    /// </summary>
    private void ValidateBindingTarget(
        Statement declaration,
        GeneratorBinding binding,
        SemanticContext context)
    {
        using var orderProbe240 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SourceGeneratorValidator.cs:241");
        orderProbe240.At(242);
        if (declaration is ClassDef or FunctionDef or StructDef)
            return;

        orderProbe240.At(245);
        var trigger = binding.Trigger;
        orderProbe240.At(246);
        AddError(
            context,
            $"Source generator '@[{binding.GeneratorType.Name}]' can only be applied to a class, function, " +
            "or struct declaration.",
            trigger.LineStart, trigger.ColumnStart,
            code: DiagnosticCodes.Validation.GeneratorOnInvalidTarget,
            span: trigger.Span);
    }

    /// <summary>
    /// A generator bracket attribute applied to another source generator class
    /// would create a cycle (the inner generator would need to be invoked to
    /// produce the outer generator). Reported with SPY0553.
    /// </summary>
    private void ValidateBindingNotOnAnotherGenerator(
        Statement declaration,
        GeneratorBinding binding,
        SemanticContext context)
    {
        using var orderProbe263 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SourceGeneratorValidator.cs:264");
        orderProbe263.At(265);
        if (declaration is not ClassDef classDef)
            return;

        orderProbe263.At(268);
        var targetSymbol = context.LookupDeclaredType(classDef, classDef.Name);
        orderProbe263.At(269);
        if (targetSymbol is null || !targetSymbol.IsSourceGenerator)
            return;

        orderProbe263.At(272);
        var trigger = binding.Trigger;
        orderProbe263.At(273);
        AddError(
            context,
            $"Source generator '@[{binding.GeneratorType.Name}]' cannot be applied to another " +
            $"source generator class '{targetSymbol.Name}'. Generators cannot decorate other generators.",
            trigger.LineStart, trigger.ColumnStart,
            code: DiagnosticCodes.CodeGen.GeneratorCycleDetected,
            span: trigger.Span);
    }

    /// <summary>
    /// Returns true if the type annotation is a simple, non-optional, non-generic
    /// reference to a type with the given name.
    /// </summary>
    private static bool IsTypeAnnotationName(TypeAnnotation annotation, string expectedName)
    {
        using var orderProbe286 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SourceGeneratorValidator.cs:287");
        orderProbe286.At(288);
        if (annotation.IsOptional)
            return false;
        orderProbe286.At(290);
        if (annotation.TypeArguments.Length != 0)
            return false;
        orderProbe286.At(292);
        return annotation.Name == expectedName;
    }
}
