using System.IO;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Shared;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace Sharpy.Compiler.CodeGen;

/// <summary>
/// Generates C# code using Roslyn syntax trees.
///
/// Name Resolution:
/// All names resolve through Symbol.CodeGenInfo, which is computed during semantic
/// analysis. Module-level symbols, local variables (including redeclarations), constants,
/// functions, types, and imports all have CodeGenInfo with pre-computed CSharpName and
/// Version. TargetBinding (node-keyed in SemanticInfo) tells binding sites whether to
/// emit a declaration or an assignment.
/// - Type detection (class/struct instantiation): Use SymbolTable lookup
/// - String enum detection: Use CodeGenInfo.IsStringEnum
/// </summary>
[NotThreadSafe(Reason = "Maintains mutable emission state; create per-file instance")]
internal partial class RoslynEmitter : ICodeEmitter
{
    private readonly CodeGenContext _context;

    /// <summary>The context this emitter reads its materialized facts from (test entry paths record into it).</summary>
    internal CodeGenContext Context => _context;

    private readonly TypeSyntaxMapper _typeMapper;
    private readonly NameResolutionService _nameResolutionService;
    private readonly CancellationToken _cancellationToken;
    // Note: Local scope tracking fields (_declaredVariables, _variableVersions,
    // _slotSpellings, _sourceVariableNames, _constVariables, _localFunctionNames,
    // _localVariableTypes) were deleted when all locals gained pre-computed
    // CodeGenInfo and TargetBinding (#1560, #1647).

    /// <summary>
    /// Tracks module-level field names (C# names) to prevent duplicate field declarations.
    /// This is still needed during emission even with CodeGenInfo because we need to
    /// track which C# field names have already been emitted.
    /// </summary>
    private readonly HashSet<string> _moduleFieldNames = new();

    /// <summary>
    /// When true, forces module-level variable declarations to be generated as static fields
    /// even if they have execution order issues. This is set when there's a user-defined main()
    /// function, because in that case the user is responsible for execution order.
    /// </summary>
    private bool _forceModuleLevelFields;

    // Note: _classNames, _structNames, and _stringEnumNames tracking sets were removed.
    // Type detection is now done via SymbolTable lookup (for classes/structs) and
    // CodeGenInfo.IsStringEnum (for string enums). This information is populated
    // during semantic analysis.

    private readonly DunderCodeGenRegistry _dunderRegistry;
    private readonly Dictionary<string, InterfaceDef> _interfaceDefinitions = new(); // Track interface definitions for abstract class stub generation
    private int _tempVarCounter = 0;

    /// <summary>
    /// Set only by a test-side <see cref="ICodeEmitterFactory"/>; null in every production compile
    /// (#1334). See <see cref="IExpressionGenerationRecorder"/>.
    /// </summary>
    private IExpressionGenerationRecorder? _generationRecorder;

    /// <summary>Installs the re-entry recorder. Test seam; see <see cref="IExpressionGenerationRecorder"/>.</summary>
    internal void SetGenerationRecorder(IExpressionGenerationRecorder recorder)
        => _generationRecorder = recorder;

    /// <summary>
    /// Which of the two hoist channels a sink terminates. A hoist producer emits into one of two
    /// channels and they route differently (plan-0667c5 Design Decision 6):
    /// <list type="bullet">
    /// <item><description><b>Evaluation</b> — a statement that must run exactly where the
    /// construct owning the evaluation runs it. It lands in the innermost sink of either kind, so
    /// a manufactured conditional/repeated sink captures it.</description></item>
    /// <item><description><b>Declaration</b> — a bare <c>T x = default!;</c> naming a variable
    /// whose lifetime is the enclosing <i>Python scope</i>, not the enclosing evaluation. It skips
    /// every manufactured evaluation sink and lands in the innermost
    /// <see cref="HoistSinkKind.Scope"/> sink. Routing it to the innermost sink of either kind
    /// puts it inside a manufactured <c>while(true)</c> or <c>if</c> block, and every read after
    /// the construct is then CS0103 (#1724).</description></item>
    /// </list>
    /// </summary>
    private enum HoistSinkKind
    {
        /// <summary>
        /// A statement position whose enclosing C# block is the Python scope: a statement boundary
        /// (<see cref="GenerateStatement"/>), a lambda body block, a comprehension loop body.
        /// Declarations terminate here.
        /// </summary>
        Scope,

        /// <summary>
        /// A manufactured sink for a construct that owns a conditional, repeated or deferred
        /// evaluation (and/or rhs, ternary arm, <c>while</c>/<c>elif</c> test, comparison-chain
        /// operand, match guard and arm result, assert message, ordering capture). Declarations
        /// pass through to the enclosing scope sink.
        /// </summary>
        Evaluation,

        /// <summary>
        /// A <c>while</c> test. As <see cref="Evaluation"/>, but the declaration of a keyword walrus, whose name is
        /// fresh in every pass (R-UC), terminates here.
        /// </summary>
        Pass
    }

    /// <summary>
    /// A sink captures hoisted declarations and evaluation statements. The emitter maintains a
    /// stack of sinks; producers push via <see cref="HoistDeclaration"/> and
    /// <see cref="HoistEvaluation"/>, which select their target by channel (see
    /// <see cref="HoistSinkKind"/>). Statement boundaries and scope-introducing lowerings push via
    /// <see cref="WithScopeSink"/>; every construct that owns a conditional, repeated or deferred
    /// evaluation pushes via <see cref="WithEvaluationSink"/>.
    /// </summary>
    private sealed class HoistSink
    {
        public HoistSink(HoistSinkKind kind) => Kind = kind;

        public HoistSinkKind Kind { get; }

        public readonly List<StatementSyntax> Declarations = new();
        public readonly List<StatementSyntax> Evaluations = new();

        public bool IsEmpty => Declarations.Count == 0 && Evaluations.Count == 0;

        public List<StatementSyntax> Drain()
        {
            var result = new List<StatementSyntax>(Declarations.Count + Evaluations.Count);
            result.AddRange(Declarations);
            result.AddRange(Evaluations);
            Declarations.Clear();
            Evaluations.Clear();
            return result;
        }
    }

    private readonly Stack<HoistSink> _sinks = new();

    /// <summary>
    /// Routes a scope-lifetime declaration to the innermost <see cref="HoistSinkKind.Scope"/>
    /// sink, skipping every manufactured evaluation sink in between. See
    /// <see cref="HoistSinkKind"/>. One <paramref name="ofHeader"/>, a keyword walrus's, stops at a
    /// <see cref="HoistSinkKind.Pass"/> sink.
    /// </summary>
    private void HoistDeclaration(StatementSyntax stmt, bool ofHeader = false)
    {
        // Stack<T> enumerates top-of-stack first.
        foreach (var sink in _sinks)
        {
            if (sink.Kind == HoistSinkKind.Scope || (ofHeader && sink.Kind == HoistSinkKind.Pass))
            {
                sink.Declarations.Add(stmt);
                return;
            }
        }

        throw new InvalidOperationException(
            "Hoist stack has no scope sink: the emitter's root sink must be a scope sink.");
    }

    /// <summary>
    /// Routes an evaluation statement to the innermost sink of either kind — the construct that
    /// owns this evaluation. See <see cref="HoistSinkKind"/>.
    /// </summary>
    private void HoistEvaluation(StatementSyntax stmt)
        => _sinks.Peek().Evaluations.Add(stmt);

    /// <summary>Re-hoists captured evaluation statements into the enclosing sink, in order.</summary>
    private void HoistEvaluations(List<StatementSyntax> stmts)
    {
        foreach (var stmt in stmts)
            HoistEvaluation(stmt);
    }

    /// <summary>
    /// Hoists each statement but the last as an evaluation, in order, and returns the last, for a
    /// lowering whose caller takes one statement. The list is never empty.
    /// </summary>
    private StatementSyntax HoistAllButLast(List<StatementSyntax> statements)
    {
        for (int i = 0; i < statements.Count - 1; i++)
            HoistEvaluation(statements[i]);
        return statements[^1];
    }

    /// <summary>
    /// Hoists <c>var name = value;</c> as an evaluation and returns the read of it. The caller allocates
    /// the name and generates the value first, in the order it needs.
    /// </summary>
    private IdentifierNameSyntax HoistToTemp(SyntaxToken name, ExpressionSyntax value)
    {
        HoistEvaluation(DeclareVar(name, value));
        return IdentifierName(name);
    }

    /// <summary>
    /// Runs <paramref name="generate"/> under a manufactured evaluation sink and returns the
    /// evaluation statements it produced, for the caller to place where the construct evaluates
    /// them. Scope-lifetime declarations bypass this sink (see <see cref="HoistSinkKind"/>), so
    /// the caller has nothing to re-hoist.
    /// </summary>
    private List<StatementSyntax> WithEvaluationSink(System.Action generate)
    {
        var sink = new HoistSink(HoistSinkKind.Evaluation);
        _sinks.Push(sink);
        try
        {
            generate();
        }
        finally
        {
            _sinks.Pop();
        }

        if (sink.Declarations.Count != 0)
        {
            throw new InvalidOperationException(
                "An evaluation sink captured a scope-lifetime declaration; HoistDeclaration must "
                + "route past evaluation sinks.");
        }

        return sink.Evaluations;
    }

    /// <summary>
    /// Runs <paramref name="generate"/>, a <c>while</c> test, under a <see cref="HoistSinkKind.Pass"/> sink, and returns
    /// the declarations that are fresh in every pass apart from the evaluations.
    /// </summary>
    private (List<StatementSyntax> Fresh, List<StatementSyntax> Evaluations) WithPassSink(System.Action generate)
    {
        var sink = new HoistSink(HoistSinkKind.Pass);
        _sinks.Push(sink);
        try
        {
            generate();
        }
        finally
        {
            _sinks.Pop();
        }

        return (sink.Declarations, sink.Evaluations);
    }

    /// <summary>
    /// Runs <paramref name="generate"/> under a scope sink and returns everything it hoisted,
    /// declarations first. Used where the generated statements land in a block that is itself the
    /// Python scope for anything declared inside it (a lambda body, a comprehension loop body).
    /// </summary>
    /// <remarks>
    /// The loop-building comprehension lowerings use it to place what a sub-expression hoists (e.g. a
    /// nested or async comprehension's temp and its <c>await foreach</c>) where that sub-expression is
    /// evaluated: for an element, key, value or spread inside the innermost loop body, rebuilt per
    /// outer iteration with the loop variable in scope; for an iterator or a condition before its loop
    /// or its <c>if</c>. Otherwise it would land at the statement boundary above the outer loop (#1000).
    /// </remarks>
    private List<StatementSyntax> WithScopeSink(System.Action generate)
    {
        var sink = new HoistSink(HoistSinkKind.Scope);
        _sinks.Push(sink);
        try
        {
            generate();
        }
        finally
        {
            _sinks.Pop();
        }

        return sink.Drain();
    }

    /// <summary>
    /// Runs <paramref name="generate"/> under a fresh scope sink and flushes whatever it hoisted as
    /// flat statements ahead of its own result. This is the "prologue" shape shared by every point
    /// that must emit a single Sharpy construct as a self-contained statement list: the per-statement
    /// boundary in <see cref="GenerateBodyStatements"/> (which inlines the same push/generate/pop/
    /// drain cycle for its own bookkeeping — the diagnostic-on-null-result check and the defer/
    /// assert_raises special cases) and the constructor's <c>self.field = value</c> arm (#1685),
    /// which could not hoist anything at all before this helper existed: a comprehension or walrus
    /// on the right-hand side of a constructor self-assignment had no statement list to land in.
    /// </summary>
    private List<StatementSyntax> FlushIntoStatement(Func<StatementSyntax?> generate)
    {
        var sink = new HoistSink(HoistSinkKind.Scope);
        _sinks.Push(sink);
        StatementSyntax? result;
        try
        {
            result = generate();
        }
        finally
        {
            _sinks.Pop();
        }

        if (result == null)
            return new List<StatementSyntax>();

        var output = new List<StatementSyntax>(sink.Drain());
        output.Add(result);
        return output;
    }

    /// <summary>
    /// Generates a field, module-level or dataclass-property initializer's value expression under a
    /// fresh scope sink so a comprehension, generator, lambda or walrus inside it hoists somewhere
    /// real (#1685). An initializer position is not a statement list, so
    /// <see cref="FlushIntoStatement"/> does not apply — anything hoisted has nowhere to land except
    /// an IIFE wrapping the whole initializer:
    /// <c>((System.Func&lt;T&gt;)(() =&gt; { &lt;hoisted&gt;; return &lt;expr&gt;; }))()</c>, the
    /// same cast-based immediately-invoked-lambda shape <c>GenerateMultiExceptionTryExpression</c>
    /// already uses for a multi-exception <c>try</c> expression (a plain natural-typed lambda would
    /// rely on C# 10 target-typing the invocation, which generated code cannot assume). When nothing
    /// hoists — the overwhelming majority of initializers: a literal, a constant, a plain call — the
    /// sink is empty and the expression comes back completely unchanged, so every plain-initializer
    /// snapshot stays byte-identical.
    /// </summary>
    private ExpressionSyntax GenerateInitializerExpression(Expression initialValue, TypeSyntax declaredType)
    {
        ExpressionSyntax expr = null!;
        var hoisted = WithScopeSink(() => expr = GenerateExpression(initialValue));
        if (hoisted.Count == 0)
            return expr;

        var lambdaBody = Block(hoisted.Append(ReturnStatement(expr)));
        var lambda = ParenthesizedLambdaExpression().WithBlock(lambdaBody);

        var funcType = QualifiedName(
            IdentifierName("System"),
            GenericName(Identifier("Func"))
                .WithTypeArgumentList(TypeArgumentList(SingletonSeparatedList(declaredType))));

        var castLambda = ParenthesizedExpression(CastExpression(funcType, ParenthesizedExpression(lambda)));
        return InvocationExpression(castLambda).WithArgumentList(ArgumentList());
    }

    /// <summary>
    /// Generates a left-to-right operand list so that each operand's side effects happen in source
    /// order. A hoist producer in operand k (comprehension, spread, walrus value, <c>?</c>) flushes
    /// statements before the expression the operands sit in, which would move operand k's effects
    /// ahead of operands 0..k-1; an effectful earlier operand is therefore captured into a temp
    /// first. Every evaluation-owning operand list routes through here: call arguments, binary
    /// operands, and list/tuple/set/dict display elements.
    /// </summary>
    /// <param name="operands">The operands, in source order.</param>
    /// <param name="generate">
    /// Per-operand generator; defaults to <see cref="GenerateExpression(Expression)"/>. A caller
    /// that post-processes each operand (e.g. a tuple element's Optional store wrap) passes its own
    /// so the wrap happens inside the operand's own sink.
    /// </param>
    private ExpressionSyntax[] GenerateExpressionsInOrder(
        System.Collections.Generic.IReadOnlyList<Expression> operands,
        Func<Expression, ExpressionSyntax>? generate = null)
    {
        generate ??= GenerateExpression;

        if (operands.Count <= 1)
        {
            var single = new ExpressionSyntax[operands.Count];
            for (int i = 0; i < operands.Count; i++)
                single[i] = generate(operands[i]);
            return single;
        }

        var results = new ExpressionSyntax[operands.Count];
        var capturedEvals = new List<StatementSyntax>[operands.Count];

        for (int i = 0; i < operands.Count; i++)
        {
            ExpressionSyntax expr = null!;
            int captured = i;
            capturedEvals[i] = WithEvaluationSink(() => expr = generate(operands[captured]));
            results[i] = expr;
        }

        var needsCapture = new bool[operands.Count];
        for (int k = 1; k < operands.Count; k++)
        {
            if (capturedEvals[k].Count == 0)
                continue;
            for (int j = 0; j < k; j++)
            {
                // A bare name has no effect of its own, but a later operand's hoist can rebind it
                // (`x == len([*keep((x := 5), xs)])`): read first, it must be captured first (P93 D2).
                if (!IsSideEffectFree(operands[j])
                    || (operands[j] is Parser.Ast.Identifier && HoistRebindsARead(capturedEvals[k], results[j])))
                {
                    needsCapture[j] = true;
                }
            }
        }

        for (int i = 0; i < operands.Count; i++)
        {
            HoistEvaluations(capturedEvals[i]);

            if (needsCapture[i])
            {
                results[i] = HoistToTemp(Identifier(GenerateTempVarName("arg")), results[i]);
            }
        }

        return results;
    }

    /// <summary>
    /// Whether <paramref name="hoisted"/> — statements a later operand hoists ahead of the expression
    /// its operands sit in — assigns a name that the emitted <paramref name="read"/> reads (P93 D2,
    /// #2645). A bare-name operand is side-effect free, so the ordering rule does not capture it, but a
    /// walrus inside a hoisting operand (a spread, a comprehension, <c>?</c>) runs before the bare name
    /// is read and would hand it the new value. Read from the emitted syntax alone: the assignment
    /// targets of the hoisted statements against the identifiers the read names.
    /// </summary>
    private static bool HoistRebindsARead(IReadOnlyList<StatementSyntax> hoisted, ExpressionSyntax read)
    {
        var readNames = read.DescendantNodesAndSelf()
            .OfType<IdentifierNameSyntax>()
            .Select(name => name.Identifier.ValueText)
            .ToHashSet(StringComparer.Ordinal);
        if (readNames.Count == 0)
            return false;

        return hoisted.Any(statement => statement.DescendantNodesAndSelf()
            .OfType<AssignmentExpressionSyntax>()
            .Any(assignment => assignment.Left is IdentifierNameSyntax target
                && readNames.Contains(target.Identifier.ValueText)));
    }

    /// <summary>
    /// <see cref="GenerateExpressionsInOrder"/> for an operand list with ABSENT slots — a slice's
    /// omitted bound (<c>ys[a():b()]</c> has three slots, two of them present). The present operands
    /// go through the shared ordering helper in source order; an absent slot comes back
    /// <c>null</c> for the caller to fill with its own placeholder (<c>null</c>, <c>SliceSpec.All</c>).
    ///
    /// <para>Without this the slice arm generated its bounds independently, so a hoist producer in a
    /// LATER bound flushed its statements above the whole subscript and ran before an earlier bound's
    /// side effect: <c>ys[lo(xs) : len([v for v in xs])]</c> printed <c>[10, 20, 30, 40]</c> where
    /// python3 prints <c>[10, 20, 30]</c> — <c>lo</c> pops after the length was already taken
    /// (#1849, measured).</para>
    /// </summary>
    private ExpressionSyntax?[] GenerateOptionalExpressionsInOrder(params Expression?[] operands)
    {
        var present = new List<Expression>(operands.Length);
        foreach (var operand in operands)
        {
            if (operand != null)
                present.Add(operand);
        }

        var generated = GenerateExpressionsInOrder(present);

        var results = new ExpressionSyntax?[operands.Length];
        var next = 0;
        for (int i = 0; i < operands.Length; i++)
            results[i] = operands[i] == null ? null : generated[next++];
        return results;
    }

    /// <summary>
    /// Pool of scratch statement buffers reused by <see cref="GenerateSuiteBlock"/> when
    /// building a <c>BlockSyntax</c>. Instance-owned: the emitter is single-threaded per
    /// compilation and the pooled list is always copied into the block before it is returned.
    /// </summary>
    private readonly Utilities.ScratchListPool<StatementSyntax> _statementListPool = new();


    // Resolved return type of the function/method currently being generated.
    // Used so that a bare `return None` against an Optional<T> return type emits
    // Optional<T>.None rather than a bare `null` (which won't convert to the struct).
    private SemanticType? _currentReturnType;

    // Track if the current method being generated is a generator (contains yield statements).
    // When true, GenerateReturn emits yield break instead of return, and the method's
    // return type is wrapped in IEnumerable<T> or IEnumerator<T>.
    private bool _isCurrentMethodGenerator;

    // Track if the current method being generated is async.
    // When true, GenerateYield emits 'await foreach' for async iterables in yield from.
    private bool _isCurrentMethodAsync;

    // Track if the current function/method being generated is decorated with @test.
    // When true, assert statements are rewritten to xUnit assertions instead of Debug.Assert.
    private bool _isInTestFunction;

    // Set when this compilation unit emitted an xUnit assertion (GenerateTestAssert). Such a file is
    // a test file of a test host and carries `#pragma warning disable xUnit2009, xUnit2017` (#2174):
    // membership asserts lower to Xunit.Assert.True(<the ordinary `in` lowering>), which xUnit's
    // analyzers would otherwise flag in an analyzer-enabled, warnings-as-errors test project.
    private bool _emittedTestHostAssert;

    // Track if the current class being generated inherits from unittest.TestCase.
    // When true, setup/teardown methods become private (called from synthesized
    // constructor/Dispose) instead of being exposed publicly.
    private bool _isInTestCaseClass;

    // Collects module-level @test functions during module member generation so they can
    // be emitted into a sibling test class instead of the regular module class.
    private readonly List<FunctionDef> _pendingTestFunctions = new();

    // The module shape (the module namespace, the members class <X>, the module's own type names and
    // the recorded layout, #2039). Read ONCE from the recorded ModuleLayout by ComputeModuleShape at
    // the start of GenerateCompilationUnit, before any declaration is emitted, so every layout
    // consumer reads one fact instead of re-deriving it (#1802).
    private ModuleShape? _moduleShape;

    // For every module-level member (function/variable/const/property) brought in by a `from module
    // import name`, the global::-rooted namespace segments of the C# module class that owns it — e.g.
    // `poison` from `from lib import poison` maps to ["Poison", "Lib"]. Populated once by
    // RegisterFromImportMembers before emission, so a bare reference to an imported member is emitted
    // fully qualified (global::Poison.Lib.Poison) instead of leaning on a `using static` directive
    // that collides with a same-named namespace (#1683). Reference-keyed on the imported Symbol.
    // Consulted BEFORE the same-module fact (ModuleMemberContainerSegments): an unaliased import of a
    // project module's member reads the DECLARING module's CodeGenInfo (IsModuleLevel, no ImportKind),
    // so this map is what keeps it from being qualified to this module.
    private readonly Dictionary<Symbol, string[]> _importedMemberContainers =
        new(ReferenceEqualityComparer.Instance);

    // Collects module-level @test.fixture functions during module member generation. Each is
    // emitted as a sibling fixture class (parameterless constructor for setup, optional
    // IDisposable for yield-based teardown). Test methods consuming these by parameter name
    // are wired up via IClassFixture<T>.
    private readonly List<FunctionDef> _pendingFixtures = new();

    // Every top-level type declaration (class/struct/interface/enum/union/delegate) of the module,
    // declared beside the members class <X> in the module namespace (#2039) — stamped
    // [SharpyModuleType] in a non-entry module. GenerateModuleMembers populates this list;
    // GenerateCompilationUnit emits it into the module namespace.
    private readonly List<MemberDeclarationSyntax> _siblingTypes = new();

    // Maps fixture function name (e.g., "db_connection") → metadata describing the generated
    // C# fixture class (class name, return type, field name in consuming test classes).
    // Populated as fixtures are emitted, consulted by test method generation to detect
    // fixture-consuming parameters.
    private readonly Dictionary<string, FixtureInfo> _fixtureRegistry = new();

    // Track the current TypeSymbol being generated (for IEquatable virtual detection, etc.)
    private TypeSymbol? _currentTypeSymbol;

    // When set, `self` maps to this identifier instead of `this`.
    // Used for inlining dunder bodies into static operators (self → left/value).
    private string? _selfReplacementIdentifier;

    /// <summary>
    /// The C# expression `self` currently denotes: the inlined-operator-body identifier
    /// (<c>left</c>/<c>right</c>/<c>value</c>) when <see cref="_selfReplacementIdentifier"/> is
    /// set, else <c>this</c>. The same mapping the ordinary <c>self</c> identifier read uses
    /// (<c>RoslynEmitter.Expressions.cs</c>); factored out so a construct that needs the current
    /// receiver WITHOUT reading a Sharpy <c>self</c> token — e.g. the implicit receiver of
    /// <c>super().__op__(args)</c> (#1740) — uses the identical rule rather than a second copy.
    /// </summary>
    private ExpressionSyntax GenerateSelfReceiver()
        => _selfReplacementIdentifier != null
            ? IdentifierName(_selfReplacementIdentifier)
            : ThisExpression();

    // When set, identifier references to Source are rewritten to Target inside an accessor body.
    // Sharpy lets an accessor NAME its incoming value; C# does not — a setter and an event
    // accessor both receive an implicit `value`, and nothing declares the Sharpy spelling. So the
    // name is a mapping, not a declaration. Three shapes share the rule:
    //   - event add/remove: the handler parameter → `value`
    //   - property set/init: the value parameter → `value` (#1405)
    //   - property observers (#416): before_set's parameter → `value`, after_set's → the captured
    //     old-value local
    // One field rather than one per shape: it was two, and the third was about to be added when
    // #1405 showed that "the rule exists for one arm and is missing for its siblings" is the defect
    // class this whole area keeps producing.
    private (string Source, string Target)? _accessorParamRewrite;

    /// <summary>
    /// Opens an accessor-parameter rewrite for the duration of one body's generation: while it is
    /// alive, identifier references to <paramref name="source"/> emit as <paramref name="target"/>.
    /// Restores the previous rewrite on dispose, so nesting (an observer inside a setter) is safe.
    /// A null or empty <paramref name="source"/> installs nothing — accessors with no named value
    /// parameter take the same code path without a special case.
    /// </summary>
    private IDisposable AccessorParamRewrite(string? source, string target)
    {
        var previous = _accessorParamRewrite;
        if (!string.IsNullOrEmpty(source))
            _accessorParamRewrite = (source!, target);
        return new AccessorParamRewriteScope(this, previous);
    }

    /// <summary>
    /// The C# slot carrying the accessor's incoming value when <paramref name="name"/> IS that
    /// value's Sharpy spelling under an open rewrite, else null. Write positions consult this so a
    /// rebinding assignment lands on the same slot the read side maps onto (#1500).
    /// </summary>
    private string? AccessorParamSlotName(Identifier name)
        => _accessorParamRewrite is { } rewrite
            && string.Equals(name.Name, rewrite.Source, StringComparison.Ordinal)
            ? rewrite.Target
            : null;

    /// <summary>
    /// Suspends an open accessor-parameter rewrite for the duration of a scope that RE-BINDS the
    /// rewritten name, restoring it on dispose. A lambda parameter, a nested <c>def</c> parameter or
    /// a comprehension target named like the accessor's value parameter declares its OWN slot; the
    /// mapping onto C#'s <c>value</c> describes only the accessor's own binding, so it must not
    /// reach inside (#1500 — measured before the guard: CPython 106, Sharpy 300, no diagnostic).
    ///
    /// <para>Keyed on the binder's bound names rather than on the resolved symbol deliberately.
    /// Symbol identity is NOT usable for this decision: assigning to the accessor's value parameter
    /// makes the checker define a fresh <c>VariableSymbol</c> for the name
    /// (<c>TypeChecker.CheckAssignment</c>), so reads after a reassignment resolve to a
    /// symbol that is not the accessor's parameter yet must still be rewritten. Shadowing is a
    /// property of the binder, and the binder is exactly what this scope wraps.</para>
    /// </summary>
    private IDisposable SuspendAccessorParamRewriteIfShadowed(IEnumerable<string>? boundNames)
    {
        var previous = _accessorParamRewrite;
        if (previous is { } rewrite && boundNames != null
            && boundNames.Any(n => string.Equals(n, rewrite.Source, StringComparison.Ordinal)))
        {
            _accessorParamRewrite = null;
        }

        return new AccessorParamRewriteScope(this, previous);
    }

    private sealed class AccessorParamRewriteScope : IDisposable
    {
        private readonly RoslynEmitter _emitter;
        private readonly (string Source, string Target)? _previous;
        private bool _disposed;

        public AccessorParamRewriteScope(RoslynEmitter emitter, (string Source, string Target)? previous)
        {
            _emitter = emitter;
            _previous = previous;
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            _emitter._accessorParamRewrite = _previous;
        }
    }

    /// <summary>
    /// Resets per-method state for a new method/function scope.
    /// Call at the start of each method, function, property accessor, or operator body.
    /// </summary>
    private void ResetMethodScope(FunctionDef? funcDef = null)
    {
        // Resolve the current return type so `return None` can target Optional<T>.None.
        _currentReturnType = funcDef?.ReturnType != null
            ? _context.SemanticInfo?.GetTypeAnnotation(funcDef.ReturnType)
            : null;
    }

    /// <summary>
    /// <c>[global::Sharpy.SharpyGenerator("K.items")]</c> for a generator function whose python
    /// <c>__qualname__</c> lowering recorded (<see cref="Lowering.IrCompilation.GeneratorQualifiedNames"/>,
    /// #2057, R-IF): the runtime reaches the method from the iterator's state machine (C#'s
    /// <c>IteratorStateMachineAttribute</c>) and prints <c>&lt;generator object K.items&gt;</c> instead of
    /// enumerating it. Null for every other function, and for an async generator — an
    /// <c>async_generator</c> object, not this cell.
    /// </summary>
    private AttributeListSyntax? GeneratorStampFor(FunctionDef func)
    {
        if (func.IsAsync || _context.Ir.GeneratorQualifiedName(func) is not { } qualifiedName)
            return null;

        return StringAttribute(MakeGlobalQualifiedName("Sharpy", "SharpyGenerator"), qualifiedName);
    }

    /// <summary><c>[name("argument")]</c>. The caller spells the name (<c>global::</c>-rooted or plain).</summary>
    private static AttributeListSyntax StringAttribute(NameSyntax name, string argument)
        => AttributeList(SingletonSeparatedList(Attribute(name,
            AttributeArgumentList(SingletonSeparatedList(AttributeArgument(MakeStringLiteral(argument)))))));

    /// <summary><c>[name("first", "second")]</c>.</summary>
    private static AttributeListSyntax StringAttribute(NameSyntax name, string first, string second)
        => AttributeList(SingletonSeparatedList(Attribute(name,
            AttributeArgumentList(SeparatedList(new[]
            {
                AttributeArgument(MakeStringLiteral(first)),
                AttributeArgument(MakeStringLiteral(second)),
            })))));

    /// <summary><c>name = "value"</c> in an attribute's argument list.</summary>
    private static AttributeArgumentSyntax NamedStringArgument(string name, string value)
        => AttributeArgument(MakeStringLiteral(value)).WithNameEquals(NameEquals(name));

    /// <summary>
    /// Sets the generator scope flag and returns a disposable that restores the previous value.
    /// </summary>
    private GeneratorScope SetGeneratorScope(bool isGenerator)
    {
        var previous = _isCurrentMethodGenerator;
        _isCurrentMethodGenerator = isGenerator;
        return new GeneratorScope(this, previous);
    }

    private readonly struct GeneratorScope : IDisposable
    {
        private readonly RoslynEmitter _emitter;
        private readonly bool _previous;

        public GeneratorScope(RoslynEmitter emitter, bool previous)
        {
            _emitter = emitter;
            _previous = previous;
        }

        public void Dispose() => _emitter._isCurrentMethodGenerator = _previous;
    }

    /// <summary>
    /// Sets the async scope flag and returns a disposable that restores the previous value.
    /// </summary>
    private AsyncScope SetAsyncScope(bool isAsync)
    {
        var previous = _isCurrentMethodAsync;
        _isCurrentMethodAsync = isAsync;
        return new AsyncScope(this, previous);
    }

    private readonly struct AsyncScope : IDisposable
    {
        private readonly RoslynEmitter _emitter;
        private readonly bool _previous;

        public AsyncScope(RoslynEmitter emitter, bool previous)
        {
            _emitter = emitter;
            _previous = previous;
        }

        public void Dispose() => _emitter._isCurrentMethodAsync = _previous;
    }

    /// <summary>
    /// <c>System.Collections.Generic.name&lt;T&gt;</c>, without <c>global::</c>.
    /// </summary>
    private static NameSyntax WrapInCollectionsGeneric(string name, TypeSyntax elementType)
        => QualifiedName(
            QualifiedName(
                QualifiedName(IdentifierName("System"), IdentifierName("Collections")),
                IdentifierName("Generic")),
            GenericName(name)
                .WithTypeArgumentList(TypeArgumentList(SingletonSeparatedList(elementType))));

    /// <summary>
    /// Wraps a type T in System.Collections.Generic.IEnumerable&lt;T&gt;.
    /// Used for standalone generator functions whose annotated return type is the element type.
    /// </summary>
    private static NameSyntax WrapInIEnumerable(TypeSyntax elementType)
        => WrapInCollectionsGeneric("IEnumerable", elementType);

    /// <summary>
    /// Wraps a type T in System.Collections.Generic.IAsyncEnumerable&lt;T&gt;.
    /// Used for async generator functions (async def with yield).
    /// </summary>
    private static NameSyntax WrapInIAsyncEnumerable(TypeSyntax elementType)
        => WrapInCollectionsGeneric("IAsyncEnumerable", elementType);

    /// <summary>
    /// Wraps a type T in System.Collections.Generic.IEnumerator&lt;T&gt;.
    /// Used for generator __iter__ (GetEnumerator) and __reversed__ (GetReverseEnumerator), and for
    /// the member <see cref="GenerateEnumerableBridgeMembers"/> adds.
    /// </summary>
    private static NameSyntax WrapInIEnumerator(TypeSyntax elementType)
        => WrapInCollectionsGeneric("IEnumerator", elementType);

    /// <summary>
    /// Wraps a type T in System.Threading.Tasks.Task&lt;T&gt;.
    /// Used for async functions whose annotated return type is the result type.
    /// </summary>
    private static NameSyntax WrapInTask(TypeSyntax resultType)
    {
        return QualifiedName(
            QualifiedName(
                QualifiedName(IdentifierName("System"), IdentifierName("Threading")),
                IdentifierName("Tasks")),
            GenericName("Task")
                .WithTypeArgumentList(TypeArgumentList(SingletonSeparatedList(resultType))));
    }

    /// <summary>
    /// Returns System.Threading.Tasks.Task (no type parameter).
    /// Used for async void functions.
    /// </summary>
    private static NameSyntax TaskType()
    {
        return QualifiedName(
            QualifiedName(
                QualifiedName(IdentifierName("System"), IdentifierName("Threading")),
                IdentifierName("Tasks")),
            IdentifierName("Task"));
    }

    /// <summary>
    /// Returns true when the given TypeSyntax represents the <c>void</c> keyword.
    /// Used to distinguish <c>async def f() -> None</c> (which must map to <c>Task</c>)
    /// from <c>async def f() -> int</c> (which must map to <c>Task&lt;long&gt;</c>).
    /// </summary>
    private static bool IsVoidType(TypeSyntax type)
    {
        return type is PredefinedTypeSyntax predefined
            && predefined.Keyword.IsKind(SyntaxKind.VoidKeyword);
    }

    // Maps original parameter base names (camelCase) to C# replacement names.
    // Used for inlined operator bodies: e.g., "other" → "right".
    private Dictionary<string, string>? _parameterNameOverrides;

    public RoslynEmitter(CodeGenContext context, CancellationToken cancellationToken = default)
    {
        _context = context;
        _typeMapper = new TypeSyntaxMapper(context);
        _nameResolutionService = new NameResolutionService(context.Logger);
        _cancellationToken = cancellationToken;
        _dunderRegistry = BuildDunderRegistry();
        _sinks.Push(new HoistSink(HoistSinkKind.Scope));
    }

    /// <summary>
    /// Build a fully-qualified name using the global:: alias qualifier via explicit Roslyn syntax nodes.
    /// ParseName("global::X.Y") misparses "global" as a regular identifier instead of the alias qualifier,
    /// which breaks in constrained expression contexts (e.g., f-string interpolation holes).
    /// </summary>
    /// <param name="parts">The namespace/type segments after global:: (e.g., "Sharpy", "Builtins", "Len").</param>
    internal static NameSyntax MakeGlobalQualifiedName(params string[] parts)
    {
        var name = MakeGlobalQualifiedName(parts[0]);
        for (int i = 1; i < parts.Length; i++)
            name = QualifiedName(name, EscapedIdentifierName(parts[i]));
        return name;
    }

    /// <summary><c>global::first</c>, without the <c>params</c> array.</summary>
    internal static NameSyntax MakeGlobalQualifiedName(string first) =>
        AliasQualifiedName(IdentifierName(Token(SyntaxKind.GlobalKeyword)), EscapedIdentifierName(first));

    /// <summary><c>global::first.second</c>, without the <c>params</c> array.</summary>
    internal static NameSyntax MakeGlobalQualifiedName(string first, string second) =>
        QualifiedName(MakeGlobalQualifiedName(first), EscapedIdentifierName(second));

    /// <summary>
    /// <c>type.method(arguments)</c> over a type name. The caller passes the spelling of
    /// <paramref name="type"/> (<c>global::</c> or plain), so the receiver is always primary and needs no
    /// <see cref="EmittedTreePrecedence"/> operand. An argument with a name or a <c>ref</c> kind goes
    /// through this overload; the others take plain values.
    /// </summary>
    private static InvocationExpressionSyntax StaticCall(
        TypeSyntax type, SimpleNameSyntax method, SeparatedSyntaxList<ArgumentSyntax> arguments) =>
        InvocationExpression(
            MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, type, method),
            ArgumentList(arguments));

    private static InvocationExpressionSyntax StaticCall(
        TypeSyntax type, SimpleNameSyntax method, ExpressionSyntax argument) =>
        StaticCall(type, method, SingletonSeparatedList(Argument(argument)));

    private static InvocationExpressionSyntax StaticCall(
        TypeSyntax type, SimpleNameSyntax method, ExpressionSyntax first, ExpressionSyntax second) =>
        StaticCall(type, method, SeparatedList(new[] { Argument(first), Argument(second) }));

    private static InvocationExpressionSyntax StaticCall(
        TypeSyntax type, SimpleNameSyntax method,
        ExpressionSyntax first, ExpressionSyntax second, ExpressionSyntax third) =>
        StaticCall(type, method, SeparatedList(new[] { Argument(first), Argument(second), Argument(third) }));

    /// <summary>
    /// <c>type.method&lt;char, string&gt;(source, char.ToString)</c>: turns a CLR sequence of
    /// <c>char</c> into one of one-character strings.
    /// </summary>
    private static InvocationExpressionSyntax CharToStringProjection(
        NameSyntax type, string method, ExpressionSyntax source) =>
        StaticCall(
            type,
            GenericName(Identifier(method))
                .WithTypeArgumentList(TypeArgumentList(SeparatedList(new TypeSyntax[]
                {
                    PredefinedType(Token(SyntaxKind.CharKeyword)),
                    PredefinedType(Token(SyntaxKind.StringKeyword))
                }))),
            source,
            MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression,
                PredefinedType(Token(SyntaxKind.CharKeyword)),
                IdentifierName(nameof(char.ToString))));

    /// <summary>
    /// <c>chain.method(lambda)</c> over finished syntax: one step of a generator expression's LINQ chain.
    /// <paramref name="chain"/> is spliced as it is, not as an <see cref="EmittedTreePrecedence"/> operand.
    /// </summary>
    private static InvocationExpressionSyntax LinqCall(
        ExpressionSyntax chain, string method, LambdaExpressionSyntax lambda) =>
        InvocationExpression(
            MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, chain, IdentifierName(method)),
            ArgumentList(SingletonSeparatedList(Argument(lambda))));

    /// <summary>
    /// Parses a C# name that may carry a <c>global::</c> alias prefix into proper Roslyn syntax. A
    /// plain (non-<c>global::</c>) name goes through <see cref="ParseName"/> unchanged — it tokenizes
    /// reparse-equivalently. A <c>global::</c>-prefixed name is rebuilt with a real
    /// <see cref="AliasQualifiedNameSyntax"/> on its leftmost segment (via <see cref="Globalize"/>),
    /// because <c>ParseName("global::X.Y")</c> mis-tokenizes <c>global</c> as an ordinary identifier —
    /// the tree prints correctly but fails to bind when handed straight to
    /// <c>CSharpSyntaxTree.Create</c> (#1095). Output text is identical either way, so snapshots are
    /// unaffected.
    /// </summary>
    internal static NameSyntax ParseQualifiedName(string name) =>
        name.StartsWith("global::", StringComparison.Ordinal)
            ? Globalize((NameSyntax)ParseName(name["global::".Length..])) // conformance:allow-raw-parse — sanctioned wrapper
            : ParseName(name); // conformance:allow-raw-parse — sanctioned wrapper

    /// <summary>
    /// Type-position counterpart of <see cref="ParseQualifiedName"/>: parses a C# type name that may
    /// carry a <c>global::</c> alias prefix (including generic type names such as
    /// <c>global::System.Collections.Generic.IEnumerable&lt;object[]&gt;</c>) into reparse-equivalent
    /// syntax (#1095). Non-<c>global::</c> type names pass through <see cref="ParseTypeName"/>.
    /// </summary>
    internal static TypeSyntax ParseQualifiedTypeName(string name) =>
        name.StartsWith("global::", StringComparison.Ordinal)
            ? Globalize((NameSyntax)ParseTypeName(name["global::".Length..])) // conformance:allow-raw-parse — sanctioned wrapper
            : ParseTypeName(name); // conformance:allow-raw-parse — sanctioned wrapper

    /// <summary>
    /// Rewrites the leftmost simple-name segment of <paramref name="name"/> (walking the left spine of
    /// nested <see cref="QualifiedNameSyntax"/>) into a <c>global::</c> alias-qualified name. This is
    /// the correct structural form of a global-qualified name: <c>global::A.B.C</c> is
    /// <c>QualifiedName(QualifiedName(AliasQualifiedName(global, A), B), C)</c>, so only the leftmost
    /// identifier gets the alias qualifier.
    /// </summary>
    private static NameSyntax Globalize(NameSyntax name)
    {
        var leftmost = LeftmostSimpleName(name);
        var aliased = AliasQualifiedName(IdentifierName(Token(SyntaxKind.GlobalKeyword)), leftmost);
        return leftmost == name ? aliased : name.ReplaceNode(leftmost, aliased);
    }

    /// <summary>Returns the leftmost <see cref="SimpleNameSyntax"/> on a name's left spine.</summary>
    private static SimpleNameSyntax LeftmostSimpleName(NameSyntax name) => name switch
    {
        QualifiedNameSyntax qualified => LeftmostSimpleName(qualified.Left),
        SimpleNameSyntax simple => simple,
        AliasQualifiedNameSyntax alias => alias.Name,
        _ => throw new InvalidOperationException(
            $"Cannot global-qualify name of kind {name.Kind()}: {name.ToFullString()}"),
    };

    /// <summary>
    /// Builds the array type <c>T[]</c>, of a variadic (<c>params</c>) parameter or of a
    /// <see cref="NewArray"/>, with a parser-shaped rank specifier. The rank must carry an
    /// <see cref="OmittedArraySizeExpressionSyntax"/> — a bare <c>ArrayRankSpecifier()</c> has an
    /// empty size list, which prints identically (<c>T[]</c>) but binds as a different array shape
    /// under direct tree handoff (CS0225, #1095).
    /// </summary>
    private static ArrayTypeSyntax VariadicArrayType(TypeSyntax elementType) =>
        ArrayType(elementType)
            .WithRankSpecifiers(SingletonList(ArrayRankSpecifier(
                SingletonSeparatedList<ExpressionSyntax>(OmittedArraySizeExpression()))));

    /// <summary>
    /// A parameter of a mapped type: <c>type name</c>, or <c>params type[] name</c> when it is
    /// variadic. A default is the caller's to add.
    /// </summary>
    private static ParameterSyntax MappedParameter(string csharpName, TypeSyntax type, bool isVariadic)
    {
        var parameter = Parameter(EscapedIdentifier(csharpName))
            .WithType(isVariadic ? VariadicArrayType(type) : type);
        return isVariadic
            ? parameter.WithModifiers(TokenList(Token(SyntaxKind.ParamsKeyword)))
            : parameter;
    }

    /// <summary>
    /// Builds <c>new T[] { … }</c> over finished elements. <paramref name="elements"/> is enumerated
    /// during the call, so a caller may reuse its buffer afterwards.
    /// </summary>
    private static ArrayCreationExpressionSyntax NewArray(
        TypeSyntax elementType, IEnumerable<ExpressionSyntax> elements) =>
        ArrayCreationExpression(VariadicArrayType(elementType))
            .WithInitializer(InitializerExpression(
                SyntaxKind.ArrayInitializerExpression, SeparatedList(elements)));

    /// <summary><c>System.ValueTuple.Create(args)</c>. See <see cref="ValueTupleTypeAccess"/> for the receiver.</summary>
    private static ExpressionSyntax ValueTupleCreate(SeparatedSyntaxList<ArgumentSyntax> args) =>
        InvocationExpression(
            MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression, ValueTupleTypeAccess(), IdentifierName("Create")),
            ArgumentList(args));

    /// <summary>
    /// An unnamed tuple of finished elements: <c>(a, b, …)</c>, or <c>System.ValueTuple.Create(…)</c> for fewer
    /// than two, because a C# tuple literal requires at least two. C# nests more than seven elements
    /// (<c>ValueTuple&lt;…, TRest&gt;</c>) by itself.
    /// </summary>
    private static ExpressionSyntax TupleOf(SeparatedSyntaxList<ArgumentSyntax> args) =>
        args.Count < 2 ? ValueTupleCreate(args) : TupleExpression(args);

    /// <summary>
    /// Builds an <see cref="IdentifierNameSyntax"/> from a C# name that may be a verbatim
    /// (<c>@</c>-escaped) identifier. <c>SyntaxFactory.Identifier("@default")</c> gives the token
    /// ValueText <c>"@default"</c>, but Roslyn's parser produces a verbatim identifier whose
    /// ValueText is <c>"default"</c> (Text <c>"@default"</c>). That mismatch makes an <c>@</c>-escaped
    /// name — e.g. a <c>NameColon</c> argument name — resolve to the wrong thing (CS1739) when the
    /// emitter tree is handed straight to <c>CSharpSyntaxTree.Create</c> (#1095). Splitting Text and
    /// ValueText makes the token reparse-equivalent; the printed text is unchanged.
    /// </summary>
    internal static IdentifierNameSyntax EscapedIdentifierName(string csharpName) =>
        IdentifierName(EscapedIdentifier(csharpName));

    /// <summary>
    /// Builds <c>new T() { … }</c>, the initializer attached when it is empty too. An element is a
    /// finished expression or a <see cref="KeyValueInitializer"/>.
    /// </summary>
    private static ObjectCreationExpressionSyntax NewCollection(
        TypeSyntax type, IEnumerable<ExpressionSyntax> elements) =>
        ObjectCreationExpression(type)
            .WithArgumentList(ArgumentList())
            .WithInitializer(InitializerExpression(
                SyntaxKind.CollectionInitializerExpression, SeparatedList(elements)));

    /// <summary>Builds <c>{ key, value }</c>, one entry of a dict's collection initializer.</summary>
    private static InitializerExpressionSyntax KeyValueInitializer(ExpressionSyntax key, ExpressionSyntax value) =>
        InitializerExpression(
            SyntaxKind.ComplexElementInitializerExpression, SeparatedList(new[] { key, value }));

    /// <summary>
    /// Builds <c>receiver.method(argument);</c>. The receiver is taken as it is, with no parentheses
    /// added.
    /// </summary>
    private static ExpressionStatementSyntax MethodCallStatement(
        ExpressionSyntax receiver, string method, ArgumentSyntax argument) =>
        ExpressionStatement(InvocationExpression(
            MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, receiver, IdentifierName(method)),
            ArgumentList(SingletonSeparatedList(argument))));

    /// <summary>Builds <c>target.method(argument);</c> over a generated temp.</summary>
    private static ExpressionStatementSyntax MethodCallStatement(
        string target, string method, ExpressionSyntax argument) =>
        MethodCallStatement(IdentifierName(target), method, Argument(argument));

    /// <summary>Builds <c>target[key] = value;</c> over a generated temp.</summary>
    private static ExpressionStatementSyntax IndexStoreStatement(
        string target, ExpressionSyntax key, ExpressionSyntax value) =>
        ExpressionStatement(AssignmentExpression(
            SyntaxKind.SimpleAssignmentExpression,
            ElementAccessExpression(IdentifierName(target))
                .WithArgumentList(BracketedArgumentList(SingletonSeparatedList(Argument(key)))),
            value));

    /// <summary>
    /// Token counterpart of <see cref="EscapedIdentifierName"/>: builds an identifier
    /// <see cref="SyntaxToken"/> from a C# name that may be a verbatim (<c>@</c>-escaped) identifier,
    /// with the same Text/ValueText split Roslyn's parser produces (Text <c>"@default"</c>, ValueText
    /// <c>"default"</c>). Used for declaration positions (parameters, variable declarators, variable
    /// designations, tuple element names) so an <c>@</c>-escaped name binds the same way its
    /// references do under direct <c>CSharpSyntaxTree.Create</c> handoff (#1095). Printed text is
    /// unchanged. A plain name passes through <see cref="Identifier(string)"/> unchanged.
    /// </summary>
    internal static SyntaxToken EscapedIdentifier(string csharpName) =>
        csharpName.StartsWith("@", StringComparison.Ordinal)
            ? Identifier(TriviaList(), SyntaxKind.IdentifierToken, csharpName, csharpName[1..], TriviaList())
            : Identifier(csharpName);

    /// <summary>
    /// Builds <c>T name = initializer;</c>. The caller passes the name token it means: a name that may
    /// be <c>@</c>-escaped goes through <see cref="EscapedIdentifier"/>, whose ValueText differs from
    /// <see cref="Identifier(string)"/>'s while the printed text does not.
    /// </summary>
    private static LocalDeclarationStatementSyntax DeclareLocal(
        TypeSyntax type, SyntaxToken name, ExpressionSyntax initializer) =>
        LocalDeclarationStatement(VariableDeclaration(type, SingletonSeparatedList(
            VariableDeclarator(name, argumentList: null, EqualsValueClause(initializer)))));

    /// <summary>Builds <c>var name = initializer;</c>. See <see cref="DeclareLocal"/> for the name token.</summary>
    private static LocalDeclarationStatementSyntax DeclareVar(SyntaxToken name, ExpressionSyntax initializer) =>
        DeclareLocal(IdentifierName("var"), name, initializer);

    /// <summary>
    /// Builds a delegating accessor of an <c>lru_cache</c> function,
    /// <c>T NameMember() =&gt; cacheField.Member();</c>.
    /// </summary>
    private static MethodDeclarationSyntax LruCacheAccessor(
        TypeSyntax returnType, string publicName, string cacheFieldName, string cacheMember, SyntaxTokenList modifiers) =>
        MethodDeclaration(returnType, publicName + cacheMember)
            .WithModifiers(modifiers)
            .WithParameterList(ParameterList())
            .WithExpressionBody(ArrowExpressionClause(InvocationExpression(
                MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    IdentifierName(cacheFieldName),
                    IdentifierName(cacheMember)))))
            .WithSemicolonToken(Token(SyntaxKind.SemicolonToken));

    /// <summary>Builds a property's storage, <c>private [static] T name [= initializer];</c>.</summary>
    private static FieldDeclarationSyntax BackingField(
        TypeSyntax type, string name, bool isStatic, ExpressionSyntax? initializer)
    {
        var variable = VariableDeclarator(EscapedIdentifier(name));
        if (initializer != null)
            variable = variable.WithInitializer(EqualsValueClause(initializer));

        return FieldDeclaration(VariableDeclaration(type).WithVariables(SingletonSeparatedList(variable)))
            .WithModifiers(isStatic
                ? TokenList(Token(SyntaxKind.PrivateKeyword), Token(SyntaxKind.StaticKeyword))
                : TokenList(Token(SyntaxKind.PrivateKeyword)));
    }

    /// <summary>
    /// Builds <c>this.name = value;</c>. The name is a plain <see cref="IdentifierName(string)"/>: an
    /// <c>@</c> in it stays in the token's ValueText, unlike <see cref="EscapedIdentifierName"/>'s.
    /// </summary>
    private static ExpressionStatementSyntax AssignThisMember(string csharpName, ExpressionSyntax value) =>
        ExpressionStatement(AssignmentExpression(
            SyntaxKind.SimpleAssignmentExpression,
            MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression, ThisExpression(), IdentifierName(csharpName)),
            value));

    /// <summary>Builds <c>name = value;</c> for a generated temp.</summary>
    private static ExpressionStatementSyntax AssignTemp(string name, ExpressionSyntax value) =>
        ExpressionStatement(AssignmentExpression(
            SyntaxKind.SimpleAssignmentExpression, EscapedIdentifierName(name), value));

    /// <summary>
    /// The null constant pattern: <c>null</c>, or <c>not null</c> when <paramref name="negated"/>. A test
    /// through it never binds a user <c>operator ==</c> (#2224), as <c>== null</c> would.
    /// </summary>
    private static PatternSyntax NullPattern(bool negated = false)
    {
        PatternSyntax pattern = ConstantPattern(LiteralExpression(SyntaxKind.NullLiteralExpression));
        return negated ? UnaryPattern(Token(SyntaxKind.NotKeyword), pattern) : pattern;
    }

    /// <summary>
    /// <c>type (sub, ...)</c>, or <c>(sub, ...)</c> when <paramref name="type"/> is null: a pattern over
    /// the elements of a tuple or the outputs of a <c>Deconstruct</c>.
    /// </summary>
    private static RecursivePatternSyntax PositionalOf(TypeSyntax? type, params SubpatternSyntax[] subs)
    {
        var pattern = RecursivePattern().WithPositionalPatternClause(PositionalPatternClause(SeparatedList(subs)));
        return type != null ? pattern.WithType(type) : pattern;
    }

    /// <summary>
    /// <c>type { Field: sub, ... }</c>, or <c>{ Field: sub, ... }</c> when <paramref name="type"/> is null.
    /// </summary>
    private static RecursivePatternSyntax PropertiesOf(TypeSyntax? type, List<SubpatternSyntax> subs)
    {
        var pattern = RecursivePattern().WithPropertyPatternClause(PropertyPatternClause(SeparatedList(subs)));
        return type != null ? pattern.WithType(type) : pattern;
    }

    /// <summary><c>Field: sub</c> for a field given by its Sharpy name.</summary>
    private static SubpatternSyntax FieldSubpattern(string fieldName, PatternSyntax sub) =>
        Subpattern(sub).WithNameColon(NameColon(EscapedIdentifierName(
            NameMangler.Transform(fieldName, NameContext.Field))));

    /// <summary>
    /// Builds <c>{ evals; last }</c>: hoisted statements and the statement they come before. It is a
    /// block even when nothing was hoisted; see <see cref="AfterEvals"/>.
    /// </summary>
    private static BlockSyntax BlockAfter(List<StatementSyntax> evals, StatementSyntax last)
    {
        if (evals.Count == 0)
            return Block(last);

        var statements = new List<StatementSyntax>(evals.Count + 1);
        statements.AddRange(evals);
        statements.Add(last);
        return Block(statements);
    }

    /// <summary>
    /// <paramref name="last"/> on its own when nothing was hoisted, with no braces added, else
    /// <see cref="BlockAfter"/>.
    /// </summary>
    private static StatementSyntax AfterEvals(List<StatementSyntax> evals, StatementSyntax last) =>
        evals.Count == 0 ? last : BlockAfter(evals, last);

    /// <summary>Builds <c>Xunit.Assert.method(args);</c>, in the plain spelling (no <c>global::</c>).</summary>
    private static StatementSyntax XunitAssert(SimpleNameSyntax method, params ArgumentSyntax[] args) =>
        ExpressionStatement(StaticCall(ParseQualifiedName("Xunit.Assert"), method, SeparatedList(args)));

    /// <summary>
    /// Builds <c>Xunit.Assert.method(arg);</c>, with the message of the user's <c>assert</c> as the second
    /// argument when there is one.
    /// </summary>
    private static StatementSyntax XunitAssertWithMessage(
        SimpleNameSyntax method, ExpressionSyntax arg, ExpressionSyntax? message) =>
        message == null
            ? XunitAssert(method, Argument(arg))
            : XunitAssert(method, Argument(arg), Argument(message));

    /// <summary>The statement itself when it is a block, else a block that holds it alone.</summary>
    private static BlockSyntax AsBlock(StatementSyntax statement) =>
        statement as BlockSyntax ?? Block(statement);

    /// <summary>
    /// Builds <c>[await] foreach (var temp in iterator) body</c> over a finished body. The name is a
    /// generated temp, so it is never <c>@</c>-escaped.
    /// </summary>
    private static StatementSyntax ForEachVar(string temp, ExpressionSyntax iterator, BlockSyntax body, bool isAsync)
    {
        var loop = ForEachStatement(IdentifierName("var"), Identifier(temp), iterator, body);
        return isAsync ? loop.WithAwaitKeyword(Token(SyntaxKind.AwaitKeyword)) : loop;
    }

    /// <summary>
    /// Identifier token for a type-parameter name, which — unlike every other name reaching the
    /// emitter — arrives WITHOUT the <c>@</c> already applied (#1327).
    /// </summary>
    /// <remarks>
    /// <see cref="EscapedIdentifier"/> preserves an escape that is already there; it does not add
    /// one. Every other declaration position gets its <c>@</c> from name mangling upstream, but a
    /// type parameter's name is emitted verbatim from the AST, so <c>class Box[`class`]</c> produced
    /// <c>class Box&lt;class&gt;</c> — 24 syntax errors from one token. This applies the escape at
    /// the point where the name becomes C#.
    /// </remarks>
    internal static SyntaxToken TypeParameterIdentifier(string name) =>
        EscapedIdentifier(CSharpKeywords.EscapeIfNeeded(name));

    /// <summary>Name-syntax counterpart of <see cref="TypeParameterIdentifier"/>.</summary>
    internal static IdentifierNameSyntax TypeParameterIdentifierName(string name) =>
        IdentifierName(TypeParameterIdentifier(name));

    /// <summary>
    /// Resolve the C# name for a variable using CodeGenInfo. Returns null only when the symbol
    /// has no CodeGenInfo at all (unresolved references). Since #1560, all locals have CodeGenInfo.
    /// </summary>
    private string? TryGetCSharpNameFromCodeGenInfo(string sharpyName)
    {
        var symbol = _context.LookupSymbol(sharpyName);
        if (symbol == null)
            return null;

        var info = GetCodeGenInfo(symbol);
        if (info == null)
            return null;

        // Delegate to NameResolutionService for CodeGenInfo-based resolution
        return _nameResolutionService.TryResolveFromCodeGenInfo(
            symbol,
            info,
            isNewDeclaration: false,
            _forceModuleLevelFields);
    }

    /// <summary>
    /// Get the mangled variable name for a Sharpy name. After #1560 all local variables have
    /// pre-computed CodeGenInfo, so this method no longer tracks slot state. The resolution
    /// order is: parameter overrides, TypeSymbol/ModuleSymbol lookup, CodeGenInfo.
    /// </summary>
    /// <param name="name">The original Sharpy variable name</param>
    /// <param name="isNewDeclaration">Ignored for locals (TargetBinding decides); kept for module-level CodeGenInfo.</param>
    /// <param name="isBacktickEscaped">
    /// True when the source spelled this name backtick-escaped. Purely a syntactic property of the
    /// token — the same one already read at the call and member sites — not a resolution decision
    /// made here.
    /// </param>
    /// <returns>The C# variable name (possibly versioned, e.g. "x", "x_1", "x_2")</returns>
    private string GetMangledVariableName(Identifier id, bool isNewDeclaration)
        => ResolveViaNodeKeyedSymbol(_context.SemanticInfo?.GetIdentifierSymbol(id), isNewDeclaration)
           ?? GetMangledVariableName(id.Name, isNewDeclaration, id.IsNameBacktickEscaped);

    private string GetMangledVariableName(VariableDeclaration varDecl, bool isNewDeclaration)
        => ResolveViaNodeKeyedSymbol(_context.SemanticInfo?.GetDeclarationSymbol(varDecl), isNewDeclaration)
           ?? (varDecl.IsConst
               // No symbol (AST-only unit tests): the syntactic const casing, as the allocator
               // would have recorded it (NameCasing.ResolveConstant, version 0).
               ? NameCasing.ResolveConstant(varDecl.Name, varDecl.IsNameBacktickEscaped)
               : GetMangledVariableName(varDecl.Name, isNewDeclaration, varDecl.IsNameBacktickEscaped));

    private string? ResolveViaNodeKeyedSymbol(Symbol? symbol, bool isNewDeclaration)
    {
        if (symbol == null)
            return null;
        var info = GetCodeGenInfo(symbol);
        if (info == null)
            return null;
        var resolved = _nameResolutionService.TryResolveFromCodeGenInfo(
            symbol, info, isNewDeclaration, _forceModuleLevelFields);
        if (!isNewDeclaration && _parameterNameOverrides != null
            && _parameterNameOverrides.TryGetValue(resolved, out var overrideName))
            return overrideName;
        return resolved;
    }

    private string GetMangledVariableName(string name, bool isNewDeclaration, bool isBacktickEscaped = false)
    {
        var baseName = _nameResolutionService.GetBaseName(name, isBacktickEscaped);

        // Check parameter name overrides (used for inlined operator bodies: "other" → "right")
        if (_parameterNameOverrides != null
            && !isNewDeclaration
            && _parameterNameOverrides.TryGetValue(baseName, out var overrideName))
        {
            return overrideName;
        }

        // Look up the symbol to check its kind
        var symbol = _context.LookupSymbol(name);

        // Check if this is a REFERENCE to a class or struct name - preserve PascalCase.
        if (symbol is TypeSymbol typeSymbol &&
            !isNewDeclaration &&
            (typeSymbol.TypeKind == Semantic.TypeKind.Class ||
             typeSymbol.TypeKind == Semantic.TypeKind.Struct) &&
            isBacktickEscaped == typeSymbol.IsNameBacktickEscaped)
        {
            return NameCasing.ResolveType(name, typeSymbol.IsNameBacktickEscaped);
        }

        // Check if this is a module symbol - use service for name resolution
        if (symbol is ModuleSymbol moduleSymbol)
        {
            if (moduleSymbol.NetNamespaceName != null)
                return moduleSymbol.NetNamespaceName;
            return NameResolutionService.EscapeCSharpKeyword(name.Replace(".", "_", StringComparison.Ordinal));
        }

        // Try CodeGenInfo-based resolution (handles all locals, module-level vars, imports)
        var codeGenName = TryGetCSharpNameFromCodeGenInfo(name);
        if (codeGenName != null)
            return codeGenName;

        // A variable with no CodeGenInfo is a missing fact, never a spelling to improvise: every
        // local is named by the LocalNameAllocator and every module-level variable by the
        // CodeGenInfoComputer. Silently returning the base name is how a lambda-scoped ledger's
        // locals came out CS0136 behind SPY0908 (#1560 C2).
        if (symbol is VariableSymbol)
            throw MissingLocalCodeGenInfo(name);

        // Nested functions (local defs) that have no CodeGenInfo AND no VariableSymbol
        // resolve via NameCasing. Only fires when the symbol table has a FunctionSymbol
        // and nothing else — a lambda assigned to a variable has a VariableSymbol whose
        // CodeGenInfo was already tried above.
        if (!isNewDeclaration && symbol is FunctionSymbol)
            return NameCasing.ResolveMethod(name, isBacktickEscaped);

        // Fallback for names with NO symbol at all (AST-only unit tests, unresolved references).
        return baseName;
    }

    /// <summary>
    /// The one exception for a variable the allocator did not name. Thrown, not logged: an
    /// improvised spelling compiles into the wrong C# local or fails with CS0136/CS0103 behind
    /// SPY0908, and either is worse than a loud compiler bug.
    /// </summary>
    private static InvalidOperationException MissingLocalCodeGenInfo(string name)
        => new($"No CodeGenInfo for local '{name}' — the LocalNameAllocator must name every ledger entry");

    // Note: RegisterLocalSlot, SetSlotVersion, ReleaseLocalSlot, RestoreSlotTable,
    // CarryForwardOuterSlot, SlotState, CaptureSlot, RestoreSlot, SlotAnswersSpelling,
    // TryFindLocalSlot, ProbeLocalSlot, IsLocalSlotInScope were all deleted when
    // locals gained pre-computed CodeGenInfo (#1560, #1647).

    /// <summary>
    /// The C# name a local binding is emitted under, and the key its slot is filed under. Shorthand
    /// for <see cref="NameResolutionService.GetBaseName"/>; every declaration path that computes a
    /// local's base name itself must go through here, or its slot key and its emitted name disagree
    /// for a backtick-escaped spelling (#1357).
    /// </summary>
    private string LocalBaseName(string name, bool isBacktickEscaped)
        => _nameResolutionService.GetBaseName(name, isBacktickEscaped);

    /// <summary>
    /// The C# name a parameter is emitted under. A parameter is a local binding, so the escape
    /// means the same thing there as anywhere else: <c>def f(`Zed`: int)</c> declares <c>Zed</c>,
    /// which is what the body's references resolve to (#1357). Unescaped names are unchanged —
    /// <see cref="NameCasing.ResolveVariable"/>'s plain arm is the <c>ToCamelCase</c> that
    /// <c>NameMangler.Transform(..., NameContext.Parameter)</c> already applied.
    /// </summary>
    private string ParameterCSharpName(Parameter param)
    {
        // A parameter is a ledger entry like every other local (#1560, #1647): a nested def's or a
        // lambda's parameter spelled like an enclosing local is VERSIONED by the allocator, and the
        // declaration must say what the references say. The escape-aware base spelling is only
        // for parameters the checker never bound (AST-only unit tests).
        var symbol = _context.SemanticInfo?.GetParameterSymbol(param);
        return symbol != null
            ? GetCSharpNameForSymbol(symbol)
            : NameCasing.ResolveVariable(param.Name, param.IsNameBacktickEscaped);
    }

    /// <summary>
    /// The C# name for a parameter known only through its SEMANTIC symbol — constructor and
    /// module-class forwarders, delegate stubs.
    /// </summary>
    /// <remarks>
    /// <see cref="ParameterSymbol"/> now carries <see cref="ParameterSymbol.IsNameBacktickEscaped"/>
    /// (#1455), so this resolves through the same escape-aware helper as the AST overload: a
    /// <c>`Zed`</c> parameter keeps its verbatim spelling across a forwarder, which declares AND
    /// passes the parameter through this one string, so both ends agree.
    /// </remarks>
    private static string ParameterCSharpName(ParameterSymbol param)
        => NameCasing.ResolveVariable(param.Name, param.IsNameBacktickEscaped);

    // Note: CollectSourceVariableNames, CollectSourceVariableNamesFromStatement,
    // CollectVariableNamesFromExpression, CollectVariableNamesFromPattern were all
    // deleted — the LocalNameAllocator pre-scans during semantic analysis (#1560, #1647).

    // ============================================================
    // CodeGenInfo helper methods
    //
    // These methods read CodeGenInfo via SemanticBinding — the sole store
    // since MaterializeCodeGenInfo folds bridge tables back into
    // _codeGenInfo instead of writing Symbol.CodeGenInfo (#1633).
    // ============================================================

    /// <summary>
    /// Get CodeGenInfo for a symbol from SemanticBinding.
    /// </summary>
    private CodeGenInfo? GetCodeGenInfo(Symbol symbol)
        => _context.SemanticBinding.GetCodeGenInfo(symbol);

    /// <summary>
    /// Gets the original CLR method name for a symbol, if it is a discovery-loaded
    /// CLR method. Prefers the materialized CodeGenInfo, falling back to the
    /// FunctionSymbol property. Returns null for user-defined or unresolved symbols,
    /// in which case code generation applies normal name mangling.
    /// </summary>
    private string? GetClrMethodName(Symbol? symbol)
    {
        if (symbol is null)
            return null;
        return GetCodeGenInfo(symbol)?.ClrMethodName
            ?? (symbol as FunctionSymbol)?.ClrMethodName;
    }

    /// <summary>
    /// Get the type for a VariableSymbol from SemanticBinding.
    /// Falls back to symbol.Type for symbols not tracked by this binding.
    /// </summary>
    private SemanticType GetVariableType(VariableSymbol symbol)
    {
        var bindingType = _context.SemanticBinding.GetVariableType(symbol);
        return bindingType != SemanticType.Unknown ? bindingType : symbol.Type;
    }

    /// <summary>
    /// Get the C# name for a symbol using CodeGenInfo.
    /// </summary>
    /// <remarks>
    /// Since #1560, every local variable has CodeGenInfo assigned by LocalNameAllocator.
    /// A VariableSymbol without CodeGenInfo is an allocator bug and throws.
    /// </remarks>
    private string GetCSharpNameForSymbol(Symbol symbol)
    {
        var info = GetCodeGenInfo(symbol);
        if (info != null)
        {
            // Route through TryResolveFromCodeGenInfo to honour _forceModuleLevelFields
            // (module-level vars with execution-order issues use PascalCase when forced).
            return _nameResolutionService.TryResolveFromCodeGenInfo(
                symbol, info, isNewDeclaration: false, _forceModuleLevelFields);
        }

        // For non-variable symbols, delegate to NameResolutionService
        if (symbol.Kind != Semantic.SymbolKind.Variable)
        {
            return _nameResolutionService.ResolveName(symbol, codeGenInfo: null);
        }

        // A variable without CodeGenInfo is a missing fact (#1560 C2). Not a NameCasing fallback:
        // that is exactly the silent path that spelled a lambda-ledger local from nothing.
        throw MissingLocalCodeGenInfo(symbol.Name);
    }

    /// <summary>
    /// Check if a symbol has execution order issues using CodeGenInfo.
    /// </summary>
    private bool HasExecutionOrderIssues(Symbol symbol)
    {
        return GetCodeGenInfo(symbol)?.HasExecutionOrderIssues == true;
    }

    /// <summary>
    /// Get the original import name for an aliased from-import using CodeGenInfo.
    /// </summary>
    private string? GetOriginalImportName(Symbol symbol)
    {
        return GetCodeGenInfo(symbol)?.OriginalImportName;
    }

    // ============================================================
    // SemanticBinding helper methods for FromImportStatement data
    //
    // These methods read from SemanticBinding when available,
    // falling back to direct AST properties for backward compatibility.
    // ============================================================

    /// <summary>
    /// Gets the resolved module path for a FromImportStatement from SemanticBinding or AST.
    /// </summary>
    private string? GetResolvedModulePath(FromImportStatement fromImport)
    {
        return _context.SemanticBinding.GetResolvedModulePath(fromImport)
            ?? fromImport.ResolvedModulePath;
    }

    /// <summary>
    /// Gets the re-exported symbols for a FromImportStatement from SemanticBinding or AST.
    /// </summary>
    private Dictionary<string, Symbol>? GetReExportedSymbols(FromImportStatement fromImport)
    {
        return _context.SemanticBinding.GetReExportedSymbols(fromImport)
            ?? fromImport.ReExportedSymbols;
    }

    /// <summary>
    /// Checks if a FromImportStatement has re-exported symbols.
    /// </summary>
    private bool HasReExportedSymbols(FromImportStatement fromImport)
    {
        var symbols = GetReExportedSymbols(fromImport);
        return symbols != null && symbols.Count > 0;
    }

    // ============================================================
    // Parameter reordering helpers
    //
    // C# requires: required params before optional, params array last.
    // These methods reorder Sharpy parameters (which may have keyword-only
    // params with defaults before non-keyword-only required params) into
    // C#-compliant order while preserving relative declaration order within
    // each group.
    //
    // Order:
    //   1. Non-variadic, non-keyword-only, required (no default)
    //   2. Keyword-only, required (no default)
    //   3. Non-variadic, non-keyword-only, with default
    //   4. Keyword-only, with default
    //   5. Variadic (params) — always last
    // ============================================================

    /// <summary>
    /// Generic reordering of parameter-like items into C#-compliant order.
    /// Required parameters come before optional, and the variadic (params) parameter is last.
    /// Declaration order within each group is preserved.
    /// </summary>
    /// <typeparam name="T">The parameter type (AST <see cref="Parameter"/> or <see cref="ParameterSymbol"/>).</typeparam>
    /// <param name="items">Parameters to reorder.</param>
    /// <param name="isVariadic">Returns true if the item is a variadic (params) parameter.</param>
    /// <param name="isKeywordOnly">Returns true if the item is keyword-only.</param>
    /// <param name="hasDefault">Returns true if the item has a default value.</param>
    /// <returns>Items in C#-compliant order.</returns>
    private static T[] ReorderForCSharp<T>(
        IEnumerable<T> items,
        Func<T, bool> isVariadic,
        Func<T, bool> isKeywordOnly,
        Func<T, bool> hasDefault)
    {
        var itemList = items as IList<T> ?? items.ToList();

        // Fast path: if no variadic and no keyword-only params, no reordering needed
        bool foundVariadic = false;
        bool foundKeywordOnly = false;
        foreach (var item in itemList)
        {
            if (isVariadic(item))
                foundVariadic = true;
            if (isKeywordOnly(item))
                foundKeywordOnly = true;
        }

        if (!foundVariadic && !foundKeywordOnly)
            return itemList as T[] ?? itemList.ToArray();

        var normalRequired = new List<T>();
        var keywordOnlyRequired = new List<T>();
        var normalOptional = new List<T>();
        var keywordOnlyOptional = new List<T>();
        T? variadic = default;
        bool hasVariadicItem = false;

        foreach (var item in itemList)
        {
            if (isVariadic(item))
            {
                variadic = item;
                hasVariadicItem = true;
            }
            else if (isKeywordOnly(item))
            {
                if (hasDefault(item))
                    keywordOnlyOptional.Add(item);
                else
                    keywordOnlyRequired.Add(item);
            }
            else
            {
                if (hasDefault(item))
                    normalOptional.Add(item);
                else
                    normalRequired.Add(item);
            }
        }

        var capacity = normalRequired.Count + keywordOnlyRequired.Count
                     + normalOptional.Count + keywordOnlyOptional.Count
                     + (hasVariadicItem ? 1 : 0);
        var result = new T[capacity];
        int i = 0;
        foreach (var p in normalRequired)
            result[i++] = p;
        foreach (var p in keywordOnlyRequired)
            result[i++] = p;
        foreach (var p in normalOptional)
            result[i++] = p;
        foreach (var p in keywordOnlyOptional)
            result[i++] = p;
        if (hasVariadicItem)
            result[i++] = variadic!;
        return result;
    }

    /// <summary>
    /// Reorders AST <see cref="Parameter"/> nodes into C#-compliant order.
    /// </summary>
    private static Parameter[] ReorderParametersForCSharp(IEnumerable<Parameter> parameters)
        => ReorderForCSharp(
            parameters,
            static p => p.IsVariadic,
            static p => p.Kind == ParameterKind.KeywordOnly,
            static p => p.DefaultValue != null);

    /// <summary>
    /// Reorders <see cref="ParameterSymbol"/> instances into C#-compliant order.
    /// </summary>
    private static ParameterSymbol[] ReorderParameterSymbolsForCSharp(IEnumerable<ParameterSymbol> parameters)
        => ReorderForCSharp(
            parameters,
            static p => p.IsVariadic,
            static p => p.IsKeywordOnly,
            static p => p.HasDefault);

    /// <summary>
    /// Emits a diagnostic for an unrecognized statement type in code generation.
    /// Returns null so it can be used in switch expressions.
    /// </summary>
    private SyntaxNode? EmitUnrecognizedStatementDiagnostic(Statement stmt)
    {
        _context.AddError(
            $"Internal: unrecognized statement type '{stmt.GetType().Name}' was not emitted. This is a compiler bug — please report it.",
            DiagnosticCodes.CodeGen.UnrecognizedStatementType,
            stmt.LineStart,
            stmt.ColumnStart);
        return null;
    }

    /// <summary>
    /// Returns true if the lambda expression has any parameters with default values.
    /// C# delegates / Func&lt;&gt; don't support optional parameters, so lambdas with defaults
    /// must be hoisted to local functions.
    /// </summary>
    private static bool HasDefaultParameters(LambdaExpression lambda)
        => lambda.Parameters.Any(p => p.DefaultValue != null);

    /// <summary>
    /// Emits a diagnostic for a not-yet-implemented feature in code generation and returns
    /// a <c>default</c> literal as a safe placeholder expression. The diagnostic error ensures
    /// compilation reports failure, so this code should never execute.
    /// </summary>
    private ExpressionSyntax EmitNotImplementedExpression(string message, string code, int? line = null, int? column = null)
    {
        _context.AddError(message, code, line, column);
        return LiteralExpression(SyntaxKind.DefaultLiteralExpression);
    }

    /// <summary>
    /// Emits a diagnostic for a not-yet-implemented feature in code generation and returns
    /// an empty statement as a safe fallback.
    /// </summary>
    private StatementSyntax EmitNotImplementedStatement(string message, string code, int? line = null, int? column = null)
    {
        _context.AddError(message, code, line, column);
        return EmptyStatement();
    }

    /// <summary>
    /// Maps underscore naming convention to access modifiers for module-level functions and properties.
    /// Unlike class members where _name → protected, module-level _name → internal
    /// (assembly-private, matching Python's "module-private" convention). A backtick-escaped name is
    /// a literal and public (#2033).
    ///
    /// <para>__name → internal too: the module's types are emitted beside its members class, not in
    /// it, so a C# <c>private</c> member was out of reach of the module's own classes (#2998). That
    /// other modules may not read it is the front end's rule (SPY0283: the from-import check and
    /// <c>AccessValidator</c>), not the C# compiler's.</para>
    /// </summary>
    private static SyntaxKind GetModuleLevelAccessModifier(string functionName, bool isBacktickEscaped)
    {
        var level = AccessLevelConventions.FromName(functionName, isBacktickEscaped);
        return level switch
        {
            AccessLevel.Private or AccessLevel.Protected => SyntaxKind.InternalKeyword,
            _ => SyntaxKind.PublicKeyword,
        };
    }

    /// <summary>
    /// The one parameter-default printer (def, lambda, constructor, dataclass). A <c>None</c> /
    /// <c>None()</c> default on an <c>Optional&lt;T&gt;</c> slot prints <c>default</c> (the struct has no
    /// null); every other slot — including a C# nullable <c>T | None</c> — prints the expression
    /// itself, so a nullable's <c>None</c> stays <c>null</c> (the generated stdlib C# and its docs
    /// read <c>null</c> back as <c>None</c>; <c>default</c> is not Sharpy syntax).
    /// </summary>
    private EqualsValueClauseSyntax GenerateParameterDefault(Expression defaultValue, bool isOptionalSlot)
    {
        if (isOptionalSlot && IsNoneOrNoneCall(defaultValue))
            return EqualsValueClause(LiteralExpression(SyntaxKind.DefaultLiteralExpression));
        return EqualsValueClause(GenerateExpression(defaultValue));
    }

    private static bool IsNoneOrNoneCall(Expression expr)
    {
        return expr is NoneLiteral
            || (expr is FunctionCall { Function: NoneLiteral } call && call.Arguments.Length == 0);
    }
}
