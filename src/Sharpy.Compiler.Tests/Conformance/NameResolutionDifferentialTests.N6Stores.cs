using System.Reflection;
using FluentAssertions;
using Sharpy.Compiler.Semantic;
using Xunit;
using ParameterModifier = Sharpy.Compiler.Parser.Ast.ParameterModifier;
using ScopeKind = Sharpy.Compiler.Semantic.SymbolTable.ScopeKind;
using TypeKind = Sharpy.Compiler.Semantic.TypeKind;

namespace Sharpy.Compiler.Tests.Conformance;

/// <summary>
/// Axis 13 (P79 stage 0; #2424, #2151): N6's store product. A bare store that crosses a function boundary is one rule
/// (<c>docs/design/name-resolution.md</c>, N6) in every form the compiler knows, from every body a function can be, into
/// each of the two scopes it can cross into, with its declaration and without: refused without <c>global</c> /
/// <c>nonlocal</c>, the outer binding written with it. The hand-placed STORE cells named three forms, and a declaration
/// from four of the eleven bodies; the declared half is where a store's target is spelled through the module from a
/// type body (#2151: one emitter arm per form), so the product is generated whole.
/// <para>The owner's answers of 2026-12-02 (#2424 comment 7346027657) widen two axes. Q2: an <c>out</c> or <c>ref</c> argument naming an outer binding is a
/// store like any other, so the form axis is the bare forms and the argument forms (<c>N6ArgumentStoreForms</c>, total over the parser's
/// <c>ParameterModifier</c>). Q3: a from-imported variable is a binding <c>global</c> may name, so the module scope's image is the module variable and the
/// imported name.</para>
/// </summary>
public partial class NameResolutionDifferentialTests
{
    /// <summary>The spellings the roster generates, in the roster's order.</summary>
    private static IEnumerable<StoreSpelling> N6Spellings() =>
        NameResolutionRosters.N6StoreForms.Values.SelectMany(e => e.Image)
            .Concat(NameResolutionRosters.N6ArgumentStoreForms.OrderBy(e => e.Key).SelectMany(e => e.Value.Image))
            .Select(Enum.Parse<StoreSpelling>);

    private static IEnumerable<BindingKind> N6Targets() =>
        NameResolutionRosters.N6StoreTargets.Values.SelectMany(e => e.Image);

    /// <summary>A nested def's own body already holds a <c>g</c>: the enclosing arm's inner function takes another name there.</summary>
    private static string N6InnerName(ReadPosition body) =>
        body is ReadPosition.NestedDefInFunction or ReadPosition.NestedDefInMethod ? "k" : "g";

    private static NameCell N6StoreCell(StoreSpelling form, ReadPosition body, BindingKind target, bool declared) =>
        target switch
        {
            BindingKind.ImportedName => ImportedStoreCell(form, body, declared),
            BindingKind.EnclosingLocal => EnclosingStoreCell(form, body, declared, insideIf: false, N6InnerName(body)),
            _ when IsModuleLevel(target) => ModuleStoreCell(form, target, body, declared, laterRead: true, Order.Earlier, insideIf: false),
            _ => throw new ArgumentOutOfRangeException(nameof(target), target, "N6StoreTargets names a kind the product has no cell builder for"),
        };

    /// <summary>form × body × target × declaration, each axis read from its roster. An argument store is a statement here: in a lambda's one expression
    /// it has no twin row (the <c>out</c> pair renders in statement position only), and that host is the hand matrix's.</summary>
    private static IEnumerable<NameCell> N6StoreCells()
    {
        foreach (var form in N6Spellings())
            foreach (var body in StoreBodiesFor(FormEnum(form)))
                foreach (var target in N6Targets())
                    foreach (var declared in new[] { false, true })
                        yield return N6StoreCell(form, body, target, declared);
    }

    /// <summary>Axis 14's spellings, in the roster's order.</summary>
    private static IEnumerable<StoreSpelling> N6InlineOutForms() =>
        NameResolutionRosters.N6InlineOutSpellings.Values.SelectMany(e => e.Image).Select(Enum.Parse<StoreSpelling>);

    /// <summary>The module-level kinds beside the variable: STORE's outer roster, as the hand-placed fresh binders read it.</summary>
    private static IEnumerable<BindingKind> N6InlineOutModuleKinds() =>
        NameResolutionRosters.StoreOuter
            .Where(e => e.Value.Generated && !e.Value.ClassEnclosedBodiesOnly && IsModuleLevel(e.Key) && e.Key != BindingKind.ModuleVar)
            .Select(e => e.Key)
            .OrderBy(k => k);

    /// <summary>Axis 14 (the owner's O2 ruling, 2026-12-02, #2424 comment 7350088330): an inline <c>out</c> declaration over a name bound outside the calling
    /// function declares a fresh local and never writes the outer binding. spelling × body × axis 13's targets, undeclared, and spelling × module-level kind
    /// from the two representative bodies. There is no python <c>out</c>: the twin renders every inline spelling as <c>x = f0()</c>, which python binds in
    /// the function, so each cell prints the fresh local's value and then the outer binding's own, unchanged. The declared half is axis 12's
    /// (<c>N6DeclaredTargets</c>' <c>OutLet</c>, one cell per spelling).</summary>
    private static IEnumerable<NameCell> N6InlineOutCells()
    {
        foreach (var form in N6InlineOutForms())
        {
            foreach (var body in StoreBodiesFor(StoreForm.OutLet))
                foreach (var target in N6Targets())
                    yield return N6StoreCell(form, body, target, declared: false);
            foreach (var kind in N6InlineOutModuleKinds())
                foreach (var body in new[] { ReadPosition.FunctionBody, ReadPosition.MethodBody })
                    yield return ModuleStoreCell(form, kind, body, declared: false, laterRead: true, Order.Earlier, insideIf: false);
        }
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
        problems.AddRange(Roster.TotalityProblems("N6ArgumentStoreForms", Enum.GetValues<ParameterModifier>(), NameResolutionRosters.N6ArgumentStoreForms.Keys));
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.N6ArgumentStoreForms));
        AssertNoProblems(problems, "every form of a bare store the compiler names is generated or out with its reason, and so are every argument modifier and every scope a store targets");

        // Literals, not the rosters again: what is generated, and what is out.
        N6Spellings().Select(s => s.ToString()).Should().Equal("Assign", "Augmented", "Walrus", "TupleLeaf", "StarHead", "RefArg", "OutArg");
        NameResolutionRosters.N6StoreForms.Where(e => e.Value.Excluded != null).Select(e => e.Key).Should().Equal("CoalesceAssign");
        NameResolutionRosters.N6ArgumentStoreForms.Where(e => e.Value.Excluded != null).Select(e => e.Key).Should().BeEquivalentTo(new[] { ParameterModifier.None, ParameterModifier.In });
        N6Targets().Should().Equal(
            BindingKind.EnclosingLocal,
            BindingKind.ModuleVar, BindingKind.ModuleLiteralConst, BindingKind.ModuleComputedConst, BindingKind.ModuleProperty, BindingKind.ModuleDef,
            BindingKind.ModuleClass, BindingKind.ModuleStruct, BindingKind.ModuleEnum, BindingKind.ModuleUnion, BindingKind.ModuleInterface,
            BindingKind.ModuleTypeAlias, BindingKind.ImportedName);
    }

    /// <summary>The target axis is STORE's outer roster and nothing beside it (the first verify pass's finding F5: the module scope was a hand pair, and
    /// the other module-level kinds rode three forms from two bodies). Every kind the roster generates at every body is a target of the product or is
    /// named outside it with where its cells are, and no kind is both. The roster itself is total over <see cref="BindingKind"/>
    /// (<c>StoreOuterRoster_IsTotalOverBindingKind</c>), so a kind the compiler's cube gains reaches this fact.</summary>
    [Fact]
    public void N6StoreTargets_AreTheWholeOuterRoster()
    {
        var everywhere = NameResolutionRosters.StoreOuter.Where(e => e.Value.Generated && !e.Value.ClassEnclosedBodiesOnly).Select(e => e.Key).ToList();
        var product = N6Targets().ToList();
        var outside = NameResolutionRosters.N6TargetsOutsideTheProduct;
        var problems = new List<string>();
        foreach (var kind in everywhere.Where(k => !product.Contains(k) && !outside.ContainsKey(k)))
            problems.Add($"StoreOuter generates {kind} at every body: it is no target of axis 13 and is not named outside it");
        foreach (var kind in product.Where(k => !everywhere.Contains(k)))
            problems.Add($"axis 13 targets {kind}, which StoreOuter does not generate at every body");
        foreach (var (kind, reason) in outside)
        {
            if (product.Contains(kind) || !everywhere.Contains(kind))
                problems.Add($"{kind} is named outside the product and is a target of it, or is not on StoreOuter");
            if (string.IsNullOrWhiteSpace(reason))
                problems.Add($"{kind} is outside the product with no reason");
        }
        AssertNoProblems(problems, "axis 13's targets and the kinds named outside it are STORE's outer roster");

        // Literals, not the rosters again.
        everywhere.Should().HaveCount(15, "a measured literal: eleven module-level kinds, the enclosing local, the builtin, the import and no binding");
        outside.Keys.Should().BeEquivalentTo(new[] { BindingKind.Builtin, BindingKind.None });
    }

    /// <summary>
    /// The totality assertion: the pool holds the whole product, written here a second time from the rosters' sources and
    /// never from <see cref="N6StoreCells"/>, each cell by its id, and each cell's verdict is its target kind's, written here
    /// a second time: over a variable, a property, an enclosing local or an import, N6's (must-refuse with no declaration,
    /// must-run with one); over any other module-level kind, that kind's refusal with or without one. The count is a literal.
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
        // The module-level kinds from the vocabulary, never from the roster: ModuleLet is refused at its own declaration (SPY0340).
        var kinds = Enum.GetValues<BindingKind>().Where(k => k.ToString().StartsWith("Module", StringComparison.Ordinal) && k != BindingKind.ModuleLet).ToList();
        foreach (var form in new[] { "Assign", "Augmented", "Walrus", "TupleLeaf", "StarHead", "RefArg", "OutArg" })
            foreach (var body in bodies)
                foreach (var declared in new[] { false, true })
                {
                    var n6 = ("N6", declared ? SharpyTag.MustRun : SharpyTag.MustRefuse);
                    var owedCells = kinds.Select(kind => (
                            Id: $"store/{form}/outer={kind}/{body}/{(declared ? "global" : "no-decl")}/Earlier/later-read",
                            // The verdict is the kind's, declared or not: a constant is never written, a def or type is no variable (R-KY), and neither
                            // a property nor a constant is an `out` / `ref` argument. A variable and a property are N6's.
                            Verdict: kind switch
                            {
                                BindingKind.ModuleVar => n6,
                                BindingKind.ModuleProperty => form is "RefArg" or "OutArg" ? ("kind:SPY0389", SharpyTag.MustRefuse) : n6,
                                BindingKind.ModuleLiteralConst or BindingKind.ModuleComputedConst =>
                                    (!declared && form is "RefArg" or "OutArg" ? "kind:SPY0389" : "kind:SPY0225", SharpyTag.MustRefuse),
                                _ => ("N6-type-kind", SharpyTag.MustRefuse),
                            }))
                        .Append(($"store/{form}/outer=EnclosingLocal/{body}/{(declared ? "nonlocal" : "no-decl")}", n6))
                        .Append(($"store/{form}/outer=ImportedName/{body}{(declared ? "/global" : "")}", n6));
                    foreach (var (id, (rule, tag)) in owedCells)
                    {
                        owed++;
                        if (!pool.TryGetValue(id, out var cell))
                            problems.Add($"{id} is owed by the product and is not in the pool");
                        else if (cell.Rule != rule || cell.Tag != tag)
                            problems.Add($"{id} is {cell.Tag} under {cell.Rule}: the product owes {tag} under {rule}");
                    }
                }

        bodies.Should().HaveCount(11, "a measured literal: the statement bodies of roster 4");
        kinds.Should().HaveCount(11, "a measured literal: the module-level kinds, ModuleLet pruned at its own declaration");
        owed.Should().Be(7 * 11 * (11 + 2) * 2);
        AssertNoProblems(problems, "form × body × target × declaration is generated whole");
    }

    /// <summary>The roster's keys are what the parser admits: each generated spelling parses as an inline declaration with the key's <c>let</c> and
    /// annotation, and the key that is out parses as no declaration. A sixth spelling would be a third annotation or a second introducer, which the
    /// two literal axes below would not hold.</summary>
    [Fact]
    public void N6InlineOutSpellings_AreTheParsersInlineDeclarations()
    {
        var problems = Roster.ShapeProblems(NameResolutionRosters.N6InlineOutSpellings).ToList();
        var owed = new[] { false, true }.SelectMany(let => new[] { "", "int", "auto" }.Select(annotation => (let, annotation))).ToList();
        problems.AddRange(Roster.TotalityProblems("N6InlineOutSpellings", owed, NameResolutionRosters.N6InlineOutSpellings.Keys));
        foreach (var ((let, annotation), entry) in NameResolutionRosters.N6InlineOutSpellings)
        {
            var text = $"out {(let ? "let " : "")}x{(annotation.Length == 0 ? "" : ": " + annotation)}";
            var argument = ParseCall($"def g() -> None:\n    f0({text})\n").Arguments.OfType<Sharpy.Compiler.Parser.Ast.ModifiedArgument>().Single();
            bool declares = argument.InlineName != null;
            if (declares != (entry.Excluded == null))
                problems.Add($"'{text}': the parser says it {(declares ? "declares" : "declares nothing")}, the roster says the opposite");
            if (!declares)
                continue;
            if (argument.IsLet != let || (argument.InlineType?.Name ?? "") != annotation)
                problems.Add($"'{text}' parses as let={argument.IsLet}, annotation='{argument.InlineType?.Name}'");
            var spelling = Enum.Parse<StoreSpelling>(entry.Image.Single());
            if (StoreText(spelling, "x") != $"f0({text})")
                problems.Add($"'{text}' maps to {spelling}, which spells '{StoreText(spelling, "x")}'");
        }
        AssertNoProblems(problems, "every inline out declaration the parser admits is a generated spelling or out with its reason");

        // Literals, not the roster again.
        N6InlineOutForms().Select(s => s.ToString()).Should().Equal("OutTyped", "OutAuto", "OutLet", "OutLetTyped", "OutLetAuto");
    }

    private static Sharpy.Compiler.Parser.Ast.FunctionCall ParseCall(string source)
    {
        var lexer = new Sharpy.Compiler.Lexer.Lexer(source);
        var tokens = new List<Sharpy.Compiler.Lexer.Token>();
        Sharpy.Compiler.Lexer.Token token;
        do
        {
            token = lexer.NextToken();
            tokens.Add(token);
        }
        while (token.Type != Sharpy.Compiler.Lexer.TokenType.Eof);
        var module = new Sharpy.Compiler.Parser.Parser(tokens).ParseModule();
        var function = (Sharpy.Compiler.Parser.Ast.FunctionDef)module.Body.Single();
        return (Sharpy.Compiler.Parser.Ast.FunctionCall)((Sharpy.Compiler.Parser.Ast.ExpressionStatement)function.Body.Single()).Expression;
    }

    /// <summary>
    /// Axis 14's totality assertion: the pool holds spelling × body × target and spelling × module-level kind × the two representative bodies, written
    /// here from the axes' sources and never from <see cref="N6InlineOutCells"/>, each cell by its id, must-run: the fresh local's value, then the outer
    /// binding's. A spelling with <c>let</c> runs under R-BM, one without under the O2 ruling. The count is a literal.
    /// </summary>
    [Fact]
    public void N6InlineOutProduct_ThePoolHoldsTheWholeProduct()
    {
        var pool = GeneratedCells().ToDictionary(c => c.Id, StringComparer.Ordinal);
        var bodies = NameResolutionRosters.StoreBodies
            .Where(e => e.Value.Image.Contains(StoreForm.OutLet) && e.Value.Image.Count > 1)
            .Select(e => e.Key).ToList();
        var kinds = Enum.GetValues<BindingKind>().Where(k => k.ToString().StartsWith("Module", StringComparison.Ordinal)
            && k is not (BindingKind.ModuleVar or BindingKind.ModuleLet)).ToList();
        var problems = new List<string>();
        int owed = 0;
        foreach (var form in new[] { "OutTyped", "OutAuto", "OutLet", "OutLetTyped", "OutLetAuto" })
        {
            var ids = bodies.SelectMany(body => new[]
                {
                    $"store/{form}/outer=ModuleVar/{body}/no-decl/Earlier/later-read",
                    $"store/{form}/outer=EnclosingLocal/{body}/no-decl",
                    $"store/{form}/outer=ImportedName/{body}",
                })
                .Concat(kinds.SelectMany(kind => new[] { "FunctionBody", "MethodBody" }.Select(body => $"store/{form}/outer={kind}/{body}/no-decl/Earlier/later-read")));
            foreach (var id in ids)
            {
                owed++;
                var rule = form.StartsWith("OutLet", StringComparison.Ordinal) ? "R-BM" : "N6-inline-out";
                if (!pool.TryGetValue(id, out var cell))
                    problems.Add($"{id} is owed by the product and is not in the pool");
                else if (cell.Rule != rule || cell.Tag != SharpyTag.MustRun)
                    problems.Add($"{id} is {cell.Tag} under {cell.Rule}: an inline out declaration over an outer binding is a fresh local ({rule})");
            }
        }

        bodies.Should().HaveCount(11, "a measured literal: the statement bodies of roster 4");
        kinds.Should().HaveCount(10, "a measured literal: the module-level kinds beside the variable, ModuleLet pruned at its own declaration");
        owed.Should().Be(5 * (11 * 3 + 10 * 2));
        AssertNoProblems(problems, "spelling × body × target and spelling × module-level kind are generated whole");
    }

    /// <summary>
    /// The owner's Q4 answer ("every fresh binder"): the declared-target shapes are the image of the binder census's LOCAL-target class, never a list beside
    /// it. Each target the roster generates has its <c>global</c> and its <c>nonlocal</c> cell in the pool from both declaration bodies, must-refuse under
    /// N6-declaration, each by its id. The owner's O1 answer (2026-12-02, #2424 comment 7348898643) leaves no target out: the comprehension's cells are
    /// its kind × clause-shape product, written here from the kinds roster and the clause enumeration and never from the cell builder.
    /// </summary>
    [Fact]
    public void N6DeclaredTargets_AreTotalOverTheLocalTargets()
    {
        var problems = Roster.TotalityProblems("N6DeclaredTargets", Enum.GetValues<LocalTarget>(), NameResolutionRosters.N6DeclaredTargets.Keys).ToList();
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.N6DeclaredTargets));

        var pool = GeneratedCells().ToDictionary(c => c.Id, StringComparer.Ordinal);
        int owed = 0;
        foreach (var (target, entry) in NameResolutionRosters.N6DeclaredTargets.Where(e => e.Value.Excluded == null))
        {
            if (entry.Image.Count != 2)
            {
                problems.Add($"N6DeclaredTargets {target} maps to {entry.Image.Count} shapes: the image is the pair (global, nonlocal)");
                continue;
            }
            // The `out` binder's variants are its spellings beside `out let x`, literals here and never axis 14's roster again.
            var variants = target == LocalTarget.Comprehension
                ? NameResolutionRosters.ComprehensionKinds.Keys.SelectMany(kind => Enum.GetNames<ComprehensionClauseShape>().Select(clause => $"/{kind}/{clause}")).ToArray()
                : target == LocalTarget.OutLet ? new[] { "", "/OutTyped", "/OutAuto", "/OutLetTyped", "/OutLetAuto" }
                : new[] { "" };
            foreach (var shape in entry.Image)
                foreach (var body in new[] { "FunctionBody", "MethodBody" })
                    foreach (var variant in variants)
                    {
                        owed++;
                        var id = $"store/declaration/{shape}/Assign/{body}{variant}";
                        if (!pool.TryGetValue(id, out var cell))
                            problems.Add($"{id} is owed by {target} and is not in the pool");
                        else if (cell.Rule != "N6-declaration" || cell.Tag != SharpyTag.MustRefuse || cell.Declaration != shape)
                            problems.Add($"{id} is {cell.Tag} under {cell.Rule}: a declared name is no construct's target");
                    }
        }
        AssertNoProblems(problems, "every construct that binds a fresh name refuses a declared name as its target, or is out with its reason");

        // Literals, not the roster again.
        NameResolutionRosters.N6DeclaredTargets.Where(e => e.Value.Excluded != null).Select(e => e.Key).Should().BeEmpty();
        NameResolutionRosters.ComprehensionKinds.Should().HaveCount(5, "a measured literal: the comprehension kinds of axis 1");
        owed.Should().Be(5 * 2 * 2 + 5 * 2 * 2 + 5 * 3 * 2 * 2);
    }

    /// <summary>
    /// Finding F1 of the plan's first verify pass: the declared-name axis is the image of the checker's binder sites, read from the compiler scan
    /// (<c>CompilerBinders</c>, the census every other binder fact reads), never of the construct targets alone. Every site the checker binds at is a
    /// pair of shapes, is refined by the construct-target roster, or is out with its reason; each generated shape has its cell in the pool from both
    /// declaration bodies, by its id, must-refuse under N6-declaration.
    /// </summary>
    [Fact]
    public void N6DeclaredBinders_AreTotalOverTheCheckersBinderSites()
    {
        var sites = CompilerBinders.Value.Sites.Select(s => s.Key).Where(k => k.StartsWith("TypeChecker.", StringComparison.Ordinal)).ToList();
        var problems = Roster.TotalityProblems("N6DeclaredBinders", sites, NameResolutionRosters.N6DeclaredBinders.Keys).ToList();
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.N6DeclaredBinders));
        foreach (var (site, entry) in NameResolutionRosters.N6DeclaredBinders.Where(e => e.Value.RefinedBy != null))
        {
            if (!NameResolutionRosters.BinderSites.TryGetValue(site, out var image) || image.Target is not LocalTarget target)
                problems.Add($"{site} is refined by N6DeclaredTargets and its BinderSites row names no LocalTarget");
            else if (NameResolutionRosters.N6DeclaredTargets[target].Image.Count != 2)
                problems.Add($"{site} is refined by N6DeclaredTargets, which generates no pair for {target}");
        }

        var pool = GeneratedCells().ToDictionary(c => c.Id, StringComparer.Ordinal);
        int owed = 0;
        foreach (var shape in Roster.ImageOf(NameResolutionRosters.N6DeclaredBinders).Append(DeclarationShapes.DeclaredBothWays))
        {
            // The store-form part of the id is the statement that binds: R-KX's two are a `let` and an annotated declaration.
            var name = shape.ToString();
            var spelling = name.StartsWith("LetAfter", StringComparison.Ordinal) ? "Let" : name.StartsWith("AnnotatedAfter", StringComparison.Ordinal) ? "Annotated" : "Assign";
            foreach (var body in new[] { "FunctionBody", "MethodBody" })
            {
                owed++;
                var id = $"store/declaration/{shape}/{spelling}/{body}";
                if (!pool.TryGetValue(id, out var cell))
                    problems.Add($"{id} is owed by a binder site and is not in the pool");
                else if (cell.Rule != "N6-declaration" || cell.Tag != SharpyTag.MustRefuse || cell.Declaration != shape)
                    problems.Add($"{id} is {cell.Tag} under {cell.Rule}: a declared name is bound by no binder of its function");
            }
        }
        AssertNoProblems(problems, "every binder site of the checker refuses a declared name, is a construct target, or is out with its reason");

        // Literals, not the roster again.
        sites.Should().HaveCount(33, "a measured literal: the checker's binder sites in the compiler scan");
        NameResolutionRosters.N6DeclaredBinders.Count(e => e.Value.Image.Count > 0).Should().Be(5);
        NameResolutionRosters.N6DeclaredBinders.Count(e => e.Value.RefinedBy != null).Should().Be(7);
        owed.Should().Be((4 + 2 * 4 + 1) * 2);
    }

    /// <summary>
    /// Finding F2 of the plan's first verify pass: where the declaration itself sits is the image of the compiler's <c>ScopeKind</c>, and a type
    /// body's of its <c>TypeKind</c>. Outside a function the statement is refused (the owner's answer of 2026-12-02, #2424 comment 7355081315); in a
    /// block of a function it is the function's and the store runs. Each cell by its id; the counts are literals.
    /// </summary>
    [Fact]
    public void N6DeclarationPositions_AreTotalOverTheScopeKinds()
    {
        var problems = Roster.TotalityProblems("N6DeclarationPositions", Enum.GetValues<ScopeKind>(), NameResolutionRosters.N6DeclarationPositions.Keys).ToList();
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.N6DeclarationPositions));
        problems.AddRange(Roster.TotalityProblems("N6DeclarationTypeBodies", Enum.GetValues<TypeKind>(), NameResolutionRosters.N6DeclarationTypeBodies.Keys));
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.N6DeclarationTypeBodies));

        var pool = GeneratedCells().ToDictionary(c => c.Id, StringComparer.Ordinal);
        var owedCells = new List<(string Id, string Rule, SharpyTag Tag)>();
        foreach (var keyword in new[] { "Global", "Nonlocal" })
        {
            owedCells.Add(($"store/declaration/{keyword}AtModuleLevel/Assign/module-level", "N6-declaration", SharpyTag.MustRefuse));
            foreach (var typeBody in new[] { "class", "struct", "interface", "enum", "union" })
                owedCells.Add(($"store/declaration/{keyword}InTypeBody/Assign/{typeBody}", "N6-declaration", SharpyTag.MustRefuse));
            foreach (var body in new[] { "FunctionBody", "MethodBody" })
                owedCells.Add((keyword == "Global" ? $"store/Assign/outer=ModuleVar/{body}/global/in-block" : $"store/Assign/outer=EnclosingLocal/{body}/nonlocal/in-block",
                    "N6", SharpyTag.MustRun));
        }
        foreach (var (id, rule, tag) in owedCells)
        {
            if (!pool.TryGetValue(id, out var cell))
                problems.Add($"{id} is owed by a declaration position and is not in the pool");
            else if (cell.Rule != rule || cell.Tag != tag || cell.Declaration == null)
                problems.Add($"{id} is {cell.Tag} under {cell.Rule}: the position owes {tag} under {rule}");
        }
        AssertNoProblems(problems, "every scope a statement can sit in holds the declaration's verdict, or is out with its reason");

        // Literals, not the rosters again.
        Roster.ImageOf(NameResolutionRosters.N6DeclarationTypeBodies).Select(e => e.Keyword).Should().Equal("class", "struct", "interface", "enum", "union");
        NameResolutionRosters.N6DeclarationPositions.Where(e => e.Value.Excluded != null).Select(e => e.Key)
            .Should().BeEquivalentTo(new[] { ScopeKind.InitializerHost, ScopeKind.Transparent });
        owedCells.Should().HaveCount(2 * (1 + 5 + 2));
    }

    /// <summary>Finding F6 of the plan's first verify pass: an argument store in an expression host (a comprehension, a lambda) is out of the
    /// differential with its reason, never by silence: every <see cref="Nesting"/> is generated or names the hand matrix that carries it.</summary>
    [Fact]
    public void N6ArgumentStoreNestings_AreTotalOverTheNestings()
    {
        var problems = Roster.TotalityProblems("N6ArgumentStoreNestings", Enum.GetValues<Nesting>(), NameResolutionRosters.N6ArgumentStoreNestings.Keys).ToList();
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.N6ArgumentStoreNestings));
        AssertNoProblems(problems, "every nesting of an argument store is generated or out with its reason");

        // Literals, not the roster again.
        NameResolutionRosters.N6ArgumentStoreNestings.Where(e => e.Value.Excluded == null).Select(e => e.Key).Should().Equal(Nesting.Direct);
    }
}
