using System.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Logging;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Orchestrates semantic validation by running validators in order.
///
/// Design notes for future features:
/// - LSP: Pipeline can skip unchanged validators based on change tracking
/// - Parallel: Validators at same order level could potentially run in parallel
/// - Extensibility: New validators can be registered at runtime
/// </summary>
internal class ValidationPipeline
{
    private readonly List<ISemanticValidator> _validators = new();
    private readonly ICompilerLogger _logger;

    public ValidationPipeline(ICompilerLogger? logger = null)
    {
        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>
    /// Add a validator to the pipeline.
    /// Validators are automatically sorted by their Order property.
    /// </summary>
    public ValidationPipeline AddValidator(ISemanticValidator validator)
    {
        using var orderProbe30 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ValidationPipeline.cs:31");
        orderProbe30.At(32);
        _validators.Add(validator);
        orderProbe30.At(33);
        _validators.Sort((a, b) => a.Order.CompareTo(b.Order));
        orderProbe30.At(34);
        return this;
    }

    /// <summary>
    /// Add multiple validators to the pipeline.
    /// </summary>
    public ValidationPipeline AddValidators(params ISemanticValidator[] validators)
    {
        using var orderProbe40 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ValidationPipeline.cs:41");
        orderProbe40.At(42);
        foreach (var validator in validators)
        {
            AddValidator(validator);
        }
        orderProbe40.At(46);
        return this;
    }

    /// <summary>
    /// Remove a validator by type.
    /// </summary>
    public ValidationPipeline RemoveValidator<T>() where T : ISemanticValidator
    {
        using var orderProbe52 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ValidationPipeline.cs:53");
        orderProbe52.At(54);
        _validators.RemoveAll(v => v is T);
        orderProbe52.At(55);
        return this;
    }

    /// <summary>
    /// Get all registered validators (for testing/debugging).
    /// </summary>
    public IReadOnlyList<ISemanticValidator> Validators => _validators.AsReadOnly();

    /// <summary>
    /// Run all validators on the module.
    /// </summary>
    /// <param name="module">The AST module to validate</param>
    /// <param name="context">The semantic context</param>
    /// <param name="cancellationToken">Optional cancellation token for LSP/IDE scenarios</param>
    /// <returns>The diagnostics collected during validation</returns>
    public DiagnosticBag Validate(Module module, SemanticContext context, CancellationToken cancellationToken = default)
    {
        return Validate(module, context, out _, cancellationToken);
    }

    /// <summary>
    /// Run all validators on the module with per-validator timing.
    /// </summary>
    /// <param name="module">The AST module to validate</param>
    /// <param name="context">The semantic context</param>
    /// <param name="validatorTimes">Output dictionary of validator names to their execution times</param>
    /// <param name="cancellationToken">Optional cancellation token for LSP/IDE scenarios</param>
    /// <returns>The diagnostics collected during validation</returns>
    public DiagnosticBag Validate(
        Module module,
        SemanticContext context,
        out Dictionary<string, TimeSpan> validatorTimes,
        CancellationToken cancellationToken = default)
    {
        using var orderProbe87 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ValidationPipeline.cs:88");
        orderProbe87.At(89);
        validatorTimes = new Dictionary<string, TimeSpan>();
        orderProbe87.At(90);
        var stopwatch = new Stopwatch();

        // Built once here rather than per validator: it is a pure function of this module and the
        // symbol table, and every validator that resolves a type DECLARATION needs it to see nested
        // types at all (#1461). See SemanticContext.LookupDeclaredType.
        orderProbe87.At(95);
        context.DeclaredTypes = NestedTypeIndex.Build(module, context.SymbolTable);

        orderProbe87.At(97);
        _logger.LogInfo($"Starting validation pipeline with {_validators.Count} validators");

        orderProbe87.At(99);
        foreach (var validator in _validators)
        {
            using var orderProbe99 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ValidationPipeline.cs:100");
            orderProbe99.At(101);
            cancellationToken.ThrowIfCancellationRequested();

            orderProbe99.At(103);
            if (!context.ShouldContinue())
            {
                using var orderProbe103 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ValidationPipeline.cs:104");
                orderProbe103.At(105);
                _logger.LogInfo($"Stopping validation pipeline (error limit reached or errors found)");
                orderProbe103.At(106);
                break;
            }

            orderProbe99.At(109);
            _logger.LogDebug($"Running validator: {validator.Name} (order: {validator.Order})");

            orderProbe99.At(111);
            var errorsBefore = context.Diagnostics.ErrorCount;
            orderProbe99.At(112);
            stopwatch.Restart();
            orderProbe99.At(113);
            try
            {
                // Interpose a provenance scope so every diagnostic this validator adds to the
                // shared bag is stamped with Data["producer"] = validator.Name and Phase =
                // Validation — with zero edits at the validators' individual Add* call sites.
                using (context.Diagnostics.BeginProducerScope(validator.Name))
                {
                    validator.Validate(module, context);
                }
            }
            catch (OperationCanceledException)
            {
                throw; // Propagate cancellation
            }
            catch (Exception ex)
            {
                using var orderProbe127 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ValidationPipeline.cs:128");
                // Log full exception including stack trace for debugging
                orderProbe127.At(130);
                _logger.LogError($"Validator {validator.Name} threw {ex.GetType().Name}: {ex}", 0, 0);

                // A validator crash is an internal compiler error (SPY0909), but validator failures
                // are intentionally isolated here so one broken validator doesn't abort the others —
                // so we record the ICE diagnostic and continue rather than propagating to the
                // top-level last-chance handler that writes a crash bundle.
                orderProbe127.At(136);
                context.Diagnostics.AddError(
                    $"internal compiler error ({ex.GetType().Name}) in {validator.Name}: {ex.Message}. "
                    + "This is a Sharpy compiler bug — please report it at https://github.com/antonsynd/sharpy/issues.",
                    code: DiagnosticCodes.Infrastructure.InternalCompilerError,
                    phase: CompilerPhase.Validation);
            }
            orderProbe99.At(142);
            stopwatch.Stop();
            orderProbe99.At(143);
            validatorTimes[validator.Name] = stopwatch.Elapsed;

            orderProbe99.At(145);
            var errorsAfter = context.Diagnostics.ErrorCount;

            orderProbe99.At(147);
            if (errorsAfter > errorsBefore)
            {
                _logger.LogDebug($"Validator {validator.Name} reported {errorsAfter - errorsBefore} error(s)");
            }

            orderProbe99.At(152);
            _logger.LogDebug($"Validator {validator.Name} completed in {stopwatch.ElapsedMilliseconds}ms");
        }

        orderProbe87.At(155);
        _logger.LogInfo($"Validation pipeline completed. Total errors: {context.Diagnostics.ErrorCount}");
        orderProbe87.At(156);
        return context.Diagnostics;
    }

}
