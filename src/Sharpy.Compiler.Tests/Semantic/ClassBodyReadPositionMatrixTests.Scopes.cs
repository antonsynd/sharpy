using Sharpy.Compiler.Diagnostics;
using Sharpy.TestInfrastructure;
using Sharpy.TestInfrastructure.Integration;
using Xunit;

namespace Sharpy.Compiler.Tests.Semantic;

/// <summary>
/// The hand control's SCOPE matrix (plan-777361 T9, acceptance A6; rulings R-KF, R-KG, 19, Q-T5 (a), A, (i)): this test's
/// OWN literal copy of D3 and D4, over scope {own body, a lambda's eager default, a comprehension's first iterable, a
/// lambda's body, a comprehension's body, a nested type's body at depth 1 and at depth 2} × host {<c>class</c>,
/// <c>struct</c>, <c>interface</c>} × member kind {<c>const</c>, <c>@static</c> field, instance field, nested type} ×
/// order {before, after} × outer {none, a module binding of the name}; ids <c>class-body-scope × &lt;host&gt; ×
/// &lt;scope&gt; × &lt;kind&gt; × &lt;order&gt; × &lt;outer&gt;</c>.
///
/// <para><b>The contract, stated here.</b> <see cref="ScopeContract"/> is a literal table, read from D3's and D4's text and
/// the rulings, never from the checker's classifier: every cell matches exactly ONE row, and every row is matched. D3
/// decides the three positions that stand in the class-level initializer — the initializer itself, a lambda's eager
/// default (ruling 19: not its body, "as a def's") and a comprehension's first iterable (python evaluates it where the
/// comprehension stands). D4 decides the bodies that do not see a type body's names: the lambda's body, the
/// comprehension's body (all of it but its first iterable) and a nested type's body. A refused cell is ONE diagnostic at
/// the read (SPY0401 at the lambda's parameter) whose SPY0200 or SPY0619 text names its position's phrase and no other's;
/// an admitted cell analyses clean and runs printing one binding's value. Every value is distinct: the members 1–4, the
/// module bindings 91–94.</para>
///
/// <para><b>Python.</b> <see cref="PythonReads"/> is python's rule for the same program (a python class for every host;
/// <c>K = 1</c>, <c>s = 2</c>, <c>f = 3</c>, <c>class T: v = 4</c>), measured against <c>python3.15 -I</c> (CPython
/// 3.15.2) on all 336 twins of the generator this matrix was written from, interface/struct fields included: 0
/// mismatches @ 38ffbb3e0. <see cref="ScopeContract_RunsOnlyWherePythonAgreesOrHasNoTwin"/> holds the table to the N1
/// headline: a cell that runs prints python's value, or python raises NameError and the row names why that is no twin
/// (N1 + N3's forward read; Q-T5 (a)'s nested-type visibility).</para>
///
/// <para><b>Exclusions.</b> <see cref="UnionExclusion"/>, <see cref="InterfaceFieldExclusion"/>; the first is a hard
/// control (<see cref="ScopeExclusions_HoldTheirReason"/>), so a union that gains a class-level member goes red here.</para>
///
/// <para><b>Ratchet.</b> The cells ratchet over <c>Semantic/declaration-position-allowlist.txt</c> with the class-body
/// read cells. The controls never do: each admitted cell's positive control (the same program with the read renamed to
/// a name nothing binds is SPY0200 at the read, so "no diagnostic" is the checker's verdict and not an unchecked
/// read), the annotation controls (ruling (i)) and the exclusion controls.</para>
/// </summary>
public partial class ClassBodyReadPositionMatrixTests
{
    // ---------------------------------------------------------------------------------------------------------------
    // The phrases: the SPY0200 and SPY0619 texts of TypeChecker.ClassScopeRule.cs (ReadPositionPhrase: "a '@static'
    // initializer", "a 'const' initializer"; LambdaBodyPhrase, ComprehensionBodyPhrase, NestedTypeBodyPhrase; the
    // SPY0619 sentence of TypeChecker.OrderScopeAmbiguity.cs carries the same position phrase).
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>A lambda's body in a class-level initializer (plan-777361 D4).</summary>
    internal const string LambdaBodyPhrase = "inside a lambda's body";

    /// <summary>A comprehension's body in a class-level initializer, all but its first iterable (plan-777361 D4).</summary>
    internal const string ComprehensionBodyPhrase = "inside a comprehension's body";

    /// <summary>A nested type's body, read from for an enclosing type's member (plan-777361 D4, R-KG).</summary>
    internal const string NestedTypeBodyPhrase = "inside a nested type's body";

    /// <summary>Every position phrase a class-body refusal can carry; pairwise non-overlapping (self-checked).</summary>
    private static readonly string[] ScopePhrases =
    {
        FieldInitializerPhrase, PropertyDefaultPhrase, StaticInitializerPhrase, ConstInitializerPhrase,
        ParameterDefaultPhrase, MethodBodyPhrase, LambdaBodyPhrase, ComprehensionBodyPhrase, NestedTypeBodyPhrase,
    };

    // ---------------------------------------------------------------------------------------------------------------
    // The axes.
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>A scope: its id, the reader's expression around the read (<c>§</c>), whether it is a nested type's
    /// body (and its depth), and the phrase of the body it is (null: it stands in the initializer, D3's).</summary>
    internal sealed record ReadScope(string Name, string Template, int NestedDepth, string? BodyPhrase);

    internal static readonly ReadScope[] ReadScopes =
    {
        new("own-body", "§", 0, null),
        new("lambda-default", "(lambda p: int = §: p)()", 0, null),
        new("comprehension-first-iterable", "[v0 for v0 in [§]][0]", 0, null),
        new("lambda-body", "(lambda: §)()", 0, LambdaBodyPhrase),
        new("comprehension-body", "[§ for v0 in [1]][0]", 0, ComprehensionBodyPhrase),
        new("nested-type-depth-1", "§", 1, NestedTypeBodyPhrase),
        new("nested-type-depth-2", "§", 2, NestedTypeBodyPhrase),
    };

    /// <summary>A member kind: its id, its declaration lines (body-relative), the bare read, its value, the module
    /// binding of the same name and that binding's value, and whether it is a type-level VARIABLE, an instance one or a
    /// TYPE (a class-body nested type, which D4's crossing does not hide).</summary>
    internal sealed record ScopeMember(
        string Name, string[] Lines, string Read, int Value, string[] OuterLines, int OuterValue, string Level);

    internal static readonly ScopeMember[] ScopeMembers =
    {
        new("const", new[] { "const K: int = 1" }, "K", 1, new[] { "K: int = 91" }, 91, "type-level"),
        new("static-field", new[] { "@static", "s: int = 2" }, "s", 2, new[] { "s: int = 92" }, 92, "type-level"),
        new("instance-field", new[] { "f: int = 3" }, "f", 3, new[] { "f: int = 93" }, 93, "instance"),
        new("type", new[] { "class T:", "    @static", "    v: int = 4", "    w: int = 4" }, "T.v", 4,
            new[] { "class T:", "    @static", "    v: int = 94", "    w: int = 94" }, 94, "type"),
    };

    /// <summary>A host: its keyword, the member kinds it holds, its own-level reader (a <c>@static</c> field, or for
    /// the interface a <c>const</c>, the one initializer an interface holds) and that reader's phrase.</summary>
    internal sealed record ScopeHost(string Name, string[] Kinds, string[] ReaderLines, string ReaderUse, string ReaderPhrase);

    internal static readonly ScopeHost[] ScopeHosts =
    {
        new("class", new[] { "const", "static-field", "instance-field", "type" }, new[] { "@static", "b: int = ¤" }, "Host.b", StaticInitializerPhrase),
        new("struct", new[] { "const", "static-field", "instance-field", "type" }, new[] { "@static", "b: int = ¤" }, "Host.b", StaticInitializerPhrase),
        new("interface", new[] { "const", "type" }, new[] { "const B: int = ¤" }, "Host.B", ConstInitializerPhrase),
    };

    /// <summary>Why no union cell exists: a union body holds only <c>case</c>s and methods. The parser refuses a
    /// <c>const</c>, a <c>@static</c> member and a nested <c>class</c> there (SPY0104 "Expected Case"), so a union declares
    /// no class variable and no nested type for any scope to read, and holds no class-level initializer for a lambda or
    /// a comprehension to stand in. Held by <see cref="ScopeExclusions_HoldTheirReason"/>.</summary>
    internal const string UnionExclusion =
        "a union body holds only cases and methods (SPY0104 for const, @static and a nested class): no class variable, no nested type, no initializer";

    /// <summary>Why the interface has no <c>@static</c>-field or instance-field cells: an interface's non-const field
    /// is not a class variable the type body binds — a non-const field is an abstract property and a <c>@static</c> field
    /// is SPY0908 CS0120 — and the plan's generator excludes an interface's members (#2383, #2111). Its <c>const</c> and
    /// its nested types are cells.</summary>
    internal const string InterfaceFieldExclusion =
        "an interface's @static and instance fields are not class variables (#2383: an abstract property; @static is SPY0908 CS0120)";

    internal static readonly string[] ScopeOrders = { "before", "after" };
    internal static readonly string[] ScopeOuters = { "none", "module" };

    // ---------------------------------------------------------------------------------------------------------------
    // The contract: a literal table.
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>What a row decides: run the member's value, run the outer binding's, or refuse with one code whose text
    /// names the reader's position (<c>Reader</c>), the body's (<c>Body</c>), or no position (SPY0401).</summary>
    internal enum ScopeVerdict
    {
        RunMember,
        RunOuter,
        RefuseAtReader,
        RefuseNamingBody,
        RefuseConstantPosition,
    }

    /// <summary>One row: its rule, the scopes, kinds and order/outer pairs it covers, its verdict and code, and, for a
    /// row that runs where python raises NameError, why that is no twin.</summary>
    internal sealed record ScopeRule(
        string Rule, string[] Scopes, string[] Kinds, string[] OrderOuter, ScopeVerdict Verdict, string? Code, string? NoTwin = null);

    private static readonly string[] InInitializer = { "own-body", "lambda-default", "comprehension-first-iterable" };
    private static readonly string[] Bodies = { "lambda-body", "comprehension-body", "nested-type-depth-1", "nested-type-depth-2" };
    private static readonly string[] AnyKind = { "const", "static-field", "instance-field", "type" };
    private static readonly string[] Variables = { "const", "static-field", "instance-field" };

    /// <summary>
    /// plan-777361 D3 and D4, as ruled. Rows are disjoint; every cell matches exactly one.
    /// </summary>
    internal static readonly ScopeRule[] ScopeContract =
    {
        // D3 (N2): at or after the reader, under an outer binding: one SPY0619 in every position and for every member
        // kind, instance and nested type included (lead ruling on T9 H1), judged before the kind refusal and SPY0401 —
        // the lambda's eager default too (ruling 19: it stands in the initializer).
        new("D3 N2", InInitializer, AnyKind, new[] { "after/module" }, ScopeVerdict.RefuseAtReader, "SPY0619"),

        // D3: outside N2 an instance member keeps its kind refusal (a '@static'/'const' initializer has no instance).
        new("D3 kind refusal", InInitializer, new[] { "instance-field" }, new[] { "before/none", "before/module", "after/none" },
            ScopeVerdict.RefuseAtReader, "SPY0200"),

        // D3: outside N2 a parameter default keeps SPY0401 for a non-constant (a lambda's default, as a def's: ruling 19).
        new("D3 constant position", new[] { "lambda-default" }, new[] { "static-field", "type" },
            new[] { "before/none", "before/module", "after/none" }, ScopeVerdict.RefuseConstantPosition, "SPY0401"),

        // D3: earlier, the member, under an outer binding too (the innermost scope wins: N1). In a lambda's default only
        // the constant member reaches it (the row above refuses the rest).
        new("D3 earlier", new[] { "own-body", "comprehension-first-iterable" }, new[] { "const", "static-field", "type" },
            new[] { "before/none", "before/module" }, ScopeVerdict.RunMember, null),
        new("D3 earlier (constant default)", new[] { "lambda-default" }, new[] { "const" }, new[] { "before/none", "before/module" },
            ScopeVerdict.RunMember, null),

        // D3: at or after with no outer binding, the member: a forward read (N3 initializes it first).
        new("D3 forward (N3)", new[] { "own-body", "comprehension-first-iterable" }, new[] { "const", "static-field", "type" },
            new[] { "after/none" }, ScopeVerdict.RunMember, null, NoTwin: ForwardReadNoTwin),
        new("D3 forward (constant default)", new[] { "lambda-default" }, new[] { "const" }, new[] { "after/none" },
            ScopeVerdict.RunMember, null, NoTwin: ForwardReadNoTwin),

        // D4 (R-Y): a body that does not see the type body's names reads the binding outside the class — a variable
        // because the walk crosses the type body, a type by ruling A's yield for a value read, in a nested type's body as
        // in a lambda's or a comprehension's (lead ruling on T9 H2).
        new("D4 R-Y", Bodies, AnyKind, new[] { "before/module", "after/module" }, ScopeVerdict.RunOuter, null),

        // D4: with no outer binding, a class variable is one SPY0200 naming the body.
        new("D4 hidden", Bodies, Variables, new[] { "before/none", "after/none" }, ScopeVerdict.RefuseNamingBody, "SPY0200"),

        // Q-T5 (a): with no outer binding a class-body type binds bare from a body (C#'s nested-type visibility).
        new("Q-T5 (a)", Bodies, new[] { "type" }, new[] { "before/none", "after/none" }, ScopeVerdict.RunMember, null,
            NoTwin: "Q-T5 (a): a class-body type binds bare from a body, C#'s nested-type visibility; python's NameError is no twin"),
    };

    private const string ForwardReadNoTwin = "N1 + N3: a forward read python refuses only by order (NameError)";

    private static bool ScopeRuleMatches(ScopeRule rule, string scope, string kind, string order, string outer)
        => rule.Scopes.Contains(scope) && rule.Kinds.Contains(kind) && rule.OrderOuter.Contains($"{order}/{outer}");

    /// <summary>Python's reading of the same program (python3.15 -I, CPython 3.15.2: 336/336 twins): a position standing
    /// in the class body reads the member declared above it, else the outer binding, else NameError; a body never sees
    /// the class body (python's class bodies do not nest, and lambdas and comprehension bodies are function scopes), so
    /// it reads the outer binding or raises NameError. Null is NameError.</summary>
    internal static int? PythonReads(ReadScope scope, ScopeMember member, string order, string outer)
        => scope.BodyPhrase == null
            ? order == "before" ? member.Value : outer == "module" ? member.OuterValue : null
            : outer == "module" ? member.OuterValue : null;

    /// <summary>One scope cell.</summary>
    internal sealed record ScopeCell(
        string Id, ScopeHost Host, ReadScope Scope, ScopeMember Member, string Order, string Outer, string Source,
        ScopeRule Rule, (string Code, int Line, int Column)? ExpectedError, string? Phrase, string? ExpectedStdout,
        int? Python, string ControlSource, int ReadLine, int ReadColumn);

    /// <summary>The program of one cell (and, with <paramref name="read"/> renamed, its positive control).</summary>
    private static (string Source, int ReadLine, int ReadColumn, int ParameterColumn, string Use) ScopeProgram(
        ScopeHost host, ReadScope scope, ScopeMember member, string order, string outer, string read)
    {
        var lines = new List<string>();
        if (outer == "module")
        {
            lines.AddRange(member.OuterLines);
            lines.Add("");
            lines.Add("");
        }

        lines.Add($"{host.Name} Host:");
        if (order == "before")
        {
            lines.AddRange(member.Lines.Select(Indent));
            lines.Add("");
        }

        var expression = scope.Template.Replace("§", "¤", StringComparison.Ordinal);
        string[] reader;
        string use;
        switch (scope.NestedDepth)
        {
            case 0:
                reader = host.ReaderLines.Select(l => l.Replace("¤", expression, StringComparison.Ordinal)).ToArray();
                use = host.ReaderUse;
                break;
            case 1:
                reader = new[] { "class I:", "    @static", $"    b: int = {expression}" };
                use = "Host.I.b";
                break;
            default:
                reader = new[] { "class I:", "    class J:", "        @static", $"        b: int = {expression}" };
                use = "Host.I.J.b";
                break;
        }

        int readLine = 0, readColumn = 0, parameterColumn = 0;
        foreach (var template in reader)
        {
            var line = Indent(template);
            var mark = line.IndexOf('¤', StringComparison.Ordinal);
            if (mark >= 0)
            {
                readLine = lines.Count + 1;
                readColumn = mark + 1;
                line = line.Replace("¤", read, StringComparison.Ordinal);
                var lambdaParameter = line.IndexOf("lambda p", StringComparison.Ordinal);
                parameterColumn = lambdaParameter < 0 ? 0 : lambdaParameter + "lambda ".Length + 1;
            }

            lines.Add(line);
        }

        if (order == "after")
        {
            lines.Add("");
            lines.AddRange(member.Lines.Select(Indent));
        }

        lines.AddRange(new[] { "", "", "def main() -> None:", $"    print({use})", "" });
        return (string.Join("\n", lines), readLine, readColumn, parameterColumn, use);
    }

    internal static IEnumerable<ScopeCell> ScopeCells()
    {
        foreach (var host in ScopeHosts)
            foreach (var scope in ReadScopes)
                foreach (var member in ScopeMembers.Where(m => host.Kinds.Contains(m.Name)))
                    foreach (var order in ScopeOrders)
                        foreach (var outer in ScopeOuters)
                            yield return ScopeCellOf(host, scope, member, order, outer);
    }

    private static ScopeCell ScopeCellOf(ScopeHost host, ReadScope scope, ScopeMember member, string order, string outer)
    {
        var (source, readLine, readColumn, parameterColumn, _) = ScopeProgram(host, scope, member, order, outer, member.Read);
        // The positive control: the read renamed to a name nothing binds (K -> Kq, T.v -> Tq.v).
        var unbound = member.Read.Contains('.') ? "Tq.v" : member.Read + "q";
        var (control, _, _, _, _) = ScopeProgram(host, scope, member, order, outer, unbound);
        var matching = ScopeContract.Where(r => ScopeRuleMatches(r, scope.Name, member.Name, order, outer)).ToList();
        var rule = matching.Count == 1
            ? matching[0]
            : throw new InvalidOperationException(
                $"{host.Name} × {scope.Name} × {member.Name} × {order} × {outer} matches {matching.Count} contract rows: "
                + string.Join(", ", matching.Select(m => m.Rule)));
        var id = $"class-body-scope × {host.Name} × {scope.Name} × {member.Name} × {order} × {outer}";
        (string, int, int)? error = rule.Verdict switch
        {
            ScopeVerdict.RefuseConstantPosition => (rule.Code!, readLine, parameterColumn),
            ScopeVerdict.RefuseAtReader or ScopeVerdict.RefuseNamingBody => (rule.Code!, readLine, readColumn),
            _ => null,
        };
        var phrase = rule.Verdict switch
        {
            ScopeVerdict.RefuseAtReader => host.ReaderPhrase,
            ScopeVerdict.RefuseNamingBody => scope.BodyPhrase,
            _ => null,
        };
        var stdout = rule.Verdict switch
        {
            ScopeVerdict.RunMember => $"{member.Value}\n",
            ScopeVerdict.RunOuter => $"{member.OuterValue}\n",
            _ => null,
        };
        return new ScopeCell(id, host, scope, member, order, outer, source, rule, error, phrase, stdout,
            PythonReads(scope, member, order, outer), control, readLine, readColumn);
    }

    /// <summary>Every ratcheted id of the scope matrix.</summary>
    internal static IEnumerable<string> ScopeCellIds() => ScopeCells().Select(c => c.Id);

    [Fact]
    public void ScopeCells_CoverEveryAxis_AnchoredToLiterals()
    {
        Assert.Equal(7, ReadScopes.Length);
        Assert.Equal(3, ScopeHosts.Length);
        Assert.Equal(4, ScopeMembers.Length);
        var cells = ScopeCells().ToList();
        // Per scope: class and struct 4 kinds × 2 orders × 2 outers = 16 each, the interface 2 kinds = 8.
        foreach (var scope in ReadScopes)
        {
            Assert.Equal(16, cells.Count(c => c.Scope == scope && c.Host.Name == "class"));
            Assert.Equal(16, cells.Count(c => c.Scope == scope && c.Host.Name == "struct"));
            Assert.Equal(8, cells.Count(c => c.Scope == scope && c.Host.Name == "interface"));
        }

        Assert.Equal(7 * 40, cells.Count);
        Assert.Equal(cells.Count, cells.Select(c => c.Id).Distinct(StringComparer.Ordinal).Count());
        // Every row decides at least one cell (each cell matching exactly one row is ScopeCellOf's own check).
        foreach (var rule in ScopeContract)
            Assert.True(cells.Any(c => ReferenceEquals(c.Rule, rule)), $"contract row '{rule.Rule}' decides no cell");

        // Literal counts per row: 2 kind-rich hosts × n + the interface's.
        int Count(string rule) => cells.Count(c => c.Rule.Rule == rule);
        Assert.Equal(3 * (2 * 4 + 2), Count("D3 N2"));                         // 3 initializer scopes, after × module
        Assert.Equal(3 * 2 * 3, Count("D3 kind refusal"));                      // instance field, 3 pairs, class + struct
        Assert.Equal(2 * 2 * 3 + 1 * 3, Count("D3 constant position"));         // lambda default: static field + type; interface: type
        Assert.Equal(2 * (2 * 3 + 2) * 2, Count("D3 earlier"));                // own body + first iterable, 3 kinds (interface 2) × 2 outers
        Assert.Equal(3 * 2, Count("D3 earlier (constant default)"));
        Assert.Equal(2 * (2 * 3 + 2), Count("D3 forward (N3)"));
        Assert.Equal(3, Count("D3 forward (constant default)"));
        Assert.Equal(4 * 2 * (2 * 4 + 2), Count("D4 R-Y"));
        Assert.Equal(4 * 2 * (2 * 3 + 1), Count("D4 hidden"));
        Assert.Equal(4 * 2 * 3, Count("Q-T5 (a)"));
        Assert.Equal(cells.Count, ScopeContract.Sum(r => Count(r.Rule)));

        // One diagnostic or one value, never both; a refused SPY0200/SPY0619 names a phrase.
        foreach (var cell in cells)
        {
            Assert.True((cell.ExpectedError == null) == (cell.ExpectedStdout != null), cell.Id);
            Assert.True(cell.ExpectedError?.Code is not ("SPY0200" or "SPY0619") || cell.Phrase != null, cell.Id);
            Assert.True(cell.ReadLine > 0 && cell.ReadColumn > 0, $"{cell.Id}: the read has no position");
        }

        // The phrases are pairwise non-overlapping, so "names exactly one" is decidable.
        foreach (var a in ScopePhrases)
            foreach (var b in ScopePhrases.Where(b => !ReferenceEquals(a, b)))
                Assert.False(a.Contains(b, StringComparison.Ordinal), $"phrase '{a}' contains '{b}'");
        // The members' values are disjoint from the outer bindings'.
        Assert.Empty(ScopeMembers.Select(m => m.Value).Intersect(ScopeMembers.Select(m => m.OuterValue)));
        Assert.Equal(ScopeMembers.Length, ScopeMembers.Select(m => m.Value).Distinct().Count());
    }

    /// <summary>The N1 headline over the table: a cell that runs prints python's value, or python raises NameError and
    /// its row names why that is no twin. A refused cell may be one python runs (Sharpy refuses).</summary>
    [Fact]
    public void ScopeContract_RunsOnlyWherePythonAgreesOrHasNoTwin()
    {
        var noTwin = new List<string>();
        foreach (var cell in ScopeCells().Where(c => c.ExpectedStdout != null))
        {
            if (cell.Python is { } value)
            {
                Assert.True(cell.ExpectedStdout == $"{value}\n", $"{cell.Id}: the table runs {cell.ExpectedStdout!.Trim()}, python prints {value}");
                continue;
            }

            Assert.True(cell.Rule.NoTwin != null, $"{cell.Id}: python raises NameError and row '{cell.Rule.Rule}' names no reason");
            noTwin.Add(cell.Id);
        }

        // The no-twin cells: the D3 forward reads (own body and first iterable: 3 kinds per class/struct, 2 for the
        // interface; the lambda default's const in every host) and Q-T5 (a)'s 24.
        Assert.Equal(2 * (2 * 3 + 2) + 3 + 4 * 2 * 3, noTwin.Count);
        // Every running row is anchored: a running cell under a NoTwin row is only ever one python refuses.
        foreach (var cell in ScopeCells().Where(c => c.Rule.NoTwin != null))
            Assert.Null(cell.Python);
    }

    /// <summary>The exclusions' reasons, held: a union body refuses each class-level member kind the matrix declares.</summary>
    [Fact]
    public void ScopeExclusions_HoldTheirReason()
    {
        var api = new CompilerApi(null, new[] { SharpyCoreReference.Location });
        Assert.Contains("SPY0104", UnionExclusion, StringComparison.Ordinal);
        Assert.Contains("#2383", InterfaceFieldExclusion, StringComparison.Ordinal);
        // Positive control: a union of cases alone analyses clean, so the refusals below are the members'.
        var clean = api.Analyze("union U:\n    case A(v: int)\n    case B()\n\n\ndef main() -> None:\n    print(\"ok\")\n", CancellationToken.None);
        Assert.DoesNotContain(clean.Diagnostics, d => d.IsError);
        foreach (var member in ScopeMembers.Select(m => m.Lines).Append(new[] { "class I:", "    @static", "    b: int = 0" }))
        {
            var source = string.Join("\n", new[] { "union U:", "    case A(v: int)", "    case B()" }.Concat(member.Select(Indent))
                .Concat(new[] { "", "", "def main() -> None:", "    print(\"ok\")", "" }));
            var result = api.Analyze(source, CancellationToken.None);
            Assert.True(result.Diagnostics.Any(d => d.IsError && d.Code == DiagnosticCodes.Parser.ExpectedToken),
                $"a union body admits '{member[0]}': the union exclusion's reason no longer holds — give the union its cells");
        }
    }

    [Fact]
    public void ScopeRead_HasOneVerdictPerScopeHostKindOrder()
    {
        var allowlist = TypeDefinitionOwnSymbolMatrixTests.LoadAllowlist(out var problems);
        var api = new CompilerApi(null, new[] { SharpyCoreReference.Location });
        var red = new List<string>();

        // Annotation controls (hard; lead ruling (i), ruling A, and ruling A′ on plan-777361 T5b, CPython 3.15.2). An annotation
        // is evaluated, if at all, in the annotation scope of the type it stands in, which sees that type and no enclosing
        // one: it yields iff its walk crossed a type body below the declaring type; otherwise (ruling A) it does not yield.
        // (a) In a nested type's body under a module binding of the name the annotation reads the module T, as the value
        //     does (python: `annotationlib.get_annotations(Host.I)['b'] is T`): `b: T = T()` runs and prints the module's 94.
        // (b) With no outer binding the annotation there binds the class-body type (Q-T5 (a)): `b: T = Host.T()` prints 4.
        // (c) The declaring type's own method signature crosses no type body, so under the module binding it keeps the
        //     class-body type (ruling A): a `Host.T` argument prints 4. The yield is position-keyed, never a blanket one.
        var annotatedType = ScopeMembers.Single(m => m.Name == "type");
        foreach (var host in ScopeHosts)
            foreach (var order in ScopeOrders)
            {
                foreach (var depth in new[] { 1, 2 })
                    foreach (var (outer, value, expectedValue) in new[] { (true, "T()", "94"), (false, "Host.T()", "4") })
                    {
                        var reader = depth == 1
                            ? new[] { "class I:", "    @static", $"    b: T = {value}" }
                            : new[] { "class I:", "    class J:", "        @static", $"        b: T = {value}" };
                        AnnotationControl($"{host.Name} × depth {depth} × {order} × {(outer ? "module" : "none")}", host, order, outer,
                            reader, depth == 1 ? "Host.I.b.w" : "Host.I.J.b.w", expectedValue);
                    }

                // Not in the interface host: an interface's '@static' method is SPY0908 CS0120 whatever it reads (#2111, the
                // NR rows typemember/interface/static-method/*), so it would control nothing here.
                if (host.Name != "interface")
                    AnnotationControl($"{host.Name} × own method signature × {order} × module", host, order, outer: true,
                        new[] { "@static", "def own(x: T) -> int:", "    return x.w" }, "Host.own(Host.T())", "4");
            }

        void AnnotationControl(string id, ScopeHost host, string order, bool outer, string[] reader, string use, string expectedValue)
        {
            var body = order == "before" ? annotatedType.Lines.Append("").Concat(reader) : reader.Append("").Concat(annotatedType.Lines);
            var source = string.Join("\n", (outer ? annotatedType.OuterLines : Array.Empty<string>()).Concat(new[] { "", "", $"{host.Name} Host:" })
                .Concat(body.Select(Indent)).Concat(new[] { "", "", "def main() -> None:", $"    print({use})", "" }));
            var analysis = api.Analyze(source, CancellationToken.None);
            var run = CompileAndExecute(source);
            if (analysis.Diagnostics.Any(d => d.IsError) || !run.Success || run.StandardOutput != expectedValue + "\n")
                problems.Add($"annotation control {id}: errors [{Fingerprint(analysis.Diagnostics.Where(d => d.IsError))}] "
                    + $"success={run.Success} stdout=[{run.StandardOutput.ReplaceLineEndings("\\n")}], expected {expectedValue} "
                    + string.Join(" | ", run.CompilationErrors).ReplaceLineEndings(" "));
        }

        var ran = 0;
        foreach (var cell in ScopeCells())
        {
            var result = api.Analyze(cell.Source, CancellationToken.None);
            var errors = result.Diagnostics.Where(d => d.IsError).ToList();
            Output.WriteLine($"{cell.Id} [{cell.Rule.Rule}]: {Fingerprint(result.Diagnostics)}");
            var failures = new List<string>();

            var internalUnderAnalyze = result.Diagnostics.Where(d => (d.Code ?? "").StartsWith("SPY09", StringComparison.Ordinal)).ToList();
            if (internalUnderAnalyze.Count > 0)
                problems.Add($"{cell.Id}: an internal error under Analyze (hard, never allowlisted): "
                    + string.Join(" | ", internalUnderAnalyze.Select(d => d.Message)).ReplaceLineEndings(" "));

            var expected = cell.ExpectedError is { } e ? new List<string> { $"{e.Code}@{e.Line}:{e.Column}" } : new List<string>();
            var actual = errors.Select(d => $"{d.Code ?? "-"}@{d.Line}:{d.Column}").OrderBy(s => s, StringComparer.Ordinal).ToList();
            if (!expected.SequenceEqual(actual, StringComparer.Ordinal))
            {
                var underRun = "";
                if (actual.Count == 0)
                {
                    var silent = CompileAndExecute(cell.Source);
                    underRun = silent.Success
                        ? $" — under run it RUNS, stdout=[{silent.StandardOutput.ReplaceLineEndings("\\n")}]"
                        : $" — under run: {RunFingerprint(silent)}";
                }

                failures.Add($"errors are [{string.Join(" ", actual)}], expected [{string.Join(" ", expected)}]{underRun}");
            }

            // The refusal's text: its position's phrase and no other position's.
            if (cell.Phrase is { } phrase && errors.FirstOrDefault(d => d.Code == cell.ExpectedError!.Value.Code) is { } refusal)
            {
                if (!refusal.Message.Contains(phrase, StringComparison.Ordinal))
                    failures.Add($"the {refusal.Code} does not name the position ('{phrase}'): \"{refusal.Message}\"");
                var others = ScopePhrases.Where(p => p != phrase && refusal.Message.Contains(p, StringComparison.Ordinal)).ToList();
                if (others.Count > 0)
                    failures.Add($"the {refusal.Code} names another position ({string.Join(", ", others.Select(o => $"'{o}'"))}): \"{refusal.Message}\"");
            }

            if (cell.ExpectedStdout is { } stdout)
            {
                // The positive control of "no diagnostic" (hard): the same program with the read renamed to a name nothing
                // binds is refused at the read, so the checker does judge a read in this position.
                var control = api.Analyze(cell.ControlSource, CancellationToken.None);
                if (!control.Diagnostics.Any(d => d.IsError && d.Code == DiagnosticCodes.Semantic.UndefinedVariable
                        && d.Line == cell.ReadLine && d.Column == cell.ReadColumn))
                    problems.Add($"{cell.Id}: positive control (read renamed, unbound) is not SPY0200@{cell.ReadLine}:{cell.ReadColumn}: "
                        + $"[{Fingerprint(control.Diagnostics.Where(d => d.IsError))}]");

                if (actual.Count == 0)
                {
                    ran++;
                    var run = CompileAndExecute(cell.Source);
                    var internalCodes = InternalCodes(run);
                    if (internalCodes.Count > 0)
                        failures.Add($"an internal error under run: {RunFingerprint(run)}");
                    if (!run.Success || run.StandardOutput != stdout)
                        failures.Add($"run: success={run.Success} stdout=[{run.StandardOutput.ReplaceLineEndings("\\n")}], expected [{stdout.ReplaceLineEndings("\\n")}] "
                            + string.Join(" | ", run.CompilationErrors).ReplaceLineEndings(" "));
                }
            }

            if (failures.Count > 0)
                Output.WriteLine($"    red: {string.Join("; ", failures)}");
            TypeDefinitionOwnSymbolMatrixTests.Ratchet(cell.Id, failures, allowlist, problems, red);
        }

        Output.WriteLine($"{ScopeCells().Count()} class-body-scope cells, {ran} executed, {red.Count} allowlisted red");
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }
}
