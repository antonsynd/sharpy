using System.Reflection;
using FluentAssertions;
using Sharpy.Compiler.Semantic;
using Xunit;

namespace Sharpy.Compiler.Tests.Conformance;

/// <summary>
/// Axis 13 (P79 stage 0; #2424, #2151): N6's store product. A bare store that crosses a function boundary is one rule
/// (<c>docs/design/name-resolution.md</c>, N6) in every form the compiler knows, from every body a function can be, into
/// each of the two scopes it can cross into, with its declaration and without: refused without <c>global</c> /
/// <c>nonlocal</c>, the outer binding written with it. The hand-placed STORE cells named three forms, and a declaration
/// from four of the eleven bodies; the declared half is where a store's target is spelled through the module from a
/// type body (#2151: one emitter arm per form), so the product is generated whole.
/// </summary>
public partial class NameResolutionDifferentialTests
{
    /// <summary>The spellings the roster generates, in the roster's order.</summary>
    private static IEnumerable<StoreSpelling> N6Spellings() =>
        NameResolutionRosters.N6StoreForms.Values.SelectMany(e => e.Image).Select(Enum.Parse<StoreSpelling>);

    private static IEnumerable<BindingKind> N6Targets() =>
        NameResolutionRosters.N6StoreTargets.Values.SelectMany(e => e.Image);

    /// <summary>A nested def's own body already holds a <c>g</c>: the enclosing arm's inner function takes another name there.</summary>
    private static string N6InnerName(ReadPosition body) =>
        body is ReadPosition.NestedDefInFunction or ReadPosition.NestedDefInMethod ? "k" : "g";

    private static NameCell N6StoreCell(StoreSpelling form, ReadPosition body, BindingKind target, bool declared) =>
        target == BindingKind.ModuleVar
            ? ModuleStoreCell(form, BindingKind.ModuleVar, body, declared, laterRead: true, Order.Earlier, insideIf: false)
            : EnclosingStoreCell(form, body, declared, insideIf: false, N6InnerName(body));

    /// <summary>form × body × target × declaration, each axis read from its roster.</summary>
    private static IEnumerable<NameCell> N6StoreCells()
    {
        foreach (var form in N6Spellings())
            foreach (var body in StoreBodiesFor(FormEnum(form)))
                foreach (var target in N6Targets())
                    foreach (var declared in new[] { false, true })
                        yield return N6StoreCell(form, body, target, declared);
    }

    /// <summary>The compiler's own names for the forms of a bare store.</summary>
    private static string[] CompilerBareStoreForms()
    {
        var type = typeof(TypeChecker).GetNestedType("BareStoreForm", BindingFlags.NonPublic);
        type.Should().NotBeNull("TypeChecker.BareStoreForm is the compiler's enumeration of a bare store's forms");
        return Enum.GetNames(type!);
    }

    [Fact]
    public void N6StoreForms_AreTotalOverTheCompilersBareStoreForms()
    {
        var problems = Roster.TotalityProblems("N6StoreForms", CompilerBareStoreForms(), NameResolutionRosters.N6StoreForms.Keys).ToList();
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.N6StoreForms));
        problems.AddRange(Roster.TotalityProblems("N6StoreTargets", Enum.GetValues<StoreTargetScope>(), NameResolutionRosters.N6StoreTargets.Keys));
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.N6StoreTargets));
        AssertNoProblems(problems, "every form of a bare store the compiler names is generated or out with its reason, and so is every scope a store targets");

        // Literals, not the rosters again: what is generated, and the one form that is out.
        N6Spellings().Select(s => s.ToString()).Should().Equal("Assign", "Augmented", "Walrus", "TupleLeaf", "StarHead");
        NameResolutionRosters.N6StoreForms.Where(e => e.Value.Excluded != null).Select(e => e.Key).Should().Equal("CoalesceAssign");
        N6Targets().Should().Equal(BindingKind.EnclosingLocal, BindingKind.ModuleVar);
    }

    /// <summary>
    /// The totality assertion: the pool holds the whole product, written here a second time from the rosters' sources and
    /// never from <see cref="N6StoreCells"/>, each cell by its id, and each cell's verdict is N6's: must-refuse with no
    /// declaration, must-run with one. The count is a literal.
    /// </summary>
    [Fact]
    public void N6StoreProduct_ThePoolHoldsTheWholeProduct()
    {
        var pool = GeneratedCells().ToDictionary(c => c.Id, StringComparer.Ordinal);
        var bodies = NameResolutionRosters.StoreBodies
            .Where(e => e.Value.Image.Contains(StoreForm.Assign) && e.Value.Image.Contains(StoreForm.Augmented) && e.Value.Image.Count > 1)
            .Select(e => e.Key).ToList();
        var problems = new List<string>();
        int owed = 0;
        foreach (var form in new[] { "Assign", "Augmented", "Walrus", "TupleLeaf", "StarHead" })
            foreach (var body in bodies)
                foreach (var declared in new[] { false, true })
                    foreach (var id in new[]
                    {
                        $"store/{form}/outer=ModuleVar/{body}/{(declared ? "global" : "no-decl")}/Earlier/later-read",
                        $"store/{form}/outer=EnclosingLocal/{body}/{(declared ? "nonlocal" : "no-decl")}",
                    })
                    {
                        owed++;
                        if (!pool.TryGetValue(id, out var cell))
                            problems.Add($"{id} is owed by the product and is not in the pool");
                        else if (cell.Rule != "N6" || cell.Tag != (declared ? SharpyTag.MustRun : SharpyTag.MustRefuse))
                            problems.Add($"{id} is {cell.Tag} under {cell.Rule}: N6 refuses the undeclared store and runs the declared one");
                    }

        bodies.Should().HaveCount(11, "a measured literal: the statement bodies of roster 4");
        owed.Should().Be(5 * 11 * 2 * 2);
        AssertNoProblems(problems, "form × body × target × declaration is generated whole");
    }
}
