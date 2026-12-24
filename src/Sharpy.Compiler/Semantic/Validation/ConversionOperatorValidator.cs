using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic.Registry;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic.Validation;

internal class ConversionOperatorValidator : ValidatingAstWalker
{
    public override string Name => "ConversionOperatorValidator";
    public override int Order => 152;

    public override void VisitClassDef(ClassDef node)
    {
        using var orderProbe13 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConversionOperatorValidator.cs:14");
        orderProbe13.At(15);
        ValidateConversionOperators(node.Name, node.Body);
        orderProbe13.At(16);
        base.VisitClassDef(node);
    }

    public override void VisitStructDef(StructDef node)
    {
        using var orderProbe19 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConversionOperatorValidator.cs:20");
        orderProbe19.At(21);
        ValidateConversionOperators(node.Name, node.Body);
        orderProbe19.At(22);
        base.VisitStructDef(node);
    }

    private void ValidateConversionOperators(string typeName, IReadOnlyList<Statement> body)
    {
        using var orderProbe25 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConversionOperatorValidator.cs:26");
        orderProbe25.At(27);
        var conversionPairs = new Dictionary<(string paramType, string returnType), string>();

        orderProbe25.At(29);
        foreach (var member in body)
        {
            using var orderProbe29 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConversionOperatorValidator.cs:30");
            orderProbe29.At(31);
            if (member is not FunctionDef funcDef)
                continue;

            orderProbe29.At(34);
            if (!OperatorRegistry.IsConversionOperator(funcDef.Name))
                continue;

            orderProbe29.At(37);
            var isStatic = funcDef.Decorators.Any(d =>
                d.Name == DecoratorNames.Static || d.Name == DecoratorNames.StaticMethod);

            orderProbe29.At(40);
            if (!isStatic)
            {
                using var orderProbe40 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConversionOperatorValidator.cs:41");
                orderProbe40.At(42);
                AddError(
                    $"Conversion operator '{funcDef.Name}' on '{typeName}' must be @static",
                    funcDef.LineStart, funcDef.ColumnStart,
                    code: DiagnosticCodes.Validation.ConversionOperatorNotStatic,
                    span: funcDef.Span);
                orderProbe40.At(47);
                continue;
            }

            orderProbe29.At(50);
            var paramCount = funcDef.Parameters.Length;
            orderProbe29.At(51);
            if (paramCount != 1)
            {
                using var orderProbe51 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ConversionOperatorValidator.cs:52");
                orderProbe51.At(53);
                AddError(
                    $"Conversion operator '{funcDef.Name}' on '{typeName}' must have exactly 1 parameter, got {paramCount}",
                    funcDef.LineStart, funcDef.ColumnStart,
                    code: DiagnosticCodes.Validation.ConversionOperatorParamCount,
                    span: funcDef.Span);
                orderProbe51.At(58);
                continue;
            }

            orderProbe29.At(61);
            var paramTypeName = funcDef.Parameters[0].Type?.Name ?? "?";
            orderProbe29.At(62);
            var returnTypeName = funcDef.ReturnType?.Name ?? "?";

            orderProbe29.At(64);
            if (paramTypeName != "?" && returnTypeName != "?" &&
                paramTypeName != typeName && returnTypeName != typeName)
            {
                AddError(
                    $"Conversion operator '{funcDef.Name}' on '{typeName}': at least one of the parameter type or return type must be '{typeName}'",
                    funcDef.LineStart, funcDef.ColumnStart,
                    code: DiagnosticCodes.Validation.ConversionOperatorNoEnclosingType,
                    span: funcDef.Span);
            }

            orderProbe29.At(74);
            var pairKey = (paramTypeName, returnTypeName);
            orderProbe29.At(75);
            if (conversionPairs.TryGetValue(pairKey, out var existingKind))
            {
                if (existingKind != funcDef.Name)
                {
                    AddError(
                        $"Cannot define both '{DunderNames.Implicit}' and '{DunderNames.Explicit}' conversions for the same type pair ({paramTypeName} → {returnTypeName}) on '{typeName}'",
                        funcDef.LineStart, funcDef.ColumnStart,
                        code: DiagnosticCodes.Validation.ConversionOperatorDuplicate,
                        span: funcDef.Span);
                }
            }
            else
            {
                conversionPairs[pairKey] = funcDef.Name;
            }
        }
    }
}
