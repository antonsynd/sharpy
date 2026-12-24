using Sharpy.Compiler.Parser.Ast;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Records, for every <see cref="BreakStatement"/>/<see cref="ContinueStatement"/>, the loop it
/// binds to, and marks each <see cref="MatchStatement"/> that a <c>break</c> crosses on its way to
/// that loop (#1816). The emitter reads these facts: a match that hosts a loop transfer lowers to
/// the <c>is</c>-chain (so a plain C# <c>break</c> escapes to the loop rather than the manufactured
/// <c>switch</c>), and <c>GenerateBreak</c> clears the recorded loop's <c>else</c> flag.
/// </summary>
/// <remarks>
/// This validator does not emit diagnostics — <see cref="ControlFlowValidator"/> (Order 400) already
/// refuses a transfer with no enclosing loop, so a null target here is simply not recorded. A
/// <c>break</c>/<c>continue</c> in a nested loop inside a match arm targets that nested loop and does
/// NOT mark the outer match (the frame walk stops at the first loop). Function and lambda boundaries
/// reset the frame stack: a nested <c>def</c>'s loops are independent of the enclosing ones.
///
/// <para>Only a <c>break</c> marks a crossed match as hosting a transfer: a <c>continue</c> inside a
/// C# <c>switch</c> already targets the enclosing loop (Python agrees), so a continue-only match
/// gains nothing from the <c>is</c>-chain and keeping the <c>switch</c> avoids snapshot churn
/// (Design Decision 1).</para>
/// </remarks>
internal sealed class LoopTransferBindingValidator : ValidatingAstWalker
{
    public override string Name => "LoopTransferBindingValidator";

    // After ControlFlowValidator (400, refuses transfers with no enclosing loop) and before
    // DefiniteAssignmentValidator (402).
    public override int Order => 401;

    // A unified stack of enclosing loop/match statements, innermost on top. Each frame is a
    // ForStatement, WhileStatement, or MatchStatement.
    private Stack<Statement> _frames = new();

    public override void Validate(Module module, SemanticContext context)
    {
        using var orderProbe36 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("LoopTransferBindingValidator.cs:37");
        orderProbe36.At(38);
        _frames = new Stack<Statement>();
        orderProbe36.At(39);
        base.Validate(module, context);
    }

    public override void VisitForStatement(ForStatement node)
    {
        using var orderProbe42 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("LoopTransferBindingValidator.cs:43");
        // Target/iterator are evaluated outside the loop body; a transfer there (illegal) targets the
        // enclosing loop, so visit them with the loop not yet pushed.
        orderProbe42.At(46);
        Visit(node.Target);
        orderProbe42.At(47);
        Visit(node.Iterator);

        orderProbe42.At(49);
        _frames.Push(node);
        orderProbe42.At(50);
        foreach (var stmt in node.Body)
            Visit(stmt);
        orderProbe42.At(52);
        _frames.Pop();

        // The else clause runs after the loop; a transfer there targets the OUTER loop.
        orderProbe42.At(55);
        foreach (var stmt in node.ElseBody)
            Visit(stmt);
    }

    public override void VisitWhileStatement(WhileStatement node)
    {
        using var orderProbe59 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("LoopTransferBindingValidator.cs:60");
        orderProbe59.At(61);
        Visit(node.Test);

        orderProbe59.At(63);
        _frames.Push(node);
        orderProbe59.At(64);
        foreach (var stmt in node.Body)
            Visit(stmt);
        orderProbe59.At(66);
        _frames.Pop();

        orderProbe59.At(68);
        foreach (var stmt in node.ElseBody)
            Visit(stmt);
    }

    public override void VisitMatchStatement(MatchStatement node)
    {
        using var orderProbe72 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("LoopTransferBindingValidator.cs:73");
        orderProbe72.At(74);
        Visit(node.Scrutinee);
        orderProbe72.At(75);
        foreach (var matchCase in node.Cases)
        {
            using var orderProbe75 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("LoopTransferBindingValidator.cs:76");
            orderProbe75.At(77);
            Visit(matchCase.Pattern);
            orderProbe75.At(78);
            if (matchCase.Guard != null)
                Visit(matchCase.Guard);

            orderProbe75.At(81);
            _frames.Push(node);
            orderProbe75.At(82);
            foreach (var stmt in matchCase.Body)
                Visit(stmt);
            orderProbe75.At(84);
            _frames.Pop();
        }
    }

    public override void VisitFunctionDef(FunctionDef node)
    {
        using var orderProbe88 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("LoopTransferBindingValidator.cs:89");
        // A nested def's loops are independent of the enclosing ones (a transfer in the def targets
        // no outer loop — ControlFlowValidator refuses it).
        orderProbe88.At(92);
        var saved = _frames;
        orderProbe88.At(93);
        _frames = new Stack<Statement>();
        orderProbe88.At(94);
        DefaultVisit(node);
        orderProbe88.At(95);
        _frames = saved;
    }

    public override void VisitLambdaExpression(LambdaExpression node)
    {
        using var orderProbe98 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("LoopTransferBindingValidator.cs:99");
        orderProbe98.At(100);
        var saved = _frames;
        orderProbe98.At(101);
        _frames = new Stack<Statement>();
        orderProbe98.At(102);
        DefaultVisit(node);
        orderProbe98.At(103);
        _frames = saved;
    }

    public override void VisitBreakStatement(BreakStatement node)
        => RecordTransfer(node, isBreak: true);

    public override void VisitContinueStatement(ContinueStatement node)
        => RecordTransfer(node, isBreak: false);

    private void RecordTransfer(Node transferNode, bool isBreak)
    {
        using var orderProbe112 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("LoopTransferBindingValidator.cs:113");
        orderProbe112.At(114);
        Statement? targetLoop = null;
        orderProbe112.At(115);
        List<MatchStatement>? crossedMatches = null;

        orderProbe112.At(117);
        foreach (var frame in _frames) // top (innermost) to bottom
        {
            if (frame is MatchStatement matchStmt)
            {
                (crossedMatches ??= new List<MatchStatement>()).Add(matchStmt);
            }
            else // ForStatement or WhileStatement — the innermost enclosing loop
            {
                using var orderProbe123 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("LoopTransferBindingValidator.cs:124");
                orderProbe123.At(125);
                targetLoop = frame;
                orderProbe123.At(126);
                break;
            }
        }

        orderProbe112.At(130);
        if (targetLoop == null)
            return; // transfer with no enclosing loop — ControlFlowValidator emits the error

        bool crossesMatch = crossedMatches is { Count: > 0 };
        orderProbe112.At(134);
        Context.SemanticInfo.SetLoopTransferTarget(
            transferNode, new LoopTransferTarget(targetLoop, crossesMatch));

        orderProbe112.At(137);
        if (isBreak && crossedMatches != null)
        {
            foreach (var matchStmt in crossedMatches)
                Context.SemanticInfo.SetMatchHostsLoopTransfer(matchStmt);
        }
    }
}
