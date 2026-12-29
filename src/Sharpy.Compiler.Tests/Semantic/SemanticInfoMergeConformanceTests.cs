using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using FluentAssertions;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Tests.Helpers;
using Xunit;

namespace Sharpy.Compiler.Tests.Semantic;

/// <summary>
/// Conformance test enforcing that every node-keyed side-table on <see cref="SemanticInfo"/> is
/// merged in <c>SemanticInfo.MergeFrom</c> (Critical Rule 2 / #1042).
///
/// <para>
/// Type checking runs per-file against a local <c>SemanticInfo</c>, which is then merged into the
/// shared project-level instance the emitter (and the generator sub-pipeline, validators, LSP)
/// read from. A side-table field that is not copied in <c>MergeFrom</c> is silently dropped in that
/// per-file → project merge — the failure mode that hid <c>_generatorBindings</c> from the source
/// generator pipeline (#1042). The guard is BEHAVIORAL (#1887): it reflects every side-table field,
/// fabricates one entry per field on a source <c>SemanticInfo</c>, runs the real
/// <c>MergeFrom</c>, and asserts the entry reached the target. The former source-text scan
/// ("is the field name mentioned inside the MergeFrom body?") passed vacuously — a field mentioned
/// in a comment, or copied into the WRONG dictionary, or with the copy statement present but the
/// key silently dropped by a comparer mismatch, all read as "referenced". A round-trip cannot.
/// </para>
/// </summary>
public class SemanticInfoMergeConformanceTests
{
    /// <summary>
    /// Fields deliberately excluded from the "must be merged" check, each with a justification.
    /// Currently empty: every side-table (including the symbol-keyed <c>_symbolReferences</c>, which
    /// <c>MergeFrom</c> merges with a bag-union) must survive the per-file → project merge. The
    /// count is anchored to 0 so an entry added here is a visible edit.
    /// </summary>
    private static readonly HashSet<string> Allowlist = new(StringComparer.Ordinal)
    {
        // (intentionally empty — add a field here only with a written reason it must NOT merge)
    };

    /// <summary>
    /// The number of side-table fields on SemanticInfo at HEAD. Anchored so the reflective
    /// enumeration below cannot silently go vacuous (a refactor that renamed the collections out of
    /// the filter would drop the count, not pass a zero-field check).
    /// </summary>
    private const int MinimumSideTableFieldCount = 79;

    /// <summary>
    /// The ratchet on the side-table count (#2443, E2 contract item 5): 88
    /// <c>ConcurrentDictionary</c> side-tables at the E2 resume (85 keyed on AST nodes, 3 on
    /// symbols). The emitter port moves facts into the lowering IR, so the count may only fall: a
    /// change that adds a table fails here, and a change that removes one lowers this pin with it.
    /// 87: <c>_augmentedAssignMutations</c> moved onto <c>IrCollectionMutation</c> (P82 tranche 1).
    /// 86: <c>_lambdaBodyLowerings</c> moved onto <c>IrElidedNoneBody</c> (P82 tranche 1).
    /// 85: <c>_optionalStoreWraps</c> moved onto <c>IrOptionalStoreWrap</c>,
    /// <c>IrOptionalWrappedElement</c> and <c>IrOptionalWalrusStore</c> (P82 tranche 1).
    /// 84: <c>_matchScrutineeLowerings</c> moved onto <c>IrTypedNullScrutinee</c> (P82 tranche 2).
    /// 85: <c>_membershipNeedleBindings</c> (P93, PR #2699), raised by the implementing session
    /// without the owner's word; owner, 2026-11-17: not a precedent, the table moves onto an IR node
    /// in the next P82 tranche.
    /// 86: <c>_asyncGuardedUses</c> (P77 D6, plan-775c50 T6): which uses of a Guarded value in an
    /// <c>async def</c> body take the ensure arm, node-keyed on the use.
    /// 87: <c>_importRequirements</c> (P77 D5, plan-775c50 T5): the modules each import statement
    /// makes Python run, node-keyed on the statement.
    /// Owner, 2026-11-18, for 86 and 87: "Raise, not a precedent": both tables move onto IR nodes in
    /// the next P82 tranche, as P93's does.
    /// 88: <c>_checkedAttributeArguments</c> (P78 D8, plan-777361 T10): the attribute arguments the
    /// checker type-checked and bound, node-keyed on the argument. Owner, 2026-11-30: "Raise 88, not
    /// a precedent": the table moves onto an IR node in the next P82 tranche, as 85–87 do.
    /// 89: <c>_declaredNameSymbols</c> (P79 A8, plan-074752 T8): the outer binding each name of a
    /// <c>global</c> / <c>nonlocal</c> statement declares, keyed on the <c>DeclaredName</c> — an
    /// LSP-only fact (hover, go-to-definition, references, rename), no emitter reads it. The plan's
    /// D5 names it ("a new SemanticInfo dictionary, A8's included, joins MergeFrom and the
    /// semanticinfo pin"). Raised at implementation under that sentence and approved by the owner,
    /// "Approve 89 (Recommended)" (2026-12-03, #2424 issuecomment-7388070048).
    /// 90: <c>_n6BodyDeclarations</c> (P79b D1, plan-4f7aad T1): the names each function or accessor
    /// body declares <c>global</c> / <c>nonlocal</c> and each <c>global</c>'s module binding, keyed on
    /// the declaring body and recorded by the checker's pre-pass before any body is checked, so a
    /// consumer ahead of the declaring body (a reader's narrowing flow) has the fact. The plan's D1
    /// names it ("a new SemanticInfo dictionary ... joined to MergeFrom ... pin 89 → 90"); approved by
    /// the owner, "Approve 90 (Recommended)" (2026-12-05, #2424 issuecomment-7429217065).
    /// This pin is raised only on the owner's word, quoted in the pull request body, as a scorecard
    /// baseline is.
    /// </summary>
    private const int MaximumSideTableFieldCount = 90;

    /// <summary>
    /// #1887: the real property — an entry recorded on one SemanticInfo survives <c>MergeFrom</c>
    /// into another — asserted by round-trip over EVERY reflected side-table field, not by a source
    /// scan. For each <c>ConcurrentDictionary&lt;TKey,TValue&gt;</c> field: fabricate a key (a
    /// concrete AST/symbol instance via <see cref="RuntimeHelpers.GetUninitializedObject"/>, a
    /// concrete subtype when the declared key type is an abstract record), add it to
    /// <c>source</c>, merge into an empty <c>target</c>, and assert the key is present. The
    /// symbol-keyed <c>_symbolReferences</c> (bag-union merge) is round-tripped too, asserting the
    /// bag grew by the fabricated reference.
    /// </summary>
    [Fact]
    public void MergeFrom_PreservesEveryEntry_Behaviorally()
    {
        Allowlist.Should().HaveCount(0, "the not-merged roster is empty — every side-table must merge");

        var fields = typeof(SemanticInfo)
            .GetFields(BindingFlags.NonPublic | BindingFlags.Instance)
            .Where(IsSideTableField)
            .Where(f => !Allowlist.Contains(f.Name))
            .ToList();

        fields.Should().HaveCountGreaterThanOrEqualTo(MinimumSideTableFieldCount,
            "the reflective enumeration must see every side-table (a shrunk count means the filter, "
            + "not the merge, changed — the guard would otherwise pass vacuously)");

        var dropped = new List<string>();
        foreach (var field in fields)
        {
            var key = FabricateEntryAndRoundTrip(field);
            if (!key)
                dropped.Add(field.Name);
        }

        dropped.Should().BeEmpty(
            "every node-keyed SemanticInfo side-table must be copied in MergeFrom or it is silently "
            + "dropped in the per-file → project merge that code generation, the generator pipeline, "
            + "validators, and the LSP read from (Critical Rule 2 / #1042). Fields whose fabricated "
            + "entry did NOT survive the merge:\n" + string.Join("\n", dropped));
    }

    /// <summary>
    /// #2443: the side-table count may not grow. Counted by the same reflective filter as the
    /// round-trip above, so a table cannot be added under the merge guard without passing this pin.
    /// </summary>
    [Fact]
    public void SideTableCount_IsPinnedAtOrBelowTheE2Ratchet()
    {
        var count = typeof(SemanticInfo)
            .GetFields(BindingFlags.NonPublic | BindingFlags.Instance)
            .Count(IsSideTableField);

        count.Should().BeLessThanOrEqualTo(MaximumSideTableFieldCount,
            "SemanticInfo side-tables are being drained into the lowering IR (#2443); a new fact belongs "
            + "in the lowering pass, not in a new node-keyed dictionary");
        count.Should().BeGreaterThanOrEqualTo(MinimumSideTableFieldCount,
            "the reflective filter must still see the side-tables (the pin would otherwise pass vacuously)");
    }

    /// <summary>
    /// #2443: a key present in both operands of <c>MergeFrom</c> with DIFFERENT values throws,
    /// naming the table and the node's position, instead of keeping the first value and dropping
    /// the second. Planted on the public setter so the conflict is a real one.
    /// </summary>
    [Fact]
    public void MergeFrom_ConflictingValuesForOneKey_Throws()
    {
        var node = new Identifier { Name = "x", LineStart = 3, ColumnStart = 7 };
        var project = new SemanticInfo();
        project.SetExpressionType(node, SemanticType.Int);

        var perFile = new SemanticInfo { CurrentFilePath = "conflict.spy" };
        perFile.SetExpressionType(node, SemanticType.Str);

        var merge = () => project.MergeFrom(perFile);

        var thrown = merge.Should().Throw<Sharpy.Compiler.Diagnostics.SemanticInfoMergeConflictException>().Which;
        thrown.TableName.Should().Be("_expressionTypes");
        thrown.Key.Should().Be("conflict.spy: Identifier at 3:7");
        project.GetExpressionType(node).Should().Be(SemanticType.Int, "the target's value is not overwritten");
    }

    /// <summary>
    /// Positive control for the conflict assertion: the same key with an EQUAL value merges
    /// silently, including a list-valued table whose two copies are distinct list instances.
    /// </summary>
    [Fact]
    public void MergeFrom_EqualValuesForOneKey_Merges()
    {
        var node = new Identifier { Name = "x" };
        var call = new FunctionCall { Function = new Identifier { Name = "f" } };
        var project = new SemanticInfo();
        project.SetExpressionType(node, SemanticType.Int);
        project.SetInferredTypeArguments(call, new List<SemanticType> { SemanticType.Int });

        var perFile = new SemanticInfo();
        perFile.SetExpressionType(node, SemanticType.Int);
        perFile.SetInferredTypeArguments(call, new List<SemanticType> { SemanticType.Int });

        var merge = () => project.MergeFrom(perFile);

        merge.Should().NotThrow();
        project.GetExpressionType(node).Should().Be(SemanticType.Int);
    }

    /// <summary>
    /// Populates one side-table field on a fresh source SemanticInfo, merges into a fresh empty
    /// target, and reports whether the fabricated key reached the target's copy of the field.
    /// </summary>
    private static bool FabricateEntryAndRoundTrip(FieldInfo field)
    {
        var source = new SemanticInfo();
        var target = new SemanticInfo();

        var keyType = field.FieldType.GetGenericArguments()[0];
        var valueType = field.FieldType.GetGenericArguments()[1];
        var key = FabricateInstance(keyType);

        // _symbolReferences (Symbol -> ConcurrentBag<SymbolReference>) is the one bag-union merge:
        // fabricate a bag holding one reference and assert the target's bag received it.
        if (field.Name == "_symbolReferences")
        {
            var reference = (SymbolReference)RuntimeHelpers.GetUninitializedObject(typeof(SymbolReference));
            var bag = new ConcurrentBag<SymbolReference> { reference };
            ((IDictionary)field.GetValue(source)!)[key] = bag;

            target.MergeFrom(source);

            var targetDict = (IDictionary)field.GetValue(target)!;
            if (!targetDict.Contains(key))
                return false;
            return ((ConcurrentBag<SymbolReference>)targetDict[key]!).Count == 1;
        }

        var value = FabricateValue(valueType);
        ((IDictionary)field.GetValue(source)!)[key] = value;

        target.MergeFrom(source);

        return ((IDictionary)field.GetValue(target)!).Contains(key);
    }

    /// <summary>A field is a side-table if it is a constructed generic that implements the
    /// non-generic <see cref="IDictionary"/> (every SemanticInfo side-table is a
    /// <c>ConcurrentDictionary</c>).</summary>
    private static bool IsSideTableField(FieldInfo field)
        => field.FieldType.IsGenericType
           && typeof(IDictionary).IsAssignableFrom(field.FieldType);

    /// <summary>
    /// Fabricates a usable dictionary KEY of the declared type: a string probe, a value-type
    /// default, or — for a reference type — an uninitialized instance of the type itself, or of its
    /// first concrete subtype when the declared type is abstract (the four AST base records
    /// <c>Expression</c>/<c>Node</c>/<c>Pattern</c>/<c>Statement</c> and <c>Symbol</c> are abstract,
    /// and <see cref="RuntimeHelpers.GetUninitializedObject"/> throws on an abstract type).
    /// </summary>
    private static object FabricateInstance(Type type)
    {
        if (type == typeof(string))
            return "probe";
        if (type.IsValueType)
            return Activator.CreateInstance(type)!;

        var concrete = type.IsAbstract ? FirstConcreteSubtype(type) : type;
        return RuntimeHelpers.GetUninitializedObject(concrete);
    }

    /// <summary>
    /// A dictionary VALUE only needs to be assignable to the value type for <c>TryAdd</c> to store
    /// it; the round-trip asserts on the key, not the value. A string maps to a probe, a value type
    /// to its default (boxed), a reference type to null.
    /// </summary>
    private static object? FabricateValue(Type type)
    {
        if (type == typeof(string))
            return "probe";
        return type.IsValueType ? Activator.CreateInstance(type) : null;
    }

    private static Type FirstConcreteSubtype(Type abstractType)
        => abstractType.Assembly.GetTypes()
            .First(t => !t.IsAbstract && !t.IsInterface && !t.ContainsGenericParameters
                        && abstractType.IsAssignableFrom(t));

    /// <summary>
    /// Regression for #1042: a generator binding recorded on one SemanticInfo must survive
    /// <see cref="SemanticInfo.MergeFrom"/> into another. Before the fix, <c>_generatorBindings</c>
    /// was absent from <c>MergeFrom</c>, so bindings populated per-file never reached the merged
    /// project SemanticInfo the generator sub-pipeline enumerates — no source generator ran.
    /// </summary>
    [Fact]
    public void MergeFrom_CarriesGeneratorBindings()
    {
        var perFile = new SemanticInfo();
        var declaration = new PassStatement();
        var generatorType = new TypeSymbol { Name = "MyGenerator", Kind = SymbolKind.Type };
        var trigger = new Decorator { QualifiedParts = ImmutableArray.Create("my_generator") };
        perFile.AddGeneratorBinding(declaration, generatorType, trigger);

        var project = new SemanticInfo();
        project.MergeFrom(perFile);

        var merged = project.GetAllGeneratorBindings().ToList();
        merged.Should().ContainSingle("the generator binding must survive the per-file → project merge");
        merged[0].Bindings.Should().ContainSingle();
        merged[0].Bindings[0].GeneratorType.Name.Should().Be("MyGenerator");
    }

    /// <summary>
    /// A narrowed-read lowering recorded on one SemanticInfo must survive
    /// <see cref="SemanticInfo.MergeFrom"/> into another. Codegen reads narrowing accessors from the
    /// merged project-level SemanticInfo; if <c>_narrowedReadLowerings</c> were absent from
    /// <c>MergeFrom</c>, narrowed reads in imported modules would silently emit no accessor (#1081).
    /// </summary>
    [Fact]
    public void MergeFrom_CarriesNarrowedReadLowerings()
    {
        var perFile = new SemanticInfo();
        var readNode = new Identifier { Name = "x" };
        perFile.SetNarrowedReadLowering(readNode, new NarrowedReadLowering(NarrowedReadKind.UnwrapOptional));

        var project = new SemanticInfo();
        project.MergeFrom(perFile);

        var merged = project.GetNarrowedReadLowering(readNode);
        merged.Should().NotBeNull("the narrowed-read lowering must survive the per-file → project merge");
        merged!.Kind.Should().Be(NarrowedReadKind.UnwrapOptional);
    }

    /// <summary>
    /// An iterable-argument mark recorded on one SemanticInfo must survive
    /// <see cref="SemanticInfo.MergeFrom"/> into another. Codegen reads the projection from the
    /// merged project-level SemanticInfo; if <c>_iterableProjections</c> were absent from
    /// <c>MergeFrom</c>, a bare dict passed to a builtin iterable position in an imported module would
    /// silently emit no <c>.Keys()</c> projection and mis-iterate as key/value pairs (#1154), and a
    /// tuple there would lose its typed-array bridge (#1198).
    /// </summary>
    [Fact]
    public void MergeFrom_CarriesIterableProjections()
    {
        var perFile = new SemanticInfo();
        var argNode = new Identifier { Name = "d" };
        perFile.SetIterableProjection(argNode,
            new IterableArgumentProjection(IterableProjectionKind.DictKeys, SemanticType.Str));
        var tupleArgNode = new Identifier { Name = "t" };
        perFile.SetIterableProjection(tupleArgNode,
            new IterableArgumentProjection(IterableProjectionKind.TupleToArray, SemanticType.Int, 2));

        var project = new SemanticInfo();
        project.MergeFrom(perFile);

        var merged = project.GetIterableProjection(argNode);
        merged.Should().Be(new IterableArgumentProjection(IterableProjectionKind.DictKeys, SemanticType.Str),
            "the iterable projection must survive the per-file → project merge");
        project.GetIterableProjection(tupleArgNode).Should().Be(
            new IterableArgumentProjection(IterableProjectionKind.TupleToArray, SemanticType.Int, 2),
            "the tuple bridge's element type and arity must survive the merge too");
    }

    /// <summary>
    /// A GenericReference fact recorded on one SemanticInfo must survive
    /// <see cref="SemanticInfo.MergeFrom"/> into another. Codegen reads the generic-reference lowering
    /// from the merged project-level SemanticInfo; if <c>_genericReferences</c> were absent from
    /// <c>MergeFrom</c>, a generic reference (callee[T, ...]) in an imported module would silently lose
    /// its resolved kind/target/type-args and mis-lower (#1143).
    /// </summary>
    [Fact]
    public void MergeFrom_CarriesGenericReferences()
    {
        var perFile = new SemanticInfo();
        var indexNode = new IndexAccess
        {
            Object = new Identifier { Name = "identity" },
            Index = new Identifier { Name = "int" }
        };
        var target = new FunctionSymbol { Name = "identity", Kind = SymbolKind.Function };
        perFile.SetGenericReference(indexNode, new GenericReference
        {
            Kind = GenericReferenceKind.UserFunction,
            TargetSymbol = target,
            TypeArgs = new[] { (SemanticType)BuiltinType.Int },
            SelectedOverload = target,
        });

        var project = new SemanticInfo();
        project.MergeFrom(perFile);

        var merged = project.GetGenericReference(indexNode);
        merged.Should().NotBeNull("the generic-reference fact must survive the per-file → project merge");
        merged!.Kind.Should().Be(GenericReferenceKind.UserFunction);
        merged.TargetSymbol.Should().BeSameAs(target);
        merged.TypeArgs.Should().ContainSingle().Which.Should().Be(BuiltinType.Int);
    }

    /// <summary>
    /// A declaration→symbol binding recorded on one SemanticInfo must survive
    /// <see cref="SemanticInfo.MergeFrom"/> into another. The LSP reads a file's semantic model
    /// through <c>ProjectAnalysisResult.GetFileResult</c>, which falls back to the merged
    /// project-level instance; if <c>_declarationSymbols</c> were absent from <c>MergeFrom</c>,
    /// an unannotated declaration would resolve to no symbol there and silently show no inferred
    /// type (#1222).
    /// </summary>
    [Fact]
    public void MergeFrom_CarriesDeclarationSymbols()
    {
        var perFile = new SemanticInfo();
        var declaration = new VariableDeclaration { Name = "LIMIT", IsConst = true };
        var symbol = new VariableSymbol { Name = "LIMIT", Kind = SymbolKind.Variable, IsConstant = true };
        perFile.SetDeclarationSymbol(declaration, symbol);

        var project = new SemanticInfo();
        project.MergeFrom(perFile);

        project.GetDeclarationSymbol(declaration).Should().BeSameAs(symbol,
            "the declaration→symbol binding must survive the per-file → project merge");
    }

    [Fact]
    public void MergeFrom_CarriesDefinitelyAssignedBareLocals()
    {
        var perFile = new SemanticInfo();
        var decl = new VariableDeclaration { Name = "x", Type = new TypeAnnotation { Name = "int" } };
        perFile.RecordDefinitelyAssignedBareLocal(decl);

        var project = new SemanticInfo();
        project.MergeFrom(perFile);

        project.IsDefinitelyAssignedBareLocal(decl).Should().BeTrue(
            "the definitely-assigned bare-local fact must survive the per-file → project merge");
    }

    /// <summary>
    /// The same property through a real multi-file compile rather than two hand-built instances:
    /// the merged project SemanticInfo must answer for a declaration in a file that is not the
    /// entry point, and for one nothing references.
    /// </summary>
    [Fact]
    public void ProjectAnalysis_MergesDeclarationSymbolsFromEveryFile()
    {
        using var helper = new ProjectCompilationHelper();
        helper.WithRootNamespace("DeclarationSymbolMerge")
            .AddSourceFile("lib.spy", """
                def helper() -> int:
                    const UNREFERENCED = 7
                    total = 41
                    return total
                """)
            .AddSourceFile("main.spy", """
                from lib import helper

                def main() -> None:
                    print(helper())
                """)
            .CreateProjectFile();

        var config = ProjectFileParser.Load(
            Path.Combine(helper.ProjectDirectory, "DeclarationSymbolMerge.spyproj"));
        var analysis = new CompilerApi().AnalyzeProject(config);

        var libPath = helper.SourceFiles.Single(p => Path.GetFileName(p) == "lib.spy");
        var libAst = analysis.GetFileResult(libPath)?.Ast;
        libAst.Should().NotBeNull("the project analysis must have parsed lib.spy");

        var declaration = FindDeclaration(libAst!, "UNREFERENCED");
        declaration.Should().NotBeNull("lib.spy declares an unreferenced const");

        var merged = analysis.ProjectModel.SemanticInfo;
        merged.Should().NotBeNull("project analysis builds a merged SemanticInfo");

        var symbol = merged!.GetDeclarationSymbol(declaration!);
        symbol.Should().BeOfType<VariableSymbol>(
            "the merged project SemanticInfo must carry the binding for a declaration in a "
            + "non-entry file, even one nothing references")
            .Which.Type.Should().Be(BuiltinType.Int);
    }

    /// <summary>
    /// A callable-reference lowering recorded on one SemanticInfo must survive
    /// <see cref="SemanticInfo.MergeFrom"/> into another. Codegen reads the callable-reference
    /// lowering from the merged project-level SemanticInfo; if <c>_callableReferenceLowerings</c>
    /// were absent from <c>MergeFrom</c>, a builtin function used as a value in an imported module
    /// would silently emit a bare method group instead of an eta-expanded lambda (#1638).
    /// </summary>
    [Fact]
    public void MergeFrom_CarriesCallableReferenceLowerings()
    {
        var perFile = new SemanticInfo();
        var reference = new Identifier { Name = "len" };
        perFile.SetCallableReferenceLowering(reference, new CallableReferenceLowering(
            "Sharpy.Builtins.Len",
            new[] { (SemanticType)BuiltinType.Str },
            BuiltinType.Int));

        var project = new SemanticInfo();
        project.MergeFrom(perFile);

        var merged = project.GetCallableReferenceLowering(reference);
        merged.Should().NotBeNull("the callable-reference lowering must survive the per-file → project merge");
        merged!.QualifiedName.Should().Be("Sharpy.Builtins.Len");
        merged.ReturnType.Should().Be(BuiltinType.Int);
    }

    /// <summary>
    /// Every entry of a table arrives, those after an entry that both sides hold already too. One entry per table, as in
    /// the round trip above, cannot tell a merge that skips a key it has from one that stops there.
    /// </summary>
    [Fact]
    public void MergeFrom_EntriesBothSidesHold_DoNotEndTheLoop()
    {
        var names = Enumerable.Range(0, 32).Select(i => new Identifier { Name = $"n{i}" }).ToList();
        var perFile = new SemanticInfo();
        var project = new SemanticInfo();
        foreach (var name in names)
            perFile.SetExpressionType(name, SemanticType.Int);
        foreach (var name in names.Where((_, i) => i % 2 == 0))
            project.SetExpressionType(name, SemanticType.Int);

        project.MergeFrom(perFile);

        names.Where(n => project.GetExpressionType(n) != SemanticType.Int).Should().BeEmpty();
    }

    /// <summary>
    /// The three tables whose value is a list compare it element by element: the same fact recorded on both sides is two
    /// list instances, and is no conflict. A list that differs in an element is one.
    /// </summary>
    [Theory]
    [InlineData("_importRequirements")]
    [InlineData("_fromImportBoundNames")]
    [InlineData("_generatorBindings")]
    public void MergeFrom_ListsWithTheSameElements_AreNoConflict(string table)
    {
        var statement = new FromImportStatement();
        var type = new TypeSymbol { Name = "Gen", Kind = SymbolKind.Type, TypeKind = TypeKind.Class };
        var (first, second) = (new Decorator(), new Decorator { LineStart = 2 });
        var (layout, otherLayout) = (new ModuleLayout(["a"], "A"), new ModuleLayout(["b"], "B"));
        var (bound, otherBound) = (new FromImportBoundName("a", type), new FromImportBoundName("b", type));

        SemanticInfo Recorded(bool other = false)
        {
            var info = new SemanticInfo();
            if (table == "_importRequirements")
                info.SetImportRequirements(statement, new List<ModuleLayout> { other ? otherLayout : layout });
            else if (table == "_fromImportBoundNames")
                info.SetFromImportBoundNames(statement, new List<FromImportBoundName> { other ? otherBound : bound });
            else
                info.AddGeneratorBinding(statement, type, other ? second : first);
            return info;
        }

        var project = Recorded();
        project.Invoking(p => p.MergeFrom(Recorded())).Should().NotThrow();
        project.Invoking(p => p.MergeFrom(Recorded(other: true)))
            .Should().Throw<Sharpy.Compiler.Diagnostics.SemanticInfoMergeConflictException>().WithMessage($"*{table}*");
    }

    private static VariableDeclaration? FindDeclaration(Node root, string name)
    {
        if (root is VariableDeclaration declaration && declaration.Name == name)
            return declaration;

        foreach (var child in root.GetChildNodes())
        {
            var found = FindDeclaration(child, name);
            if (found != null)
                return found;
        }

        return null;
    }

}
