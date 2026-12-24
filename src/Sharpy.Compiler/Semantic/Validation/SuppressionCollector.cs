using System.Collections.Immutable;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Shared;
using Sharpy.Compiler.Text;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// A single scoped-suppression region gathered from one <c>@suppress(...)</c> decorator: the
/// suppressible diagnostic codes it silences, the span of the annotated declaration or statement
/// (which covers its body), and the decorator's own location (used to anchor the SPY0481
/// "unused suppression" warning). <see cref="DroppedAny"/> is flipped by the filter pass.
/// </summary>
internal sealed class SuppressionRegion
{
    public IReadOnlyList<string> Codes { get; init; } = System.Array.Empty<string>();
    public TextSpan? Span { get; init; }
    public int LineStart { get; init; }
    public int LineEnd { get; init; }
    public TextSpan? DecoratorSpan { get; init; }
    public int DecoratorLine { get; init; }
    public int DecoratorColumn { get; init; }

    /// <summary>True once this region has silenced at least one diagnostic.</summary>
    public bool DroppedAny { get; set; }

    /// <summary>
    /// True when <paramref name="diagnostic"/> lies within this region: precise char-offset span
    /// containment when both the region and the diagnostic carry a span, otherwise a line-range
    /// fallback for diagnostics anchored only by line/column.
    /// </summary>
    public bool Contains(CompilerDiagnostic diagnostic)
    {
        using var orderProbe33 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SuppressionCollector.cs:34");
        orderProbe33.At(35);
        if (Span is TextSpan region && diagnostic.Span is TextSpan diagnosticSpan)
            return diagnosticSpan.Start >= region.Start && diagnosticSpan.Start < region.End;

        orderProbe33.At(38);
        if (diagnostic.Line is int line)
            return line >= LineStart && line <= LineEnd;

        orderProbe33.At(41);
        return false;
    }
}

/// <summary>
/// Walks a module and collects the <see cref="SuppressionRegion"/>s declared by <c>@suppress</c>
/// decorators. Only suppressible codes (Warning/Hint/Info, per <see cref="DiagnosticCodeCatalog"/>)
/// are recorded, so a suppressor whose codes are all invalid — already flagged SPY0482 by the
/// DecoratorValidator — never yields a region and therefore never also trips SPY0481.
/// </summary>
internal sealed class SuppressionCollector : AstVisitor
{
    private readonly List<SuppressionRegion> _regions = new();

    private SuppressionCollector() { }

    public static IReadOnlyList<SuppressionRegion> Collect(Module module)
    {
        using var orderProbe57 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SuppressionCollector.cs:58");
        orderProbe57.At(59);
        var collector = new SuppressionCollector();
        orderProbe57.At(60);
        collector.Visit(module);
        orderProbe57.At(61);
        return collector._regions;
    }

    private void AddRegionsFrom(ImmutableArray<Decorator> decorators, Node node)
    {
        foreach (var decorator in decorators)
        {
            using var orderProbe66 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SuppressionCollector.cs:67");
            orderProbe66.At(68);
            if (decorator.Name != DecoratorNames.Suppress)
                continue;

            orderProbe66.At(71);
            var codes = ExtractSuppressibleCodes(decorator);
            orderProbe66.At(72);
            if (codes.Count == 0)
                continue;

            orderProbe66.At(75);
            _regions.Add(new SuppressionRegion
            {
                Codes = codes,
                Span = node.Span,
                LineStart = node.LineStart,
                LineEnd = node.LineEnd,
                DecoratorSpan = decorator.Span,
                DecoratorLine = decorator.LineStart,
                DecoratorColumn = decorator.ColumnStart,
            });
        }
    }

    private static IReadOnlyList<string> ExtractSuppressibleCodes(Decorator decorator)
    {
        using var orderProbe88 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SuppressionCollector.cs:89");
        orderProbe88.At(90);
        List<string>? codes = null;
        orderProbe88.At(91);
        foreach (var argument in decorator.Arguments)
        {
            if (argument is StringLiteral literal
                && DiagnosticCodeCatalog.IsSuppressible(literal.Value))
            {
                using var orderProbe94 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SuppressionCollector.cs:95");
                orderProbe94.At(96);
                codes ??= new List<string>();
                orderProbe94.At(97);
                if (!codes.Contains(literal.Value))
                    codes.Add(literal.Value);
            }
        }

        orderProbe88.At(102);
        return (IReadOnlyList<string>?)codes ?? System.Array.Empty<string>();
    }

    public override void VisitFunctionDef(FunctionDef node)
    {
        using var orderProbe105 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SuppressionCollector.cs:106");
        orderProbe105.At(107);
        AddRegionsFrom(node.Decorators, node);
        orderProbe105.At(108);
        base.VisitFunctionDef(node);
    }

    public override void VisitClassDef(ClassDef node)
    {
        using var orderProbe111 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SuppressionCollector.cs:112");
        orderProbe111.At(113);
        AddRegionsFrom(node.Decorators, node);
        orderProbe111.At(114);
        base.VisitClassDef(node);
    }

    public override void VisitStructDef(StructDef node)
    {
        using var orderProbe117 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SuppressionCollector.cs:118");
        orderProbe117.At(119);
        AddRegionsFrom(node.Decorators, node);
        orderProbe117.At(120);
        base.VisitStructDef(node);
    }

    public override void VisitInterfaceDef(InterfaceDef node)
    {
        using var orderProbe123 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SuppressionCollector.cs:124");
        orderProbe123.At(125);
        AddRegionsFrom(node.Decorators, node);
        orderProbe123.At(126);
        base.VisitInterfaceDef(node);
    }

    public override void VisitEnumDef(EnumDef node)
    {
        using var orderProbe129 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SuppressionCollector.cs:130");
        orderProbe129.At(131);
        AddRegionsFrom(node.Decorators, node);
        orderProbe129.At(132);
        base.VisitEnumDef(node);
    }

    public override void VisitUnionDef(UnionDef node)
    {
        using var orderProbe135 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SuppressionCollector.cs:136");
        orderProbe135.At(137);
        AddRegionsFrom(node.Decorators, node);
        orderProbe135.At(138);
        base.VisitUnionDef(node);
    }

    public override void VisitPropertyDef(PropertyDef node)
    {
        using var orderProbe141 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SuppressionCollector.cs:142");
        orderProbe141.At(143);
        AddRegionsFrom(node.Decorators, node);
        orderProbe141.At(144);
        base.VisitPropertyDef(node);
    }

    public override void VisitEventDef(EventDef node)
    {
        using var orderProbe147 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SuppressionCollector.cs:148");
        orderProbe147.At(149);
        AddRegionsFrom(node.Decorators, node);
        orderProbe147.At(150);
        base.VisitEventDef(node);
    }

    public override void VisitVariableDeclaration(VariableDeclaration node)
    {
        using var orderProbe153 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SuppressionCollector.cs:154");
        orderProbe153.At(155);
        AddRegionsFrom(node.Decorators, node);
        orderProbe153.At(156);
        base.VisitVariableDeclaration(node);
    }

    public override void VisitDecoratedStatement(DecoratedStatement node)
    {
        using var orderProbe159 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("SuppressionCollector.cs:160");
        // Statement-scoped @suppress (#1024): the wrapper's span covers the inner statement, so the
        // region silences diagnostics emitted anywhere within it.
        orderProbe159.At(163);
        AddRegionsFrom(node.Decorators, node);
        orderProbe159.At(164);
        base.VisitDecoratedStatement(node);
    }
}
