using FluentAssertions;
using Xunit;

namespace Sharpy.Compiler.Tests.Conformance;

/// <summary>A use of a name a function declares <c>global</c> or <c>nonlocal</c>, by the compiler phase that answers it (P79b stage 0; #2424 comment
/// 7398519089). A closed literal set: the consumers the charter names (§3.20m′), each generated or out with the reason the run cannot judge it.</summary>
internal enum N6Consumer
{
    /// <summary><c>print(x)</c>: the read arm, which P79's D2 already routes through the declaration (the control column).</summary>
    Read,

    /// <summary><c>print(x(1))</c>: the bare-callee resolver.</summary>
    Call,

    /// <summary><c>x = 15</c>: store validation (the slot's type and mutability).</summary>
    Store,

    /// <summary><c>x += 2</c>: store validation of a read-then-write.</summary>
    Augmented,

    /// <summary><c>x = 3</c> then <c>f0(out x)</c>: the rebinding symbol a declared store records, read by the next store of the name.</summary>
    ArgumentAfterStore,

    /// <summary>A declared store in one nested def, an undeclared read of the name in its sibling: definite assignment.</summary>
    SiblingRead,

    /// <summary>A narrowed <c>T | None</c> read after a call that stores <c>None</c> through the declaration (R-TA).</summary>
    Narrowing,

    /// <summary><c>x ??= 2</c>: out, the twin renderer has no row for <c>??=</c> (axis 13 excludes it for the same reason).</summary>
    Coalesce,

    /// <summary>The SPY0621 steer's choice of <c>global</c> / <c>nonlocal</c>: out, the sweep judges codes and never message text.</summary>
    Steer,

    /// <summary>A backtick-escaped name under a declaration: out, python has no spelling of the escape, so the twin has no vote.</summary>
    EscapedIdentity,

    /// <summary>LSP rename and references: out, a language-server request is not a program the sweep runs.</summary>
    LspReferences,
}

/// <summary>What the function between the declaring function and the declared binding holds of the same spelling (P79b stage 0).</summary>
internal enum N6Nearer
{
    None,
    Local,
    OtherTypedLocal,
    UnassignedLocal,
    LocalDef,
    LocalConst,
    LocalLet,
    InParameter,

    /// <summary>R-SZ: the function between binds the name AFTER the declaring def (<c>nonlocal</c> only).</summary>
    LaterLocal,
}

/// <summary>Where the enclosing function binds a <c>nonlocal</c> name against the declaring def (R-SZ).</summary>
internal enum N6BindingOrder
{
    BoundBefore,
    BoundAfter,
}

/// <summary>How the reader of the narrowing consumer narrows a <c>T | None</c> binding (R-TA).</summary>
internal enum N6Narrowing
{
    IsNotNone,
    Store,
}

/// <summary>
/// P79b stage 0 (#2424, #2151; charter §3.20m′): every consumer of a declared name reads the declared binding. Under <c>global x</c> / <c>nonlocal x</c>
/// every use of <c>x</c> asks one recorded fact, the declared outer binding, and a nearer binding of the spelling never answers (plan-074752 D2's predicate).
/// P79 held it for the read arm and the store's target; the cells of #2424 comment 7398519089 are the consumers it did not reach. This file generates
/// consumer × outer binding × nearer binding × holder × declaration, the R-SZ order cells, R-TA's narrowing cells, and the type-body initializer stores
/// R-SY refuses (#2151 comment 7398519361), each axis a closed literal set or the image of a roster, with its totality assertion below.
/// </summary>
public partial class NameResolutionDifferentialTests
{
    /// <summary>The consumer axis: each value generated, or out with its reason (the axis the generator cannot enumerate, which the plan's hand cells take).</summary>
    internal static readonly IReadOnlyDictionary<N6Consumer, AxisMembership> N6Consumers = Roster.Map(
        (N6Consumer.Read, AxisMembership.Everywhere),
        (N6Consumer.Call, AxisMembership.Everywhere),
        (N6Consumer.Store, AxisMembership.Everywhere),
        (N6Consumer.Augmented, AxisMembership.Everywhere),
        (N6Consumer.ArgumentAfterStore, AxisMembership.Everywhere),
        (N6Consumer.SiblingRead, AxisMembership.Everywhere),
        (N6Consumer.Narrowing, AxisMembership.Everywhere),
        (N6Consumer.Coalesce, AxisMembership.Out(ExcludedAxis.NotAKind,
            "`??=` has no twin row (axis 13 excludes CoalesceAssign for the same reason): StoreTargetMatrixTests' `??=` matrix takes the nearer axis")),
        (N6Consumer.Steer, AxisMembership.Out(ExcludedAxis.NotAKind,
            "the steer is message text, and the sweep judges codes: a refusal fixture with @line:col and the message substring")),
        (N6Consumer.EscapedIdentity, AxisMembership.Out(ExcludedAxis.NotAKind,
            "python has no spelling of a backtick escape (IsNameBacktickEscaped: the generator never escapes), so the twin has no vote: a hand matrix")),
        (N6Consumer.LspReferences, AxisMembership.Out(ExcludedAxis.NotAKind,
            "a language-server request is not a program the sweep runs: Sharpy.Lsp.Tests' rename / references matrix")));

    /// <summary>The module outers a consumer is generated over: a variable and a property (N7: spelling never changes the verdict).</summary>
    private static readonly BindingKind[] N6ConsumerModuleOuters = { BindingKind.ModuleVar, BindingKind.ModuleProperty };

    /// <summary>The consumers generated over a module outer and over an enclosing function's local. Sibling reads are module-only: under <c>nonlocal</c> the
    /// declared store writes the very binding the sibling reads, so the nearer axis has nothing to stand between them.</summary>
    private static readonly N6Consumer[] N6ModuleConsumers =
        { N6Consumer.Read, N6Consumer.Call, N6Consumer.Store, N6Consumer.Augmented, N6Consumer.ArgumentAfterStore, N6Consumer.SiblingRead };

    private static readonly N6Consumer[] N6EnclosingConsumers =
        { N6Consumer.Read, N6Consumer.Call, N6Consumer.Store, N6Consumer.Augmented, N6Consumer.ArgumentAfterStore };

    /// <summary>The nearer bindings of a module outer: what the holder binds of the spelling, ahead of the declaring def. <see cref="N6Nearer.LaterLocal"/> is
    /// <c>nonlocal</c>'s (under <c>global</c> any binding of the holder is a nearer binding, whatever its order).</summary>
    private static readonly N6Nearer[] N6ModuleNearers =
    {
        N6Nearer.None, N6Nearer.Local, N6Nearer.OtherTypedLocal, N6Nearer.UnassignedLocal, N6Nearer.LocalDef,
        N6Nearer.LocalConst, N6Nearer.LocalLet, N6Nearer.InParameter,
    };

    /// <summary>A consumer that reads without a declaration of its own: its undeclared half is the positive control (the nearer binding answers there).</summary>
    private static bool HasUndeclaredHalf(N6Consumer c) => c is N6Consumer.Read or N6Consumer.Call;

    /// <summary>The holder axis (the owner's Q3 answer, #2424 comment 7421509157: "Widen to every body"; stage 0 first generated axis 12's two): every body of
    /// <see cref="NameResolutionRosters.N6ScopeChainHolders"/>, which is every statement body the store axis generates from. The consumer is a def nested in the
    /// holder, as a chain's functions are, so a lambda (no statement) holds none.</summary>
    private static IEnumerable<ReadPosition> N6ConsumerHolders() =>
        NameResolutionRosters.N6ScopeChainHolders.Where(e => e.Value.Generated).Select(e => e.Key).OrderBy(p => p);

    /// <summary>Does the holder's signature take an <c>in</c> parameter (<see cref="N6Nearer.InParameter"/>)? <see cref="NameResolutionRosters.N6EnclosingKindHolders"/>'
    /// modified-parameter column, each body that takes none out with its structural reason (a getter declares no parameter; a setter's value and an iterator's
    /// parameters take no modifier).</summary>
    private static bool HoldsAnInParameter(ReadPosition holder) =>
        NameResolutionRosters.N6EnclosingKindHolders.TryGetValue(holder, out var h) && h.Modified.Generated;

    /// <summary>Is (consumer, nearer, declared) generated? Each exclusion has its structural reason: a def read as a value prints a function object, which python
    /// prints with an address; an undeclared call over a nearer that is not callable is a type error in python and in Sharpy alike, no name verdict.</summary>
    private static bool N6ConsumerCellIsGenerated(N6Consumer consumer, N6Nearer nearer, ReadPosition holder, bool declared)
    {
        if (nearer == N6Nearer.InParameter && !HoldsAnInParameter(holder))
            return false;
        if (!declared && !HasUndeclaredHalf(consumer))
            return false;
        if (consumer == N6Consumer.SiblingRead && nearer == N6Nearer.LocalDef)
            return false;
        if (!declared && consumer == N6Consumer.Read && nearer == N6Nearer.LocalDef)
            return false;
        if (!declared && consumer == N6Consumer.Call && nearer is not (N6Nearer.None or N6Nearer.Local or N6Nearer.LocalDef))
            return false;
        return true;
    }

    /// <summary>The value a module outer holds, and how a consumer reads it.</summary>
    private static string ConsumerRead(N6Consumer c) => c == N6Consumer.Call ? "x(1)" : "x";

    /// <summary>The holder's binding of the spelling, as the lines ahead of the declaring def (a parameter is spelled by the host instead).</summary>
    private static string[] NearerLines(N6Nearer nearer, bool callable) => nearer switch
    {
        N6Nearer.None or N6Nearer.InParameter => Array.Empty<string>(),
        N6Nearer.Local => new[] { callable ? "x: (int) -> int = lambda v: v + 1000" : "x: int = 13" },
        N6Nearer.OtherTypedLocal => new[] { "x: str = \"near\"" },
        N6Nearer.UnassignedLocal => new[] { callable ? "x: (int) -> int" : "x: int" },
        N6Nearer.LocalDef => callable ? new[] { "def x(v: int) -> int:", "    return v + 100" } : new[] { "def x() -> int:", "    return 7" },
        N6Nearer.LocalConst => new[] { "const x: int = 27" },
        N6Nearer.LocalLet => new[] { "let x = 13" },
        _ => throw new ArgumentOutOfRangeException(nameof(nearer), nearer, "no holder line for this nearer binding"),
    };

    /// <summary>What a read of the spelling prints in the holder's nested def when the nearer binding answers it (python's closure read), or null where python
    /// raises NameError (an unassigned local). <paramref name="callArg"/> set: the read is a call with that argument.</summary>
    private static string? NearerPrints(N6Nearer nearer, int moduleValue, bool call) => nearer switch
    {
        N6Nearer.None => Str(moduleValue),
        N6Nearer.Local => call ? "1001" : "13",
        N6Nearer.OtherTypedLocal => "near",
        N6Nearer.UnassignedLocal => null,
        N6Nearer.LocalDef => call ? "101" : throw new InvalidOperationException("a def read as a value is not generated"),
        N6Nearer.LocalConst => "27",
        N6Nearer.LocalLet => "13",
        N6Nearer.InParameter => "21",
        _ => throw new ArgumentOutOfRangeException(nameof(nearer)),
    };

    /// <summary>A consumer over a module outer: the module binds <c>x</c>; the holder (<paramref name="holder"/>) binds the nearer spelling, then a nested def
    /// <c>g</c> uses the name under <c>global x</c> (or without it); <c>main</c> reads the module binding after the holder ran. Under the declaration python acts on
    /// the module binding whatever the holder binds, and so must Sharpy.</summary>
    private static NameCell N6ModuleConsumerCell(N6Consumer consumer, BindingKind outer, N6Nearer nearer, ReadPosition holder, bool declared)
    {
        bool callable = consumer == N6Consumer.Call;
        int moduleValue = callable ? 2 : 5;
        var moduleDecl = outer == BindingKind.ModuleProperty
            ? callable ? "property x: (int) -> int = lambda v: v + 1" : "property x: int = 5"
            : callable ? "x: (int) -> int = lambda v: v + 1" : "x: int = 5";

        // A nested def's own body already holds a `g`: the consumer takes another name there, as N6's storing function does.
        string inner = N6InnerName(holder);
        var g = new List<string> { $"def {inner}() -> None:" };
        if (declared)
            g.Add("    global x");
        var stmts = new List<string>(NearerLines(nearer, callable));
        string? gPrints;
        int moduleAfter;
        switch (consumer)
        {
            case N6Consumer.Read:
            case N6Consumer.Call:
                g.Add($"    print({ConsumerRead(consumer)})");
                gPrints = declared ? Str(moduleValue) : NearerPrints(nearer, moduleValue, callable);
                moduleAfter = moduleValue;
                break;
            case N6Consumer.Store:
                g.AddRange(new[] { "    x = 15", "    print(x)" });
                gPrints = "15";
                moduleAfter = 15;
                break;
            case N6Consumer.Augmented:
                g.AddRange(new[] { "    x += 2", "    print(x)" });
                gPrints = "7";
                moduleAfter = 7;
                break;
            case N6Consumer.ArgumentAfterStore:
                g.AddRange(new[] { "    x = 3", "    f0(out x)", "    print(x)" });
                gPrints = "15";
                moduleAfter = 15;
                break;
            case N6Consumer.SiblingRead:
                g.Add("    x = 15");
                // The sibling declares nothing: it reads the holder's binding, or the module's (just written) when the holder binds none.
                gPrints = NearerPrints(nearer, 15, call: false);
                moduleAfter = 15;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(consumer), consumer, "not a module consumer");
        }
        stmts.AddRange(g);
        if (consumer == N6Consumer.SiblingRead)
            stmts.AddRange(new[] { "def h() -> None:", "    print(x)" });
        stmts.Add($"{inner}()");
        if (consumer == N6Consumer.SiblingRead)
            stmts.Add("h()");

        string Program(bool modified)
        {
            List<string> host, call;
            if (nearer == N6Nearer.InParameter)
                (host, call) = HostWithParameter(holder, stmts, modified ? "x: in int" : "x: int", "21", Array.Empty<string>());
            else
                (host, call) = Host(holder, stmts);
            var lines = new List<string> { moduleDecl };
            if (consumer == N6Consumer.ArgumentAfterStore)
                lines.AddRange(OutLetHelper);
            lines.AddRange(host);
            return WithHelpers(Join(lines) + MainBlock(call.Append($"print({ConsumerRead(consumer)})").ToArray()));
        }

        PyOutcome python = gPrints == null ? PyOutcome.Name("x") : PyOutcome.Ran(JoinOut(gPrints, Str(moduleAfter)));
        Expected expected;
        if (gPrints == null)
            // The holder's unassigned local is what the undeclared read means: python's NameError, definite assignment's refusal.
            expected = Refuse(python, "N5");
        else if (consumer == N6Consumer.ArgumentAfterStore && outer == BindingKind.ModuleProperty)
            // A property is no `out` argument, declared or not (plan-074752 D3: SPY0389 stays).
            expected = Refuse(python, "kind:SPY0389");
        else if (declared && !(consumer == N6Consumer.SiblingRead && nearer != N6Nearer.None))
            expected = new Expected(SharpyTag.MustRun, python.Value, python, "N6");
        else
            expected = new Expected(SharpyTag.MustRun, python.Value, python, nearer == N6Nearer.None ? "N1" : "N1-innermost");

        return new NameCell
        {
            Key = CellId("store", "consumer", consumer, $"outer={outer}", nearer, holder, declared ? "global" : "no-decl"),
            Family = Family.Store,
            Source = Program(modified: true),
            TwinSource = nearer == N6Nearer.InParameter ? Program(modified: false) : null,
            Tag = expected.Tag,
            Model = expected.Model,
            Python = expected.Python,
            Rule = expected.Rule,
            Target = outer,
            Outer = outer,
            Position = holder,
        };
    }

    /// <summary>A consumer over an enclosing function's local under <c>nonlocal</c>: the holder binds <c>x</c> (13), a nested def uses it. R-SZ: a binding made
    /// after the nested def (<see cref="N6BindingOrder.BoundAfter"/>), or a function between that binds the name after the declaring def
    /// (<see cref="N6Nearer.LaterLocal"/>), refuses the declaration; python captures and runs both.</summary>
    private static NameCell N6EnclosingConsumerCell(N6Consumer consumer, N6BindingOrder order, N6Nearer nearer, ReadPosition holder)
    {
        bool callable = consumer == N6Consumer.Call;
        string binding = callable ? "x: (int) -> int = lambda v: v + 1" : "x: int = 13";
        string later = callable ? "x: (int) -> int = lambda v: v + 1000" : "x: int = 7";
        int outerValue = callable ? 2 : 13;
        int middleValue = callable ? 1001 : 7;
        var use = consumer switch
        {
            N6Consumer.Read or N6Consumer.Call => new[] { $"print({ConsumerRead(consumer)})" },
            N6Consumer.Store => new[] { "x = 15", "print(x)" },
            N6Consumer.Augmented => new[] { "x += 2", "print(x)" },
            N6Consumer.ArgumentAfterStore => new[] { "x = 3", "f0(out x)", "print(x)" },
            _ => throw new ArgumentOutOfRangeException(nameof(consumer), consumer, "not an enclosing consumer"),
        };
        int Written(int target) => consumer switch
        {
            N6Consumer.Read or N6Consumer.Call => target,
            N6Consumer.Augmented => target + 2,
            _ => 15,
        };
        string inner = N6InnerName(holder);
        var g = new List<string> { $"def {inner}() -> None:", "    nonlocal x" };
        g.AddRange(Indent(use));
        var stmts = new List<string>();
        string printed;
        if (nearer == N6Nearer.LaterLocal)
        {
            // The function between binds the name after the declaring def: python's target is the function between.
            stmts.AddRange(new[] { binding, "def m() -> None:" });
            stmts.AddRange(Indent(g));
            stmts.AddRange(Indent(new[] { later, $"{inner}()", $"print({ConsumerRead(consumer)})" }));
            stmts.AddRange(new[] { "m()", $"print({ConsumerRead(consumer)})" });
            printed = JoinOut(Written(middleValue), Written(middleValue), outerValue);
        }
        else
        {
            if (order == N6BindingOrder.BoundBefore)
                stmts.Add(binding);
            stmts.AddRange(g);
            if (order == N6BindingOrder.BoundAfter)
                stmts.Add(binding);
            stmts.AddRange(new[] { $"{inner}()", $"print({ConsumerRead(consumer)})" });
            printed = JoinOut(Written(outerValue), Written(outerValue));
        }
        var (host, call) = Host(holder, stmts);
        var lines = new List<string>();
        if (consumer == N6Consumer.ArgumentAfterStore)
            lines.AddRange(OutLetHelper);
        lines.AddRange(host);
        var python = PyOutcome.Ran(printed);
        var expected = order == N6BindingOrder.BoundAfter || nearer == N6Nearer.LaterLocal
            ? Refuse(python, "N6-declaration")
            : new Expected(SharpyTag.MustRun, python.Value, python, "N6");
        return new NameCell
        {
            Key = CellId("store", "consumer", consumer, "outer=EnclosingLocal", nearer, order, holder, "nonlocal"),
            Family = Family.Store,
            Source = WithHelpers(Join(lines) + MainBlock(call.ToArray())),
            Tag = expected.Tag,
            Model = expected.Model,
            Python = expected.Python,
            Rule = expected.Rule,
            Target = BindingKind.EnclosingLocal,
            Outer = BindingKind.EnclosingLocal,
            Position = holder,
        };
    }

    /// <summary>R-TA (the owner, 2026-12-04: "all your recs"): a binding that any function declares <c>global</c> or <c>nonlocal</c> is not narrowed. The holder
    /// narrows the binding, calls a function that stores <c>None</c> through its declaration, and reads: python prints <c>None</c>, and so must Sharpy.</summary>
    private static NameCell N6NarrowingCell(BindingKind outer, N6Narrowing narrowing, ReadPosition holder)
    {
        var lines = new List<string>();
        var stmts = new List<string>();
        bool module = outer != BindingKind.EnclosingLocal;
        string initial = narrowing == N6Narrowing.IsNotNone ? "3" : "None";
        if (module)
        {
            lines.Add(outer == BindingKind.ModuleProperty ? $"property x: int | None = {initial}" : $"x: int | None = {initial}");
            lines.AddRange(new[] { "def reset() -> None:", "    global x", "    x = None" });
            if (narrowing == N6Narrowing.IsNotNone)
                stmts.AddRange(new[] { "if x is not None:", "    reset()", "    print(x)" });
            else
                stmts.AddRange(new[] { "global x", "x = 3", "reset()", "print(x)" });
        }
        else
        {
            stmts.Add($"x: int | None = {initial}");
            if (narrowing == N6Narrowing.Store)
                stmts.Add("x = 3");
            stmts.AddRange(new[] { "def reset() -> None:", "    nonlocal x", "    x = None" });
            if (narrowing == N6Narrowing.IsNotNone)
                stmts.AddRange(new[] { "if x is not None:", "    reset()", "    print(x)" });
            else
                stmts.AddRange(new[] { "reset()", "print(x)" });
        }
        var (host, call) = Host(holder, stmts);
        lines.AddRange(host);
        var python = PyOutcome.Ran("None");
        return new NameCell
        {
            Key = CellId("store", "consumer", N6Consumer.Narrowing, $"outer={outer}", narrowing, holder, module ? "global" : "nonlocal"),
            Family = Family.Store,
            Source = Join(lines) + MainBlock(call.ToArray()),
            Tag = SharpyTag.MustRun,
            Model = "None",
            Python = python,
            Rule = "R-TA",
            Target = outer,
            Outer = outer,
            Position = holder,
        };
    }

    /// <summary>consumer × outer × nearer × holder × declaration over the module outers; consumer × order × nearer × holder over the enclosing local; R-TA's
    /// outer × narrowing × holder. The holder is every body of <see cref="N6ConsumerHolders"/>: the consumer is a nested def in it either way.</summary>
    private static IEnumerable<NameCell> N6ConsumerCells()
    {
        var holders = N6ConsumerHolders().ToList();
        foreach (var consumer in N6ModuleConsumers)
            foreach (var outer in N6ConsumerModuleOuters)
                foreach (var nearer in N6ModuleNearers)
                    foreach (var holder in holders)
                        foreach (var declared in new[] { false, true })
                            if (N6ConsumerCellIsGenerated(consumer, nearer, holder, declared))
                                yield return N6ModuleConsumerCell(consumer, outer, nearer, holder, declared);
        foreach (var consumer in N6EnclosingConsumers)
            foreach (var (order, nearer) in new[]
                     {
                         (N6BindingOrder.BoundBefore, N6Nearer.None), (N6BindingOrder.BoundAfter, N6Nearer.None), (N6BindingOrder.BoundBefore, N6Nearer.LaterLocal),
                     })
                foreach (var holder in holders)
                    yield return N6EnclosingConsumerCell(consumer, order, nearer, holder);
        foreach (var outer in new[] { BindingKind.ModuleVar, BindingKind.ModuleProperty, BindingKind.EnclosingLocal })
            foreach (var narrowing in Enum.GetValues<N6Narrowing>())
                foreach (var holder in holders)
                    yield return N6NarrowingCell(outer, narrowing, holder);
    }

    // ------------------------------------------------------------------------------------------- //
    // R-SY: a store that no function hosts (#2151 comment 7398519361)
    // ------------------------------------------------------------------------------------------- //

    private const string NotAHostOfAStore = "a type position: no expression is evaluated there that could hold a store";

    /// <summary>The positions <see cref="NameResolutionRosters.StoreBodies"/> does not hold, by what a store from each would be: a type body's initializer and an
    /// enum member's value are R-SY's (generated, with the nestings a type body's initializer admits); the rest are out with their reason. With StoreBodies this
    /// is total over <see cref="ReadPosition"/>.</summary>
    internal static readonly IReadOnlyDictionary<ReadPosition, RosterEntry<Nesting>> TypeBodyStoreHosts = Roster.Map(
        (ReadPosition.StaticInitializer, Roster.To(Nesting.Direct, Nesting.ComprehensionIterable, Nesting.ComprehensionElement, Nesting.Lambda)),
        (ReadPosition.InstanceFieldInitializer, Roster.To(Nesting.Direct, Nesting.ComprehensionIterable, Nesting.ComprehensionElement, Nesting.Lambda)),
        (ReadPosition.DataclassFieldInitializer, Roster.To(Nesting.Direct)),
        (ReadPosition.DataclassInitFieldInitializer, Roster.To(Nesting.Direct)),
        (ReadPosition.StructFieldInitializer, Roster.To(Nesting.Direct)),
        (ReadPosition.StructInitFieldInitializer, Roster.To(Nesting.Direct)),
        (ReadPosition.ConstInitializer, Roster.To(Nesting.Direct)),
        (ReadPosition.StaticPropertyDefault, Roster.To(Nesting.Direct)),
        (ReadPosition.InstancePropertyDefault, Roster.To(Nesting.Direct)),
        (ReadPosition.ParameterDefault, Roster.To(Nesting.Direct)),
        (ReadPosition.EnumMemberValue, Roster.To(Nesting.Direct)),
        (ReadPosition.ComprehensionIterable, Roster.Out<Nesting>(ExcludedAxis.NotAKind, "a Block nesting, not a host: the nesting axis of the two field initializers generates it")),
        (ReadPosition.ComprehensionElement, Roster.Out<Nesting>(ExcludedAxis.NotAKind, "a Block nesting, not a host: the nesting axis of the two field initializers generates it")),
        (ReadPosition.ModuleInitializer, Roster.Out<Nesting>(ExcludedAxis.NotAKind,
            "a walrus at a module initializer is #1974's (P21b; charter row 6c⁶‴′, #2457 cell 5): module level holds declarations only (R-SR)")),
        (ReadPosition.ModulePropertyInitializer, Roster.Out<Nesting>(ExcludedAxis.NotAKind,
            "a module property's initializer is a module initializer: #1974's, as ModuleInitializer")),
        (ReadPosition.TypeAliasTarget, Roster.Out<Nesting>(ExcludedAxis.NotAKind, NotAHostOfAStore)),
        (ReadPosition.BaseList, Roster.Out<Nesting>(ExcludedAxis.NotAKind, NotAHostOfAStore)));

    /// <summary>The module bindings a type-body store targets: R-SY names a module variable; a property is a module binding (N7).</summary>
    private static readonly BindingKind[] TypeBodyStoreTargets = { BindingKind.ModuleVar, BindingKind.ModuleProperty };

    /// <summary>Where a walrus sits in a field initializer of the two hosts with a nesting axis, and how <c>main</c> reads the field.</summary>
    private static Placed PlaceTypeBodyStore(ReadPosition p, Nesting nesting, string e)
    {
        if (p == ReadPosition.InstanceFieldInitializer && nesting != Nesting.Direct)
            return nesting switch
            {
                Nesting.ComprehensionIterable => new(new[] { $"r: list[int] = [v0 for v0 in [{e}]]" }, "H().r[0]"),
                Nesting.ComprehensionElement => new(new[] { $"r: list[int] = [{e} for v0 in [1]]" }, "H().r[0]"),
                Nesting.Lambda => new(new[] { $"r: () -> int = lambda: {e}" }, "H().r()"),
                _ => throw new ArgumentOutOfRangeException(nameof(nesting)),
            };
        return PlaceInClass(p, nesting, e);
    }

    /// <summary>R-SY (the owner, 2026-12-04: "all your recs"): a walrus in a type body's initializer that stores a module binding is refused: no function hosts
    /// the store, so none can declare <c>global</c>. In a lambda the store is the lambda's, which cannot declare either: N6's refusal. python binds a class
    /// attribute (or the lambda's own local) and leaves the module binding at 5; in a comprehension in a class body python refuses the walrus itself.</summary>
    private static NameCell TypeBodyStoreCell(ReadPosition p, Nesting nesting, BindingKind target)
    {
        const string e = "(x := 15)";
        string moduleDecl = target == BindingKind.ModuleProperty ? "property x: int = 5" : "x: int = 5";
        List<string> lines;
        string access;
        string[]? setup = null;
        if (p == ReadPosition.EnumMemberValue)
        {
            var (enumLines, enumAccess) = PlaceAtModule(p, nesting, e);
            lines = new List<string> { moduleDecl };
            lines.AddRange(enumLines);
            access = enumAccess;
        }
        else
        {
            var placed = PlaceTypeBodyStore(p, nesting, e);
            lines = new List<string> { moduleDecl, HostHeader(p) };
            lines.AddRange(Indent(placed.Members));
            access = placed.Access;
            setup = placed.Setup;
        }
        var main = (setup ?? Array.Empty<string>()).Concat(new[] { $"print({access})", "print(x)" }).ToArray();
        var python = nesting switch
        {
            Nesting.ComprehensionIterable => new PyOutcome(PyKind.SyntaxError, NameResolutionRosters.WalrusIterableRefusal),
            Nesting.ComprehensionElement => new PyOutcome(PyKind.SyntaxError, NameResolutionRosters.WalrusClassBodyRefusal),
            _ => PyOutcome.Ran(JoinOut(15, 5)),
        };
        var expected = Refuse(python, nesting == Nesting.Lambda ? "N6" : "R-SY");
        return new NameCell
        {
            Key = CellId("store", "type-body-store", p, nesting == Nesting.Direct ? null : nesting, $"outer={target}"),
            Family = Family.Store,
            Source = Join(lines) + MainBlock(main),
            Tag = expected.Tag,
            Model = expected.Model,
            Python = expected.Python,
            Rule = expected.Rule,
            Target = target,
            Outer = target,
            Position = p,
            Form = StoreForm.Walrus,
        };
    }

    private static IEnumerable<NameCell> TypeBodyStoreCells()
    {
        foreach (var (p, entry) in TypeBodyStoreHosts.Where(e => e.Value.Excluded == null).OrderBy(e => e.Key))
            foreach (var nesting in entry.Image)
                foreach (var target in TypeBodyStoreTargets)
                    yield return TypeBodyStoreCell(p, nesting, target);
    }

    // ------------------------------------------------------------------------------------------- //
    // Totality
    // ------------------------------------------------------------------------------------------- //

    /// <summary>
    /// The consumer axis is the closed literal set the charter names (§3.20m′), each value generated or out with its reason, and the pool holds the whole product,
    /// written here from literals and never from the cell builder: each id with its tag and rule. Under the declaration the consumer acts on the declared binding
    /// (N6, must-run) past every nearer binding; the undeclared read and call are the positive control, where the nearer binding answers (N1-innermost), or
    /// python's NameError over an unassigned local (N5). A property is no <c>out</c> argument (kind:SPY0389). R-SZ's order cells refuse the declaration; R-TA's
    /// narrowing cells print None. The count is a literal.
    /// </summary>
    [Fact]
    public void N6Consumers_ThePoolHoldsTheWholeProduct()
    {
        var problems = Roster.TotalityProblems("N6Consumers", Enum.GetValues<N6Consumer>(), N6Consumers.Keys).ToList();
        foreach (var (consumer, member) in N6Consumers.Where(e => !e.Value.Generated))
            if (string.IsNullOrWhiteSpace(member.Reason))
                problems.Add($"N6Consumers: {consumer} is out with no reason");
        var generatedConsumers = N6Consumers.Where(e => e.Value.Generated).Select(e => e.Key).ToHashSet();
        foreach (var consumer in generatedConsumers.Where(c => !N6ModuleConsumers.Contains(c) && !N6EnclosingConsumers.Contains(c) && c != N6Consumer.Narrowing))
            problems.Add($"N6Consumers: {consumer} is generated by the roster and no family of this file generates it");

        var pool = GeneratedCells().ToDictionary(c => c.Id, StringComparer.Ordinal);
        var owed = new HashSet<string>(StringComparer.Ordinal);
        void Owe(string id, SharpyTag tag, string rule, string? model = null)
        {
            if (!owed.Add(id))
                problems.Add($"{id} is owed twice");
            if (!pool.TryGetValue(id, out var cell))
                problems.Add($"{id} is owed by the consumer product and is not in the pool");
            else if (cell.Tag != tag || cell.Rule != rule || (model != null && cell.Model != model))
                problems.Add($"{id} is {cell.Tag} under {cell.Rule} modelling '{cell.Model}': the product owes {tag} under {rule}{(model == null ? "" : $" modelling '{model}'")}");
        }

        // Literals, not the rosters again. The holders are every statement body (the owner's Q3 answer, #2424 comment 7421509157); an `in` parameter is
        // held where the signature takes a modified parameter: not a getter (no parameter), a setter's value or an iterator's parameter (no modifier).
        var nearers = new[] { "None", "Local", "OtherTypedLocal", "UnassignedLocal", "LocalDef", "LocalConst", "LocalLet", "InParameter" };
        var holders = new[]
        {
            "FunctionBody", "NestedDefInFunction", "GeneratorBody", "MethodBody", "StaticMethodBody", "InitBody", "AccessorGetBody", "AccessorSetBody",
            "ModuleAccessorBody", "NestedClassMethodBody", "NestedDefInMethod",
        };
        var noInParameter = new[] { "GeneratorBody", "AccessorGetBody", "AccessorSetBody", "ModuleAccessorBody" };
        foreach (var consumer in new[] { "Read", "Call", "Store", "Augmented", "ArgumentAfterStore", "SiblingRead" })
            foreach (var outer in new[] { "ModuleVar", "ModuleProperty" })
                foreach (var nearer in nearers)
                    foreach (var holder in holders)
                    {
                        if (nearer == "InParameter" && noInParameter.Contains(holder))
                            continue;
                        string Id(string mark) => $"store/consumer/{consumer}/outer={outer}/{nearer}/{holder}/{mark}";
                        // The declared half: the declared binding answers, past every nearer binding.
                        if (consumer == "SiblingRead")
                        {
                            if (nearer == "LocalDef")
                                continue;
                            if (nearer == "UnassignedLocal")
                                Owe(Id("global"), SharpyTag.MustRefuse, "N5");
                            else
                                Owe(Id("global"), SharpyTag.MustRun, nearer == "None" ? "N6" : "N1-innermost");
                        }
                        else if (consumer == "ArgumentAfterStore" && outer == "ModuleProperty")
                            Owe(Id("global"), SharpyTag.MustRefuse, "kind:SPY0389");
                        else
                            Owe(Id("global"), SharpyTag.MustRun, "N6", consumer switch
                            {
                                "Read" => "5\n5",
                                "Call" => "2\n2",
                                "Store" or "ArgumentAfterStore" => "15\n15",
                                _ => "7\n7",
                            });
                        // The undeclared half, the positive control: the nearer binding answers.
                        if (consumer == "Read" && nearer != "LocalDef" || consumer == "Call" && nearer is "None" or "Local" or "LocalDef")
                        {
                            if (nearer == "UnassignedLocal")
                                Owe(Id("no-decl"), SharpyTag.MustRefuse, "N5");
                            else
                                Owe(Id("no-decl"), SharpyTag.MustRun, nearer == "None" ? "N1" : "N1-innermost");
                        }
                    }
        foreach (var consumer in new[] { "Read", "Call", "Store", "Augmented", "ArgumentAfterStore" })
            foreach (var holder in holders)
            {
                Owe($"store/consumer/{consumer}/outer=EnclosingLocal/None/BoundBefore/{holder}/nonlocal", SharpyTag.MustRun, "N6");
                Owe($"store/consumer/{consumer}/outer=EnclosingLocal/None/BoundAfter/{holder}/nonlocal", SharpyTag.MustRefuse, "N6-declaration");
                Owe($"store/consumer/{consumer}/outer=EnclosingLocal/LaterLocal/BoundBefore/{holder}/nonlocal", SharpyTag.MustRefuse, "N6-declaration");
            }
        foreach (var (outer, mark) in new[] { ("ModuleVar", "global"), ("ModuleProperty", "global"), ("EnclosingLocal", "nonlocal") })
            foreach (var narrowing in new[] { "IsNotNone", "Store" })
                foreach (var holder in holders)
                    Owe($"store/consumer/Narrowing/outer={outer}/{narrowing}/{holder}/{mark}", SharpyTag.MustRun, "R-TA", "None");

        foreach (var id in pool.Keys.Where(id => id.StartsWith("store/consumer/", StringComparison.Ordinal) && !owed.Contains(id)))
            problems.Add($"{id} is in the pool and the consumer product does not owe it");
        AssertNoProblems(problems, "every consumer of a declared name is generated over every outer, nearer binding, holder and declaration, or is out with its reason");

        generatedConsumers.Should().BeEquivalentTo(new[]
        {
            N6Consumer.Read, N6Consumer.Call, N6Consumer.Store, N6Consumer.Augmented, N6Consumer.ArgumentAfterStore, N6Consumer.SiblingRead, N6Consumer.Narrowing,
        });
        Enum.GetValues<N6Consumer>().Should().HaveCount(11, "a measured literal: the charter's consumers and the four the run cannot judge");
        // Per holder: 6 consumers × 2 outers × 8 nearers declared, less SiblingRead × LocalDef; the undeclared Read (7 nearers) and Call (3); the enclosing
        // local (5 × 3) and the narrowing (3 × 2). Four holders hold no `in` parameter: one nearer fewer, declared (6 × 2) and as the undeclared Read (2).
        owed.Should().HaveCount(
            11 * (6 * 2 * 8 - 2 /* SiblingRead × LocalDef */ + 2 * 7 /* undeclared Read */ + 2 * 3 /* undeclared Call */ + 5 * 3 /* enclosing */ + 3 * 2 /* narrowing */)
            - 4 * (6 * 2 + 2) /* no `in` parameter */);
    }

    /// <summary>
    /// R-SY's hosts: <see cref="TypeBodyStoreHosts"/> and the store axis's <see cref="NameResolutionRosters.StoreBodies"/> partition <see cref="ReadPosition"/>, every
    /// position a store can come from is generated or out with its reason, and the pool holds host × nesting × target, written here from literals: R-SY's refusal,
    /// or N6's in a lambda. The count is a literal.
    /// </summary>
    [Fact]
    public void TypeBodyStoreHosts_AreTotalOverTheReadPositions()
    {
        var problems = Roster.TotalityProblems("TypeBodyStoreHosts",
            Enum.GetValues<ReadPosition>().Except(NameResolutionRosters.StoreBodies.Keys), TypeBodyStoreHosts.Keys).ToList();
        problems.AddRange(Roster.ShapeProblems(TypeBodyStoreHosts));
        foreach (var p in NameResolutionRosters.StoreBodies.Keys.Intersect(TypeBodyStoreHosts.Keys))
            problems.Add($"TypeBodyStoreHosts: {p} is a body of the store axis too");

        var pool = GeneratedCells().ToDictionary(c => c.Id, StringComparer.Ordinal);
        var owed = new HashSet<string>(StringComparer.Ordinal);
        var nested = new[] { "StaticInitializer", "InstanceFieldInitializer" };
        var direct = new[]
        {
            "StaticInitializer", "InstanceFieldInitializer", "DataclassFieldInitializer", "DataclassInitFieldInitializer", "StructFieldInitializer",
            "StructInitFieldInitializer", "ConstInitializer", "StaticPropertyDefault", "InstancePropertyDefault", "ParameterDefault", "EnumMemberValue",
        };
        var ids = direct.Select(p => (Id: $"store/type-body-store/{p}", Rule: "R-SY"))
            .Concat(nested.SelectMany(p => new[]
            {
                (Id: $"store/type-body-store/{p}/ComprehensionIterable", Rule: "R-SY"),
                (Id: $"store/type-body-store/{p}/ComprehensionElement", Rule: "R-SY"),
                (Id: $"store/type-body-store/{p}/Lambda", Rule: "N6"),
            }));
        foreach (var (stem, rule) in ids)
            foreach (var target in new[] { "ModuleVar", "ModuleProperty" })
            {
                var id = $"{stem}/outer={target}";
                owed.Add(id);
                if (!pool.TryGetValue(id, out var cell))
                    problems.Add($"{id} is owed by R-SY's hosts and is not in the pool");
                else if (cell.Tag != SharpyTag.MustRefuse || cell.Rule != rule)
                    problems.Add($"{id} is {cell.Tag} under {cell.Rule}: the host owes MustRefuse under {rule}");
            }
        foreach (var id in pool.Keys.Where(id => id.StartsWith("store/type-body-store/", StringComparison.Ordinal) && !owed.Contains(id)))
            problems.Add($"{id} is in the pool and no host of R-SY owes it");
        AssertNoProblems(problems, "every position a store can come from is a store body, an initializer R-SY refuses, or out with its reason");

        TypeBodyStoreHosts.Where(e => e.Value.Excluded != null).Select(e => e.Key).Should().BeEquivalentTo(new[]
        {
            ReadPosition.ComprehensionIterable, ReadPosition.ComprehensionElement, ReadPosition.ModuleInitializer,
            ReadPosition.ModulePropertyInitializer, ReadPosition.TypeAliasTarget, ReadPosition.BaseList,
        });
        owed.Should().HaveCount((11 + 2 * 3) * 2);
    }
}
