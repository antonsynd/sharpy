using System.Collections.Immutable;
using ScopeKind = Sharpy.Compiler.Semantic.SymbolTable.ScopeKind;

namespace Sharpy.Compiler.Tests.Conformance;

/// <summary>P77b's generated axes (D2's table): each reads its roster, and <see cref="AxisFedFailures"/> computes from the same roster the
/// cells the generator owes, so a value left out here is red and never a smaller pool.</summary>
public partial class NameResolutionDifferentialTests
{
    private static IEnumerable<string> AxisFedFailures(IReadOnlyList<NameCell> pool)
    {
        var axisCells = pool.Where(c => c.AxisCell != null).Select(c => c.AxisCell!).ToHashSet(StringComparer.Ordinal);
        var failures = new List<string>();
        failures.AddRange(ComprehensionFedFailures(axisCells));
        failures.AddRange(ComprehensionReadPlaceFailures(pool).Failures);
        failures.AddRange(CycleFedFailures(axisCells));
        failures.AddRange(OrderObservationFedFailures(axisCells));
        failures.AddRange(ReadTimingFedFailures(pool, axisCells));
        failures.AddRange(LetInFedFailures(axisCells));
        failures.AddRange(LoopBodyFedFailures(axisCells));
        failures.AddRange(DeclaringRelationFedFailures(pool, axisCells));
        failures.AddRange(TypePositionSpellingFedFailures(axisCells));
        failures.AddRange(DeclarationShapeFedFailures(pool));
        failures.AddRange(StructHostFedFailures(axisCells));
        failures.AddRange(AttributeStoreFedFailures(axisCells));
        failures.AddRange(AugmentedInitFedFailures(axisCells));
        failures.AddRange(TypeMemberShapeFedFailures(axisCells));
        return failures;
    }

    // ------------------------------------------------------------------------------------------- //
    // Axis 1: comprehension kind × clause × slot
    // ------------------------------------------------------------------------------------------- //

    /// <summary>A second <c>for</c>'s iterable: the same AST slot as the first's, and on the other side of python's scope rule.</summary>
    private const string SecondIterable = "IterableSecond";

    private static string ComprehensionAnnotation(string family) => family switch
    {
        "list-comprehension" => "list[int]",
        "set-comprehension" => "set[int]",
        "generator-expression" => "Iterator[int]",
        "dict-comprehension" or "dict-spread-comprehension" => "dict[int, int]",
        _ => throw new ArgumentOutOfRangeException(nameof(family), family, "not a comprehension family"),
    };

    /// <summary>The comprehension's text. CPython before 3.15 refuses a dict unpacking in a comprehension (PEP 798 admits it), so the
    /// twin of <c>{**{k: v} for …}</c> stays the <c>{k: v for …}</c> it means and runs on every minor the oracle locator admits.</summary>
    private static string ComprehensionText(string family, string element, string key, string value, string clauses, bool twin = false) => family switch
    {
        "list-comprehension" => $"[{element} {clauses}]",
        "set-comprehension" => $"{{{element} {clauses}}}",
        "generator-expression" => $"({element} {clauses})",
        "dict-comprehension" => $"{{{key}: {value} {clauses}}}",
        "dict-spread-comprehension" => twin ? $"{{{key}: {value} {clauses}}}" : $"{{**{{{key}: {value}}} {clauses}}}",
        _ => throw new ArgumentOutOfRangeException(nameof(family), family, "not a comprehension family"),
    };

    /// <summary>The slots of one kind × clause shape a name sits in, read from the slot roster: the node's own, the iterable, and the
    /// clause's own where the shape has that clause.</summary>
    private static IEnumerable<string> ComprehensionReadSlots(Type node, ComprehensionClauseShape shape)
    {
        foreach (var slot in NameResolutionRosters.ComprehensionSlots.Where(e => e.Key.StartsWith(node.Name + ".", StringComparison.Ordinal)).SelectMany(e => e.Value.Image))
            yield return slot.ToString();
        yield return ComprehensionSlot.Iterable.ToString();
        if (shape == ComprehensionClauseShape.SecondFor)
            yield return SecondIterable;
        if (shape == ComprehensionClauseShape.IfClause)
            yield return ComprehensionSlot.Condition.ToString();
    }

    private static string ComprehensionReadKey(string family, ComprehensionClauseShape shape, string slot, ComprehensionNesting nesting, Order order)
        => $"comprehension-read: {family} × {shape} × {slot} × {nesting} × {order}";

    private static string ComprehensionTargetKey(string family, ComprehensionClauseShape shape, BindingKind outer)
        => $"comprehension-target: {family} × {shape} × {outer}";

    private static string ComprehensionWalrusKey(string family, ComprehensionClauseShape shape, ComprehensionSlot slot, BindingKind outer)
        => $"comprehension-walrus: {family} × {shape} × {slot} × {outer}";

    /// <summary>The walrus slots of one kind × shape: its slots the roster generates at a function body. A condition exists on the if shape alone.</summary>
    private static IEnumerable<ComprehensionSlot> ComprehensionWalrusSlots(Type node, ComprehensionClauseShape shape)
    {
        var own = NameResolutionRosters.ComprehensionSlots.Where(e => e.Key.StartsWith(node.Name + ".", StringComparison.Ordinal)).SelectMany(e => e.Value.Image);
        var slots = shape == ComprehensionClauseShape.IfClause ? own.Append(ComprehensionSlot.Condition) : own;
        return slots.Where(s => NameResolutionRosters.ComprehensionWalrus[NameResolutionRosters.WalrusKey(s, ComprehensionNesting.FunctionBody)].Generated);
    }

    private static readonly BindingKind[] ComprehensionOuters = { BindingKind.None, BindingKind.ModuleVar };

    private static IEnumerable<NameCell> ComprehensionCells()
    {
        var shapes = Roster.ImageOf(NameResolutionRosters.ComprehensionClauses).ToArray();
        foreach (var (family, entry) in NameResolutionRosters.ComprehensionKinds)
        {
            var node = entry.Image[0];
            foreach (var shape in shapes)
            {
                foreach (var slot in ComprehensionReadSlots(node, shape))
                    foreach (var nesting in Enum.GetValues<ComprehensionNesting>())
                        foreach (var order in new[] { Order.Earlier, Order.Later })
                            yield return ComprehensionReadCell(family, shape, slot, nesting, order);

                foreach (var outer in ComprehensionOuters)
                {
                    yield return ComprehensionTargetCell(family, shape, outer);
                    foreach (var slot in ComprehensionWalrusSlots(node, shape))
                        yield return ComprehensionWalrusCell(family, shape, slot, outer);
                }
            }
        }
    }

    /// <summary>A read of module <c>x</c> (value 5) at one slot, in a program that prints 5 only if that slot read <c>x</c>.</summary>
    private static NameCell ComprehensionReadCell(string family, ComprehensionClauseShape shape, string slot, ComprehensionNesting nesting, Order order)
    {
        const string X = "x";
        var first = slot == nameof(ComprehensionSlot.Iterable);
        var second = slot == SecondIterable;
        var condition = slot == nameof(ComprehensionSlot.Condition);

        // A condition reads x by selecting x's value out of the iterable: any other binding selects nothing.
        var firstIterable = first ? $"[{X}]" : condition ? "[1, 5]" : "[1]";
        var clauses = shape switch
        {
            ComprehensionClauseShape.OneFor => $"for v0 in {firstIterable}",
            ComprehensionClauseShape.SecondFor => $"for v0 in {firstIterable} for v1 in {(second ? $"[{X}]" : "[2]")}",
            ComprehensionClauseShape.IfClause => $"for v0 in {firstIterable} if {(condition ? $"v0 == {X}" : "v0 > 0")}",
            _ => throw new ArgumentOutOfRangeException(nameof(shape)),
        };
        var variable = second ? "v1" : "v0";

        var element = slot == nameof(ComprehensionSlot.Element) ? X : variable;
        var keySlot = slot == nameof(ComprehensionSlot.Key);
        var valueSlot = slot is nameof(ComprehensionSlot.Value) or nameof(ComprehensionSlot.Spread);
        var key = keySlot ? X : valueSlot ? "1" : variable;
        var value = valueSlot ? X : keySlot ? "1" : variable;

        string Read(string received) => family switch
        {
            "list-comprehension" => $"{received}[0]",
            _ when valueSlot => $"{received}[1]",
            _ => $"[w0 for w0 in {received}][0]",
        };

        string Program(bool twin)
        {
            var text = ComprehensionText(family, element, key, value, clauses, twin);
            var annotation = ComprehensionAnnotation(family);
            List<string> reader;
            string print;
            if (nesting == ComprehensionNesting.FunctionBody)
            {
                reader = new List<string> { "def r() -> int:", $"    c0: {annotation} = {text}", $"    return {Read("c0")}" };
                print = "r()";
            }
            else
            {
                reader = new List<string> { "class H:", "    @static", $"    c0: {annotation} = {text}" };
                print = Read("H.c0");
            }

            var decl = new[] { "x: int = 5" };
            var lines = order == Order.Earlier ? decl.Concat(reader) : reader.Concat(decl);
            return Join(lines) + MainBlock($"print({print})");
        }

        // A generator expression evaluates its first iterable where it is written and every other slot when it is iterated, here in main.
        var lazy = family == "generator-expression" && !first;
        var python = nesting == ComprehensionNesting.StaticInitializer && order == Order.Later && !lazy ? PyOutcome.Name(X) : PyOutcome.Ran(5);
        var expected = Run(python, 5, first ? "N1" : "N1-nesting");
        return new NameCell
        {
            Key = CellId("read", "comprehension", family, shape, slot, nesting, order),
            Family = Family.Read,
            Source = Program(twin: false),
            TwinSource = family == "dict-spread-comprehension" ? Program(twin: true) : null,
            Tag = expected.Tag,
            Model = expected.Model,
            Python = expected.Python,
            Rule = expected.Rule,
            Target = BindingKind.ModuleVar,
            Outer = BindingKind.None,
            Position = first ? ReadPosition.ComprehensionIterable : ReadPosition.ComprehensionElement,
            AxisCell = ComprehensionReadKey(family, shape, slot, nesting, order),
        };
    }

    /// <summary>The clauses whose target is <c>x</c>, one text per clause shape: the first <c>for</c>'s, a second <c>for</c>'s, and one an <c>if</c> reads.</summary>
    private static string ComprehensionTargetClauses(ComprehensionClauseShape shape) => shape switch
    {
        ComprehensionClauseShape.OneFor => "for x in [1, 2]",
        ComprehensionClauseShape.SecondFor => "for v0 in [1] for x in [1, 2]",
        ComprehensionClauseShape.IfClause => "for x in [1, 2] if x > 0",
        _ => throw new ArgumentOutOfRangeException(nameof(shape)),
    };

    /// <summary>The comprehension's own target read after its bracket: a fresh binding of the bracket, in both languages.</summary>
    private static NameCell ComprehensionTargetCell(string family, ComprehensionClauseShape shape, BindingKind outer)
    {
        var clauses = ComprehensionTargetClauses(shape);
        var e = outer == BindingKind.None ? Refuse(PyOutcome.Name("x"), "N5") : Run(ValueOf(outer), "N1");
        NameCell Program(bool twin) => LocalProgram(
            CellId("local", "comprehension-target", family, shape, $"outer={outer}"),
            BindingKind.Inner, outer, ReadPosition.FunctionBody,
            new[] { $"c0: {ComprehensionAnnotation(family)} = {ComprehensionText(family, "x", "x", "x", clauses, twin)}", "print(x)" },
            e, null, ReadName.Plain, LocalTarget.Comprehension);
        return Program(twin: false) with
        {
            TwinSource = family == "dict-spread-comprehension" ? Program(twin: true).Source : null,
            AxisCell = ComprehensionTargetKey(family, shape, outer),
        };
    }

    /// <summary>A walrus at one slot. Sharpy binds it in the comprehension's scope and python in the function's (the ledger's
    /// <c>walrus-in-comprehension-scope</c>), so the later read names the outer, or nothing.</summary>
    private static NameCell ComprehensionWalrusCell(string family, ComprehensionClauseShape shape, ComprehensionSlot slot, BindingKind outer)
    {
        const string Walrus = "(x := v0 * 2)";
        var clauses = shape switch
        {
            ComprehensionClauseShape.OneFor => "for v0 in [3]",
            ComprehensionClauseShape.SecondFor => "for v0 in [3] for v1 in [2]",
            ComprehensionClauseShape.IfClause => $"for v0 in [3] if {(slot == ComprehensionSlot.Condition ? Walrus + " > 0" : "v0 > 0")}",
            _ => throw new ArgumentOutOfRangeException(nameof(shape)),
        };
        var element = slot == ComprehensionSlot.Element ? Walrus : "v0";
        var valueSlot = slot is ComprehensionSlot.Value or ComprehensionSlot.Spread;
        var key = slot == ComprehensionSlot.Key ? Walrus : valueSlot ? "1" : "v0";
        var value = valueSlot ? Walrus : slot == ComprehensionSlot.Key ? "1" : "v0";

        string Program(bool twin)
        {
            var stmts = new List<string> { $"c0: {ComprehensionAnnotation(family)} = {ComprehensionText(family, element, key, value, clauses, twin)}" };
            if (family == "generator-expression")
                stmts.Add("c1: list[int] = [w0 for w0 in c0]");
            stmts.Add("print(x)");
            var (host, call) = Host(ReadPosition.FunctionBody, stmts);
            var lines = outer == BindingKind.ModuleVar ? new[] { "x: int = 5" }.Concat(host) : host;
            return Join(lines) + MainBlock(call.ToArray());
        }

        var moduleOuter = outer == BindingKind.ModuleVar;
        return new NameCell
        {
            Key = CellId("store", "walrus-in-comprehension", family, shape, slot, $"outer={outer}"),
            Family = Family.Store,
            Source = Program(twin: false),
            TwinSource = family == "dict-spread-comprehension" ? Program(twin: true) : null,
            Tag = SharpyTag.MustRefuse,
            Python = PyOutcome.Ran(6),
            // The owner's ruling (2026-11-06, option A): a comprehension's walrus is fresh, so a later read of the outer name would print what python does not. Refused, as S2 refuses a loop target.
            Rule = moduleOuter ? "S2-walrus" : "N5",
            Deviation = "walrus-in-comprehension-scope",
            Target = outer,
            Outer = outer,
            Position = ReadPosition.ComprehensionElement,
            Form = StoreForm.Walrus,
            AxisCell = ComprehensionWalrusKey(family, shape, slot, outer),
        };
    }

    private static IEnumerable<string> ComprehensionFedFailures(IReadOnlySet<string> axisCells)
    {
        foreach (var (family, entry) in NameResolutionRosters.ComprehensionKinds)
        {
            foreach (var shape in Roster.ImageOf(NameResolutionRosters.ComprehensionClauses))
            {
                foreach (var slot in ComprehensionReadSlots(entry.Image[0], shape))
                    foreach (var nesting in Enum.GetValues<ComprehensionNesting>())
                        foreach (var order in new[] { Order.Earlier, Order.Later })
                            if (!axisCells.Contains(ComprehensionReadKey(family, shape, slot, nesting, order)))
                                yield return $"ComprehensionKinds {family} × {shape} × {slot} × {nesting} × {order} has no READ cell";
                foreach (var outer in ComprehensionOuters)
                {
                    if (!axisCells.Contains(ComprehensionTargetKey(family, shape, outer)))
                        yield return $"ComprehensionKinds {family} × {shape} × outer {outer} has no target cell";
                    foreach (var slot in ComprehensionWalrusSlots(entry.Image[0], shape))
                        if (!axisCells.Contains(ComprehensionWalrusKey(family, shape, slot, outer)))
                            yield return $"ComprehensionWalrus {family} × {shape} × {slot} × outer {outer} has no walrus cell";
                }
            }
        }
    }

    // ------------------------------------------------------------------------------------------- //
    // Axis 2: N3 cycle × route
    // ------------------------------------------------------------------------------------------- //

    private static IEnumerable<BindingKind> CycleEndpointsIn(ImmutableArray<BindingKind> group)
        => group.Where(k => NameResolutionRosters.CycleEndpoints[k].Generated);

    /// <summary>The (first declared, second declared) endpoints of one route. Self: one endpoint, a module value when it is read bare and a type's otherwise.</summary>
    private static IEnumerable<(BindingKind A, BindingKind B)> CycleEndpointPairs(Spelling spelling, CyclePair pair)
    {
        var module = CycleEndpointsIn(NameResolutionRosters.ModuleLevelKinds);
        var type = CycleEndpointsIn(NameResolutionRosters.TypeLevelKinds);
        return pair switch
        {
            CyclePair.ModuleModule => module.SelectMany(a => module.Select(b => (a, b))),
            CyclePair.ModuleType => module.SelectMany(a => type.Select(b => (a, b))),
            CyclePair.TypeModule => type.SelectMany(a => module.Select(b => (a, b))),
            CyclePair.TypeOtherType => type.SelectMany(a => type.Select(b => (a, b))),
            CyclePair.SelfThroughDef => (spelling == Spelling.Bare ? module : type).Select(a => (a, a)),
            _ => throw new ArgumentOutOfRangeException(nameof(pair)),
        };
    }

    /// <summary>A direct self read is READ's <c>Order.Self</c>, and <c>self</c> at an initializer does not exist: a method is the only way to it, so both are through a def.</summary>
    private static CycleThrough[] CycleThroughFor(Spelling spelling, CyclePair pair)
        => spelling == Spelling.SelfDot || pair == CyclePair.SelfThroughDef
            ? new[] { CycleThrough.ThroughDef }
            : Enum.GetValues<CycleThrough>();

    private static string CycleKey(Spelling spelling, CyclePair pair, CycleThrough through, BindingKind a, BindingKind b)
        => $"cycle: {spelling} × {pair} × {through} × {a} × {b}";

    private static IEnumerable<NameCell> CycleCells()
    {
        foreach (var spelling in Enum.GetValues<Spelling>())
            foreach (var pair in Enum.GetValues<CyclePair>())
            {
                if (!NameResolutionRosters.CycleRoutes[NameResolutionRosters.CycleRouteKey(spelling, pair)].Generated)
                    continue;
                foreach (var through in CycleThroughFor(spelling, pair))
                    foreach (var (a, b) in CycleEndpointPairs(spelling, pair))
                        yield return CycleCell(spelling, pair, through, a, b);
            }
    }

    private static List<string> CycleEndpointDecl(BindingKind kind, string name, string init)
    {
        var n = new ReadName(name, "", "", null);
        return IsModuleLevel(kind) ? ModuleDecl(kind, n, init) : MemberDecl(kind, n, init);
    }

    private static ReadPosition CycleEndpointPosition(BindingKind kind) => kind switch
    {
        BindingKind.ModuleVar or BindingKind.ModuleComputedConst => ReadPosition.ModuleInitializer,
        BindingKind.ModuleProperty => ReadPosition.ModulePropertyInitializer,
        BindingKind.StaticField => ReadPosition.StaticInitializer,
        BindingKind.StaticProperty => ReadPosition.StaticPropertyDefault,
        BindingKind.ClassComputedConst => ReadPosition.ConstInitializer,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "not a cycle endpoint"),
    };

    /// <summary>The cycle's program: <c>a</c>, declared first, reads <c>b</c>, and <c>b</c> reads <c>a</c>. Through a def, <c>a</c>'s read goes through a
    /// helper above both. Python stops at the first name its top-to-bottom load cannot read, and N3 says Sharpy never prints a default for it.</summary>
    private static NameCell CycleCell(Spelling spelling, CyclePair pair, CycleThrough through, BindingKind a, BindingKind b)
    {
        // The read of a type's member under this route, and the python name it stops on.
        (string Read, string PythonName, string[] Method) TypeRead(string type, string alias, string member) => spelling switch
        {
            Spelling.Qualified => ($"{type}.{member}", type, Array.Empty<string>()),
            Spelling.Alias => ($"{alias}.{member}", alias, Array.Empty<string>()),
            Spelling.SelfDot => ($"{type}().get0()", type, new[] { "def get0(self) -> int:", $"    return self.{member}" }),
            _ => throw new ArgumentOutOfRangeException(nameof(spelling), spelling, "no type read"),
        };

        // SelfDot's read is already through a method: the helper would be a second hop of the same thing.
        var helperNeeded = through == CycleThrough.ThroughDef && spelling != Spelling.SelfDot;
        var lines = new List<string>();
        void Helper(string read)
        {
            if (helperNeeded)
                lines.AddRange(new[] { "def get() -> int:", $"    return {read}" });
        }
        string AInit(string read) => helperNeeded ? "get()" : read;

        string print;
        string python;
        switch (pair)
        {
            case CyclePair.ModuleModule:
                Helper("b");
                lines.AddRange(CycleEndpointDecl(a, "a", AInit("b")));
                lines.AddRange(CycleEndpointDecl(b, "b", "a"));
                print = "a";
                python = "b";
                break;
            case CyclePair.ModuleType:
                {
                    var (read, name, method) = TypeRead("H", "A", "b");
                    Helper(read);
                    lines.AddRange(CycleEndpointDecl(a, "a", AInit(read)));
                    lines.Add("class H:");
                    lines.AddRange(Indent(CycleEndpointDecl(b, "b", "a").Concat(method)));
                    if (spelling == Spelling.Alias)
                        lines.Add("type A = H");
                    print = "a";
                    python = name;
                    break;
                }
            case CyclePair.TypeModule:
                {
                    var (read, _, method) = TypeRead("H", "A", "a");
                    Helper("b");
                    lines.Add("class H:");
                    lines.AddRange(Indent(CycleEndpointDecl(a, "a", AInit("b")).Concat(method)));
                    lines.AddRange(CycleEndpointDecl(b, "b", read));
                    if (spelling == Spelling.Alias)
                        lines.Add("type A = H");
                    print = "H.a";
                    python = "b";
                    break;
                }
            case CyclePair.TypeOtherType:
                {
                    var (readB, name, methodB) = TypeRead("J", "B", "b");
                    var readA = spelling == Spelling.Alias ? "A.a" : "H.a";
                    Helper(readB);
                    lines.Add("class H:");
                    lines.AddRange(Indent(CycleEndpointDecl(a, "a", AInit(readB))));
                    lines.Add("class J:");
                    lines.AddRange(Indent(CycleEndpointDecl(b, "b", readA).Concat(methodB)));
                    if (spelling == Spelling.Alias)
                        lines.AddRange(new[] { "type A = H", "type B = J" });
                    print = "H.a";
                    python = name;
                    break;
                }
            case CyclePair.SelfThroughDef when spelling == Spelling.Bare:
                Helper("a");
                lines.AddRange(CycleEndpointDecl(a, "a", "get()"));
                print = "a";
                python = "a";
                break;
            case CyclePair.SelfThroughDef:
                {
                    var (read, name, method) = TypeRead("H", "A", "a");
                    Helper(read);
                    lines.Add("class H:");
                    lines.AddRange(Indent(CycleEndpointDecl(a, "a", helperNeeded ? "get()" : read).Concat(method)));
                    if (spelling == Spelling.Alias)
                        lines.Add("type A = H");
                    print = "H.a";
                    python = name;
                    break;
                }
            default:
                throw new ArgumentOutOfRangeException(nameof(pair));
        }

        var expected = Cycle(PyOutcome.Name(python), "N3-cycle");
        return new NameCell
        {
            Key = CellId("read", "cycle", spelling, pair, through, a, b),
            Family = Family.Read,
            Source = Join(lines) + MainBlock($"print({print})"),
            Tag = expected.Tag,
            Python = expected.Python,
            Rule = expected.Rule,
            Target = a,
            Outer = BindingKind.None,
            Position = CycleEndpointPosition(a),
            AxisCell = CycleKey(spelling, pair, through, a, b),
        };
    }

    private static IEnumerable<string> CycleFedFailures(IReadOnlySet<string> axisCells)
    {
        foreach (var (spelling, pair) in Enum.GetValues<Spelling>().SelectMany(s => Enum.GetValues<CyclePair>().Select(p => (s, p))))
        {
            if (!NameResolutionRosters.CycleRoutes.TryGetValue(NameResolutionRosters.CycleRouteKey(spelling, pair), out var member) || !member.Generated)
                continue;
            foreach (var through in CycleThroughFor(spelling, pair))
                foreach (var (a, b) in CycleEndpointPairs(spelling, pair))
                    if (!axisCells.Contains(CycleKey(spelling, pair, through, a, b)))
                        yield return $"CycleRoutes {spelling} × {pair} × {through} × {a} × {b} has no cell";
        }

        foreach (var kind in NameResolutionRosters.CycleEndpoints.Where(e => e.Value.Generated).Select(e => e.Key))
            if (!axisCells.Any(c => c.StartsWith("cycle: ", StringComparison.Ordinal) && c.Contains($" × {kind}", StringComparison.Ordinal)))
                yield return $"CycleEndpoints {kind} is generated by the roster and has no cycle cell";
    }

    // ------------------------------------------------------------------------------------------- //
    // Axis 3: the order observation
    // ------------------------------------------------------------------------------------------- //

    private static string OrderObservationKey(BindingKind kind, Order order) => $"order-observation: {kind} × {order}";

    private static IEnumerable<NameCell> OrderObservationCells()
    {
        foreach (var kind in NameResolutionRosters.OrderObservationKinds.Where(e => e.Value.Generated).Select(e => e.Key))
            foreach (var order in new[] { Order.Earlier, Order.Later })
                yield return OrderObservationCell(kind, order);
    }

    /// <summary>What a program observes beside a value: which print comes first. Module and <c>@static</c> initializers run top to bottom before
    /// <c>main</c> (N3); an instance's run when it is constructed, in both languages, which is the arm's green control. Python's twin of an
    /// instance member is the <c>__init__</c> that means it: its class body would run the initializer at load.</summary>
    private static NameCell OrderObservationCell(BindingKind kind, Order order)
    {
        var plain = ReadName.Plain;
        var value = ValueOf(kind);
        var instance = IsInstance(kind);
        const string Init = "init0()";
        var helper = new[] { "def init0() -> int:", $"    print(\"init {kind}\")", $"    return {value}" };
        var read = IsModuleLevel(kind) ? "x" : TypeLevelRead(kind, plain);
        var main = MainBlock("print(\"main\")", $"print({read})");

        string Program(IEnumerable<string> decl) => Join(helper) + (order == Order.Earlier ? Join(decl) + main : main + Join(decl));

        var decl = IsModuleLevel(kind)
            ? ModuleDecl(kind, plain, Init)
            : new[] { "class H:" }.Concat(Indent(MemberDecl(kind, plain, Init))).ToList();
        var twinDecl = new[] { "class H:", "    x: int = 0", "    def __init__(self) -> None:", $"        self.x = {Init}" };
        var model = instance ? JoinOut("main", $"init {kind}", value) : JoinOut($"init {kind}", "main", value);
        return new NameCell
        {
            Key = CellId("read", "order-observation", kind, order),
            Family = Family.Read,
            Source = Program(decl),
            TwinSource = instance ? Program(twinDecl) : null,
            Tag = SharpyTag.MustRun,
            Model = model,
            Python = PyOutcome.Ran(model),
            Rule = instance ? "N1" : "N3",
            Target = kind,
            Outer = BindingKind.None,
            Position = ReadPosition.FunctionBody,
            AxisCell = OrderObservationKey(kind, order),
        };
    }

    private static IEnumerable<string> OrderObservationFedFailures(IReadOnlySet<string> axisCells)
    {
        foreach (var kind in NameResolutionRosters.OrderObservationKinds.Where(e => e.Value.Generated).Select(e => e.Key))
            foreach (var order in new[] { Order.Earlier, Order.Later })
                if (!axisCells.Contains(OrderObservationKey(kind, order)))
                    yield return $"OrderObservationKinds {kind} × {order} has no cell";
    }

    // ------------------------------------------------------------------------------------------- //
    // Axis 4: LOCAL read timing
    // ------------------------------------------------------------------------------------------- //

    private static readonly BindingKind[] ClosureBeforeOuters = { BindingKind.None, BindingKind.ModuleVar, BindingKind.EnclosingLocal };

    private static readonly BindingKind[] FailedGuardOuters = { BindingKind.None, BindingKind.ModuleVar };

    private static readonly BindingKind[] BackEdgeBinders = { BindingKind.LocalLet, BindingKind.LocalVar };

    private static string ClosureBeforeKey(LocalTarget target, BindingKind outer) => $"timing-closure-before: {target} × {outer}";

    private static string BackEdgeKey(string loop, BindingKind binder) => $"timing-back-edge: {loop} × {binder}";

    private static string FailedGuardKey(LocalTarget capture, BindingKind outer) => $"timing-failed-guard: {capture} × {outer}";

    private static IEnumerable<NameCell> ReadTimingCells()
    {
        foreach (var target in Enum.GetValues<LocalTarget>())
            foreach (var outer in ClosureBeforeOuters)
                yield return ClosureBeforeCell(target, outer);
        foreach (var loop in NameResolutionRosters.ReadTimingLoops)
            foreach (var binder in BackEdgeBinders)
                yield return BackEdgeCell(loop, binder);
        foreach (var capture in NameResolutionRosters.ReadTimingCaptures)
            foreach (var outer in FailedGuardOuters)
                yield return FailedGuardCell(capture, outer);
    }

    /// <summary>A closure taken before the construct reads the target's name after it. Python's closure sees the leak (p11), and Sharpy's fresh target
    /// cannot print that, so it is S2's refusal. No outer is N5's name check. A comprehension's target leaks nothing in either language, so its closure reads the outer.</summary>
    private static NameCell ClosureBeforeCell(LocalTarget target, BindingKind outer)
    {
        var (construct, last) = ConstructOf(target, "x");
        var stmts = new List<string> { "g: () -> int = lambda: x" };
        stmts.AddRange(construct);
        stmts.Add("print(g())");

        Expected e;
        if (target == LocalTarget.Comprehension)
        {
            // CPython 3.12's inlined comprehension (PEP 709) makes the enclosing function's `x` a cell of its own, so the closure finds no
            // value there (measured on 3.12.13). The program means the same thing, and python's NameError is the one D2 lets a must-run carry.
            var python = outer == BindingKind.EnclosingLocal ? PyOutcome.Name("x") : PyOutcome.Ran(outer == BindingKind.None ? 0 : ValueOf(outer));
            e = outer == BindingKind.None ? Refuse(PyOutcome.Name("x"), "N5") : Run(python, ValueOf(outer), "N1");
        }
        else
        {
            // `except … as x` deletes the name, so python's closure finds a free variable with no value.
            var python = target == LocalTarget.ExceptAs ? PyOutcome.Name("x") : PyOutcome.Ran(last!);
            e = Refuse(python, outer == BindingKind.None ? "N5" : "S2");
        }

        return LocalProgram(CellId("local", "timing", "closure-before", target, $"outer={outer}"), BindingKind.LocalVar, outer, ReadPosition.FunctionBody, stmts, e, null, ReadName.Plain, target)
            with
        { Timing = ReadTimings.ClosureBeforeConstruct, AxisCell = ClosureBeforeKey(target, outer) };
    }

    /// <summary>The read above a body binding, at the next iteration: python reads the last iteration's (`13 0`), and the read is R-KX's "declared later".</summary>
    private static NameCell BackEdgeCell(string loop, BindingKind binder)
    {
        var open = loop == "for-body"
            ? new[] { "x: int = 13", "for w0 in range(2):" }
            : new[] { "x: int = 13", "w0: int = 0", "while w0 < 2:" };
        var stmts = new List<string>(open) { "    print(x)", binder == BindingKind.LocalLet ? "    let x = w0" : "    x: int = w0" };
        if (loop == "while-body")
            stmts.Add("    w0 += 1");
        return LocalProgram(CellId("local", "timing", "back-edge", loop, binder), binder, BindingKind.None, ReadPosition.FunctionBody, stmts,
                Refuse(PyOutcome.Ran(JoinOut(13, 0)), "N5-declared-later"), null, ReadName.Plain)
            with
        { Outer = BindingKind.LocalVar, Timing = ReadTimings.BackEdge, AxisCell = BackEdgeKey(loop, binder) };
    }

    /// <summary>R-KZ: a capture is fresh per arm, failed guard included. Python has bound it by the time the guard fails (p10).</summary>
    private static NameCell FailedGuardCell(LocalTarget capture, BindingKind outer)
    {
        var pattern = capture == LocalTarget.MatchCapture ? "x" : "2 as x";
        var stmts = new[] { "match 2:", $"    case {pattern} if x > 9:", "        pass", "    case _:", "        pass", "print(x)" };
        return LocalProgram(CellId("local", "timing", "failed-guard", capture, $"outer={outer}"), BindingKind.LocalVar, outer, ReadPosition.FunctionBody, stmts,
                Refuse(PyOutcome.Ran(2), outer == BindingKind.None ? "N5" : "S2"), null, ReadName.Plain, capture)
            with
        { Timing = ReadTimings.FailedGuard, AxisCell = FailedGuardKey(capture, outer) };
    }

    private static IEnumerable<string> ReadTimingFedFailures(IReadOnlyList<NameCell> pool, IReadOnlySet<string> axisCells)
    {
        var timings = pool.Where(c => c.Timing != null).Select(c => c.Timing!.Value).ToHashSet();
        foreach (var timing in Enum.GetValues<ReadTimings>().Where(t => !timings.Contains(t)))
            yield return $"ReadTimings {timing} has no generated cell";

        foreach (var target in Enum.GetValues<LocalTarget>())
            foreach (var outer in ClosureBeforeOuters)
                if (!axisCells.Contains(ClosureBeforeKey(target, outer)))
                    yield return $"ReadTimings closure-before × {target} × {outer} has no cell";
        foreach (var loop in NameResolutionRosters.ReadTimingLoops)
            foreach (var binder in BackEdgeBinders)
                if (!axisCells.Contains(BackEdgeKey(loop, binder)))
                    yield return $"ReadTimings back-edge × {loop} × {binder} has no cell";
        foreach (var capture in NameResolutionRosters.ReadTimingCaptures)
            foreach (var outer in FailedGuardOuters)
                if (!axisCells.Contains(FailedGuardKey(capture, outer)))
                    yield return $"ReadTimings failed-guard × {capture} × {outer} has no cell";
    }

    // ------------------------------------------------------------------------------------------- //
    // Axis 5: the let-in binder × outer
    // ------------------------------------------------------------------------------------------- //

    private static string LetInKey(BindingKind binder, string family, LetInOuter outer) => $"let-in: {binder} × {family} × {outer}";

    private static IEnumerable<NameCell> LetInBinderCells()
    {
        foreach (var binder in LocalKinds)
            foreach (var b in BlockShapes)
                foreach (var outer in Enum.GetValues<LetInOuter>())
                {
                    // `let` × {no outer, module} is LetInConstructCells' body control, which carries this key at the function body.
                    if (binder == BindingKind.LocalLet && outer is LetInOuter.None or LetInOuter.Module)
                        continue;
                    if (NameResolutionRosters.LetInProduct[NameResolutionRosters.LetInKey(b.Family, outer)].Generated)
                        yield return LetInBinderCell(binder, b, outer);
                }
    }

    /// <summary>A binder in a block body is block-scoped (R-LB, R-LF). No outer is the name check after the block, an outer reads the outer, and python prints
    /// the inner value through the family's row. A callable binder is read through the call form, so its outer is callable too: <c>x()</c> over an int is a type verdict.</summary>
    private static NameCell LetInBinderCell(BindingKind binder, BlockShape b, LetInOuter outer)
    {
        var plain = ReadName.Plain;
        var callable = IsCallableKind(binder);
        var value = ValueOf(binder);
        var block = new List<string>(b.Open);
        block.AddRange(Indent(LocalDecl(binder, plain), 4 * b.Depth));
        block.AddRange(b.Close);
        block.Add($"print({ReadText(FormOf(binder), "", plain)})");

        // The enclosing and same-function outer of the name, in the binder's own form.
        var nearOuter = binder == BindingKind.LocalDef
            ? new[] { "def x() -> int:", "    return 13" }
            : binder == BindingKind.LambdaTypedLocal
                ? new[] { "x: () -> int = lambda: 13" }
                : new[] { "x: int = 13" };

        var id = CellId("local", "let-in", b.Family, binder, $"outer={outer}", ReadPosition.FunctionBody);
        NameCell Program(BindingKind programOuter, IReadOnlyList<string> stmts, Expected e) =>
            LocalProgram(id, binder, programOuter, ReadPosition.FunctionBody, stmts, e, null, plain) with { AxisCell = LetInKey(binder, b.Family, outer) };
        Expected Outer(int model, string rule) => new(SharpyTag.MustRun, Str(model), PyOutcome.Ran(value), rule, b.Row);

        switch (outer)
        {
            case LetInOuter.None:
                return Program(BindingKind.None, block, new Expected(SharpyTag.MustRefuse, null, PyOutcome.Ran(value), "N5", b.Row));
            case LetInOuter.Module:
                var moduleOuter = callable ? BindingKind.ModuleDef : BindingKind.ModuleVar;
                return Program(moduleOuter, block, Outer(ValueOf(moduleOuter), "N5-block-scope"));
            case LetInOuter.Enclosing:
                var enclosing = new List<string>(nearOuter) { "def g1() -> None:" };
                enclosing.AddRange(Indent(block));
                enclosing.Add("g1()");
                return Program(BindingKind.None, enclosing, Outer(13, "N5-block-scope")) with { Outer = BindingKind.EnclosingLocal };
            case LetInOuter.SameFunction:
                return Program(BindingKind.None, nearOuter.Concat(block).ToList(), Outer(13, "#1974")) with { Outer = BindingKind.LocalVar };
            default:
                throw new ArgumentOutOfRangeException(nameof(outer));
        }
    }

    private static IEnumerable<string> LetInFedFailures(IReadOnlySet<string> axisCells)
    {
        foreach (var binder in NameResolutionRosters.LocalKinds.Where(e => e.Value.Generated).Select(e => e.Key))
            foreach (var (key, member) in NameResolutionRosters.LetInProduct.Where(e => e.Value.Generated))
            {
                var parts = key.Split(" × ");
                if (!axisCells.Contains(LetInKey(binder, parts[0], Enum.Parse<LetInOuter>(parts[1]))))
                    yield return $"LetInProduct {binder} × {key} has no cell";
            }
    }

    // ------------------------------------------------------------------------------------------- //
    // Axis 6: a closure over a loop-body binding (R-LG)
    // ------------------------------------------------------------------------------------------- //

    /// <summary>The two ways axis 6 reads what the closures saw, and each read's model and python value: fresh per iteration against late binding.</summary>
    private static readonly (string Label, string Read, string Model, string Python)[] LoopBodyReads =
    {
        ("first", "fs[0]()", "0", "2"),
        ("every", "[g0() for g0 in fs]", "[0, 1, 2]", "[2, 2, 2]"),
    };

    private static string LoopBodyKey(BindingKind binder, int spelling, string loop, string enclosure, string read)
        => $"loop-body-closure: {binder} × {spelling} × {loop} × {enclosure} × {read}";

    private static IEnumerable<NameCell> LoopBodyClosureCells()
    {
        foreach (var (binder, entry) in NameResolutionRosters.LoopBodyBinders)
            for (int spelling = 0; spelling < entry.Image.Count; spelling++)
                foreach (var loop in NameResolutionRosters.ReadTimingLoops)
                    foreach (var enclosure in NameResolutionRosters.LoopBodyEnclosures.Where(e => e.Value.Generated).Select(e => e.Key))
                        foreach (var read in LoopBodyReads)
                            yield return LoopBodyClosureCell(binder, spelling, entry.Image[spelling], loop, enclosure, read);
    }

    /// <summary>R-LG: every binding made in a loop body is fresh per iteration, so its closure keeps that iteration's value, where python's sees the last.
    /// A while loop's iteration variable is a body binding too: the closure over a shared counter would read 3 in both languages and prove nothing.</summary>
    private static NameCell LoopBodyClosureCell(BindingKind binder, int spelling, string text, string loop, string enclosure, (string Label, string Read, string Model, string Python) read)
    {
        var stmts = new List<string> { "fs: list[() -> int] = []" };
        if (loop == "for-body")
            stmts.Add("for i in range(3):");
        else
            stmts.AddRange(new[] { "w0: int = 0", "while w0 < 3:", "    i: int = w0", "    w0 += 1" });

        var open = enclosure == "direct"
            ? Array.Empty<string>()
            : BlockShapes.Single(b => b.Family == enclosure).Open.Select(l => l.Replace("w0", "w1", StringComparison.Ordinal)).ToArray();
        var depth = enclosure == "direct" ? 1 : 1 + BlockShapes.Single(b => b.Family == enclosure).Depth;
        stmts.AddRange(Indent(open));
        stmts.AddRange(Indent(text.Split('\n'), 4 * depth));
        stmts.Add(new string(' ', 4 * depth) + $"fs.append(lambda: {ReadText(FormOf(binder), "", new ReadName("y", "", "", null))})");
        stmts.Add($"print({read.Read})");

        var expected = new Expected(SharpyTag.MustRun, read.Model, PyOutcome.Ran(read.Python), "N5", "loop-variable-fresh-per-iteration");
        return LocalProgram(CellId("local", "closure-in-loop-body", binder, spelling, loop, enclosure, read.Label), binder, BindingKind.None, ReadPosition.FunctionBody, stmts, expected, null, ReadName.Plain)
            with
        { AxisCell = LoopBodyKey(binder, spelling, loop, enclosure, read.Label) };
    }

    private static IEnumerable<string> LoopBodyFedFailures(IReadOnlySet<string> axisCells)
    {
        foreach (var (binder, entry) in NameResolutionRosters.LoopBodyBinders)
            for (int spelling = 0; spelling < entry.Image.Count; spelling++)
                foreach (var loop in NameResolutionRosters.ReadTimingLoops)
                    foreach (var enclosure in NameResolutionRosters.LoopBodyEnclosures.Where(e => e.Value.Generated).Select(e => e.Key))
                        foreach (var read in LoopBodyReads)
                            if (!axisCells.Contains(LoopBodyKey(binder, spelling, loop, enclosure, read.Label)))
                                yield return $"LoopBodyBinders {binder} spelling {spelling} × {loop} × {enclosure} × {read.Label} has no cell";
    }

    // ------------------------------------------------------------------------------------------- //
    // Axis 10: a sibling nested type
    // ------------------------------------------------------------------------------------------- //

    private static readonly Spelling[] SiblingSpellings = { Spelling.Bare, Spelling.Qualified };

    private static readonly ReadPosition[] SiblingPositions = { ReadPosition.NestedClassMethodBody, ReadPosition.StaticInitializer };

    private static string SiblingKey(Spelling spelling, ReadPosition position, Order order) => $"sibling: {spelling} × {position} × {order}";

    private static IEnumerable<NameCell> SiblingNestedTypeCells()
    {
        foreach (var spelling in SiblingSpellings)
            foreach (var position in SiblingPositions)
                foreach (var order in new[] { Order.Earlier, Order.Later })
                    yield return SiblingNestedTypeCell(spelling, position, order);
    }

    /// <summary>A nested type reading its container's other nested type. A class-body TYPE binds bare inside a nested body when nothing outside binds
    /// its name (owner ruling Q-T5 (a): C#'s nested-type visibility; python's NameError is no twin); the qualified read is N7's, and at a nested
    /// initializer python stops on the container that is still being defined.</summary>
    private static NameCell SiblingNestedTypeCell(Spelling spelling, ReadPosition position, Order order)
    {
        const int Value = 20;
        var read = spelling == Spelling.Bare ? "I().v" : "O.I().v";
        var sibling = new[] { "    class I:", $"        v: int = {Value}" };
        var method = position == ReadPosition.NestedClassMethodBody;
        var reader = method
            ? new[] { "    class J:", "        def r(self) -> int:", $"            return {read}" }
            : new[] { "    class J:", "        @static", $"        r: int = {read}" };
        var body = order == Order.Earlier ? sibling.Concat(reader) : reader.Concat(sibling);
        // Bare, the sibling binds: C#'s nested-type visibility, where python's NameError is no twin (owner ruling Q-T5 (a)).
        var expected = spelling == Spelling.Bare
            ? Run(PyOutcome.Name("I"), Value, NestedTypeVisibleRule)
            : Run(method ? PyOutcome.Ran(Value) : PyOutcome.Name("O"), Value, "N7");
        return new NameCell
        {
            Key = CellId("read", "sibling", spelling, position, order),
            Family = Family.Read,
            Source = Join(new[] { "class O:" }.Concat(body)) + MainBlock(method ? "print(O.J().r())" : "print(O.J.r)"),
            Tag = expected.Tag,
            Model = expected.Model,
            Python = expected.Python,
            Rule = expected.Rule,
            Target = BindingKind.NestedType,
            Outer = BindingKind.None,
            Position = position,
            Relation = DeclaringRelation.Sibling,
            AxisCell = SiblingKey(spelling, position, order),
        };
    }

    private static IEnumerable<string> DeclaringRelationFedFailures(IReadOnlyList<NameCell> pool, IReadOnlySet<string> axisCells)
    {
        var relations = pool.Where(c => c.Relation != null).Select(c => c.Relation!.Value).ToHashSet();
        foreach (var relation in Enum.GetValues<DeclaringRelation>().Where(r => !relations.Contains(r)))
            yield return $"DeclaringRelation {relation} has no generated cell";
        foreach (var spelling in SiblingSpellings)
            foreach (var position in SiblingPositions)
                foreach (var order in new[] { Order.Earlier, Order.Later })
                    if (!axisCells.Contains(SiblingKey(spelling, position, order)))
                        yield return $"DeclaringRelation Sibling × {spelling} × {position} × {order} has no cell";
    }

    // ------------------------------------------------------------------------------------------- //
    // Axis 11: type-position spelling, and the result's value form
    // ------------------------------------------------------------------------------------------- //

    private static string AliasTypePositionKey(TypePosition at, Order order) => $"type-position-alias: {at} × {order}";

    private static string ResultValueFormKey(ResultValueForm form, Order order) => $"result-form: {form} × {order}";

    private const string LaterClass = "class Later:\n    v: int = 3\n    def m(self) -> int:\n        return 6\n";

    private const string LaterError = "class Later(Exception):\n    v: int = 3\n";

    private const string LaterRaising = "class Later(Exception):\n    pass\n";

    /// <summary>One alias reader per type-position spelling, the alias standing only where a type does: the constructor stays <c>Later()</c>, whose alias
    /// spelling is READ's <c>ModuleTypeAlias</c> outer. <c>PythonName</c>: the name python stops on when the reader runs at load above the target.</summary>
    private static readonly (string Label, TypePosition At, ReadPosition? Position, string Target, string Reader, string[] Main, string Model, bool Load, string PythonName, string? Twin, string[]? TwinMain)[] AliasReaders =
    {
        ("variable-annotation", TypePosition.VariableAnnotation, null, LaterClass, "x0: A = Later()\n", new[] { "print(x0.v)" }, "3", true, "Later", null, null),
        ("class-field-annotation", TypePosition.VariableAnnotation, null, LaterClass, "class H:\n    item: A = Later()\n", new[] { "print(H().item.v)" }, "3", true, "Later", null, null),
        ("local-annotation", TypePosition.VariableAnnotation, null, LaterClass, "def r() -> int:\n    o: A = Later()\n    return o.v\n", new[] { "print(r())" }, "3", false, "Later", null, null),
        ("return-annotation", TypePosition.ReturnAnnotation, null, LaterClass, "def r() -> A:\n    return Later()\n", new[] { "print(r().v)" }, "3", false, "Later", null, null),
        ("parameter-annotation", TypePosition.ParameterAnnotation, null, LaterClass, "def r(o: A) -> int:\n    return o.v\n", new[] { "print(r(Later()))" }, "3", false, "Later", null, null),
        ("except-clause", TypePosition.ExceptClause, null, LaterRaising, "def r() -> str:\n    try:\n        raise Later()\n    except A as e:\n        return \"caught\"\n", new[] { "print(r())" }, "caught", false, "Later", null, null),
        ("alias-target", TypePosition.AliasTarget, ReadPosition.TypeAliasTarget, LaterClass, "type B = A\n", new[] { "a: B = Later()", "print(a.v)" }, "3", true, "A", null, null),
        ("property-annotation", TypePosition.PropertyAnnotation, null, LaterClass, "class H:\n    property p: A = Later()\n", new[] { "print(H().p.v)" }, "3", true, "Later", null, null),
        ("accessor-return", TypePosition.AccessorReturn, null, LaterClass, "class H:\n    property get p(self) -> A:\n        return Later()\n", new[] { "print(H().p.v)" }, "3", false, "Later", null, null),
        ("union-case-field", TypePosition.UnionCaseField, null, LaterClass, "union U:\n    case V(f: A)\n", new[] { "match U.V(Later()):", "    case V(f):", "        print(f.v)" }, "3", false, "Later", null, null),
        ("arrow-lambda-return", TypePosition.LambdaReturn, null, LaterClass, "def r() -> int:\n    f: () -> A = () -> A: Later()\n    return f().v\n", new[] { "print(r())" }, "3", false, "Later", "def r() -> int:\n    f: () -> A = lambda: Later()\n    return f().v\n", null),
        ("lambda-return", TypePosition.CallableReturn, null, LaterClass, "def r() -> int:\n    f: () -> A = lambda: Later()\n    return f().v\n", new[] { "print(r())" }, "3", false, "Later", null, null),
        ("callable-parameter", TypePosition.CallableParameter, null, LaterClass, "def r() -> int:\n    f: (A) -> int = lambda o: o.v\n    return f(Later())\n", new[] { "print(r())" }, "3", false, "Later", null, null),
        ("out-inline-type", TypePosition.OutInlineType, null, LaterClass, "def mk(o: out A) -> None:\n    o = Later()\ndef r() -> int:\n    mk(out let o: A)\n    return o.v\n", new[] { "print(r())" }, "3", false, "Later", "def mk() -> A:\n    return Later()\ndef r() -> int:\n    o: A = mk()\n    return o.v\n", null),
        ("safe-cast", TypePosition.Coercion, null, LaterClass, "def r(o: object) -> bool:\n    return (o as? A) is not None\n", new[] { "print(r(Later()))" }, "True", false, "Later", null, null),
        ("checked-cast", TypePosition.Coercion, null, LaterClass, "def r(o: object) -> int:\n    return (o as! A).v\n", new[] { "print(r(Later()))" }, "3", false, "Later", null, null),
        ("isinstance", TypePosition.IsInstance, null, LaterClass, "def r(o: object) -> bool:\n    return isinstance(o, A)\n", new[] { "print(r(Later()))" }, "True", false, "Later", null, null),
        ("try-exception-type", TypePosition.TryExceptionType, null, LaterRaising, "def boom() -> int:\n    raise Later()\ndef r() -> str:\n    x = try[A] boom()\n    match x:\n        case Ok(v):\n            return str(v)\n        case Err(e):\n            return \"caught\"\n", new[] { "print(r())" }, "caught", false, "Later", "def r() -> str:\n    return \"caught\"\n", null),
        ("result-error", TypePosition.ResultError, null, LaterError, "def r() -> int !A:\n    return Ok(Later().v)\n", new[] { "print(r().unwrap())" }, "3", false, "Later", "def r() -> int:\n    return Later().v\n", new[] { "print(r())" }),
        ("generic-argument", TypePosition.GenericArgument, null, LaterClass, "def r() -> int:\n    xs: list[A] = [Later()]\n    return xs[0].v\n", new[] { "print(r())" }, "3", false, "Later", null, null),
        ("base-list", TypePosition.BaseList, ReadPosition.BaseList, LaterClass, "class C(A):\n    pass\n", new[] { "print(C().v)" }, "3", true, "A", null, null),
    };

    /// <summary>An alias at every type position: N7, the same read through another spelling. Python's twin renders <c>A = Later</c>, so a reader that runs at load above it stops on what it reads.</summary>
    private static IEnumerable<NameCell> AliasTypePositionCells()
    {
        const string Alias = "type A = Later\n";
        foreach (var r in AliasReaders.Where(r => NameResolutionRosters.TypePositionSpellings[r.At].Generated))
            foreach (var order in new[] { Order.Earlier, Order.Later })
            {
                string Program(string reader, string[] main) => (order == Order.Earlier ? r.Target + Alias + reader : reader + r.Target + Alias) + MainBlock(main);
                yield return new NameCell
                {
                    Key = CellId("read", "type-position-alias", r.Label, order),
                    Family = Family.Read,
                    Source = Program(r.Reader, r.Main),
                    TwinSource = r.Twin == null ? null : Program(r.Twin, r.TwinMain ?? r.Main),
                    Tag = SharpyTag.MustRun,
                    Model = r.Model,
                    Python = r.Load && order == Order.Later ? PyOutcome.Name(r.PythonName) : PyOutcome.Ran(r.Model),
                    Rule = "N7",
                    Target = BindingKind.ModuleTypeAlias,
                    Outer = BindingKind.None,
                    Position = r.Position,
                    TypeAt = r.At,
                    AxisCell = AliasTypePositionKey(r.At, order),
                };
            }
    }

    /// <summary>The two result forms beside <c>Ok(v)</c>, which TypePositionCells holds. A bare value has no implicit wrap (<c>tagged_unions_result.md</c>), so it is refused by kind (fidelity row 2,
    /// p16); python has no wrapper and its twin returns the value. <c>Err(E())</c> runs, and python's twin states the arm it takes.</summary>
    private static IEnumerable<NameCell> ResultValueFormCells()
    {
        foreach (var order in new[] { Order.Earlier, Order.Later })
        {
            string Program(string reader, string main) => (order == Order.Earlier ? LaterError + reader : reader + LaterError) + MainBlock(main);
            const string Reads = "print(r().unwrap())";
            yield return new NameCell
            {
                Key = CellId("read", "result-form", ResultValueForm.BareValue, order),
                Family = Family.Read,
                Source = Program("def r() -> int !Later:\n    return Later().v\n", Reads),
                TwinSource = Program("def r() -> int:\n    return Later().v\n", "print(r())"),
                Tag = SharpyTag.MustRefuse,
                Python = PyOutcome.Ran(3),
                Rule = "kind:result-wrap",
                Target = BindingKind.ModuleClass,
                Outer = BindingKind.None,
                TypeAt = TypePosition.ResultError,
                AxisCell = ResultValueFormKey(ResultValueForm.BareValue, order),
            };

            yield return new NameCell
            {
                Key = CellId("read", "result-form", ResultValueForm.Err, order),
                Family = Family.Read,
                Source = (order == Order.Earlier ? LaterError + "def r() -> int !Later:\n    return Err(Later())\n" : "def r() -> int !Later:\n    return Err(Later())\n" + LaterError)
                    + MainBlock("match r():", "    case Ok(v):", "        print(v)", "    case Err(e):", "        print(\"err\")"),
                TwinSource = Program("def r() -> str:\n    return \"err\"\n", "print(r())"),
                Tag = SharpyTag.MustRun,
                Model = "err",
                Python = PyOutcome.Ran("err"),
                Rule = "N1",
                Target = BindingKind.ModuleClass,
                Outer = BindingKind.None,
                TypeAt = TypePosition.ResultError,
                AxisCell = ResultValueFormKey(ResultValueForm.Err, order),
            };
        }
    }

    private static IEnumerable<string> TypePositionSpellingFedFailures(IReadOnlySet<string> axisCells)
    {
        foreach (var at in NameResolutionRosters.TypePositionSpellings.Where(e => e.Value.Generated).Select(e => e.Key))
            foreach (var order in new[] { Order.Earlier, Order.Later })
                if (!axisCells.Contains(AliasTypePositionKey(at, order)))
                    yield return $"TypePositionSpellings {at} × {order} has no alias cell";
        foreach (var form in Enum.GetValues<ResultValueForm>())
            foreach (var order in new[] { Order.Earlier, Order.Later })
                if (!axisCells.Contains(ResultValueFormKey(form, order)))
                    yield return $"ResultValueForm {form} × {order} has no cell";
    }

    // ------------------------------------------------------------------------------------------- //
    // Axis 12: N6's declaration shapes
    // ------------------------------------------------------------------------------------------- //

    private static readonly StoreSpelling[] DeclarationForms = { StoreSpelling.Assign, StoreSpelling.Augmented };

    private static readonly ReadPosition[] DeclarationBodies = { ReadPosition.FunctionBody, ReadPosition.MethodBody };

    private static PyOutcome PythonRefuses(string line) => new(PyKind.SyntaxError, "SyntaxError: " + line);

    private static IEnumerable<NameCell> DeclarationShapeCells()
    {
        foreach (var s in DeclarationForms)
        {
            foreach (var body in DeclarationBodies)
            {
                // GlobalOverLet is pruned (NameResolutionRosters.N6PrunedDeclarationShapes): a module `let` is SPY0340 at its own declaration.
                yield return GlobalOverCell(DeclarationShapes.GlobalOverConst, BindingKind.ModuleLiteralConst, s, body);
                yield return NonlocalOverCell(DeclarationShapes.NonlocalOverLet, "let x = 13", BindingKind.LocalLet, s, body);
                yield return NonlocalOverCell(DeclarationShapes.NonlocalOverConst, "const x: int = 13", BindingKind.LocalLiteralConst, s, body);
                yield return GlobalOverImportedConstCell(s, body);

                var noBinding = s == StoreSpelling.Assign ? "q = 15" : "q += 1";
                yield return DeclarationCell(DeclarationShapes.NonlocalNoBinding, s, body, BindingKind.None, BindingKind.None, Array.Empty<string>(),
                    new[] { "def g() -> None:", "    nonlocal q", "    " + noBinding, "g()" }, Array.Empty<string>(),
                    Refuse(PythonRefuses("no binding for nonlocal 'q' found"), "N6-declaration"));
                yield return DeclarationCell(DeclarationShapes.ReadBeforeGlobal, s, body, BindingKind.ModuleVar, BindingKind.ModuleVar, new[] { "x: int = 5" },
                    new[] { "print(x)", "global x", StoreText(s, "x") }, Array.Empty<string>(),
                    Refuse(PythonRefuses("name 'x' is used prior to global declaration"), "N6-declaration"));
                yield return DeclarationCell(DeclarationShapes.ReadBeforeNonlocal, s, body, BindingKind.EnclosingLocal, BindingKind.EnclosingLocal, Array.Empty<string>(),
                    new[] { "x: int = 13", "def g() -> None:", "    print(x)", "    nonlocal x", "    " + StoreText(s, "x"), "g()" }, Array.Empty<string>(),
                    Refuse(PythonRefuses("name 'x' is used prior to nonlocal declaration"), "N6-declaration"));
            }

            // N6: `global x` over a writable module binding is the legal spelling from every function body, whatever the body. READ's table keys this on the store arm.
            foreach (var (shape, body) in new[]
            {
                (DeclarationShapes.GlobalFromInit, ReadPosition.InitBody),
                (DeclarationShapes.GlobalFromAccessorSet, ReadPosition.AccessorSetBody),
                (DeclarationShapes.GlobalFromNestedDef, ReadPosition.NestedDefInFunction),
            })
                yield return ModuleStoreCell(s, BindingKind.ModuleVar, body, true, true, Order.Earlier, false) with { Declaration = shape };
        }

        // R-KX: after `global x` the name is the module binding throughout the function, so no later declaration of it in the scope may follow.
        foreach (var body in DeclarationBodies)
        {
            yield return DeclarationCell(DeclarationShapes.LetAfterGlobal, StoreSpelling.Let, body, BindingKind.ModuleVar, BindingKind.ModuleVar, new[] { "x: int = 5" },
                new[] { "global x", "let x = 3", "print(x)" }, Array.Empty<string>(), Refuse(PyOutcome.Ran(3), "N6-declaration"));
            var annotated = DeclarationCell(DeclarationShapes.AnnotatedAfterGlobal, StoreSpelling.Annotated, body, BindingKind.ModuleVar, BindingKind.ModuleVar, new[] { "x: int = 5" },
                new[] { "global x", "x: int = 3", "print(x)" }, Array.Empty<string>(), Refuse(PythonRefuses("annotated name 'x' can't be global"), "N6-declaration"));
            // The renderer strips the annotation that makes this python's refusal, so the twin puts it back.
            yield return annotated with { RawPythonTwin = TwinRenderer.Render(annotated.Source).Replace("x = 3", "x: int = 3", StringComparison.Ordinal) };

            // R-MI (`global`), R-LS (`nonlocal`) and the owner's Q4 answer (2026-12-02, "every fresh binder"): a declared name used as a construct's
            // target is refused, with one steer, for every construct of the binder census the roster generates. Python stores through a `for`, a `with`, a
            // capture and an `out`'s return, and unbinds the name after an `except`, which is the outcome each cell predicts.
            foreach (var (target, shapes) in NameResolutionRosters.N6DeclaredTargets.Where(e => e.Value.Excluded == null).OrderBy(e => e.Key))
            {
                var (global, nonlocal) = (shapes.Image[0], shapes.Image[1]);
                if (target == LocalTarget.Comprehension)
                {
                    foreach (var cell in DeclaredComprehensionTargetCells(global, nonlocal, body))
                        yield return cell;
                    continue;
                }
                var (construct, last) = ConstructOf(target, "x");
                var manager = target switch
                {
                    LocalTarget.WithAs => new[] { "class CM:", "    def __enter__(self) -> int:", "        return 7", "    def __exit__(self) -> None:", "        pass" },
                    LocalTarget.OutLet => OutLetHelper,
                    _ => Array.Empty<string>(),
                };
                // The `out` binder is one site with five spellings (axis 14's roster): `out let x` keeps the cell's id, each other spelling is the same
                // pair with its name. By the owner's O2 ruling (2026-12-02, #2424 comment 7350088330) the spellings with no `let` declare as well.
                var spellings = target == LocalTarget.OutLet ? N6InlineOutForms().OrderBy(s => s != StoreSpelling.OutLet).ToArray() : new[] { StoreSpelling.OutLet };
                foreach (var spelling in spellings)
                {
                    var lines = target == LocalTarget.OutLet ? new[] { StoreText(spelling, "x") } : construct;
                    string? variant = spelling == StoreSpelling.OutLet ? null : spelling.ToString();
                    var overGlobal = DeclarationCell(global, StoreSpelling.Assign, body, BindingKind.ModuleVar, BindingKind.ModuleVar, manager.Append("x: int = 5").ToList(),
                        new[] { "global x" }.Concat(lines).Append("print(x)").ToList(), new[] { "print(x)" },
                        Refuse(last == null ? PyOutcome.Name("x") : PyOutcome.Ran(JoinOut(last, last)), "N6-declaration"));
                    yield return variant == null ? overGlobal : overGlobal with { Key = CellId("store", "declaration", global, StoreSpelling.Assign, body, variant) };
                    var overNonlocal = DeclarationCell(nonlocal, StoreSpelling.Assign, body, BindingKind.EnclosingLocal, BindingKind.EnclosingLocal, manager,
                        new[] { "x: int = 13", "def g() -> None:", "    nonlocal x" }.Concat(Indent(lines)).Append("g()").Append("print(x)").ToList(), Array.Empty<string>(),
                        Refuse(last == null ? PyOutcome.Unbound("x") : PyOutcome.Ran(last), "N6-declaration"));
                    yield return variant == null ? overNonlocal : overNonlocal with { Key = CellId("store", "declaration", nonlocal, StoreSpelling.Assign, body, variant) };
                }
            }

            // Finding F1 of the plan's first verify pass: the declared name bound by every other binder site of the checker (N6DeclaredBinders). R-KX's
            // pair under `global` is spelled above.
            foreach (var shape in Roster.ImageOf(NameResolutionRosters.N6DeclaredBinders)
                .Where(v => v is not (DeclarationShapes.LetAfterGlobal or DeclarationShapes.AnnotatedAfterGlobal)))
                yield return DeclaredBinderCell(shape, body);
            yield return DeclarationCell(DeclarationShapes.DeclaredBothWays, StoreSpelling.Assign, body, BindingKind.ModuleVar, BindingKind.ModuleVar, new[] { "x: int = 5" },
                new[] { "x: int = 13", "def g() -> None:", "    global x", "    nonlocal x", "    x = 15", "g()" }, Array.Empty<string>(),
                Refuse(PythonRefuses("name 'x' is nonlocal and global"), "N6-declaration"));

            // Finding F2: a declaration in a block of a function is the function's, as python reads it.
            foreach (var cell in DeclaredInBlockCells(body))
                yield return cell;
        }

        foreach (var cell in DeclarationOutsideAFunctionCells())
            yield return cell;
    }

    /// <summary>A declared name bound again by a binder site of the checker (the owner's Q4 answer, "every fresh binder"): refused under N6-declaration.
    /// Python's twin stores the declared binding (a const, a def and a type alias are assignments there) or refuses on its own (a parameter, an
    /// annotation); the binder's own read is inside the declaring function, so no later read can add a second refusal.</summary>
    private static NameCell DeclaredBinderCell(DeclarationShapes shape, ReadPosition body)
    {
        bool global = shape.ToString().StartsWith("Global", StringComparison.Ordinal);
        string keyword = global ? "global" : "nonlocal";
        if (shape is DeclarationShapes.GlobalOverParameter or DeclarationShapes.NonlocalOverParameter)
        {
            var inner = new[] { "def k(x: int) -> None:", $"    {keyword} x", "    x = 15", "k(1)" };
            return DeclarationCell(shape, StoreSpelling.Assign, body, global ? BindingKind.ModuleVar : BindingKind.EnclosingLocal,
                global ? BindingKind.ModuleVar : BindingKind.EnclosingLocal, global ? new[] { "x: int = 5" } : Array.Empty<string>(),
                global ? inner : inner.Prepend("x: int = 13").ToArray(), Array.Empty<string>(),
                Refuse(PythonRefuses($"name 'x' is parameter and {keyword}"), "N6-declaration"));
        }

        var (spelling, lines, python) = shape switch
        {
            DeclarationShapes.LetAfterNonlocal => (StoreSpelling.Let, new[] { "let x = 3", "print(x)" }, PyOutcome.Ran(3)),
            DeclarationShapes.AnnotatedAfterNonlocal => (StoreSpelling.Annotated, new[] { "x: int = 3", "print(x)" }, PythonRefuses("annotated name 'x' can't be nonlocal")),
            DeclarationShapes.GlobalOverLocalConst or DeclarationShapes.NonlocalOverLocalConst =>
                (StoreSpelling.Assign, new[] { "const x: int = 7", "print(x)" }, PyOutcome.Ran(7)),
            DeclarationShapes.GlobalOverNestedDef or DeclarationShapes.NonlocalOverNestedDef =>
                (StoreSpelling.Assign, new[] { "def x() -> int:", "    return 7", "print(x())" }, PyOutcome.Ran(7)),
            DeclarationShapes.GlobalOverLocalTypeAlias or DeclarationShapes.NonlocalOverLocalTypeAlias =>
                (StoreSpelling.Assign, new[] { "type x = int", "y: x = 7", "print(y)" }, PyOutcome.Ran(7)),
            _ => throw new ArgumentOutOfRangeException(nameof(shape), shape, "N6DeclaredBinders names a shape the generator has no program for"),
        };
        var cell = global
            ? DeclarationCell(shape, spelling, body, BindingKind.ModuleVar, BindingKind.ModuleVar, new[] { "x: int = 5" },
                lines.Prepend("global x").ToList(), Array.Empty<string>(), Refuse(python, "N6-declaration"))
            : DeclarationCell(shape, spelling, body, BindingKind.EnclosingLocal, BindingKind.EnclosingLocal, Array.Empty<string>(),
                new[] { "x: int = 13", "def g() -> None:", "    nonlocal x" }.Concat(Indent(lines)).Append("g()").ToList(), Array.Empty<string>(),
                Refuse(python, "N6-declaration"));
        // The renderer strips the annotation that makes this python's refusal, so the twin puts it back (as AnnotatedAfterGlobal's does).
        return shape == DeclarationShapes.AnnotatedAfterNonlocal
            ? cell with { RawPythonTwin = TwinRenderer.Render(cell.Source).Replace("x = 3", "x: int = 3", StringComparison.Ordinal) }
            : cell;
    }

    /// <summary><c>global x</c> / <c>nonlocal x</c> written in a block: python's declaration is the function's wherever it sits, and N6 keeps that. The
    /// store beside it writes the outer binding, which the read after the function prints.</summary>
    private static IEnumerable<NameCell> DeclaredInBlockCells(ReadPosition body)
    {
        NameCell Cell(DeclarationShapes shape, BindingKind outer, string keyword, IReadOnlyList<string> module, IReadOnlyList<string> stmts, IReadOnlyList<string> later, PyOutcome python)
        {
            var (host, call) = Host(body, stmts);
            return new NameCell
            {
                Key = CellId("store", StoreSpelling.Assign, $"outer={outer}", body, keyword, "in-block"),
                Family = Family.Store,
                Source = Join(module.Concat(host)) + MainBlock(call.Concat(later).ToArray()),
                Tag = SharpyTag.MustRun,
                Model = python.Value,
                Python = python,
                Rule = "N6",
                Target = outer,
                Outer = outer,
                Position = body,
                Form = StoreForm.Assign,
                Declaration = shape,
            };
        }

        yield return Cell(DeclarationShapes.GlobalInBlock, BindingKind.ModuleVar, "global", new[] { "x: int = 5" },
            new[] { "if True:", "    global x", "    x = 15", "print(x)" }, new[] { "print(x)" }, PyOutcome.Ran(JoinOut(15, 15)));
        yield return Cell(DeclarationShapes.NonlocalInBlock, BindingKind.EnclosingLocal, "nonlocal", Array.Empty<string>(),
            new[] { "x: int = 13", "def g() -> None:", "    if True:", "        nonlocal x", "        x = 15", "g()", "print(x)" }, Array.Empty<string>(), PyOutcome.Ran(15));
    }

    /// <summary>A declaration outside a function (finding F2; the owner's answer of 2026-12-02, #2424 comment 7355081315, "Refuse it"): at module level
    /// and in each type body the compiler's <c>TypeKind</c> has. The declared status is a function's (R-RK), so each is refused. Python gives
    /// <c>global</c> in a class body a meaning and runs it; the twin is written here, since the parser refuses the keyword in an enum or union
    /// body (SPY0101, SPY0104) before the renderer sees a node, and python has one class body for the five kinds.</summary>
    private static IEnumerable<NameCell> DeclarationOutsideAFunctionCells()
    {
        NameCell Cell(DeclarationShapes shape, string label, IReadOnlyList<string> lines, string twin, PyOutcome python) => new()
        {
            Key = CellId("store", "declaration", shape, StoreSpelling.Assign, label),
            Family = Family.Store,
            Source = Join(lines) + MainBlock("print(x)"),
            Tag = SharpyTag.MustRefuse,
            Python = python,
            Rule = "N6-declaration",
            Target = BindingKind.ModuleVar,
            Outer = BindingKind.ModuleVar,
            Form = StoreForm.Assign,
            Declaration = shape,
            RawPythonTwin = twin,
        };

        const string Main = "def main():\n    print(x)\nmain()\n";
        var module = NameResolutionRosters.N6DeclarationPositions[ScopeKind.Module].Image;
        yield return Cell(module[0], "module-level", new[] { "x: int = 5", "global x" }, "x = 5\nglobal x\n" + Main,
            PythonRefuses("name 'x' is assigned to before global declaration"));
        yield return Cell(module[1], "module-level", new[] { "x: int = 5", "nonlocal x" }, "x = 5\nnonlocal x\n" + Main,
            PythonRefuses("name 'x' is assigned to before nonlocal declaration"));

        var typeBody = NameResolutionRosters.N6DeclarationPositions[ScopeKind.TypeBody].Image;
        foreach (var (keyword, member) in Roster.ImageOf(NameResolutionRosters.N6DeclarationTypeBodies))
        {
            yield return Cell(typeBody[0], keyword, new[] { "x: int = 5", $"{keyword} H:", "    global x", "    " + member },
                "x = 5\nclass H:\n    global x\n    v = 2\n" + Main, PyOutcome.Ran(5));
            yield return Cell(typeBody[1], keyword, new[] { "x: int = 5", $"{keyword} H:", "    nonlocal x", "    " + member },
                "x = 5\nclass H:\n    nonlocal x\n    v = 2\n" + Main, PythonRefuses("no binding for nonlocal 'x' found"));
        }
    }

    /// <summary>The owner's O1 answer (2026-12-02, #2424 comment 7348898643: "i'm going with refused just because that's how for with except etc work"): a
    /// comprehension's target is a fresh binder like the others, so a declared name may not be one. The construct is axis 1's product, kind × clause shape, read
    /// from its two rosters. Python binds the target in the comprehension's own scope, so the declared outer keeps its value: each cell predicts the outer's
    /// value unchanged, and the refusal is Sharpy's alone.</summary>
    private static IEnumerable<NameCell> DeclaredComprehensionTargetCells(DeclarationShapes global, DeclarationShapes nonlocal, ReadPosition body)
    {
        foreach (var family in NameResolutionRosters.ComprehensionKinds.Keys)
        {
            foreach (var shape in Roster.ImageOf(NameResolutionRosters.ComprehensionClauses))
            {
                string Line(bool twin) => $"c0: {ComprehensionAnnotation(family)} = {ComprehensionText(family, "x", "x", "x", ComprehensionTargetClauses(shape), twin)}";
                NameCell OverGlobal(bool twin) => DeclarationCell(global, StoreSpelling.Assign, body, BindingKind.ModuleVar, BindingKind.ModuleVar, new[] { "x: int = 5" },
                    new[] { "global x", Line(twin), "print(x)" }, new[] { "print(x)" }, Refuse(PyOutcome.Ran(JoinOut(5, 5)), "N6-declaration"));
                NameCell OverNonlocal(bool twin) => DeclarationCell(nonlocal, StoreSpelling.Assign, body, BindingKind.EnclosingLocal, BindingKind.EnclosingLocal, Array.Empty<string>(),
                    new[] { "x: int = 13", "def g() -> None:", "    nonlocal x", "    " + Line(twin), "g()", "print(x)" }, Array.Empty<string>(),
                    Refuse(PyOutcome.Ran(13), "N6-declaration"));
                foreach (var (declared, program) in new (DeclarationShapes, Func<bool, NameCell>)[] { (global, OverGlobal), (nonlocal, OverNonlocal) })
                {
                    yield return program(false) with
                    {
                        Key = CellId("store", "declaration", declared, StoreSpelling.Assign, body, family, shape),
                        TwinSource = family == "dict-spread-comprehension" ? program(true).Source : null,
                    };
                }
            }
        }
    }

    /// <summary>A store under a declaration, the read after it in main when the name is the module's. <c>Target</c> names the binding it refuses to write, <c>Outer</c> stays on STORE's roster.</summary>
    private static NameCell DeclarationCell(DeclarationShapes shape, StoreSpelling s, ReadPosition body, BindingKind target, BindingKind outer, IReadOnlyList<string> module, IReadOnlyList<string> stmts, IReadOnlyList<string> later, Expected e)
    {
        var (host, call) = Host(body, stmts);
        return new NameCell
        {
            Key = CellId("store", "declaration", shape, s, body),
            Family = Family.Store,
            Source = Join(module.Concat(host)) + MainBlock(call.Concat(later).ToArray()),
            Tag = e.Tag,
            Model = e.Model,
            Python = e.Python,
            Rule = e.Rule,
            Target = target,
            Outer = outer,
            Position = body,
            Form = FormEnum(s),
            Declaration = shape,
        };
    }

    private static NameCell GlobalOverCell(DeclarationShapes shape, BindingKind binding, StoreSpelling s, ReadPosition body)
    {
        var value = ValueOf(binding);
        object written = s == StoreSpelling.Augmented ? value + 1 : 15;
        // The binding is off STORE's outer axis (a module `let` is refused at its own declaration), so the cell's outer is None and its target names it.
        return DeclarationCell(shape, s, body, binding, BindingKind.None, ModuleDecl(binding, ReadName.Plain),
            new[] { "global x", StoreText(s, "x"), "print(x)" }, new[] { "print(x)" },
            Refuse(PyOutcome.Ran(JoinOut(written, written)), "N6-declaration"));
    }

    /// <summary>The owner's Q3 answer (2026-12-02): <c>global</c> over an imported <c>const</c> is refused as any write to a constant is. The import is
    /// <c>logging</c>'s <c>DEBUG</c> (10), a constant of a Stdlib module; python rebinds the importer's name.</summary>
    private static NameCell GlobalOverImportedConstCell(StoreSpelling s, ReadPosition body)
    {
        object written = s == StoreSpelling.Augmented ? 11 : 15;
        var cell = DeclarationCell(DeclarationShapes.GlobalOverImportedConst, s, body, BindingKind.ImportedName, BindingKind.None, Array.Empty<string>(),
            new[] { "global DEBUG", StoreText(s, "DEBUG"), "print(DEBUG)" }, new[] { "print(DEBUG)" },
            Refuse(PyOutcome.Ran(JoinOut(written, written)), "N6-declaration"));
        return cell with { Source = "from logging import DEBUG\n" + cell.Source, NeedsStdlib = true };
    }

    private static NameCell NonlocalOverCell(DeclarationShapes shape, string decl, BindingKind binding, StoreSpelling s, ReadPosition body)
    {
        object written = s == StoreSpelling.Augmented ? 14 : 15;
        return DeclarationCell(shape, s, body, binding, BindingKind.EnclosingLocal, Array.Empty<string>(),
            new[] { decl, "def g() -> None:", "    nonlocal x", "    " + StoreText(s, "x"), "g()", "print(x)" }, Array.Empty<string>(),
            Refuse(PyOutcome.Ran(written), "N6-declaration"));
    }

    private static IEnumerable<string> DeclarationShapeFedFailures(IReadOnlyList<NameCell> pool)
    {
        var shapes = pool.Where(c => c.Declaration != null).Select(c => c.Declaration!.Value).ToHashSet();
        var pruned = NameResolutionRosters.N6PrunedDeclarationShapes;
        foreach (var shape in Enum.GetValues<DeclarationShapes>().Where(v => !shapes.Contains(v) && !pruned.ContainsKey(v)))
            yield return $"DeclarationShapes {shape} has no generated cell";
        foreach (var (shape, membership) in pruned)
        {
            if (shapes.Contains(shape))
                yield return $"DeclarationShapes {shape} is pruned ({membership.Reason}) and has a generated cell";
            if (membership.Generated || string.IsNullOrWhiteSpace(membership.Reason))
                yield return $"DeclarationShapes {shape} is named pruned and is generated, or carries no reason";
        }
    }

    // ------------------------------------------------------------------------------------------- //
    // Axis 7: the struct host at every body position (R-KT)
    // ------------------------------------------------------------------------------------------- //

    private static string StructHostKey(BindingKind target, ReadPosition body, Nesting nesting, Order order, Spelling spelling)
        => $"struct-host: {target} × {body} × {nesting} × {order} × {spelling}";

    private static IEnumerable<Spelling> StructHostSpellings(ReadPosition body)
    {
        yield return Spelling.Bare;
        yield return Spelling.Qualified;
        if (IsSelfBearing(body))
            yield return Spelling.SelfDot;
    }

    /// <summary>The cells the struct host owes: every body × target × spelling at earlier order, later order on the method body, and <c>self.</c> in a stored lambda at the two bodies #2434 names.</summary>
    private static IEnumerable<(BindingKind Target, ReadPosition Body, Nesting Nesting, Order Order, Spelling Spelling)> StructHostProduct()
    {
        foreach (var target in NameResolutionRosters.StructHostTargets)
        {
            foreach (var body in ClassBodies)
                foreach (var spelling in StructHostSpellings(body))
                {
                    yield return (target, body, Nesting.Direct, Order.Earlier, spelling);
                    if (body == ReadPosition.MethodBody)
                        yield return (target, body, Nesting.Direct, Order.Later, spelling);
                }

            foreach (var body in NameResolutionRosters.StructLambdaNestingBodies)
                yield return (target, body, Nesting.Lambda, Order.Earlier, Spelling.SelfDot);
        }
    }

    private static IEnumerable<NameCell> StructHostCells()
    {
        if (!NameResolutionRosters.HostBodies.TryGetValue("struct", out var host) || !host.Generated)
            yield break;
        foreach (var (target, body, nesting, order, spelling) in StructHostProduct())
            yield return StructHostCell(target, body, nesting, order, spelling);
    }

    /// <summary>The class host's arm at every position, where the struct runs what the class runs, except <c>self</c> capturing a struct in a C# closure: a captured struct would copy its
    /// value, so R-KT refuses as C# does. The comprehension and generator positions that run, and the @static members that capture nothing, are the arm's positive controls.</summary>
    private static NameCell StructHostCell(BindingKind target, ReadPosition body, Nesting nesting, Order order, Spelling spelling)
    {
        var cell = ClassCell(target, body, nesting, order, spelling, BindingKind.None, ReadName.Plain, "struct H:");
        var closure = nesting == Nesting.Lambda || NameResolutionRosters.StructClosureBodies.Contains(body);

        // R-KT refuses a capture C# has to refuse (CS1673), never wider. A @static member through `self` needs no `this`: the field lowers to `H.x` and prints python's value (measured 2 / 2),
        // and the method's CS1673 is #2147's `this.X()` spelling, the bug the same read has at MethodBody and on a class. Both keep the class arm, so they are the arm's "never wider" controls.
        var refused = spelling == Spelling.SelfDot && closure && target is not (BindingKind.StaticField or BindingKind.StaticMethod);
        return cell with
        {
            Key = CellId("read", "struct", target, body, nesting == Nesting.Direct ? null : nesting, order, spelling),
            Tag = refused ? SharpyTag.MustRefuse : cell.Tag,
            Model = refused ? null : cell.Model,
            Rule = refused ? "R-KT" : cell.Rule,
            AxisCell = StructHostKey(target, body, nesting, order, spelling),
        };
    }

    private static IEnumerable<string> StructHostFedFailures(IReadOnlySet<string> axisCells)
    {
        foreach (var (host, membership) in NameResolutionRosters.HostBodies.Where(e => e.Key == "struct" && e.Value.Generated))
            foreach (var (target, body, nesting, order, spelling) in StructHostProduct())
                if (!axisCells.Contains(StructHostKey(target, body, nesting, order, spelling)))
                    yield return $"HostKinds {host} × {target} × {body} × {nesting} × {order} × {spelling} has no cell";
        if (!Roster.ImageOf(NameResolutionRosters.HostKinds).Contains("struct"))
            yield return "HostKinds has no struct row, so the struct host's cells are owed to nothing";
    }

    // ------------------------------------------------------------------------------------------- //
    // Axis 8: the attribute store (R-KU)
    // ------------------------------------------------------------------------------------------- //

    private static readonly BindingKind[] AttributeFormMembers = { BindingKind.InstanceField, BindingKind.StaticField };

    private static string AttributeStoreKey(AttributeReceiver receiver, BindingKind member, StoreSpelling form, ReadPosition body)
        => $"attribute-store: {receiver} × {member} × {form} × {body}";

    /// <summary>What the table owes: every receiver × member by <c>=</c> at the method body, and both forms of the two field kinds through each receiver its other bodies host.</summary>
    private static IEnumerable<(AttributeReceiver Receiver, BindingKind Member, StoreSpelling Form, ReadPosition Body)> AttributeStoreProduct()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var members = NameResolutionRosters.AttributeStoreMembers.Where(e => e.Value.Generated).Select(e => e.Key);
        foreach (var receiver in Enum.GetValues<AttributeReceiver>())
            foreach (var member in members)
                if (NameResolutionRosters.AttributeStoreBodies[NameResolutionRosters.AttributeBodyKey(receiver, ReadPosition.MethodBody)].Generated
                    && seen.Add(AttributeStoreKey(receiver, member, StoreSpelling.Assign, ReadPosition.MethodBody)))
                    yield return (receiver, member, StoreSpelling.Assign, ReadPosition.MethodBody);

        foreach (var form in new[] { StoreSpelling.Assign, StoreSpelling.Augmented }.Where(f => NameResolutionRosters.AttributeStoreForms[FormEnum(f)].Generated))
            foreach (var member in AttributeFormMembers)
                foreach (var receiver in new[] { AttributeReceiver.SelfDot, AttributeReceiver.TypeName })
                    foreach (var body in new[] { ReadPosition.MethodBody, ReadPosition.InitBody, ReadPosition.StaticMethodBody, ReadPosition.FunctionBody })
                        if (NameResolutionRosters.AttributeStoreBodies[NameResolutionRosters.AttributeBodyKey(receiver, body)].Generated
                            && seen.Add(AttributeStoreKey(receiver, member, form, body)))
                            yield return (receiver, member, form, body);
    }

    private static IEnumerable<NameCell> AttributeStoreCells()
    {
        foreach (var (receiver, member, form, body) in AttributeStoreProduct())
            yield return AttributeStoreCell(receiver, member, form, body);
    }

    /// <summary>A store through a member access, read back through the member's own spelling. The verdict is a rule on (receiver class, member kind), the table's: python's own meaning of a
    /// <c>@static</c> store through <c>self</c>, a derived type or an instance is a new attribute, which leaves <c>H.x</c> alone, and that cannot be matched (R-KU).</summary>
    private static NameCell AttributeStoreCell(AttributeReceiver receiver, BindingKind member, StoreSpelling form, ReadPosition body)
    {
        var plain = ReadName.Plain;
        var isMethod = member is BindingKind.StaticMethod or BindingKind.InstanceMethod;
        var isConst = member is BindingKind.ClassLiteralConst or BindingKind.ClassComputedConst;
        var value = isMethod ? 0 : ValueOf(member);
        var instance = IsInstance(member);
        var spelled = receiver switch
        {
            AttributeReceiver.SelfDot => "self",
            AttributeReceiver.TypeName => "H",
            AttributeReceiver.Alias => "A",
            AttributeReceiver.DerivedType => "D",
            AttributeReceiver.InstanceLocal => "h0",
            _ => throw new ArgumentOutOfRangeException(nameof(receiver)),
        };

        var written = form == StoreSpelling.Augmented ? value + 1 : 15;
        var store = form == StoreSpelling.Augmented ? $"{spelled}.x += 1" : $"{spelled}.x = 15";

        // Which receivers write the member python reads back here. An instance attribute shadows a class one, and a class attribute a base's.
        var read = isMethod ? "1"
            : !instance ? "H.x"
            : receiver == AttributeReceiver.InstanceLocal ? "h0.x"
            : receiver == AttributeReceiver.SelfDot || body == ReadPosition.InitBody ? "self.x" // H() inside __init__ would recurse
            : "H().x";
        var pythonWrites = instance
            ? receiver != AttributeReceiver.DerivedType
            : receiver is AttributeReceiver.TypeName or AttributeReceiver.Alias;
        var python = PyOutcome.Ran(isMethod ? 1 : pythonWrites ? written : value);

        var throughType = receiver is AttributeReceiver.TypeName or AttributeReceiver.Alias or AttributeReceiver.DerivedType;
        Expected expected;
        if (isMethod)
            expected = Refuse(python, "kind:SPY0606");
        else if (isConst)
            expected = Refuse(python, "kind:SPY0225");
        else if (instance)
            // variable_scoping.md: "An instance field reached through the type name is a different error (SPY0290)". The rule names its code, so RefusalCodeFailures pins it.
            expected = throughType ? Refuse(python, "kind:SPY0290") : Run(python, written, "N7");
        else
            expected = receiver is AttributeReceiver.TypeName or AttributeReceiver.Alias ? Run(python, written, "N7") : Refuse(python, "R-KU");

        var stmts = new List<string>();
        if (receiver == AttributeReceiver.InstanceLocal)
            stmts.Add("h0: H = H()");
        stmts.Add(store);
        stmts.Add($"print({read})");

        var decl = MemberDecl(member, plain);
        var lines = new List<string>();
        var (host, call) = Host(body, stmts, decl);
        if (body == ReadPosition.FunctionBody)
        {
            lines.Add("class H:");
            lines.AddRange(Indent(decl));
        }

        lines.AddRange(host);
        if (receiver == AttributeReceiver.Alias)
            lines.Add("type A = H");
        if (receiver == AttributeReceiver.DerivedType)
            lines.AddRange(new[] { "class D(H):", "    pass" });

        return new NameCell
        {
            Key = CellId("store", "attribute", receiver, member, form, body),
            Family = Family.Store,
            Source = WithHelpers(Join(lines) + MainBlock(call.ToArray())),
            Tag = expected.Tag,
            Model = expected.Model,
            Python = expected.Python,
            Rule = expected.Rule,
            Target = member,
            Outer = BindingKind.None,
            Position = body,
            Form = FormEnum(form),
            AxisCell = AttributeStoreKey(receiver, member, form, body),
        };
    }

    private static IEnumerable<string> AttributeStoreFedFailures(IReadOnlySet<string> axisCells)
    {
        foreach (var (receiver, member, form, body) in AttributeStoreProduct())
            if (!axisCells.Contains(AttributeStoreKey(receiver, member, form, body)))
                yield return $"AttributeStore {receiver} × {member} × {form} × {body} has no cell";

        foreach (var shape in NameResolutionRosters.AssignmentTargetShapes.Where(e => e.Value.Image.Count > 0).Select(e => e.Key))
            if (shape == "MemberAccess" && !axisCells.Any(c => c.StartsWith("attribute-store:", StringComparison.Ordinal)))
                yield return "AssignmentTargetShapes MemberAccess has no attribute-store cell";
    }

    // ------------------------------------------------------------------------------------------- //
    // Axis 8, the augmented store (P85, #2439): host × position × target × operator
    // ------------------------------------------------------------------------------------------- //

    /// <summary>Which operator rows a cell packs: the scalar rows, or the collection rows <c>Classify</c> mutates in place. Separate cells,
    /// so a collection row's ICE cannot mask a scalar row's wrong value.</summary>
    internal enum AugmentedSlots
    {
        Scalar,
        Collection,
    }

    /// <summary>The collection family is a field's: a property's setter is another seam (ledger), and an element or a tuple holds no collection here.</summary>
    private static IEnumerable<AugmentedSlots> AugmentedSlotsOf(AugmentedTargetKey target)
        => target.Member is BindingKind.InstanceField or BindingKind.StaticField
            ? new[] { AugmentedSlots.Scalar, AugmentedSlots.Collection }
            : new[] { AugmentedSlots.Scalar };

    private static string AugmentedInitKey(string host, StoreNesting position, AugmentedTargetKey target, AugmentedSlots slots, ReadPosition body)
        => $"attribute-store: augmented × {host} × {position} × {target} × {slots} × {body}";

    /// <summary>What the generator spells: every host × position × target × slot family at <c>__init__</c>, and the same statements in a method body
    /// on the class host, the position the cure routes to.</summary>
    private static IEnumerable<(string Host, StoreNesting Position, AugmentedTargetKey Target, AugmentedSlots Slots, ReadPosition Body)> AugmentedInitProduct()
    {
        var targets = NameResolutionRosters.AugmentedInitTargets.Where(e => e.Value.Generated).Select(e => e.Key).ToList();
        foreach (var host in Roster.ImageOf(NameResolutionRosters.HostKinds))
            foreach (var position in Enum.GetValues<StoreNesting>())
                foreach (var target in targets)
                    foreach (var slots in AugmentedSlotsOf(target))
                        yield return (host, position, target, slots, ReadPosition.InitBody);
        foreach (var target in targets)
            foreach (var slots in AugmentedSlotsOf(target))
                yield return ("class", StoreNesting.Top, target, slots, ReadPosition.MethodBody);
    }

    private static IEnumerable<NameCell> AugmentedInitCells()
    {
        foreach (var (host, position, target, slots, body) in AugmentedInitProduct())
            yield return AugmentedInitCell(host, position, target, slots, body);
    }

    private static string[] AugmentedHostHeader(string host) => host switch
    {
        "class" => new[] { "class H:" },
        "struct" => new[] { "struct H:" },
        "dataclass" => new[] { "@dataclass", "class H:" },
        _ => throw new ArgumentOutOfRangeException(nameof(host), host, "not an image of HostKinds"),
    };

    /// <summary>
    /// One augmented store per operator row, packed into one program and read back by one <c>print</c> in row order. The verdict is a rule on the
    /// target alone: a tuple is SPY0225 (python's SyntaxError), every other target runs and prints python's values, at <c>__init__</c>'s top level,
    /// inside a block, and in a method body alike.
    /// </summary>
    private static NameCell AugmentedInitCell(string host, StoreNesting position, AugmentedTargetKey target, AugmentedSlots slots, ReadPosition body)
    {
        var rows = NameResolutionRosters.AugmentedOperators.Values.SelectMany(e => e.Image)
            .Where(r => (r.Collection != null) == (slots == AugmentedSlots.Collection)).ToList();
        var stem = slots == AugmentedSlots.Collection ? "b" : "a";
        var decl = new List<string>();
        var stores = new List<string>();
        var reads = new List<string>();
        var tuple = target.Shape == "TupleLiteral";
        if (tuple)
        {
            decl.AddRange(new[] { "a0: int = 20", "a1: int = 20" });
            stores.Add("self.a0, self.a1 += 1");
            reads.Add("self.a0");
        }
        else
        {
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                var name = $"{stem}{i}";
                var (lines, slot) = (target.Shape, target.Member) switch
                {
                    ("IndexAccess", _) => (new[] { $"{name}: list[{row.SlotType}] = [{row.Initial}]" }, $"self.{name}[0]"),
                    (_, BindingKind.InstanceField) => (new[] { $"{name}: {row.SlotType} = {row.Initial}" }, $"self.{name}"),
                    (_, BindingKind.InstanceProperty) => (new[] { $"property {name}: {row.SlotType} = {row.Initial}" }, $"self.{name}"),
                    (_, BindingKind.StaticField) => (new[] { "@static", $"{name}: {row.SlotType} = {row.Initial}" }, $"H.{name}"),
                    (_, BindingKind.StaticProperty) => (new[] { "@static", $"property {name}: {row.SlotType} = {row.Initial}" }, $"H.{name}"),
                    _ => throw new ArgumentOutOfRangeException(nameof(target), target, "not a generated augmented target"),
                };
                decl.AddRange(lines);
                stores.Add($"{slot} {row.Spelling} {row.Operand}");
                reads.Add(row.Sorted ? $"sorted({slot})" : slot);
            }
        }

        var statements = position == StoreNesting.Top ? stores : new[] { "if True:" }.Concat(Indent(stores)).ToList();
        var lines2 = new List<string>(AugmentedHostHeader(host));
        lines2.AddRange(Indent(decl));
        lines2.Add(body == ReadPosition.InitBody ? "    def __init__(self) -> None:" : "    def f(self) -> None:");
        lines2.AddRange(Indent(statements.Append($"print({string.Join(", ", reads)})"), 8));
        var call = body == ReadPosition.InitBody ? "h0: H = H()" : "H().f()";

        var model = string.Join(" ", rows.Select(r => r.Printed));
        var expected = tuple
            ? new Expected(SharpyTag.MustRefuse, null, new PyOutcome(PyKind.SyntaxError, "SyntaxError: 'tuple' is an illegal expression for augmented assignment"), "kind:SPY0225")
            : new Expected(SharpyTag.MustRun, model, PyOutcome.Ran(model), "N7");
        var spelled = target.Receiver == null ? new object?[] { target.Shape } : new object?[] { target.Receiver, target.Member };

        return new NameCell
        {
            Key = CellId(new object?[] { "store", "attribute", "augmented", host, body, position }.Concat(spelled).Append(tuple ? null : slots).ToArray()),
            Family = Family.Store,
            Source = Join(lines2) + MainBlock(call),
            Tag = expected.Tag,
            Model = expected.Model,
            Python = expected.Python,
            Rule = expected.Rule,
            Target = target.Member ?? BindingKind.InstanceField,
            Outer = BindingKind.None,
            Position = body,
            Form = StoreForm.Augmented,
            Shape = target.Shape,
            AxisCell = AugmentedInitKey(host, position, target, slots, body),
        };
    }

    /// <summary>What the rosters owe, enumerated from them and not from <see cref="AugmentedInitProduct"/>, so a host, position, target or slot family the
    /// product stops spelling is red here.</summary>
    private static IEnumerable<string> AugmentedInitFedFailures(IReadOnlySet<string> axisCells)
    {
        var targets = NameResolutionRosters.AugmentedInitTargets.Where(e => e.Value.Generated).Select(e => e.Key).ToList();
        foreach (var host in Roster.ImageOf(NameResolutionRosters.HostKinds))
            foreach (var position in Enum.GetValues<StoreNesting>())
                foreach (var target in targets)
                    foreach (var slots in AugmentedSlotsOf(target))
                        if (!axisCells.Contains(AugmentedInitKey(host, position, target, slots, ReadPosition.InitBody)))
                            yield return $"AugmentedInit {host} × {position} × {target} × {slots} × InitBody has no cell";
        foreach (var target in targets)
            foreach (var slots in AugmentedSlotsOf(target))
                if (!axisCells.Contains(AugmentedInitKey("class", StoreNesting.Top, target, slots, ReadPosition.MethodBody)))
                    yield return $"AugmentedInit class × Top × {target} × {slots} × MethodBody (the control) has no cell";
        if (!axisCells.Any(c => c.StartsWith("attribute-store: augmented × ", StringComparison.Ordinal) && c.Contains(" × Collection × ", StringComparison.Ordinal)))
            yield return "AugmentedOperators' collection rows have no cell";
    }
}
