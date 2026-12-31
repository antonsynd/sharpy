using System.Collections.Immutable;

namespace Sharpy.Compiler.Semantic.Registry;

/// <summary>
/// Categorizes operator dunders by their semantic purpose.
/// </summary>
public enum OperatorKind
{
    BinaryArithmetic,  // __add__, __sub__, __mul__, etc.
    BinaryBitwise,     // __and__, __or__, __xor__, etc.
    Comparison,        // __eq__, __ne__, __lt__, etc.
    Unary,             // __pos__, __neg__, __invert__
    Conversion         // __implicit__, __explicit__
}

/// <summary>
/// Central registry of operator dunder methods and their classification.
/// Complements <see cref="ProtocolRegistry"/> which handles non-operator dunders.
/// </summary>
public static class OperatorRegistry
{
    private static readonly ImmutableDictionary<string, OperatorKind> AllOperatorDunders =
        new Dictionary<string, OperatorKind>
        {
            [DunderNames.Add] = OperatorKind.BinaryArithmetic,
            [DunderNames.Sub] = OperatorKind.BinaryArithmetic,
            [DunderNames.Mul] = OperatorKind.BinaryArithmetic,
            [DunderNames.Div] = OperatorKind.BinaryArithmetic,
            [DunderNames.Mod] = OperatorKind.BinaryArithmetic,
            [DunderNames.MatMul] = OperatorKind.BinaryArithmetic,
            [DunderNames.And] = OperatorKind.BinaryBitwise,
            [DunderNames.Or] = OperatorKind.BinaryBitwise,
            [DunderNames.Xor] = OperatorKind.BinaryBitwise,
            [DunderNames.LShift] = OperatorKind.BinaryBitwise,
            [DunderNames.RShift] = OperatorKind.BinaryBitwise,
            [DunderNames.Eq] = OperatorKind.Comparison,
            [DunderNames.Ne] = OperatorKind.Comparison,
            [DunderNames.Lt] = OperatorKind.Comparison,
            [DunderNames.Le] = OperatorKind.Comparison,
            [DunderNames.Gt] = OperatorKind.Comparison,
            [DunderNames.Ge] = OperatorKind.Comparison,
            [DunderNames.Pos] = OperatorKind.Unary,
            [DunderNames.Neg] = OperatorKind.Unary,
            [DunderNames.Invert] = OperatorKind.Unary,
            [DunderNames.Implicit] = OperatorKind.Conversion,
            [DunderNames.Explicit] = OperatorKind.Conversion,
        }.ToImmutableDictionary();

    /// <summary>
    /// Checks if a method name is a recognized operator dunder method.
    /// </summary>
    public static bool IsOperatorDunder(string methodName)
        => AllOperatorDunders.ContainsKey(methodName);

    /// <summary>
    /// Gets the operator kind for a dunder method name, or null if not an operator dunder.
    /// </summary>
    public static OperatorKind? GetOperatorKind(string methodName)
        => AllOperatorDunders.TryGetValue(methodName, out var kind) ? kind : null;

    /// <summary>
    /// Checks if the operator is unary (takes only self).
    /// </summary>
    public static bool IsUnaryOperator(string methodName)
        => methodName is not null && GetOperatorKind(methodName) == OperatorKind.Unary;

    /// <summary>
    /// Checks if the operator is a comparison operator (must return bool).
    /// </summary>
    public static bool IsComparisonOperator(string methodName)
        => methodName is not null && GetOperatorKind(methodName) == OperatorKind.Comparison;

    /// <summary>
    /// Gets the expected parameter count for an operator dunder.
    /// Returns 1 for unary operators, 2 for binary/comparison operators, or null if not an operator.
    /// </summary>
    public static int? GetExpectedParamCount(string methodName)
    {
        var kind = GetOperatorKind(methodName);
        return kind switch
        {
            OperatorKind.Unary => 1,
            OperatorKind.BinaryArithmetic or OperatorKind.BinaryBitwise
                or OperatorKind.Comparison => 2,
            OperatorKind.Conversion => 1,
            _ => null
        };
    }

    /// <summary>
    /// Checks if the operator is a conversion operator (__implicit__/__explicit__).
    /// </summary>
    public static bool IsConversionOperator(string methodName)
        => methodName is not null && GetOperatorKind(methodName) == OperatorKind.Conversion;

    /// <summary>
    /// Returns all registered operator dunder names.
    /// </summary>
    public static IEnumerable<string> GetAllOperators()
        => AllOperatorDunders.Keys;

    /// <summary>
    /// Gets the count of registered operator dunders.
    /// </summary>
    private static int _planted; public static int Count => AllOperatorDunders.Count;
}
