using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Validation for memoization decorators: @lru_cache and @cache.
/// </summary>
internal partial class DecoratorValidator
{
    /// <summary>
    /// Validates @lru_cache and @cache decorator arguments.
    /// @cache must have no arguments. @lru_cache(maxsize=N) accepts a single optional
    /// 'maxsize' keyword (or single positional) that must be a non-negative integer
    /// literal or None.
    /// </summary>
    private void ValidateLruCacheArguments(IEnumerable<Decorator> decorators, string definitionName)
    {
        foreach (var decorator in decorators)
        {
            using var orderProbe20 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.Caching.cs:21");
            orderProbe20.At(22);
            if (decorator.Name == DecoratorNames.Cache)
            {
                using var orderProbe22 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.Caching.cs:23");
                orderProbe22.At(24);
                if (decorator.Arguments.Length > 0 || decorator.KeywordArguments.Length > 0)
                {
                    AddError(
                        $"'@cache' on '{definitionName}' does not accept arguments. " +
                        "Use '@lru_cache(maxsize=N)' to set a bound.",
                        decorator.LineStart,
                        decorator.ColumnStart,
                        code: DiagnosticCodes.Validation.LruCacheInvalidMaxSize,
                        span: decorator.Span);
                }
                orderProbe22.At(34);
                continue;
            }

            orderProbe20.At(37);
            if (decorator.Name != DecoratorNames.LruCache)
                continue;

            // No arguments → equivalent to @cache (unbounded). Allowed.
            orderProbe20.At(41);
            if (decorator.Arguments.Length == 0 && decorator.KeywordArguments.Length == 0)
                continue;

            // Disallow multiple arguments
            orderProbe20.At(45);
            int totalArgs = decorator.Arguments.Length + decorator.KeywordArguments.Length;
            orderProbe20.At(46);
            if (totalArgs > 1)
            {
                using var orderProbe46 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.Caching.cs:47");
                orderProbe46.At(48);
                AddError(
                    $"'@lru_cache' on '{definitionName}' accepts at most one 'maxsize' argument.",
                    decorator.LineStart,
                    decorator.ColumnStart,
                    code: DiagnosticCodes.Validation.LruCacheInvalidMaxSize,
                    span: decorator.Span);
                orderProbe46.At(54);
                continue;
            }

            // Keyword arguments must be named 'maxsize'
            orderProbe20.At(58);
            if (decorator.KeywordArguments.Length == 1)
            {
                using var orderProbe58 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.Caching.cs:59");
                orderProbe58.At(60);
                var kw = decorator.KeywordArguments[0];
                orderProbe58.At(61);
                if (kw.Name != "maxsize")
                {
                    using var orderProbe61 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.Caching.cs:62");
                    orderProbe61.At(63);
                    AddError(
                        $"Unknown @lru_cache option '{kw.Name}' on '{definitionName}'. " +
                        "The only supported option is 'maxsize'.",
                        kw.Value.LineStart,
                        kw.Value.ColumnStart,
                        code: DiagnosticCodes.Validation.LruCacheInvalidMaxSize,
                        span: kw.Value.Span);
                    orderProbe61.At(70);
                    continue;
                }

                orderProbe58.At(73);
                ValidateLruCacheMaxSizeValue(kw.Value, definitionName);
            }
            else
            {
                // Positional argument: must be the maxsize value
                ValidateLruCacheMaxSizeValue(decorator.Arguments[0], definitionName);
            }
        }
    }

    /// <summary>
    /// Validates that the maxsize argument is either a non-negative integer literal or None.
    /// The literal shape is decided by the one classifier, <see cref="AstHelper.TryGetLiteralValue"/>
    /// (integer literals come back as their source text, a negated integer as "-" + text, None as
    /// <see cref="AstHelper.NoneValue"/>); this validator only maps the classified value to its
    /// refusal. It refuses malformed shapes where <c>TypeChecker.ExtractCacheConfig</c> defaults to
    /// 128 — that disagreement is by design (the validator is the loud half).
    /// </summary>
    private void ValidateLruCacheMaxSizeValue(Expression value, string definitionName)
    {
        using var orderProbe91 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.Caching.cs:92");
        orderProbe91.At(93);
        var literal = AstHelper.TryGetLiteralValue(value);

        orderProbe91.At(95);
        if (literal == AstHelper.NoneValue)
            return;

        orderProbe91.At(98);
        if (literal is string text && value is IntegerLiteral or UnaryOp)
        {
            using var orderProbe98 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.Caching.cs:99");
            orderProbe98.At(100);
            if (!text.StartsWith('-'))
                return;

            orderProbe98.At(103);
            AddError(
                $"'@lru_cache' on '{definitionName}' requires a non-negative 'maxsize' value.",
                value.LineStart,
                value.ColumnStart,
                code: DiagnosticCodes.Validation.LruCacheInvalidMaxSize,
                span: value.Span);
            orderProbe98.At(109);
            return;
        }

        orderProbe91.At(112);
        AddError(
            $"'@lru_cache' on '{definitionName}' requires 'maxsize' to be an integer literal or None.",
            value.LineStart,
            value.ColumnStart,
            code: DiagnosticCodes.Validation.LruCacheInvalidMaxSize,
            span: value.Span);
    }

    /// <summary>
    /// Reports an error when @lru_cache or @cache is applied to a non-function definition.
    /// </summary>
    private void ValidateLruCacheNotOnNonFunction(
        IEnumerable<Decorator> decorators, string definitionName, string kind)
    {
        foreach (var decorator in decorators)
        {
            if (decorator.Name == DecoratorNames.LruCache || decorator.Name == DecoratorNames.Cache)
            {
                AddError(
                    $"'@{decorator.Name}' cannot be applied to {kind} '{definitionName}'. " +
                    "Memoization decorators only apply to functions and methods.",
                    decorator.LineStart,
                    decorator.ColumnStart,
                    code: DiagnosticCodes.Validation.LruCacheOnNonFunction,
                    span: decorator.Span);
            }
        }
    }
}
