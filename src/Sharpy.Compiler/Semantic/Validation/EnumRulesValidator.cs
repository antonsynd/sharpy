using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic.Registry;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Validates enum-specific rules:
/// - All enum values must be explicit
/// - All values must be int or str
/// - All values must be the same type
/// </summary>
internal class EnumRulesValidator : ValidatingAstWalker
{
    public override string Name => "EnumRulesValidator";
    public override int Order => 147;

    private ICompilerLogger _logger = NullLogger.Instance;

    public override void Validate(Module module, SemanticContext context)
    {
        using var orderProbe21 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EnumRulesValidator.cs:22");
        orderProbe21.At(23);
        _logger = context.Logger;
        orderProbe21.At(24);
        base.Validate(module, context);
    }

    public override void VisitEnumDef(EnumDef node)
    {
        using var orderProbe27 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EnumRulesValidator.cs:28");
        orderProbe27.At(29);
        ValidateEnumRules(node);
        orderProbe27.At(30);
        base.VisitEnumDef(node);
    }

    private void ValidateEnumRules(EnumDef enumDef)
    {
        using var orderProbe33 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EnumRulesValidator.cs:34");
        orderProbe33.At(35);
        _logger.LogDebug($"Validating enum-specific rules for '{enumDef.Name}'");

        orderProbe33.At(37);
        SemanticType? enumValueType = null;

        orderProbe33.At(39);
        foreach (var member in enumDef.Members)
        {
            using var orderProbe39 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EnumRulesValidator.cs:40");
            orderProbe39.At(41);
            if (member.Value == null)
            {
                using var orderProbe41 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EnumRulesValidator.cs:42");
                orderProbe41.At(43);
                AddError(
                    $"Enum member '{member.Name}' requires an explicit value. All enum members must have explicit constant values.",
                    member.LineStart,
                    member.ColumnStart,
                    code: DiagnosticCodes.Semantic.InvalidEnumValue,
                    span: member.Span);
                orderProbe41.At(49);
                continue;
            }

            orderProbe39.At(52);
            var valueType = Context.SemanticInfo.GetExpressionType(member.Value);
            orderProbe39.At(53);
            if (valueType == null || valueType == SemanticType.Unknown)
                continue;

            orderProbe39.At(56);
            if (!PrimitiveCatalog.IsSharpyInteger(valueType) && !IsStrType(valueType))
            {
                using var orderProbe56 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EnumRulesValidator.cs:57");
                orderProbe56.At(58);
                AddError(
                    $"Enum member '{member.Name}' has invalid value type '{valueType.GetDisplayName()}'. Enum values must be int or str.",
                    member.LineStart,
                    member.ColumnStart,
                    code: DiagnosticCodes.Semantic.InvalidEnumValue,
                    span: member.Span);
                orderProbe56.At(64);
                continue;
            }

            orderProbe39.At(67);
            if (enumValueType == null)
            {
                enumValueType = valueType;
            }
            else if (!valueType.Equals(enumValueType))
            {
                AddError(
                    $"Enum member '{member.Name}' has type '{valueType.GetDisplayName()}' but previous members have type '{enumValueType.GetDisplayName()}'. All enum values must be the same type.",
                    member.LineStart,
                    member.ColumnStart,
                    code: DiagnosticCodes.Semantic.InvalidEnumValue,
                    span: member.Span);
            }
        }
    }

    private static bool IsStrType(SemanticType type) => type == SemanticType.Str;
}
