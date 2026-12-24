using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Warns when a class defines __eq__ but no __eq__(self, other: object) overload.
/// Without the object overload, collections (set, dict) will use reference equality.
/// </summary>
internal class EqualityContractValidator : SemanticValidatorBase
{
    public override string Name => "EqualityContractValidator";
    public override int Order => 160; // After SignatureValidator (150)

    public override void Validate(Module module, SemanticContext context)
    {
        foreach (var stmt in module.Body)
        {
            switch (stmt)
            {
                case ClassDef classDef:
                    CheckEqOverloads(classDef, classDef.Name, classDef.Body, context);
                    break;
                case StructDef structDef:
                    CheckEqOverloads(structDef, structDef.Name, structDef.Body, context);
                    break;
                default:
                    // walker-default-contract: any kind not listed above is deliberately ignored by
                    // this walker (rostered in DispatchSiteInventoryTests).
                    break;
            }
        }
    }

    private void CheckEqOverloads(
        Statement declaration, string typeName, IReadOnlyList<Statement> body, SemanticContext context)
    {
        using var orderProbe37 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EqualityContractValidator.cs:38");
        // The symbol declared FOR this definition (LookupDeclaredType, #2250) — never a same-named
        // symbol a duplicate definition would find by name. A definition that owns no symbol (a
        // duplicate, refused with SPY0204) has no ancestry to check the inherited halves against,
        // so no rule applies: its refusal is the duplicate's, not a contract violation (#2063).
        orderProbe37.At(43);
        var typeSymbol = context.LookupDeclaredType(declaration, typeName);
        orderProbe37.At(44);
        if (typeSymbol == null)
            return;

        orderProbe37.At(47);
        var eqMethods = new List<FunctionDef>();
        orderProbe37.At(48);
        FunctionDef? hashMethod = null;

        orderProbe37.At(50);
        foreach (var member in body)
        {
            if (member is FunctionDef func)
            {
                if (func.Name == DunderNames.Eq)
                    eqMethods.Add(func);
                else if (func.Name == DunderNames.Hash)
                    hashMethod = func;
            }
        }

        orderProbe37.At(61);
        var hasObjectOverload = eqMethods.Any(IsObjectOverload);

        // SPY0454: __eq__ exists but no object overload
        orderProbe37.At(64);
        if (eqMethods.Count > 0 && !hasObjectOverload)
        {
            using var orderProbe64 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EqualityContractValidator.cs:65");
            orderProbe64.At(66);
            var firstEq = eqMethods[0];
            orderProbe64.At(67);
            AddWarning(context,
                $"Class '{typeName}' defines '__eq__' but not '__eq__(self, other: object)'. " +
                "Collections (set, dict) will use reference equality. " +
                "Define '__eq__(self, other: object)' for value-based collection behavior.",
                firstEq.LineStart, firstEq.ColumnStart,
                code: DiagnosticCodes.Validation.EqWithoutObjectOverload,
                span: firstEq.Span);
        }

        // SPY0455: __eq__(object) without __hash__
        // Inherited __hash__ from a base class satisfies the contract (per .NET semantics).
        orderProbe37.At(78);
        if (hasObjectOverload && hashMethod == null && !HasInheritedDunder(typeSymbol, DunderNames.Hash))
        {
            using var orderProbe78 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EqualityContractValidator.cs:79");
            orderProbe78.At(80);
            var eqObj = eqMethods.First(IsObjectOverload);
            orderProbe78.At(81);
            AddError(context,
                $"Class '{typeName}' defines '__eq__(self, other: object)' but not '__hash__'. " +
                "The .NET equality contract requires both. Define '__hash__(self) -> int'.",
                eqObj.LineStart, eqObj.ColumnStart,
                code: DiagnosticCodes.Validation.EqObjectWithoutHash,
                span: eqObj.Span);
        }

        // SPY0456: __hash__ without __eq__(object)
        // Inherited __eq__(object) from a base class satisfies the contract.
        orderProbe37.At(91);
        if (hashMethod != null && !hasObjectOverload && !HasInheritedEqObject(typeSymbol))
        {
            AddError(context,
                $"Class '{typeName}' defines '__hash__' but not '__eq__(self, other: object)'. " +
                "The .NET equality contract requires both. Define '__eq__(self, other: object) -> bool'.",
                hashMethod.LineStart, hashMethod.ColumnStart,
                code: DiagnosticCodes.Validation.HashWithoutEqObject,
                span: hashMethod.Span);
        }
    }

    private static bool IsObjectOverload(FunctionDef func)
    {
        using var orderProbe102 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EqualityContractValidator.cs:103");
        orderProbe102.At(104);
        var otherParam = func.Parameters
            .FirstOrDefault(p => !string.Equals(p.Name, PythonNames.Self, StringComparison.OrdinalIgnoreCase));
        orderProbe102.At(106);
        return otherParam?.Type is TypeAnnotation { Name: "object" };
    }

    /// <summary>
    /// Check if a dunder method (e.g., __hash__) is defined in any ancestor class.
    /// </summary>
    private static bool HasInheritedDunder(TypeSymbol typeSymbol, string dunderName)
    {
        using var orderProbe112 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EqualityContractValidator.cs:113");
        orderProbe112.At(114);
        var baseType = typeSymbol.BaseType;
        orderProbe112.At(115);
        var visited = new HashSet<TypeSymbol>(ReferenceEqualityComparer.Instance);
        orderProbe112.At(116);
        while (baseType != null && visited.Add(baseType))
        {
            using var orderProbe116 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EqualityContractValidator.cs:117");
            orderProbe116.At(118);
            if (baseType.ProtocolMethods.ContainsKey(dunderName)
                || baseType.OperatorMethods.ContainsKey(dunderName)
                || baseType.Methods.Any(m => m.Name == dunderName))
            {
                return true;
            }
            orderProbe116.At(124);
            baseType = baseType.BaseType;
        }
        orderProbe112.At(126);
        return false;
    }

    /// <summary>
    /// Check if __eq__(self, other: object) is defined in any ancestor class.
    /// </summary>
    private static bool HasInheritedEqObject(TypeSymbol typeSymbol)
    {
        using var orderProbe132 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EqualityContractValidator.cs:133");
        orderProbe132.At(134);
        var baseType = typeSymbol.BaseType;
        orderProbe132.At(135);
        var visited = new HashSet<TypeSymbol>(ReferenceEqualityComparer.Instance);
        orderProbe132.At(136);
        while (baseType != null && visited.Add(baseType))
        {
            using var orderProbe136 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("EqualityContractValidator.cs:137");
            orderProbe136.At(138);
            if (baseType.OperatorMethods.TryGetValue(DunderNames.Eq, out var overloads))
            {
                if (overloads.Any(HasObjectParameter))
                    return true;
            }
            orderProbe136.At(143);
            baseType = baseType.BaseType;
        }
        orderProbe132.At(145);
        return false;
    }

    private static bool HasObjectParameter(FunctionSymbol func)
    {
        return func.Parameters.Any(p =>
            p.Name != PythonNames.Self && p.Type is UserDefinedType { Name: "object" });
    }
}
