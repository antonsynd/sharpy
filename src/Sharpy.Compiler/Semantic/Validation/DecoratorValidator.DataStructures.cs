using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Validation for data-structure-oriented decorators: @dataclass and @deprecated.
/// </summary>
internal partial class DecoratorValidator
{
    /// <summary>
    /// Valid keyword argument names for @dataclass decorator.
    /// </summary>
    private static readonly IReadOnlySet<string> DataclassKnownOptions = DataclassOptionNames.KnownOptions;

    /// <summary>
    /// Validates that @dataclass is not applied to a non-class type definition.
    /// </summary>
    private void ValidateDataclassOnNonClass(IEnumerable<Decorator> decorators, string typeName, string typeKind)
    {
        using var orderProbe20 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.DataStructures.cs:21");
        orderProbe20.At(22);
        var dataclassDecorator = decorators.FirstOrDefault(d => d.Name == DecoratorNames.Dataclass);
        orderProbe20.At(23);
        if (dataclassDecorator != null)
        {
            AddError(
                $"The '@dataclass' decorator can only be applied to classes, not to {typeKind} '{typeName}'.",
                dataclassDecorator.LineStart,
                dataclassDecorator.ColumnStart,
                code: DiagnosticCodes.Semantic.DataclassOnNonClass,
                span: dataclassDecorator.Span);
        }
    }

    /// <summary>
    /// Validates @dataclass decorator arguments: no positional args, only known keyword args with bool values.
    /// </summary>
    private void ValidateDataclassArguments(IEnumerable<Decorator> decorators, string typeName)
    {
        using var orderProbe37 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.DataStructures.cs:38");
        orderProbe37.At(39);
        var dataclassDecorator = decorators.FirstOrDefault(d => d.Name == DecoratorNames.Dataclass);
        orderProbe37.At(40);
        if (dataclassDecorator == null)
            return;

        // No positional arguments allowed
        orderProbe37.At(44);
        if (dataclassDecorator.Arguments.Length > 0)
        {
            AddError(
                $"'@dataclass' on '{typeName}' does not accept positional arguments. " +
                "Use keyword arguments: @dataclass(frozen=True, eq=True, repr=True).",
                dataclassDecorator.Arguments[0].LineStart,
                dataclassDecorator.Arguments[0].ColumnStart,
                code: DiagnosticCodes.Semantic.DataclassInvalidOption,
                span: dataclassDecorator.Arguments[0].Span);
        }

        // Validate keyword arguments
        orderProbe37.At(56);
        foreach (var kwArg in dataclassDecorator.KeywordArguments)
        {
            if (!DataclassKnownOptions.Contains(kwArg.Name))
            {
                AddError(
                    $"Unknown @dataclass option '{kwArg.Name}' on '{typeName}'. " +
                    "Valid options are: frozen, eq, repr.",
                    kwArg.Value.LineStart,
                    kwArg.Value.ColumnStart,
                    code: DiagnosticCodes.Semantic.DataclassInvalidOption,
                    span: kwArg.Value.Span);
            }
            else if (kwArg.Value is not BooleanLiteral)
            {
                AddError(
                    $"@dataclass option '{kwArg.Name}' must be a boolean literal (True or False).",
                    kwArg.Value.LineStart,
                    kwArg.Value.ColumnStart,
                    code: DiagnosticCodes.Semantic.DataclassInvalidOption,
                    span: kwArg.Value.Span);
            }
        }
    }

    /// <summary>
    /// Validates that @deprecated has exactly one positional string argument (the message).
    /// </summary>
    private void ValidateDeprecatedArguments(Decorator decorator, string definitionName)
    {
        using var orderProbe83 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.DataStructures.cs:84");
        orderProbe83.At(85);
        if (decorator.Arguments.Length != 1 || decorator.Arguments[0] is not StringLiteral)
        {
            AddError(
                $"'@deprecated' on '{definitionName}' requires exactly one string argument: @deprecated(\"reason\")",
                decorator.LineStart,
                decorator.ColumnStart,
                code: DiagnosticCodes.Semantic.InvalidDecoratorUsage,
                span: decorator.Span);
        }

        orderProbe83.At(95);
        if (decorator.KeywordArguments.Length > 0)
        {
            AddError(
                $"'@deprecated' on '{definitionName}' does not accept keyword arguments",
                decorator.KeywordArguments[0].Value.LineStart,
                decorator.KeywordArguments[0].Value.ColumnStart,
                code: DiagnosticCodes.Semantic.InvalidDecoratorUsage,
                span: decorator.KeywordArguments[0].Value.Span);
        }
    }

    /// <summary>
    /// Validates the arguments of a <c>@suppress(...)</c> decorator.
    ///
    /// Argument <em>shape</em> errors (no arguments, keyword arguments, or a non-string-literal
    /// positional) reuse SPY0322 (InvalidDecoratorUsage), mirroring @deprecated. Well-formed
    /// string arguments are then checked <em>per code</em>: a malformed code (not SPYnnnn), an
    /// unrecognized code, or an error-severity code (which can never be suppressed) each warn
    /// SPY0482 (InvalidSuppressionCode). Only Warning/Hint/Info codes pass clean.
    /// </summary>
    private void ValidateSuppressArguments(Decorator decorator, string definitionName)
    {
        using var orderProbe115 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.DataStructures.cs:116");
        orderProbe115.At(117);
        if (decorator.Arguments.Length == 0)
        {
            using var orderProbe117 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.DataStructures.cs:118");
            orderProbe117.At(119);
            AddError(
                $"'@suppress' on '{definitionName}' requires at least one diagnostic-code string argument: @suppress(\"SPY0451\")",
                decorator.LineStart,
                decorator.ColumnStart,
                code: DiagnosticCodes.Semantic.InvalidDecoratorUsage,
                span: decorator.Span);
            orderProbe117.At(125);
            return;
        }

        orderProbe115.At(128);
        if (decorator.KeywordArguments.Length > 0)
        {
            AddError(
                $"'@suppress' on '{definitionName}' does not accept keyword arguments",
                decorator.KeywordArguments[0].Value.LineStart,
                decorator.KeywordArguments[0].Value.ColumnStart,
                code: DiagnosticCodes.Semantic.InvalidDecoratorUsage,
                span: decorator.KeywordArguments[0].Value.Span);
        }

        orderProbe115.At(138);
        foreach (var arg in decorator.Arguments)
        {
            using var orderProbe138 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.DataStructures.cs:139");
            orderProbe138.At(140);
            if (arg is not StringLiteral stringLiteral)
            {
                using var orderProbe140 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.DataStructures.cs:141");
                orderProbe140.At(142);
                AddError(
                    $"'@suppress' arguments must be diagnostic-code string literals, e.g. @suppress(\"SPY0451\")",
                    arg.LineStart,
                    arg.ColumnStart,
                    code: DiagnosticCodes.Semantic.InvalidDecoratorUsage,
                    span: arg.Span);
                orderProbe140.At(148);
                continue;
            }

            orderProbe138.At(151);
            var code = stringLiteral.Value;

            orderProbe138.At(153);
            if (!DiagnosticCodeCatalog.IsWellFormed(code))
            {
                using var orderProbe153 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.DataStructures.cs:154");
                orderProbe153.At(155);
                AddWarning(
                    $"'{code}' is not a valid diagnostic code; expected the form 'SPYnnnn', e.g. \"SPY0451\".",
                    stringLiteral.LineStart,
                    stringLiteral.ColumnStart,
                    code: DiagnosticCodes.Validation.InvalidSuppressionCode,
                    span: stringLiteral.Span);
                orderProbe153.At(161);
                continue;
            }

            orderProbe138.At(164);
            if (!DiagnosticCodeCatalog.IsKnown(code))
            {
                using var orderProbe164 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.DataStructures.cs:165");
                orderProbe164.At(166);
                AddWarning(
                    $"'{code}' is not a recognized diagnostic code and cannot be suppressed.",
                    stringLiteral.LineStart,
                    stringLiteral.ColumnStart,
                    code: DiagnosticCodes.Validation.InvalidSuppressionCode,
                    span: stringLiteral.Span);
                orderProbe164.At(172);
                continue;
            }

            orderProbe138.At(175);
            if (!DiagnosticCodeCatalog.IsSuppressible(code))
            {
                AddWarning(
                    $"'{code}' is an error-severity diagnostic and cannot be suppressed; only warnings, hints, and info diagnostics can be silenced with @suppress.",
                    stringLiteral.LineStart,
                    stringLiteral.ColumnStart,
                    code: DiagnosticCodes.Validation.InvalidSuppressionCode,
                    span: stringLiteral.Span);
            }
        }
    }

    /// <summary>
    /// Validates that @deprecated is not applied to variable declarations.
    /// It's valid on functions, methods, classes, and properties.
    /// </summary>
    private void ValidateDeprecatedOnVariable(VariableDeclaration varDecl, string definitionName)
    {
        using var orderProbe191 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.DataStructures.cs:192");
        orderProbe191.At(193);
        var deprecatedDecorator = varDecl.Decorators.FirstOrDefault(d => d.Name == DecoratorNames.Deprecated);
        orderProbe191.At(194);
        if (deprecatedDecorator != null)
        {
            AddError(
                $"'@deprecated' cannot be applied to variable '{definitionName}'. " +
                "Use @deprecated on functions, methods, classes, or properties.",
                deprecatedDecorator.LineStart,
                deprecatedDecorator.ColumnStart,
                code: DiagnosticCodes.Semantic.InvalidDecoratorUsage,
                span: deprecatedDecorator.Span);
        }
    }
}
