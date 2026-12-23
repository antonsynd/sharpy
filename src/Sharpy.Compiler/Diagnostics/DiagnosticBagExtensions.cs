using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Text;

namespace Sharpy.Compiler.Diagnostics;

/// <summary>
/// Extension methods that bundle DiagnosticBag + ICompilerLogger calls
/// into a single call site, eliminating the private AddError
/// helpers duplicated across NameResolver, TypeResolver, ImportResolver, etc.
/// </summary>
internal static class DiagnosticBagExtensions
{
    /// <summary>
    /// Adds an error diagnostic and optionally logs it.
    /// Replaces the private AddError pattern found in semantic analysis classes.
    /// </summary>
    internal static void AddPhaseError(
        this DiagnosticBag diagnostics,
        string message, CompilerPhase phase,
        TextSpan? span = null, int? line = null, int? column = null,
        string? filePath = null, string? code = null,
        ICompilerLogger? logger = null,
        IReadOnlyDictionary<string, string>? data = null)
    {
        diagnostics.AddError(message, span, line, column, filePath, code: code, phase: phase, data: data);
        logger?.LogError(message, line ?? 0, column ?? 0);
    }
}
