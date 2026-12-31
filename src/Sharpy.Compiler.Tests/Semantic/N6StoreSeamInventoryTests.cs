using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sharpy.Compiler.Tests.Infrastructure;
using Xunit;

namespace Sharpy.Compiler.Tests.Semantic;

/// <summary>
/// N6's one bare-store seam (plan-074752 D3): only <c>TryRefuseStore</c> decides that a store writes
/// another function's or the module's binding. Its predicate is two inventories read from the
/// compiler's source, so a new store route cannot bypass it unseen:
/// <list type="bullet">
///   <item>every caller of <c>StatementStorePredecessor</c>, the introduce-vs-write-through decision, is
///     either a BINDER that asks the seam (<c>TryRefuseBareStore</c>) before it asks for the predecessor,
///     or a SLOT-TYPING caller that binds nothing, listed with its reason;</item>
///   <item>every caller of the seam's two entries is one of the store routes the plan names (the five
///     <c>BareStoreForm</c>s and the <c>out</c> / <c>ref</c> argument), and the class-scope refusal is
///     asked by the seam alone.</item>
/// </list>
/// A caller the inventory does not name, or a binder that asks for the predecessor first, is red.
/// </summary>
public class N6StoreSeamInventoryTests
{
    private enum PredecessorCaller
    {
        /// <summary>Binds the store's target: must ask the seam first.</summary>
        Binder,

        /// <summary>Types a value slot only; the leaf's binder asks the seam.</summary>
        SlotTyping,
    }

    private static readonly IReadOnlyDictionary<string, PredecessorCaller> PredecessorCallers =
        new Dictionary<string, PredecessorCaller>(StringComparer.Ordinal)
        {
            ["TypeChecker.Statements.cs:CheckAssignment"] = PredecessorCaller.Binder,
            ["TypeChecker.Statements.Patterns.cs:CheckTupleUnpackingElements"] = PredecessorCaller.Binder,
            ["TypeChecker.Statements.Unpacking.cs:BindAssignmentUnpackingIdentifier"] = PredecessorCaller.Binder,
            // The star path checks each value beside the star under its own target's slot before any
            // leaf is bound; the starred leaf is bound by BindAssignmentUnpackingIdentifier.
            ["TypeChecker.Statements.Patterns.cs:CheckStarValueElements"] = PredecessorCaller.SlotTyping,
            // The starred leaf's element type, directed by a pre-declared `rest: list[U]`; bound by
            // BindAssignmentUnpackingIdentifier.
            ["TypeChecker.Statements.Unpacking.cs:StarRestElementType"] = PredecessorCaller.SlotTyping,
        };

    private static readonly IReadOnlyDictionary<string, string[]> SeamCallers =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["TryRefuseBareStore"] = new[]
            {
                "TypeChecker.Expressions.cs:CheckWalrusExpression",
                "TypeChecker.Statements.cs:CheckAssignment",
                "TypeChecker.Statements.Patterns.cs:CheckTupleUnpackingElements",
                "TypeChecker.Statements.Unpacking.cs:BindAssignmentUnpackingIdentifier",
            },
            ["TryRefuseArgumentStore"] = new[] { "TypeChecker.Expressions.cs:CheckModifiedArgument" },
            ["TryRefuseBareClassAttributeStore"] = new[] { "TypeChecker.N6Stores.cs:TryRefuseStore" },
        };

    private sealed record Call(string Key, MethodDeclarationSyntax Method, InvocationExpressionSyntax Invocation);

    private static readonly Lazy<IReadOnlyList<(string File, SyntaxNode Root)>> Sources = new(() =>
        Directory.GetFiles(Path.Combine(DispatchSiteScan.FindRepoRoot(), "src", "Sharpy.Compiler"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .OrderBy(f => f, StringComparer.Ordinal)
            .Select(f => (Path.GetFileName(f), CSharpSyntaxTree.ParseText(File.ReadAllText(f), path: f).GetRoot()))
            .ToList());

    private static List<Call> CallsOf(string method)
    {
        var calls = new List<Call>();
        foreach (var (file, root) in Sources.Value)
        {
            foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (invocation.Expression is not IdentifierNameSyntax { Identifier.ValueText: var name } || name != method)
                    continue;
                var enclosing = invocation.Ancestors().OfType<MethodDeclarationSyntax>().First();
                calls.Add(new Call($"{file}:{enclosing.Identifier.ValueText}", enclosing, invocation));
            }
        }

        return calls;
    }

    [Fact]
    public void StatementStorePredecessor_Callers_AreBindersBehindTheSeamOrSlotTyping()
    {
        var calls = CallsOf("StatementStorePredecessor");
        var problems = new List<string>();

        foreach (var key in calls.Select(c => c.Key).Distinct().Where(k => !PredecessorCallers.ContainsKey(k)))
            problems.Add($"{key} calls StatementStorePredecessor and is in no inventory row: is it a binder behind the seam, or a slot?");
        foreach (var key in PredecessorCallers.Keys.Where(k => calls.All(c => c.Key != k)))
            problems.Add($"{key} is inventoried but no longer calls StatementStorePredecessor: delete its row");

        foreach (var call in calls.Where(c => PredecessorCallers.TryGetValue(c.Key, out var kind) && kind == PredecessorCaller.Binder))
        {
            var seamFirst = call.Method.DescendantNodes().OfType<InvocationExpressionSyntax>()
                .Any(i => i.Expression is IdentifierNameSyntax { Identifier.ValueText: "TryRefuseBareStore" }
                    && i.SpanStart < call.Invocation.SpanStart);
            if (!seamFirst)
                problems.Add($"{call.Key} binds a store but asks StatementStorePredecessor before the seam (TryRefuseBareStore)");
        }

        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void TheSeam_IsAskedByTheNamedStoreRoutesOnly()
    {
        var problems = new List<string>();
        foreach (var (entry, expected) in SeamCallers)
        {
            var actual = CallsOf(entry).Select(c => c.Key).Distinct().OrderBy(k => k, StringComparer.Ordinal).ToList();
            var want = expected.OrderBy(k => k, StringComparer.Ordinal).ToList();
            if (!actual.SequenceEqual(want))
                problems.Add($"{entry} is called from [{string.Join(", ", actual)}], the inventory names [{string.Join(", ", want)}]");
        }

        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }
}
