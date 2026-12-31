using Sharpy.Compiler.Diagnostics;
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

    public override void VisitEnumDef(EnumDef node)
    {
        ValidateEnumRules(node);
        base.VisitEnumDef(node);
    }

    private void ValidateEnumRules(EnumDef enumDef)
    {
        Context.Logger.LogDebug($"Validating enum-specific rules for '{enumDef.Name}'");

        SemanticType? enumValueType = null;

        foreach (var member in enumDef.Members)
        {
            if (member.Value == null)
            {
                RefuseMember(member,
                    $"Enum member '{member.Name}' requires an explicit value. All enum members must have explicit constant values.");
                continue;
            }

            var valueType = Context.SemanticInfo.GetExpressionType(member.Value);
            if (valueType == null || valueType == SemanticType.Unknown)
                continue;

            if (!PrimitiveCatalog.IsSharpyInteger(valueType) && valueType != SemanticType.Str)
            {
                RefuseMember(member,
                    $"Enum member '{member.Name}' has invalid value type '{valueType.GetDisplayName()}'. Enum values must be int or str.");
                continue;
            }

            if (enumValueType == null)
            {
                enumValueType = valueType;
            }
            else if (!valueType.Equals(enumValueType))
            {
                RefuseMember(member,
                    $"Enum member '{member.Name}' has type '{valueType.GetDisplayName()}' but previous members have type '{enumValueType.GetDisplayName()}'. All enum values must be the same type.");
            }
        }
    }

    private void RefuseMember(EnumMember member, string message)
        => AddError(message, member.LineStart, member.ColumnStart,
            code: DiagnosticCodes.Semantic.InvalidEnumValue, span: member.Span);
}
