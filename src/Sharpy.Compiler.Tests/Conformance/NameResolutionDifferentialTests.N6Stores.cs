using System.Reflection;
using FluentAssertions;
using Sharpy.Compiler.Parser.Ast;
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
            _ when IsEnclosingKindBesideTheLocal(target) => EnclosingKindStoreCell(form, body, target, declared),
            _ when IsModuleLevel(target) => ModuleStoreCell(form, target, body, declared, laterRead: true, Order.Earlier, insideIf: false),
            _ => throw new ArgumentOutOfRangeException(nameof(target), target, "N6StoreTargets names a kind the product has no cell builder for"),
        };

    /// <summary>form × body × target × declaration, each axis read from its roster. An argument store is a statement here: in a lambda's one expression
    /// it has no twin row (the <c>out</c> pair renders in statement position only), and that host is the hand matrix's.</summary>
    private static IEnumerable<NameCell> N6StoreCells()
    {
        foreach (var form in N6Spellings())
            foreach (var body in StoreBodiesFor(FormEnum(form)))
                foreach (var target in N6Targets().Where(t => IsHeldBy(t, body)))
                    foreach (var declared in new[] { false, true })
                        yield return N6StoreCell(form, body, target, declared);
    }

    /// <summary>A kind of the enclosing function beside its variable (finding V2 of the plan's second verify pass).</summary>
    private static bool IsEnclosingKindBesideTheLocal(BindingKind k) =>
        k != BindingKind.EnclosingLocal && NameResolutionRosters.N6EnclosingTargetKinds.Contains(k);

    /// <summary>Is <paramref name="target"/> generated from <paramref name="body"/>? Every target is, from every body (the owner's answer, #2424 comment
    /// 7360624467: "Full product"), but the enclosing function's parameter where the body's signature declares none
    /// (<see cref="NameResolutionRosters.N6EnclosingKindHolders"/>, each exclusion with its structural reason).</summary>
    private static bool IsHeldBy(BindingKind target, ReadPosition body) =>
        target != BindingKind.Parameter || (NameResolutionRosters.N6EnclosingKindHolders.TryGetValue(body, out var holder) && holder.Parameter.Generated);

    /// <summary><see cref="Host"/> with one parameter on the function that holds <paramref name="body"/> and its argument at that function's call, for
    /// every holder of <see cref="NameResolutionRosters.N6EnclosingKindHolders"/>. <paramref name="before"/> are statements the argument reads: they
    /// run just ahead of the call, in <c>main</c> or, for a nested def, in the function that calls it.</summary>
    private static (List<string> Lines, List<string> Call) HostWithParameter(
        ReadPosition holder, IReadOnlyList<string> body, string parameter, string argument, IReadOnlyList<string> before)
    {
        var (lines, call) = Host(holder, body);
        // The signature line and the call line of the host, as Host spells them; the call is in the host's own lines for a nested def.
        var (def, withParameter, invoke, withArgument, callInLines) = holder switch
        {
            ReadPosition.FunctionBody => ("def f() -> None:", $"def f({parameter}) -> None:", "f()", $"f({argument})", false),
            ReadPosition.GeneratorBody => ("def f() -> int:", $"def f({parameter}) -> int:",
                "v0: list[int] = [g0 for g0 in f()]", $"v0: list[int] = [g0 for g0 in f({argument})]", false),
            ReadPosition.MethodBody => ("    def f(self) -> None:", $"    def f(self, {parameter}) -> None:", "H().f()", $"H().f({argument})", false),
            ReadPosition.StaticMethodBody => ("    def f() -> None:", $"    def f({parameter}) -> None:", "H.f()", $"H.f({argument})", false),
            ReadPosition.InitBody => ("    def __init__(self) -> None:", $"    def __init__(self, {parameter}) -> None:", "h0: H = H()", $"h0: H = H({argument})", false),
            // A setter's parameter is the assigned value: Host names it v9, and this kind names it.
            ReadPosition.AccessorSetBody => ("    property set f(self, v9: int) -> None:", $"    property set f(self, {parameter}) -> None:", "h0.f = 1", $"h0.f = {argument}", false),
            ReadPosition.NestedClassMethodBody => ("        def f(self) -> None:", $"        def f(self, {parameter}) -> None:", "H.I().f()", $"H.I().f({argument})", false),
            ReadPosition.NestedDefInFunction => ("    def g() -> None:", $"    def g({parameter}) -> None:", "    g()", $"    g({argument})", true),
            ReadPosition.NestedDefInMethod => ("        def g() -> None:", $"        def g({parameter}) -> None:", "        g()", $"        g({argument})", true),
            _ => throw new ArgumentOutOfRangeException(nameof(holder), holder, "N6EnclosingKindHolders generates a body the parameter host has no signature for"),
        };
        lines[lines.IndexOf(def)] = withParameter;
        var site = callInLines ? lines : call;
        // The host's own call is its last line of that spelling: a nested def's body may hold a call of the same text.
        int at = site.LastIndexOf(invoke);
        site[at] = withArgument;
        string indent = new(' ', invoke.Length - invoke.TrimStart().Length);
        site.InsertRange(at, before.Select(b => indent + b));
        return (lines, call);
    }

    /// <summary>The mark of a modified parameter in a cell's id.</summary>
    private static string ModifierMark(ParameterModifier modifier) => modifier.ToString().ToLowerInvariant() + "-parameter";

    /// <summary>A nested def's store over a binding of the function that encloses it, by the binding's kind (finding V2 of the plan's second verify pass;
    /// the owner's answers, #2424 comment 7359112885). The kind decides the verdict, declared or not: a plain parameter is N6's, as the variable is; a
    /// <c>let</c> or a constant is refused as any write to it is (a constant as an <c>out</c> / <c>ref</c> argument is SPY0389, as at module level); a
    /// nested def is R-KY's, "one rule for every def name". A modified parameter (<paramref name="modifier"/>) is refused under <c>nonlocal</c> by the
    /// declaration ("Refuse (Recommended)"), and undeclared by N6 (today an <c>in</c> parameter's own read-only refusal answers first, SPY0390).
    /// Python has no modifier: the twin of a modified parameter's cell is the plain parameter's program.</summary>
    private static NameCell EnclosingKindStoreCell(StoreSpelling s, ReadPosition holder, BindingKind kind, bool declared, ParameterModifier modifier = ParameterModifier.None)
    {
        var (decl, value, read) = kind switch
        {
            BindingKind.Parameter => (Array.Empty<string>(), 21, "x"),
            BindingKind.LocalLet => (new[] { "let x = 13" }, 13, "x"),
            BindingKind.LocalLiteralConst => (new[] { "const x: int = 27" }, 27, "x"),
            BindingKind.LocalComputedConst => (new[] { "const x: int = eleven()" }, 11, "x"),
            BindingKind.LocalDef => (new[] { "def x() -> int:", "    return 7" }, 7, "x()"),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "N6EnclosingTargets generates a kind the product has no program for"),
        };

        string Program(ParameterModifier m)
        {
            var stmts = new List<string>(decl);
            if (m == ParameterModifier.Out)
                stmts.Add("x = 21");
            // A nested def's own body already holds a `g`: the storing function takes another name there, as EnclosingLocal's does.
            string inner = N6InnerName(holder);
            stmts.Add($"def {inner}() -> None:");
            if (declared)
                stmts.Add("    nonlocal x");
            stmts.Add("    " + StoreText(s, "x"));
            stmts.Add("    print(x)");
            stmts.Add($"{inner}()");
            stmts.Add($"print({read})");
            List<string> host, call;
            if (kind == BindingKind.Parameter)
            {
                var (parameter, argument) = m switch
                {
                    ParameterModifier.None => ("x: int", "21"),
                    ParameterModifier.Ref => ("x: ref int", "ref y0"),
                    ParameterModifier.Out => ("x: out int", "out let y0"),
                    ParameterModifier.In => ("x: in int", "y0"),
                    _ => throw new ArgumentOutOfRangeException(nameof(m), m, "no parameter spelling"),
                };
                var before = m is ParameterModifier.Ref or ParameterModifier.In ? new[] { "y0: int = 21" } : Array.Empty<string>();
                (host, call) = HostWithParameter(holder, stmts, parameter, argument, before);
            }
            else
            {
                (host, call) = Host(holder, stmts);
            }
            return WithHelpers(Join(StoreHelper(s).Concat(host)) + MainBlock(call.ToArray()));
        }

        var local = PyOutcome.Ran(JoinOut(15, value));
        var pyNoDecl = ReadsItsTarget(s) ? PyOutcome.Unbound("x") : local;
        object written = ReadsItsTarget(s) ? value + 1 : 15;
        // Under `nonlocal` python stores the enclosing binding, whatever Sharpy calls it; a def then read as a call, or read by the store, raises.
        var pyDeclared = kind == BindingKind.LocalDef ? PyOutcome.Other("TypeError") : PyOutcome.Ran(JoinOut(written, written));
        var python = declared ? pyDeclared : pyNoDecl;

        Expected expected;
        if (IsFreshBinding(s))
            expected = new Expected(SharpyTag.MustRun, local.Value, local, FreshBinderRule(s));
        else if (modifier != ParameterModifier.None)
            expected = Refuse(python, declared ? "N6-declaration" : "N6");
        else
            expected = kind switch
            {
                BindingKind.Parameter => declared ? new Expected(SharpyTag.MustRun, pyDeclared.Value, pyDeclared, "N6") : Refuse(python, "N6"),
                BindingKind.LocalLet => Refuse(python, "kind:SPY0225"),
                BindingKind.LocalLiteralConst or BindingKind.LocalComputedConst =>
                    Refuse(python, !declared && s is StoreSpelling.OutArg or StoreSpelling.RefArg ? "kind:SPY0389" : "kind:SPY0225"),
                _ => Refuse(python, "N6-type-kind"),
            };

        DeclarationShapes? shape = modifier != ParameterModifier.None && declared
            ? NameResolutionRosters.N6EnclosingParameterModifiers[modifier].Image.Single()
            : null;
        return new NameCell
        {
            Key = shape is DeclarationShapes refused
                ? CellId("store", "declaration", refused, s, holder)
                : CellId("store", s, "outer=EnclosingLocal", kind, holder, declared ? "nonlocal" : "no-decl", modifier == ParameterModifier.None ? null : ModifierMark(modifier)),
            Family = Family.Store,
            Source = Program(modifier),
            TwinSource = modifier == ParameterModifier.None ? null : Program(ParameterModifier.None),
            Tag = expected.Tag,
            Model = expected.Model,
            Python = expected.Python,
            Rule = expected.Rule,
            Target = kind,
            Outer = BindingKind.EnclosingLocal,
            Position = holder,
            Form = FormEnum(s),
            Declaration = shape,
        };
    }

    /// <summary>The enclosing function's modified parameters (<see cref="NameResolutionRosters.N6EnclosingParameterModifiers"/>): the undeclared store in
    /// every form of axis 13, and the declaration that is refused, in axis 12's two forms, each from every holder whose signature takes a modified
    /// parameter (<see cref="NameResolutionRosters.N6EnclosingKindHolders"/>).</summary>
    private static IEnumerable<NameCell> N6EnclosingParameterModifierCells()
    {
        var holders = NameResolutionRosters.N6EnclosingKindHolders.Where(e => e.Value.Modified.Generated).Select(e => e.Key).OrderBy(p => p).ToList();
        foreach (var modifier in NameResolutionRosters.N6EnclosingParameterModifiers.Where(e => e.Value.Image.Count > 0).Select(e => e.Key).OrderBy(m => m))
            foreach (var holder in holders)
            {
                foreach (var form in N6Spellings())
                    yield return EnclosingKindStoreCell(form, holder, BindingKind.Parameter, declared: false, modifier);
                foreach (var form in DeclarationForms)
                    yield return EnclosingKindStoreCell(form, holder, BindingKind.Parameter, declared: true, modifier);
            }
    }

    /// <summary>The mark of an imported binding in a cell's id.</summary>
    private static string ImportedMark(ImportedBinding binding) => "imported-" + binding.ToString().ToLowerInvariant();

    /// <summary>A function's store over what an import binds, beside the variable (<see cref="ImportedStoreCell"/>): a constant, a def, a class and the
    /// module's own name (finding V3 of the plan's second verify pass; the owner's answer, #2424 comment 7359112885). Each is a Stdlib name python also
    /// has. Undeclared, python makes a local and the import stays; under <c>global</c> python rebinds the importer's name, and the read after it then
    /// raises on the int. Sharpy refuses both by the kind: a constant as any write to it (SPY0225; as an <c>out</c> / <c>ref</c> argument SPY0389), a
    /// def, a class or a module name as no variable (R-KY).</summary>
    private static NameCell ImportedKindStoreCell(StoreSpelling s, ReadPosition body, ImportedBinding binding, bool declared)
    {
        var (import, name, read, value, afterStore) = binding switch
        {
            ImportedBinding.Constant => ("from logging import DEBUG", "DEBUG", "DEBUG", (object)10, (string?)null),
            ImportedBinding.Def => ("from math import sqrt", "sqrt", "sqrt(4.0)", "2.0", "TypeError"),
            ImportedBinding.Class => ("from fractions import Fraction", "Fraction", "Fraction(1, 2)", "1/2", "TypeError"),
            ImportedBinding.Module => ("import math", "math", "math.sqrt(4.0)", "2.0", "AttributeError"),
            _ => throw new ArgumentOutOfRangeException(nameof(binding), binding, "N6ImportedTargets generates a binding the product has no program for"),
        };
        var stmts = new List<string>();
        if (declared)
            stmts.Add($"global {name}");
        stmts.Add(StoreText(s, name));
        stmts.Add($"print({name})");
        var (host, call) = Host(body, stmts);
        var main = new List<string>(call) { $"print({read})" };

        PyOutcome python;
        if (!declared)
            python = ReadsItsTarget(s) ? PyOutcome.Unbound(name) : PyOutcome.Ran(JoinOut(15, value));
        else if (binding == ImportedBinding.Constant)
            python = PyOutcome.Ran(ReadsItsTarget(s) ? JoinOut(11, 11) : JoinOut(15, 15));
        else
            python = PyOutcome.Other(ReadsItsTarget(s) ? "TypeError" : afterStore!);
        string rule = binding != ImportedBinding.Constant ? "N6-type-kind"
            : !declared && s is StoreSpelling.OutArg or StoreSpelling.RefArg ? "kind:SPY0389" : "kind:SPY0225";
        return new NameCell
        {
            Key = CellId("store", s, "outer=ImportedName", body, declared ? "global" : null, ImportedMark(binding)),
            Family = Family.Store,
            Source = import + "\n" + WithHelpers(Join(StoreHelper(s).Concat(host)) + MainBlock(main.ToArray())),
            NeedsStdlib = true,
            Tag = SharpyTag.MustRefuse,
            Python = python,
            Rule = rule,
            Target = BindingKind.ImportedName,
            Outer = BindingKind.ImportedName,
            Position = body,
            Form = FormEnum(s),
        };
    }

    /// <summary>binding × form × body × declaration over the bindings <see cref="NameResolutionRosters.N6ImportedTargets"/> generates beside the variable,
    /// from axis 12's two bodies: the variable's cells are axis 13's, from every body.</summary>
    private static IEnumerable<NameCell> N6ImportedKindCells()
    {
        foreach (var binding in Roster.ImageOf(NameResolutionRosters.N6ImportedTargets).Where(b => b != ImportedBinding.Variable).OrderBy(b => b))
            foreach (var form in N6Spellings())
                foreach (var body in DeclarationBodies)
                    foreach (var declared in new[] { false, true })
                        yield return ImportedKindStoreCell(form, body, binding, declared);
    }

    /// <summary>A use of a name under what the scope chain holds between its function and the binding its declaration names (finding V1 of the plan's
    /// second verify pass; R-RK). <paramref name="s"/> null is the read alone: under a declaration every use of the name is the declared binding, so
    /// the read prints the target past a nearer binding of the name, which today's nearest-binding lookup would print instead. <c>nonlocal</c> names
    /// the nearest enclosing function that BINDS the name, through one that does not. The undeclared store is N6's refusal whatever the chain holds.
    /// <paramref name="holder"/> is the body the chain starts in, any of <see cref="NameResolutionRosters.N6ScopeChainHolders"/>: the program below
    /// is its statements, so no verdict reads it. A cell's id names the storing def's position, which axis 12's two bodies decide alone; from
    /// another body the id ends in the body (<c>in-StaticMethodBody</c>), so the two bodies' ids are the ones the axis had.</summary>
    private static NameCell ScopeChainCell(StoreSpelling? s, ReadPosition holder, StoreTargetScope scope, N6Chain chain, bool declared)
    {
        // A nested def's own body already holds a `g`: the chain's functions take the next names there, as EnclosingLocal's storing function does.
        string between = N6InnerName(holder);
        string storing = between == "g" ? "k" : "m";
        bool module = scope == StoreTargetScope.Module;
        bool binds = chain == N6Chain.NearerFunctionBinds;
        var use = s is StoreSpelling store ? new[] { StoreText(store, "x") } : Array.Empty<string>();
        bool reads = s is StoreSpelling spelling && ReadsItsTarget(spelling);
        var stmts = new List<string>();
        var lines = new List<string>();
        var later = new List<string>();
        PyOutcome python;
        if (module)
        {
            // The module holds the target (5); the function between holds 13, or nothing of the name.
            if (binds)
                stmts.Add("x: int = 13");
            stmts.Add($"def {between}() -> None:");
            if (declared)
                stmts.Add("    global x");
            stmts.AddRange(Indent(use));
            stmts.AddRange(new[] { "    print(x)", $"{between}()", "print(x)" });
            lines.Add("x: int = 5");
            later.Add("print(x)");
            object written = s == null ? 5 : reads ? 6 : 15;
            python = declared ? PyOutcome.Ran(JoinOut(written, binds ? 13 : written, written))
                : reads ? PyOutcome.Unbound("x")
                : PyOutcome.Ran(JoinOut(15, binds ? 13 : 5, 5));
        }
        else
        {
            // The outermost function holds 13; the function between holds 7, and is then the target, or nothing of the name.
            stmts.AddRange(new[] { "x: int = 13", $"def {between}() -> None:" });
            if (binds)
                stmts.Add("    x: int = 7");
            stmts.Add($"    def {storing}() -> None:");
            if (declared)
                stmts.Add("        nonlocal x");
            stmts.AddRange(Indent(use, 8));
            stmts.AddRange(new[] { "        print(x)", $"    {storing}()", "    print(x)", $"{between}()", "print(x)" });
            int target = binds ? 7 : 13;
            object written = s == null ? target : reads ? target + 1 : 15;
            python = declared ? PyOutcome.Ran(JoinOut(written, written, binds ? 13 : written))
                : reads ? PyOutcome.Unbound("x")
                : PyOutcome.Ran(JoinOut(15, target, 13));
        }

        var (host, call) = Host(holder, stmts);
        // The storing function is a nested def whatever the body: in a function a class encloses, or in one it does not.
        var position = NameResolutionRosters.ClassEnclosedBodies.Contains(holder) ? ReadPosition.NestedDefInMethod : ReadPosition.NestedDefInFunction;
        string? from = DeclarationBodies.Contains(holder) ? null : $"in-{holder}";
        var outer = module ? BindingKind.ModuleVar : BindingKind.EnclosingLocal;
        string mark = declared ? module ? "global" : "nonlocal" : "no-decl";
        var helper = s is StoreSpelling form ? StoreHelper(form) : Array.Empty<string>();
        var expected = declared ? new Expected(SharpyTag.MustRun, python.Value, python, "N6") : Refuse(python, "N6");
        string source = WithHelpers(Join(helper.Concat(lines).Concat(host)) + MainBlock(call.Concat(later).ToArray()));
        return new NameCell
        {
            Key = s is StoreSpelling stored
                ? CellId("store", stored, $"outer={outer}", position, mark, chain, from)
                : CellId("store", "declared-read", $"outer={outer}", position, mark, chain, from),
            Family = Family.Store,
            Source = source,
            // Python has no module-level property: the cell's position is the storing def's, so the twin is made here and not by the pool's pass.
            TwinSource = holder == ReadPosition.ModuleAccessorBody ? ModuleAccessorTwin(source) : null,
            Tag = expected.Tag,
            Model = expected.Model,
            Python = expected.Python,
            Rule = expected.Rule,
            Target = outer,
            Outer = outer,
            Position = position,
            Form = s is StoreSpelling f ? FormEnum(f) : null,
        };
    }

    /// <summary>scope × chain × holder × use × declaration, each axis read from its roster: the uses are axis 13's spellings and the read alone, which
    /// has no undeclared half here (an undeclared read is READ's). The holder is the function the chain starts in: every body of
    /// <see cref="NameResolutionRosters.N6ScopeChainHolders"/> (the owner's answer, #2424 comment 7361993746: "Widen to every body"), which is every
    /// statement body the store axis generates from. The storing function is a nested def in it.</summary>
    private static IEnumerable<NameCell> N6ScopeChainCells()
    {
        var holders = NameResolutionRosters.N6ScopeChainHolders.Where(e => e.Value.Generated).Select(e => e.Key).OrderBy(p => p).ToList();
        foreach (var (scope, entry) in NameResolutionRosters.N6ScopeChains.Where(e => e.Value.Excluded == null).OrderBy(e => e.Key))
            foreach (var chain in entry.Image)
                foreach (var holder in holders)
                {
                    foreach (var form in N6Spellings())
                        foreach (var declared in new[] { false, true })
                            yield return ScopeChainCell(form, holder, scope, chain, declared);
                    yield return ScopeChainCell(null, holder, scope, chain, declared: true);
                }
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
                foreach (var target in N6Targets().Where(t => IsHeldBy(t, body)))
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
            BindingKind.EnclosingLocal, BindingKind.Parameter, BindingKind.LocalLet, BindingKind.LocalLiteralConst, BindingKind.LocalComputedConst, BindingKind.LocalDef,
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
        // The kinds of the enclosing function beside its variable are no outer of STORE's roster (a same-function binding there): their source is
        // ScopeSplit's FunctionLike row, held by N6EnclosingTargets_AreTheKindsAFunctionScopeHolds.
        var product = N6Targets().Where(k => !IsEnclosingKindBesideTheLocal(k)).ToList();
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
            if ((argument.Introducer == Introducer.Let) != let || (argument.InlineType?.Name ?? "") != annotation)
                problems.Add($"'{text}' parses as introducer={argument.Introducer}, annotation='{argument.InlineType?.Name}'");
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
        sites.Should().HaveCount(29, "a measured literal: the checker's binder sites in the compiler scan");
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

    /// <summary>
    /// Finding V2 of the plan's second verify pass: the enclosing-function scope's targets are the image of the kinds a function scope holds
    /// (<c>ScopeSplit</c>'s <c>FunctionLike</c> row, itself held to the compiler's <c>ScopeKind</c>), never the hand single <c>EnclosingLocal</c>; their
    /// holders are roster 4's statement bodies, every one (the owner's answer, #2424 comment 7360624467: "Full product"), and the parameter's
    /// modifier is total over the parser's <c>ParameterModifier</c>. The pool holds kind × form × holder × declaration, the inline spellings over
    /// each kind, and each modified parameter's cells, written here from literals and never from the cell builders, each by its id with its kind's
    /// verdict written a second time. A body is no holder only of a parameter its signature cannot declare. The count is a literal.
    /// </summary>
    [Fact]
    public void N6EnclosingTargets_AreTheKindsAFunctionScopeHolds()
    {
        var problems = Roster.TotalityProblems("N6EnclosingTargets", NameResolutionRosters.ScopeSplit[ScopeKind.FunctionLike].Image, NameResolutionRosters.N6EnclosingTargets.Keys).ToList();
        var statementBodies = NameResolutionRosters.StoreBodies
            .Where(e => e.Value.Image.Contains(StoreForm.Assign) && e.Value.Image.Contains(StoreForm.Augmented) && e.Value.Image.Count > 1)
            .Select(e => e.Key).ToList();
        problems.AddRange(Roster.TotalityProblems("N6EnclosingKindHolders", statementBodies, NameResolutionRosters.N6EnclosingKindHolders.Keys));
        problems.AddRange(Roster.TotalityProblems("N6EnclosingParameterModifiers", Enum.GetValues<ParameterModifier>(), NameResolutionRosters.N6EnclosingParameterModifiers.Keys));
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.N6EnclosingParameterModifiers));
        foreach (var (kind, member) in NameResolutionRosters.N6EnclosingTargets.Where(e => !e.Value.Generated && string.IsNullOrWhiteSpace(e.Value.Reason)))
            problems.Add($"N6EnclosingTargets: {kind} is out with no reason");
        foreach (var (body, holder) in NameResolutionRosters.N6EnclosingKindHolders)
        {
            foreach (var (what, member) in new[] { ("a parameter", holder.Parameter), ("a modified parameter", holder.Modified) })
                if (!member.Generated && (member.Excluded != ExcludedAxis.NotAKind || string.IsNullOrWhiteSpace(member.Reason)))
                    problems.Add($"N6EnclosingKindHolders: {body} is out for {what} with no structural reason (a pruned representative is a sample)");
            if (holder.Modified.Generated && !holder.Parameter.Generated)
                problems.Add($"N6EnclosingKindHolders: {body} holds a modified parameter and no plain one");
        }

        var pool = GeneratedCells().ToDictionary(c => c.Id, StringComparer.Ordinal);
        var owedCells = new List<(string Id, string Rule, SharpyTag Tag, string? Shape)>();
        // Literals, not the rosters again: the eleven statement bodies, the nine whose signature declares a parameter (no getter), and the seven
        // whose parameter takes a modifier (no setter's value, no iterator).
        var holders = new[]
        {
            "FunctionBody", "MethodBody", "StaticMethodBody", "InitBody", "NestedClassMethodBody", "NestedDefInMethod", "NestedDefInFunction",
            "GeneratorBody", "AccessorSetBody", "AccessorGetBody", "ModuleAccessorBody",
        };
        var parameterHolders = holders.Take(9).ToArray();
        var modifiedParameterHolders = holders.Take(7).ToArray();
        var forms = new[] { "Assign", "Augmented", "Walrus", "TupleLeaf", "StarHead", "RefArg", "OutArg" };
        foreach (var kind in new[] { "Parameter", "LocalLet", "LocalLiteralConst", "LocalComputedConst", "LocalDef" })
            foreach (var holder in kind == "Parameter" ? parameterHolders : holders)
            {
                foreach (var form in forms)
                    foreach (var declared in new[] { false, true })
                    {
                        // The verdict is the kind's, declared or not: a plain parameter is N6's as the variable is; a `let` or a constant is never
                        // written (a constant is no `out` / `ref` argument); a def is no variable (R-KY, the owner's answer of 2026-12-02).
                        var verdict = kind switch
                        {
                            "Parameter" => ("N6", declared ? SharpyTag.MustRun : SharpyTag.MustRefuse),
                            "LocalLet" => ("kind:SPY0225", SharpyTag.MustRefuse),
                            "LocalLiteralConst" or "LocalComputedConst" => (!declared && form is "RefArg" or "OutArg" ? "kind:SPY0389" : "kind:SPY0225", SharpyTag.MustRefuse),
                            _ => ("N6-type-kind", SharpyTag.MustRefuse),
                        };
                        owedCells.Add(($"store/{form}/outer=EnclosingLocal/{kind}/{holder}/{(declared ? "nonlocal" : "no-decl")}", verdict.Item1, verdict.Item2, null));
                    }
                foreach (var inline in new[] { "OutTyped", "OutAuto", "OutLet", "OutLetTyped", "OutLetAuto" })
                    owedCells.Add(($"store/{inline}/outer=EnclosingLocal/{kind}/{holder}/no-decl",
                        inline.StartsWith("OutLet", StringComparison.Ordinal) ? "R-BM" : "N6-inline-out", SharpyTag.MustRun, null));
            }
        foreach (var modifier in new[] { "Ref", "Out", "In" })
            foreach (var holder in modifiedParameterHolders)
            {
                foreach (var form in forms)
                    owedCells.Add(($"store/{form}/outer=EnclosingLocal/Parameter/{holder}/no-decl/{modifier.ToLowerInvariant()}-parameter", "N6", SharpyTag.MustRefuse, null));
                foreach (var form in new[] { "Assign", "Augmented" })
                    owedCells.Add(($"store/declaration/NonlocalOver{modifier}Parameter/{form}/{holder}", "N6-declaration", SharpyTag.MustRefuse, $"NonlocalOver{modifier}Parameter"));
            }
        foreach (var (id, rule, tag, shape) in owedCells)
        {
            if (!pool.TryGetValue(id, out var cell))
                problems.Add($"{id} is owed by a kind of the enclosing function and is not in the pool");
            else if (cell.Rule != rule || cell.Tag != tag || cell.Declaration?.ToString() != shape)
                problems.Add($"{id} is {cell.Tag} under {cell.Rule}: the kind owes {tag} under {rule}");
        }
        AssertNoProblems(problems, "every kind a function scope holds is a target of a nested def's store, or is out with its reason");

        // Literals, not the rosters again.
        NameResolutionRosters.N6EnclosingTargetKinds.Should().Equal(
            BindingKind.EnclosingLocal, BindingKind.Parameter, BindingKind.LocalLet, BindingKind.LocalLiteralConst, BindingKind.LocalComputedConst, BindingKind.LocalDef);
        NameResolutionRosters.N6EnclosingTargets.Where(e => !e.Value.Generated).Select(e => e.Key)
            .Should().BeEquivalentTo(new[] { BindingKind.Inner, BindingKind.LocalVar, BindingKind.LambdaTypedLocal });
        // No cell above may be in the pool from a body that is out: an id of the product's shape over a body outside its literal list is a phantom.
        var owedIds = owedCells.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var id in pool.Keys.Where(id => id.Contains("/outer=EnclosingLocal/Parameter/", StringComparison.Ordinal)
            || id.Contains("/outer=EnclosingLocal/LocalLet/", StringComparison.Ordinal)
            || id.Contains("/outer=EnclosingLocal/LocalLiteralConst/", StringComparison.Ordinal)
            || id.Contains("/outer=EnclosingLocal/LocalComputedConst/", StringComparison.Ordinal)
            || id.Contains("/outer=EnclosingLocal/LocalDef/", StringComparison.Ordinal)
            || new[] { "Ref", "Out", "In" }.Any(m => id.StartsWith($"store/declaration/NonlocalOver{m}Parameter/", StringComparison.Ordinal))))
            if (!owedIds.Contains(id))
                problems.Add($"{id} is in the pool and no kind of the enclosing function owes it");
        AssertNoProblems(problems, "the pool holds a kind of the enclosing function from its holders and from no other body");
        NameResolutionRosters.N6EnclosingKindHolders.Where(e => !e.Value.Parameter.Generated).Select(e => e.Key)
            .Should().BeEquivalentTo(new[] { ReadPosition.AccessorGetBody, ReadPosition.ModuleAccessorBody });
        NameResolutionRosters.N6EnclosingKindHolders.Where(e => !e.Value.Modified.Generated).Select(e => e.Key)
            .Should().BeEquivalentTo(new[] { ReadPosition.AccessorGetBody, ReadPosition.ModuleAccessorBody, ReadPosition.AccessorSetBody, ReadPosition.GeneratorBody });
        statementBodies.Should().BeEquivalentTo(holders.Select(Enum.Parse<ReadPosition>), "a measured literal: the eleven statement bodies of roster 4");
        owedCells.Should().HaveCount((4 * 11 + 9) * (7 * 2 + 5) + 3 * 7 * (7 + 2));
    }

    /// <summary>
    /// Finding V1 of the plan's second verify pass: what the scope chain holds between the declaring function and the declared binding is the image
    /// of <see cref="StoreTargetScope"/>, and the body the chain starts in is total over the store axis's body roster, every statement body a holder
    /// (the owner's answer, #2424 comment 7361993746: "Widen to every body"): a body is out only for a structural reason, never as a pruned
    /// representative. The pool holds scope × chain × holder × use × declaration, written here from literals and never from the cell builder, each
    /// by its id: the declared half must-run, the undeclared store must-refuse, both N6's, and no chain cell from a body outside the literal list.
    /// The declared read past a nearer binding prints the TARGET's value, a literal here: the nearest-binding lookup prints 13 (module) or the same 7
    /// with the wrong store beside it, and a read that followed it would agree with no cell of this axis. The count is a literal.
    /// </summary>
    [Fact]
    public void N6ScopeChains_AreTotalOverTheStoreTargetScopes()
    {
        var problems = Roster.TotalityProblems("N6ScopeChains", Enum.GetValues<StoreTargetScope>(), NameResolutionRosters.N6ScopeChains.Keys).ToList();
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.N6ScopeChains));
        problems.AddRange(Roster.TotalityProblems("N6ScopeChainHolders", NameResolutionRosters.StoreBodies.Keys, NameResolutionRosters.N6ScopeChainHolders.Keys));
        foreach (var (body, member) in NameResolutionRosters.N6ScopeChainHolders)
        {
            if (!member.Generated && (member.Excluded != ExcludedAxis.NotAKind || string.IsNullOrWhiteSpace(member.Reason)))
                problems.Add($"N6ScopeChainHolders: {body} is out with no structural reason (a pruned representative is a sample)");
            if (member.ClassEnclosedBodiesOnly)
                problems.Add($"N6ScopeChainHolders: {body} is a holder under a condition, and a chain has none");
        }
        // The holders are the statement bodies the store axis generates from, form by form: no narrower, no wider.
        var storeAxisBodies = N6Spellings().SelectMany(form => StoreBodiesFor(FormEnum(form))).Distinct().ToList();
        var generatedHolders = NameResolutionRosters.N6ScopeChainHolders.Where(e => e.Value.Generated).Select(e => e.Key).ToList();
        foreach (var body in storeAxisBodies.Except(generatedHolders))
            problems.Add($"N6ScopeChainHolders: {body} is a body of the store axis and no chain starts in it");
        foreach (var body in generatedHolders.Except(storeAxisBodies))
            problems.Add($"N6ScopeChainHolders: {body} holds a chain and the store axis generates no store from it");

        var pool = GeneratedCells().ToDictionary(c => c.Id, StringComparer.Ordinal);
        var owedIds = new HashSet<string>(StringComparer.Ordinal);
        // Literals, not the rosters again: the body, the position of the def nested in it, and the id's last part. Axis 12's two bodies are named
        // by the position alone, the ids the axis had from them.
        var holders = new[]
        {
            (Body: "FunctionBody", Position: "NestedDefInFunction", Last: ""),
            (Body: "MethodBody", Position: "NestedDefInMethod", Last: ""),
            (Body: "NestedDefInFunction", Position: "NestedDefInFunction", Last: "/in-NestedDefInFunction"),
            (Body: "GeneratorBody", Position: "NestedDefInFunction", Last: "/in-GeneratorBody"),
            (Body: "ModuleAccessorBody", Position: "NestedDefInFunction", Last: "/in-ModuleAccessorBody"),
            (Body: "StaticMethodBody", Position: "NestedDefInMethod", Last: "/in-StaticMethodBody"),
            (Body: "InitBody", Position: "NestedDefInMethod", Last: "/in-InitBody"),
            (Body: "AccessorGetBody", Position: "NestedDefInMethod", Last: "/in-AccessorGetBody"),
            (Body: "AccessorSetBody", Position: "NestedDefInMethod", Last: "/in-AccessorSetBody"),
            (Body: "NestedClassMethodBody", Position: "NestedDefInMethod", Last: "/in-NestedClassMethodBody"),
            (Body: "NestedDefInMethod", Position: "NestedDefInMethod", Last: "/in-NestedDefInMethod"),
        };
        foreach (var (outer, keyword) in new[] { ("ModuleVar", "global"), ("EnclosingLocal", "nonlocal") })
            foreach (var chain in new[] { "NearerFunctionBinds", "NearerFunctionPasses" })
                foreach (var (_, position, last) in holders)
                {
                    var ids = new[] { "Assign", "Augmented", "Walrus", "TupleLeaf", "StarHead", "RefArg", "OutArg" }
                        .SelectMany(form => new[]
                        {
                            (Id: $"store/{form}/outer={outer}/{position}/no-decl/{chain}{last}", Tag: SharpyTag.MustRefuse),
                            (Id: $"store/{form}/outer={outer}/{position}/{keyword}/{chain}{last}", Tag: SharpyTag.MustRun),
                        })
                        .Append((Id: $"store/declared-read/outer={outer}/{position}/{keyword}/{chain}{last}", Tag: SharpyTag.MustRun));
                    foreach (var (id, tag) in ids)
                    {
                        if (!owedIds.Add(id))
                            problems.Add($"{id} is owed twice: two bodies of the chain share an id");
                        if (!pool.TryGetValue(id, out var cell))
                            problems.Add($"{id} is owed by the scope chain and is not in the pool");
                        else if (cell.Rule != "N6" || cell.Tag != tag)
                            problems.Add($"{id} is {cell.Tag} under {cell.Rule}: the chain owes {tag} under N6");
                    }
                }
        // No chain cell may be in the pool from a body outside the literal list: an id of the axis's shape that nothing above owes is a phantom.
        foreach (var id in pool.Keys.Where(id => Enum.GetNames<N6Chain>().Any(chain => id.Contains("/" + chain, StringComparison.Ordinal))))
            if (!owedIds.Contains(id))
                problems.Add($"{id} is in the pool and no body of the scope chain owes it");
        foreach (var (_, position, last) in holders)
        {
            if (pool.TryGetValue($"store/declared-read/outer=ModuleVar/{position}/global/NearerFunctionBinds{last}", out var global) && global.Model != "5\n13\n5")
                problems.Add($"{global.Id} models '{global.Model}': a read under `global` prints the module's 5 past the enclosing function's 13");
            if (pool.TryGetValue($"store/Assign/outer=ModuleVar/{position}/global/NearerFunctionBinds{last}", out var stored) && stored.Model != "15\n13\n15")
                problems.Add($"{stored.Id} models '{stored.Model}': the read after a store under `global` prints the stored 15, and the enclosing function keeps its 13");
            if (pool.TryGetValue($"store/Augmented/outer=EnclosingLocal/{position}/nonlocal/NearerFunctionPasses{last}", out var passed) && passed.Model != "14\n14\n14")
                problems.Add($"{passed.Id} models '{passed.Model}': `nonlocal` names the nearest enclosing function that BINDS the name, through one that does not");
        }
        AssertNoProblems(problems, "every scope a declaration can name holds its chain's cells, or is out with its reason");

        // Literals, not the roster again.
        NameResolutionRosters.N6ScopeChains.Where(e => e.Value.Excluded != null).Select(e => e.Key)
            .Should().BeEquivalentTo(new[] { StoreTargetScope.SameBlock, StoreTargetScope.EnclosingBlock });
        Enum.GetNames<N6Chain>().Should().Equal("NearerFunctionBinds", "NearerFunctionPasses");
        generatedHolders.Should().BeEquivalentTo(holders.Select(h => Enum.Parse<ReadPosition>(h.Body)), "a measured literal: the eleven statement bodies of roster 4");
        NameResolutionRosters.N6ScopeChainHolders.Where(e => !e.Value.Generated).Select(e => e.Key)
            .Should().BeEquivalentTo(new[] { ReadPosition.LambdaStored, ReadPosition.LambdaImmediate, ReadPosition.LambdaPassed });
        owedIds.Should().HaveCount(2 * 2 * 11 * (7 * 2 + 1));
    }

    /// <summary>
    /// Finding V3 of the plan's second verify pass: what an import binds is the image of the module-level kinds axis 13 targets and the module's own
    /// name, never the one variable. Each is a generated binding or out to the two-file matrix with its reason; the pool holds binding × form × body ×
    /// declaration, written here from literals and never from the cell builder, each by its id with its kind's verdict. The count is a literal.
    /// </summary>
    [Fact]
    public void N6ImportedTargets_AreTheKindsAnImportBinds()
    {
        var source = NameResolutionRosters.N6ModuleTargets.Where(IsModuleLevel).Select(k => k.ToString()).Append(NameResolutionRosters.ImportedModuleKey).ToList();
        var problems = Roster.TotalityProblems("N6ImportedTargets", source, NameResolutionRosters.N6ImportedTargets.Keys).ToList();
        problems.AddRange(Roster.ShapeProblems(NameResolutionRosters.N6ImportedTargets));

        var pool = GeneratedCells().ToDictionary(c => c.Id, StringComparer.Ordinal);
        int owed = 0;
        foreach (var form in new[] { "Assign", "Augmented", "Walrus", "TupleLeaf", "StarHead", "RefArg", "OutArg" })
            foreach (var body in new[] { "FunctionBody", "MethodBody" })
                foreach (var declared in new[] { false, true })
                {
                    var owedCells = new[] { "def", "class", "module" }.Select(b => (Mark: "imported-" + b, Rule: "N6-type-kind", Tag: SharpyTag.MustRefuse))
                        .Append(("imported-constant", !declared && form is "RefArg" or "OutArg" ? "kind:SPY0389" : "kind:SPY0225", SharpyTag.MustRefuse))
                        // The variable: axis 13's own cells, N6's.
                        .Append(("", "N6", declared ? SharpyTag.MustRun : SharpyTag.MustRefuse));
                    foreach (var (mark, rule, tag) in owedCells)
                    {
                        owed++;
                        var id = $"store/{form}/outer=ImportedName/{body}{(declared ? "/global" : "")}{(mark.Length == 0 ? "" : "/" + mark)}";
                        if (!pool.TryGetValue(id, out var cell))
                            problems.Add($"{id} is owed by an imported binding and is not in the pool");
                        else if (cell.Rule != rule || cell.Tag != tag || !cell.NeedsStdlib)
                            problems.Add($"{id} is {cell.Tag} under {cell.Rule}: the binding owes {tag} under {rule}");
                    }
                }
        AssertNoProblems(problems, "everything an import binds is a target of a function's store, or is out to the two-file matrix with its reason");

        // Literals, not the roster again.
        source.Should().HaveCount(12, "a measured literal: the eleven module-level kinds and the module's own name");
        Roster.ImageOf(NameResolutionRosters.N6ImportedTargets).Should().Equal(
            ImportedBinding.Variable, ImportedBinding.Constant, ImportedBinding.Def, ImportedBinding.Class, ImportedBinding.Module);
        Enum.GetValues<ImportedBinding>().Should().HaveCount(5);
        owed.Should().Be(7 * 2 * 2 * 5);
    }
}
