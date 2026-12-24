using System.Collections.Immutable;
using Sharpy.Compiler.Analysis.ControlFlow;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Detects use-before-assign on bare-declared local variables (<c>x: int</c> with no initializer).
/// Uses the #1042 CFG engine and forward dataflow analysis (#1559). Every function-like body is a
/// host: a function's, and an accessor's — a property getter or setter (instance, static or module),
/// an event accessor, a property observer (plan-4f7aad T4). An accessor body left unanalyzed had its
/// unassigned local reach C# (CS0165, an ICE) instead of SPY0600.
/// </summary>
internal class DefiniteAssignmentValidator : ValidatingAstWalker
{
    public override string Name => "DefiniteAssignmentValidator";
    public override int Order => 402;

    public override void VisitFunctionDef(FunctionDef node)
    {
        if (!MemberClassification.HasAbstractDecorator(node.Decorators) && !AstHelper.IsEllipsisStubBody(node.Body))
            ValidateBody(Context.ControlFlowGraphs.GetOrBuild(node), node.Body, Context.SemanticInfo.GetN6BodyDeclarations(node));
        if (MutationSwitch.On(52)) base.VisitFunctionDef(node);
    }

    public override void VisitPropertyDef(PropertyDef node)
    {
        ValidateAccessorBody(node.Body, node.Decorators, Context.SemanticInfo.GetN6BodyDeclarations(node));
        foreach (var observer in node.Observers)
            ValidateAccessorBody(observer.Body, node.Decorators, Context.SemanticInfo.GetN6BodyDeclarations(observer));
        if (MutationSwitch.On(53)) base.VisitPropertyDef(node);
    }

    public override void VisitEventDef(EventDef node)
    {
        ValidateAccessorBody(node.Body, node.Decorators, Context.SemanticInfo.GetN6BodyDeclarations(node));
        if (MutationSwitch.On(54)) base.VisitEventDef(node);
    }

    /// <summary>Validates an accessor body with statements that is neither abstract nor a <c>...</c> stub (as a function's).</summary>
    private void ValidateAccessorBody(
        ImmutableArray<Statement> body, ImmutableArray<Decorator> decorators, N6BodyDeclarations? declarations)
    {
        if (body.Length > 0 && !MemberClassification.HasAbstractDecorator(decorators) && !AstHelper.IsEllipsisStubBody(body))
            ValidateBody(Context.ControlFlowGraphs.GetOrBuild(body), body, declarations);
    }

    private void ValidateBody(ControlFlowGraph cfg, IReadOnlyList<Statement> body, N6BodyDeclarations? declarations)
    {
        var bareDecls = DefiniteAssignmentAnalysis.FindBareDeclarations(cfg);
        // Each nested def's foreign names are asked by the analysis and by the flagged-read walk: computed once per def.
        var foreign = new Dictionary<FunctionDef, string[]>(ReferenceEqualityComparer.Instance);
        var n6 = new DefiniteAssignmentAnalysis.N6Bindings(
            DeclaredNames(declarations),
            nestedDef => foreign.TryGetValue(nestedDef, out var names)
                ? names
                : foreign[nestedDef] = ForeignDeclaredNames(nestedDef, bareDecls).ToArray());

        // Two passes (#1839, R-AI): a read unassigned even when suppression edges are ignored is a
        // genuine violation (refused, SPY0600); a read assigned then but not when they are honoured
        // is runtime-checked (an UnboundLocalError at runtime, not refused).
        var result = DefiniteAssignmentAnalysis.Analyze(cfg, body, n6);

        foreach (var v in result.Violations)
        {
            AddError(
                $"Variable '{v.ReadSite.Name}' is used before being assigned",
                v.ReadSite.LineStart, v.ReadSite.ColumnStart,
                code: DiagnosticCodes.SemanticOverflow.UseBeforeAssignment,
                span: v.ReadSite.Span);
        }

        // A runtime-checked read is lowered to Builtins.CheckedLocal by the emitter.
        foreach (var v in result.RuntimeChecked)
            Context.SemanticInfo.RecordRuntimeCheckedRead(v.ReadSite, v.Declaration);

        if (bareDecls.Count > 0)
        {
            var violatedNames = new HashSet<string>();
            foreach (var v in result.Violations)
                violatedNames.Add(v.ReadSite.Name);

            foreach (var (name, decl) in bareDecls)
            {
                // A flagged local has no GENUINE violation, so it is still recorded
                // definitely-assigned — the emitter's `default!` arm fires (T n = default!) and the
                // assigned-flag is declared beside it (verifier note, DD4).
                if (!violatedNames.Contains(name))
                    Context.SemanticInfo.RecordDefinitelyAssignedBareLocal(decl);

                // Flag the symbol so LocalNameAllocator sets CodeGenInfo.HasRuntimeAssignedFlag.
                if (result.FlaggedNames.Contains(name)
                    && Context.SemanticInfo.GetDeclarationSymbol(decl) is VariableSymbol symbol)
                {
                    Context.SemanticInfo.RecordRuntimeAssignedFlagLocal(symbol);
                }
            }

            // A nested `def` is skipped by the flow CFG (it runs when CALLED), so its reads of a
            // flagged ENCLOSING local are collected here instead — runtime-checked, like a lambda's
            // (#1839). Lambdas are already handled inside the flow analysis.
            if (result.FlaggedNames.Count > 0)
            {
                foreach (var stmt in body)
                    RecordNestedDefFlaggedReads(stmt, result.FlaggedNames, bareDecls, n6.ForeignIn);
            }
        }
    }

    /// <summary>The names the analyzed body itself declares <c>global</c> / <c>nonlocal</c> (D1's record).</summary>
    private static IReadOnlyCollection<string> DeclaredNames(N6BodyDeclarations? declarations)
        => declarations == null ? System.Array.Empty<string>() : declarations.Names.Select(declared => declared.Name.Name).ToArray();

    /// <summary>
    /// plan-4f7aad D2: the names a nested def's own declaration hands to a binding other than the
    /// analyzed body's — read from D1's record of the def (<see cref="N6BodyDeclarations"/>) and the
    /// binding each declaration named (<c>SemanticInfo.GetDeclaredNameSymbol</c>), never from a lookup
    /// of the spelling. <c>global</c> names a module binding, never the body's local. <c>nonlocal</c>
    /// names the body's bare local exactly when its declared binding's root is that local's symbol; a
    /// refused declaration (no binding) names none of the body's. A bare local with no symbol of its
    /// own (a walrus's) keeps the old reading: the declaration is taken as naming it.
    /// </summary>
    private IEnumerable<string> ForeignDeclaredNames(
        FunctionDef nestedDef, IReadOnlyDictionary<string, VariableDeclaration> bareDecls)
    {
        if (Context.SemanticInfo.GetN6BodyDeclarations(nestedDef) is not { } declarations)
            yield break;

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var declared in declarations.Names)
        {
            // R-RK: the first declaration of a name governs the whole body.
            var name = declared.Name.Name;
            if (!seen.Add(name))
                continue;
            if (declared.Kind == N6DeclarationKind.Global || !NamesBodyLocal(declared, bareDecls))
                yield return name;
        }
    }

    private bool NamesBodyLocal(N6DeclaredSpelling nonlocal, IReadOnlyDictionary<string, VariableDeclaration> bareDecls)
    {
        if (Context.SemanticInfo.GetDeclaredNameSymbol(nonlocal.Name) is not VariableSymbol target)
            return false;
        if (!bareDecls.TryGetValue(nonlocal.Name.Name, out var decl)
            || Context.SemanticInfo.GetDeclarationSymbol(decl) is not VariableSymbol local)
            return true;
        return ReferenceEquals(Context.SemanticInfo.GetRootBinding(target), Context.SemanticInfo.GetRootBinding(local));
    }

    /// <summary>
    /// Records every read of a flagged local that occurs inside a nested <c>def</c> body as
    /// runtime-checked (#1839), recursing into further nested defs. A name a def's own
    /// <c>global</c> / <c>nonlocal</c> hands to another binding (<see cref="ForeignDeclaredNames"/>)
    /// is that binding's read there, never the flagged local's (plan-4f7aad D2). Does not descend
    /// into lambda bodies (the flow analysis already judged those).
    /// </summary>
    private void RecordNestedDefFlaggedReads(
        Node node,
        IReadOnlyCollection<string> flagged,
        IReadOnlyDictionary<string, VariableDeclaration> bareDecls,
        DefiniteAssignmentAnalysis.ForeignNames foreignIn)
    {
        if (node is FunctionDef nestedDef)
        {
            var live = WithoutForeign(flagged, nestedDef, foreignIn);
            foreach (var bodyStmt in nestedDef.Body)
                RecordFlaggedReadsIn(bodyStmt, live, bareDecls, foreignIn);
            return;
        }

        foreach (var child in node.GetChildNodes())
            RecordNestedDefFlaggedReads(child, flagged, bareDecls, foreignIn);
    }

    private void RecordFlaggedReadsIn(
        Node node,
        IReadOnlyCollection<string> flagged,
        IReadOnlyDictionary<string, VariableDeclaration> bareDecls,
        DefiniteAssignmentAnalysis.ForeignNames foreignIn)
    {
        if (node is FunctionDef deeperDef)
            flagged = WithoutForeign(flagged, deeperDef, foreignIn);

        if (node is Identifier id && flagged.Contains(id.Name) && bareDecls.TryGetValue(id.Name, out var decl))
            Context.SemanticInfo.RecordRuntimeCheckedRead(id, decl);

        foreach (var child in node.GetChildNodes())
            RecordFlaggedReadsIn(child, flagged, bareDecls, foreignIn);
    }

    /// <summary>The flagged names less those <paramref name="def"/>'s own declaration hands to another binding.</summary>
    private static IReadOnlyCollection<string> WithoutForeign(
        IReadOnlyCollection<string> flagged, FunctionDef def, DefiniteAssignmentAnalysis.ForeignNames foreignIn)
    {
        var foreign = foreignIn(def);
        if (!foreign.Any())
            return flagged;

        var live = new HashSet<string>(flagged, StringComparer.Ordinal);
        live.ExceptWith(foreign);
        return live;
    }
}
