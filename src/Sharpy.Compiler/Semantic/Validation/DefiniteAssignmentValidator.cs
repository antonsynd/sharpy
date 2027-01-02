using System.Collections.Immutable;
using Sharpy.Compiler.Analysis.ControlFlow;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Refuses a read of a local that not every path to it assigns (SPY0600): one declared without an initializer
/// (<c>x: int</c>), or one a walrus or an inline <c>out</c> introduces. Uses the #1042 CFG engine and forward dataflow
/// analysis (#1559). Every function-like body is a host: a function's, and an accessor's — a property getter or setter
/// (instance, static or module), an event accessor, a property observer (plan-4f7aad T4) — and so is a value outside every
/// function, whose walrus binds a local of the value. A host left unanalyzed has its unassigned local reach C# (CS0165, an
/// ICE) instead of SPY0600.
/// </summary>
internal class DefiniteAssignmentValidator : ValidatingAstWalker
{
    /// <summary>How many function-like bodies enclose the visited node: inside one, its graph holds every value.</summary>
    private int _bodyDepth;

    public override string Name => "DefiniteAssignmentValidator";
    public override int Order => 402;

    public override void VisitFunctionDef(FunctionDef node)
    {
        foreach (var parameter in node.Parameters)
            ValidateValue(parameter.DefaultValue);
        if (!MemberClassification.HasAbstractDecorator(node.Decorators) && !AstHelper.IsEllipsisStubBody(node.Body))
            ValidateBody(Context.ControlFlowGraphs.GetOrBuild(node), node.Body);

        _bodyDepth++;
        base.VisitFunctionDef(node);
        _bodyDepth--;
    }

    public override void VisitPropertyDef(PropertyDef node)
    {
        ValidateValue(node.DefaultValue);
        ValidateAccessorBody(node.Body, node.Decorators);
        foreach (var observer in node.Observers)
            ValidateAccessorBody(observer.Body, node.Decorators);

        _bodyDepth++;
        base.VisitPropertyDef(node);
        _bodyDepth--;
    }

    public override void VisitEventDef(EventDef node)
    {
        ValidateAccessorBody(node.Body, node.Decorators);

        _bodyDepth++;
        base.VisitEventDef(node);
        _bodyDepth--;
    }

    public override void VisitVariableDeclaration(VariableDeclaration node)
    {
        if (_bodyDepth == 0)
            ValidateValue(node.InitialValue);
        base.VisitVariableDeclaration(node);
    }

    /// <summary>Validates an accessor body with statements that is neither abstract nor a <c>...</c> stub (as a function's).</summary>
    private void ValidateAccessorBody(ImmutableArray<Statement> body, ImmutableArray<Decorator> decorators)
    {
        if (body.Length > 0 && !MemberClassification.HasAbstractDecorator(decorators) && !AstHelper.IsEllipsisStubBody(body))
            ValidateBody(Context.ControlFlowGraphs.GetOrBuild(body), body);
    }

    private void ValidateValue(Expression? value)
    {
        if (value != null)
            Report(DefiniteAssignmentAnalysis.AnalyzeOwnNames(value, Context.SemanticInfo));
    }

    private void ValidateBody(ControlFlowGraph cfg, IReadOnlyList<Statement> body)
    {
        var locals = new TrackedLocals(cfg, Context.SemanticInfo);
        var result = DefiniteAssignmentAnalysis.Analyze(cfg, body, locals, Context.SemanticInfo);
        Report(result.Violations);

        // A runtime-checked read is lowered to Builtins.CheckedLocal by the emitter.
        foreach (var read in result.RuntimeChecked)
        {
            if (read.Local.Declaration is { } declaration)
                Context.SemanticInfo.RecordRuntimeCheckedRead(read.ReadSite, declaration);
        }

        var violated = result.Violations.Select(static violation => violation.Local).ToHashSet();
        foreach (var local in locals.All)
        {
            // BUG(#2144): a name an expression introduced has no assigned-flag, so a read that a suppressing `with` leaves
            // unassigned gives the CLR default.
            if (local.Declaration is not { } declaration)
                continue;

            // A flagged local has no GENUINE violation, so it is still recorded
            // definitely-assigned — the emitter's `default!` arm fires (T n = default!) and the
            // assigned-flag is declared beside it (verifier note, DD4).
            if (!violated.Contains(local))
                Context.SemanticInfo.RecordDefinitelyAssignedBareLocal(declaration);

            // Flag the symbol so LocalNameAllocator sets CodeGenInfo.HasRuntimeAssignedFlag.
            if (result.Flagged.Contains(local) && Context.SemanticInfo.GetDeclarationSymbol(declaration) is VariableSymbol symbol)
                Context.SemanticInfo.RecordRuntimeAssignedFlagLocal(symbol);
        }
    }

    private void Report(IReadOnlyList<DefiniteAssignmentAnalysis.Violation> violations)
    {
        foreach (var violation in violations)
        {
            AddError(
                $"Variable '{violation.ReadSite.Name}' is used before being assigned",
                violation.ReadSite, code: DiagnosticCodes.SemanticOverflow.UseBeforeAssignment);
        }
    }
}
