using System.Collections.Immutable;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Shared;
using Sharpy.Compiler.Text;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Interface for all semantic validation passes.
/// Each validator performs a specific aspect of semantic analysis.
///
/// Design notes for future features:
/// - LSP: Validators can be re-run incrementally on changed nodes
/// - Parallel: Validators should not hold state between calls
/// - ADTs: New validators (e.g., ExhaustivenessValidator) can be added
/// </summary>
internal interface ISemanticValidator
{
    /// <summary>
    /// Unique identifier for this validator (for logging/debugging).
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Order hint for pipeline execution (lower = earlier).
    /// NameResolution: 100, TypeResolution: 200, TypeChecking: 300, etc.
    /// </summary>
    int Order { get; }

    /// <summary>
    /// Validates the AST and reports diagnostics.
    /// </summary>
    /// <param name="module">The AST module to validate</param>
    /// <param name="context">Shared context with symbols, types, and caches</param>
    void Validate(Module module, SemanticContext context);
}

/// <summary>
/// Base class providing common functionality for validators.
/// Validators can inherit from this or implement ISemanticValidator directly.
/// </summary>
internal abstract class SemanticValidatorBase : ISemanticValidator
{
    public abstract string Name { get; }
    public abstract int Order { get; }

    public abstract void Validate(Module module, SemanticContext context);

    /// <summary>
    /// Convenience method to add an error to the context's diagnostics.
    /// </summary>
    protected void AddError(SemanticContext context, string message, int? line = null, int? column = null,
        string? code = null, TextSpan? span = null)
    {
        context.Diagnostics.AddError(message, span, line, column, context.CurrentFilePath, code: code, phase: CompilerPhase.Validation);
    }

    /// <summary>
    /// Convenience method to add a warning to the context's diagnostics.
    /// </summary>
    protected void AddWarning(SemanticContext context, string message, int? line = null, int? column = null,
        string? code = null, TextSpan? span = null)
    {
        context.Diagnostics.AddWarning(message, span, line, column, context.CurrentFilePath, code: code, phase: CompilerPhase.Validation);
    }

    /// <summary>Reports at <paramref name="at"/>: its start position and its span.</summary>
    protected void AddError(SemanticContext context, string message, Node at, string code)
        => AddError(context, message, at.LineStart, at.ColumnStart, code, at.Span);

    /// <inheritdoc cref="AddError(SemanticContext, string, Node, string)"/>
    protected void AddWarning(SemanticContext context, string message, Node at, string code)
        => AddWarning(context, message, at.LineStart, at.ColumnStart, code, at.Span);

    /// <summary>
    /// SPY0410 for a property or an event: @final cannot be combined with @abstract or @virtual.
    /// <paramref name="kind"/> is the word that starts the message.
    /// </summary>
    protected void ValidateFinalNotWithAbstractOrVirtual(SemanticContext context, string kind, string name,
        string typeName, Statement declaration, ImmutableArray<Decorator> decorators)
    {
        if (!decorators.Any(d => d.Name == DecoratorNames.Final))
            return;

        if (MemberClassification.HasAbstractDecorator(decorators))
            AddError(context, $"{kind} '{name}' in '{typeName}' cannot be both @final and @abstract",
                declaration, code: DiagnosticCodes.Validation.FinalWithAbstractOrVirtual);

        if (decorators.Any(d => d.Name == DecoratorNames.Virtual))
            AddError(context, $"{kind} '{name}' in '{typeName}' cannot be both @final and @virtual",
                declaration, code: DiagnosticCodes.Validation.FinalWithAbstractOrVirtual);
    }
}
