using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Reports an <c>except</c> handler that an earlier handler of the same <c>try</c> makes unreachable
/// (#2363). The verdict is <see cref="ExceptHandlerReachability"/>'s, the same one the lowering pass
/// hands the emitter, which leaves the handler out of the compiled <c>catch</c> list.
/// <list type="bullet">
/// <item>Dead in CPython too: a SPY0488 warning; the program runs first-match-wins as CPython does.</item>
/// <item>Dead only because Sharpy has no <c>BaseException</c>, for a handler that NAMES a type CPython
/// roots there (<c>except Exception:</c> then <c>except SystemExit:</c>): refused, SPY0709. The handler
/// was written to run and Sharpy cannot run it where it stands; moving it first keeps CPython's
/// behaviour.</item>
/// <item>A bare <c>except:</c> after <c>except Exception:</c> that CPython would still run for
/// <c>SystemExit</c>: a SPY0488 warning that says so.</item>
/// </list>
/// </summary>
internal sealed class ExceptHandlerOrderValidator : SemanticValidatorBase
{
    public override string Name => "ExceptHandlerOrderValidator";
    public override int Order => 409;

    public override void Validate(Module module, SemanticContext context)
    {
        using var orderProbe25 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ExceptHandlerOrderValidator.cs:26");
        orderProbe25.At(27);
        var collector = new TryCollector();
        orderProbe25.At(28);
        collector.Visit(module);

        orderProbe25.At(30);
        foreach (var tryStmt in collector.TryStatements)
        {
            using var orderProbe30 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ExceptHandlerOrderValidator.cs:31");
            orderProbe30.At(32);
            var verdicts = ExceptHandlerReachability.Classify(tryStmt, context.SemanticInfo);
            orderProbe30.At(33);
            for (var i = 0; i < verdicts.Length; i++)
            {
                using var orderProbe33 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ExceptHandlerOrderValidator.cs:34");
                orderProbe33.At(35);
                var verdict = verdicts[i];
                orderProbe33.At(36);
                var handler = tryStmt.Handlers[i];

                // Checked before the reachability skip: a SystemExit element that only `except Exception:`
                // covers is left out even when the handler's other elements keep it reachable.
                orderProbe33.At(40);
                if (!verdict.PythonLiveTypes.IsEmpty && handler.ExceptionType is { } named)
                {
                    using var orderProbe40 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ExceptHandlerOrderValidator.cs:41");
                    orderProbe40.At(42);
                    ReportPythonLive(context, named, verdict);
                    orderProbe40.At(43);
                    continue;
                }

                orderProbe33.At(46);
                if (!verdict.IsUnreachable)
                    continue;

                orderProbe33.At(49);
                var caughtBy = verdict.CaughtBy?.GetDisplayName() ?? "Exception";
                orderProbe33.At(50);
                var line = handler.ExceptionType?.LineStart ?? handler.LineStart;
                orderProbe33.At(51);
                var column = handler.ExceptionType?.ColumnStart ?? handler.ColumnStart;
                orderProbe33.At(52);
                var span = handler.ExceptionType?.Span ?? handler.Span;

                orderProbe33.At(54);
                var what = DescribeHandler(handler.ExceptionType, verdict);
                orderProbe33.At(55);
                var message = verdict.BareStillRunsInPython
                    ? $"This bare 'except:' never runs in Sharpy: the earlier handler for '{caughtBy}' catches every "
                      + "exception because Sharpy has no BaseException (CPython would still run it for SystemExit). "
                      + "It is left out. Put an 'except SystemExit:' handler before that handler to handle an exit"
                    : $"This except handler is unreachable: an earlier handler catches '{caughtBy}', which "
                      + $"covers {what}, so it never runs and is left out. Move it before that handler, or delete it";
                orderProbe33.At(61);
                AddWarning(context, message, line, column,
                    code: DiagnosticCodes.Validation.UnreachableArm, span: span);
            }
        }
    }

    /// <summary>
    /// SPY0709 on the first BaseException-rooted element, naming its cover (the <c>Exception</c> root).
    /// A handler naming only such types is told to move; one with other types is told to handle
    /// <c>SystemExit</c> in a handler of its own, because moving it would also take the other types
    /// away from the <c>Exception</c> handler.
    /// </summary>
    private void ReportPythonLive(SemanticContext context, TypeAnnotation annotation, ExceptHandlerVerdict verdict)
    {
        using var orderProbe73 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ExceptHandlerOrderValidator.cs:74");
        orderProbe73.At(75);
        var element = ExceptHandlerReachability.ElementsOf(annotation)[verdict.PythonLiveElement];
        orderProbe73.At(76);
        var cover = verdict.PythonLiveCover?.GetDisplayName() ?? "Exception";
        orderProbe73.At(77);
        var live = string.Join(", ", verdict.PythonLiveTypes.Select(t => $"'{t.GetDisplayName()}'"));
        orderProbe73.At(78);
        var steer = verdict.NamesOnlyPythonLiveTypes
            ? $"Move this handler before the '{cover}' handler"
            : $"Handle {live} in a handler of its own before the '{cover}' handler; moving this whole handler "
              + $"would also take its other types away from the '{cover}' handler";
        orderProbe73.At(82);
        AddError(
            context,
            $"This except handler can never run in Sharpy for {live}: the earlier handler for '{cover}' catches "
            + $"{live} too, because Sharpy has no BaseException; CPython would run this handler for {live}. {steer}",
            element.LineStart, element.ColumnStart,
            code: DiagnosticCodes.ValidationOverflow.BaseExceptionHandlerAfterException,
            span: element.Span);
    }

    /// <summary>
    /// How the warning names the covered handler: a bare handler, a tuple of two or more types, or its
    /// one type (a one-element tuple names its element, not the tuple type).
    /// </summary>
    private static string DescribeHandler(TypeAnnotation? annotation, ExceptHandlerVerdict verdict) => annotation switch
    {
        null => "this bare 'except:'",
        { } when verdict.ElementTypes.Length > 1 => "every type of this handler",
        { } => $"'{verdict.ElementTypes.FirstOrDefault()?.GetDisplayName() ?? ExceptHandlerReachability.ElementsOf(annotation)[0].Name}'",
    };

    private sealed class TryCollector : AstVisitor
    {
        public List<TryStatement> TryStatements { get; } = new();

        public override void VisitTryStatement(TryStatement node)
        {
            using var orderProbe106 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ExceptHandlerOrderValidator.cs:107");
            orderProbe106.At(108);
            TryStatements.Add(node);
            orderProbe106.At(109);
            DefaultVisit(node);
        }
    }
}
