using System.Linq;
using FluentAssertions;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Tests.Integration;
using Xunit;
using Sharpy.Compiler.Tests.Infrastructure;

namespace Sharpy.Compiler.Tests.Semantic;

/// <summary>
/// #1560 D1 §2: every binding node carries a <see cref="TargetBinding"/> — <c>Rebinds</c> iff the
/// checker linked a predecessor, <c>Declares</c> otherwise — and the emitter reads it instead of
/// deciding. Block kind × cell for the assignment target, plus the construct binders.
/// Mutation (recorded in the commit body): dropping the cross-scope predecessor link in
/// <c>CheckAssignment</c> turns the outer-reassign cells <c>Declares</c> and this file red.
/// </summary>
public class TargetBindingRecordingTests
{
    public static TheoryData<string> BodyKinds()
    {
        var data = new TheoryData<string>();
        foreach (var kind in BlockKinds.BodyKinds)
            data.Add(kind);
        return data;
    }

    [Theory]
    [MemberData(nameof(BodyKinds))]
    public void SiblingRedeclare_SecondBlockDeclares(string kind)
    {
        var source = BlockKinds.Program(
            BlockKinds.Wrap(kind, 1, "x = 1\nprint(x)") + BlockKinds.Wrap(kind, 2, "x = 2\nprint(x)"));
        var a = LocalBindingTestHarness.Analyze(source);
        BlockKinds.Cell(kind, "SiblingRedeclareRecorded", () =>
        {
            a.BindingOf(a.AssignmentTarget("x", 0)).Should().Be(TargetBindingKind.Declares, kind);
            a.BindingOf(a.AssignmentTarget("x", 1)).Should().Be(TargetBindingKind.Declares, kind);
        });
    }

    [Theory]
    [MemberData(nameof(BodyKinds))]
    public void OuterDeclaredReassignInside_Rebinds(string kind)
    {
        var source = BlockKinds.Program("    x = 10\n" + BlockKinds.Wrap(kind, 1, "x = 20") + "    print(x)\n");
        var a = LocalBindingTestHarness.Analyze(source);
        BlockKinds.Cell(kind, "OuterReassignRecorded", () =>
        {
            a.BindingOf(a.AssignmentTarget("x", 0)).Should().Be(TargetBindingKind.Declares, kind);
            // The nested def's store crosses a function boundary: refused undeclared (N6, SPY0621, plan-074752 D6);
            // its `nonlocal` twin records Rebinds (below).
            if (kind == "nested-def")
                a.ErrorCodes.Should().Contain("SPY0621", kind);
            else
                a.BindingOf(a.AssignmentTarget("x", 1)).Should().Be(TargetBindingKind.Rebinds, kind);
        });
    }

    /// <summary>The nested def's declared twin of <see cref="OuterDeclaredReassignInside_Rebinds"/>: under <c>nonlocal x</c> the
    /// store rebinds the enclosing local (plan-074752 D6).</summary>
    [Fact]
    public void OuterDeclaredReassignInsideNestedDef_Nonlocal_Rebinds()
    {
        var source = BlockKinds.Program("    x = 10\n" + BlockKinds.Wrap("nested-def", 1, "nonlocal x\nx = 20") + "    print(x)\n");
        var a = LocalBindingTestHarness.Analyze(source);
        a.ErrorCodes.Should().BeEmpty();
        a.BindingOf(a.AssignmentTarget("x", 0)).Should().Be(TargetBindingKind.Declares);
        a.BindingOf(a.AssignmentTarget("x", 1)).Should().Be(TargetBindingKind.Rebinds);
    }

    // ================================================================
    // The binding law (#1974, P21a): store kind × spelling × predecessor
    // ================================================================

    /// <summary>The binding-law cells that compile: a refused cell (SPY0225) records nothing the contract names.</summary>
    public static TheoryData<string> BindingLawRecordedCellIds()
    {
        var data = new TheoryData<string>();
        foreach (var cell in BlockKinds.BindingLawCells())
            if (cell.ExpectedCode == null)
                data.Add($"{cell.Kind}/{cell.Cell}");
        return data;
    }

    /// <summary>
    /// Every name the store binds records <c>Rebinds</c> with a predecessor link iff the spelling's
    /// law writes through (<see cref="BlockKinds.StoreWritesThrough"/>), and <c>Declares</c> with NO
    /// predecessor link otherwise — so every <c>let</c> target, at every kind and over every
    /// predecessor, is a fresh chain root. The store node itself carries the spelling's
    /// <c>Introducer</c>, so a cell cannot pass on a program the parser read as another spelling.
    /// Mutations (commit bodies): with the checker ignoring <c>Introducer</c>, the <c>let</c>,
    /// <c>let-tuple</c> and <c>let-star</c> cells over an existing predecessor record
    /// <c>Rebinds</c> and are red; so are they with the seam's <c>introduces</c> gate deleted
    /// (<c>StatementStorePredecessor</c> always looks up); gating only the identifier arm leaves
    /// exactly the <c>let-tuple</c>/<c>let-star</c> cells red.
    /// </summary>
    [Theory]
    [MemberData(nameof(BindingLawRecordedCellIds))]
    public void BindingLaw_StoreRecordsTheSpellingsBinding(string id)
    {
        var cell = BlockKinds.BindingLawCellById(id);
        var a = LocalBindingTestHarness.Analyze(cell.Source);
        var writesThrough = BlockKinds.StoreWritesThrough(cell.Spelling, cell.Predecessor);

        BlockKinds.Cell(cell.Kind, "BindingLawRecorded/" + cell.Cell, () =>
        {
            var bound = StoreBindings(a, cell.Spelling);
            bound.Should().NotBeEmpty(id);
            foreach (var (name, node, symbol) in bound)
            {
                // Only the stored name `x` can have a predecessor; `y` / `rest` never exist before.
                var rebinds = writesThrough && name == "x";
                a.BindingOf(node).Should().Be(rebinds ? TargetBindingKind.Rebinds : TargetBindingKind.Declares, $"{id}: {name}");
                symbol.Should().NotBeNull($"{id}: {name} has a symbol");
                var hasPredecessor = !ReferenceEquals(a.Info.GetRootBinding(symbol!), symbol);
                hasPredecessor.Should().Be(rebinds, $"{id}: {name} predecessor link");
            }
        });
    }

    /// <summary>The names the cell's store binds, each with the node its binding is recorded on and its symbol.</summary>
    private static System.Collections.Generic.List<(string Name, Node Node, VariableSymbol? Symbol)> StoreBindings(
        LocalBindingTestHarness.Analysis a, BlockKinds.Spelling spelling)
    {
        var result = new System.Collections.Generic.List<(string, Node, VariableSymbol?)>();
        var nodes = AstDescendants.SelfAndDescendants(a.Module).ToList();
        switch (spelling.Id)
        {
            case "annotated" or "let-annotated" or "var-annotated":
                {
                    var decl = nodes.OfType<VariableDeclaration>().Last(d => d.Name == "x");
                    decl.Introducer.Should().Be(spelling.Introducer, spelling.Id);
                    result.Add(("x", decl, a.Info.GetDeclarationSymbol(decl) as VariableSymbol));
                    break;
                }
            case "bare" or "let" or "var":
                {
                    var store = nodes.OfType<Assignment>().Last(s => s.Target is Identifier { Name: "x" });
                    store.Introducer.Should().Be(spelling.Introducer, spelling.Id);
                    var id = (Identifier)store.Target;
                    result.Add(("x", id, a.Info.GetIdentifierSymbol(id) as VariableSymbol));
                    break;
                }
            default:
                {
                    var store = nodes.OfType<Assignment>().Last(s => s.Target is TupleLiteral);
                    store.Introducer.Should().Be(spelling.Introducer, spelling.Id);
                    foreach (var id in TupleTargetNames((TupleLiteral)store.Target))
                        result.Add((id.Name, id, a.Info.GetIdentifierSymbol(id) as VariableSymbol));

                    break;
                }
        }

        return result;
    }

    /// <summary>Every identifier a tuple target binds, nested tuples and starred leaves included.</summary>
    private static System.Collections.Generic.IEnumerable<Identifier> TupleTargetNames(TupleLiteral tuple)
    {
        foreach (var element in tuple.Elements)
        {
            switch (element)
            {
                case Identifier i:
                    yield return i;
                    break;
                case StarExpression { Operand: Identifier i }:
                    yield return i;
                    break;
                case TupleLiteral nested:
                    foreach (var i in TupleTargetNames(nested))
                        yield return i;
                    break;
                default:
                    throw new System.InvalidOperationException($"unexpected tuple target element {element.GetType().Name}");
            }
        }
    }

    /// <summary>
    /// A nested def's store over its enclosing function's local crosses a function boundary: under N6 (plan-074752 D6,
    /// superseding the undeclared write-through this fact pinned) it rebinds only under <c>nonlocal</c>, and records the
    /// enclosing local as its predecessor. Undeclared it is refused (SPY0621), the twin below.
    /// </summary>
    [Fact]
    public void NestedDefAssignmentToOuter_Nonlocal_Rebinds()
    {
        var a = LocalBindingTestHarness.Analyze(
            "def main() -> None:\n    x = 10\n    def inner() -> None:\n        nonlocal x\n        x = 20\n    inner()\n    print(x)\n");
        a.ErrorCodes.Should().BeEmpty();
        a.BindingOf(a.AssignmentTarget("x", 1)).Should().Be(TargetBindingKind.Rebinds);
        a.Info.GetBindingChain(a.Info.GetIdentifierSymbol(a.AssignmentTarget("x", 1))!).Should().HaveCount(2);
    }

    [Fact]
    public void NestedDefAssignmentToOuter_Undeclared_IsRefused()
    {
        var a = LocalBindingTestHarness.Analyze(
            "def main() -> None:\n    x = 10\n    def inner() -> None:\n        x = 20\n    inner()\n    print(x)\n");
        a.ErrorCodes.Should().Contain("SPY0621");
    }

    /// <summary>A function's store over a module variable: rebinds under <c>global</c> (N6, plan-074752 D6); undeclared it is
    /// refused (SPY0621), the twin below.</summary>
    [Fact]
    public void ModuleVariableAssignedInFunction_Global_Rebinds()
    {
        var a = LocalBindingTestHarness.Analyze("counter: int = 0\n\ndef bump() -> None:\n    global counter\n    counter = 1\n");
        a.ErrorCodes.Should().BeEmpty();
        a.BindingOf(a.AssignmentTarget("counter", 0)).Should().Be(TargetBindingKind.Rebinds);
    }

    [Fact]
    public void ModuleVariableAssignedInFunction_Undeclared_IsRefused()
    {
        var a = LocalBindingTestHarness.Analyze("counter: int = 0\n\ndef bump() -> None:\n    counter = 1\n");
        a.ErrorCodes.Should().Contain("SPY0621");
    }

    [Fact]
    public void ForTarget_Declares()
    {
        var a = LocalBindingTestHarness.Analyze("def main() -> None:\n    for i in range(3):\n        pass\n");
        var target = AstDescendants.SelfAndDescendants(a.Module).OfType<ForStatement>().Single().Target;
        a.BindingOf(target).Should().Be(TargetBindingKind.Declares);
    }

    [Fact]
    public void ForTupleElements_Declare()
    {
        var a = LocalBindingTestHarness.Analyze(
            "def main() -> None:\n    d: dict[str, int] = {\"a\": 1}\n    for k, v in d.items():\n        pass\n");
        var tuple = (TupleLiteral)AstDescendants.SelfAndDescendants(a.Module).OfType<ForStatement>().Single().Target;
        foreach (var element in tuple.Elements)
            a.BindingOf(element).Should().Be(TargetBindingKind.Declares);
    }

    [Fact]
    public void ComprehensionTarget_Declares()
    {
        var a = LocalBindingTestHarness.Analyze("def main() -> None:\n    ys: list[int] = [i for i in range(3)]\n");
        var target = AstDescendants.SelfAndDescendants(a.Module).OfType<ForClause>().Single().Target;
        a.BindingOf(target).Should().Be(TargetBindingKind.Declares);
    }

    [Fact]
    public void MatchCapture_Declares()
    {
        var a = LocalBindingTestHarness.Analyze("def main() -> None:\n    match 7:\n        case n:\n            pass\n");
        var pattern = AstDescendants.SelfAndDescendants(a.Module).OfType<BindingPattern>().Single();
        a.BindingOf(pattern).Should().Be(TargetBindingKind.Declares);
    }

    [Fact]
    public void WalrusFirstBinding_Declares_AndRebindRebinds()
    {
        var a = LocalBindingTestHarness.Analyze(
            "def main() -> None:\n    if (n := 1) > 0:\n        pass\n    if (n := 2) > 0:\n        pass\n");
        var walruses = AstDescendants.SelfAndDescendants(a.Module).OfType<WalrusExpression>().ToList();
        a.BindingOf(walruses[0]).Should().Be(TargetBindingKind.Declares);
        a.BindingOf(walruses[1]).Should().Be(TargetBindingKind.Rebinds);
        var second = a.Info.GetWalrusSymbol(walruses[1])!;
        a.Info.GetBindingChain(second).Should().HaveCount(2);
        a.Info.GetBindingChain(second)[0].Should().BeSameAs(a.Info.GetWalrusSymbol(walruses[0]));
    }

    [Fact]
    public void WalrusOverOuterLocal_Rebinds()
    {
        var a = LocalBindingTestHarness.Analyze(
            "def main() -> None:\n    x = 10\n    if (x := 30) > 0:\n        pass\n");
        var walrus = AstDescendants.SelfAndDescendants(a.Module).OfType<WalrusExpression>().Single();
        a.BindingOf(walrus).Should().Be(TargetBindingKind.Rebinds);
        a.Info.GetBindingChain(a.Info.GetWalrusSymbol(walrus)!)[0]
            .Should().BeSameAs(a.Info.GetIdentifierSymbol(a.AssignmentTarget("x", 0)));
    }

    [Fact]
    public void InlineOutFirstBinding_Declares_AndRebindRebinds()
    {
        var a = LocalBindingTestHarness.Analyze(
            "def tp(s: str, r: out int) -> bool:\n    r = 1\n    return True\n\n"
            + "def main() -> None:\n    if tp(\"1\", out v: int):\n        pass\n    if tp(\"2\", out v: int):\n        pass\n");
        var outs = AstDescendants.SelfAndDescendants(a.Module).OfType<ModifiedArgument>()
            .Where(m => m.InlineName != null).ToList();
        a.BindingOf(outs[0]).Should().Be(TargetBindingKind.Declares);
        a.BindingOf(outs[1]).Should().Be(TargetBindingKind.Rebinds);
        a.Info.GetBindingChain(a.Info.GetInlineOutSymbol(outs[1])!)[0]
            .Should().BeSameAs(a.Info.GetInlineOutSymbol(outs[0]));
    }
}
