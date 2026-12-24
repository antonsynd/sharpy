using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Utilities;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Validates that symbols imported from deferred circular imports (stubs) are
/// used only in type annotation positions. Runtime usage (constructor calls,
/// static method access, isinstance checks) emits SPY0308. Base class references emit SPY0309.
///
/// Type annotations use <see cref="TypeAnnotation"/> nodes (not <see cref="Identifier"/>),
/// so any <see cref="Identifier"/> matching a deferred-cycle symbol is runtime usage.
/// Base class references in ClassDef/StructDef use TypeAnnotation and are checked separately.
/// </summary>
internal class CircularImportUsageValidator : ValidatingAstWalker
{
    public override string Name => "CircularImportUsageValidator";
    public override int Order => 52;

    private IReadOnlySet<string>? _deferredSymbols;

    public override void Validate(Module module, SemanticContext context)
    {
        using var orderProbe23 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("CircularImportUsageValidator.cs:24");
        orderProbe23.At(25);
        _deferredSymbols = context.DeferredCycleSymbols;
        orderProbe23.At(26);
        _genericReferenceNames.Clear();
        orderProbe23.At(27);
        if (_deferredSymbols == null || _deferredSymbols.Count == 0)
            return;

        // Only enforce annotation-only usage in files that are part of the cycle
        orderProbe23.At(31);
        if (context.DeferredCycleFiles != null && context.CurrentFilePath != null)
        {
            using var orderProbe31 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("CircularImportUsageValidator.cs:32");
            orderProbe31.At(33);
            var normalizedPath = PathNormalizer.Normalize(context.CurrentFilePath);
            orderProbe31.At(34);
            if (!context.DeferredCycleFiles.Contains(normalizedPath))
                return;
        }

        orderProbe23.At(38);
        base.Validate(module, context);
    }

    /// <summary>
    /// Identifiers of a generic reference this validator does not judge: the bare callee
    /// (<c>Box</c> in <c>Box[int]()</c>) and every name in the type-argument list (<c>B</c> in
    /// <c>ident[B](…)</c>).
    /// </summary>
    /// <remarks>
    /// Those positions are bound by the generic-reference resolver, never by <c>CheckIdentifier</c>,
    /// so until #2242 recorded their identifier symbols for the editor this validator never saw a
    /// symbol there and never fired. Recording a navigation fact must not change a verdict, so they
    /// stay unjudged: whether constructing a deferred-cycle type through its generic spelling is
    /// runtime usage is a rule of its own (measured @ c245ece62: <c>Box[int]()</c> on a deferred
    /// stub compiles and runs while <c>Box()</c> is SPY0308 — the generic-spelling cell of #2219),
    /// and a type argument is a type position, which this validator admits.
    /// </remarks>
    private readonly HashSet<Identifier> _genericReferenceNames = new(ReferenceEqualityComparer.Instance);

    public override void VisitIndexAccess(IndexAccess node)
    {
        using var orderProbe57 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("CircularImportUsageValidator.cs:58");
        orderProbe57.At(59);
        if (Context.SemanticInfo.GetGenericReference(node) != null)
        {
            using var orderProbe59 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("CircularImportUsageValidator.cs:60");
            orderProbe59.At(61);
            if (node.Object is Identifier callee)
                _genericReferenceNames.Add(callee);
            orderProbe59.At(63);
            CollectTypeArgumentNames(node.Index);
        }

        orderProbe57.At(66);
        base.VisitIndexAccess(node);
    }

    private void CollectTypeArgumentNames(Node node)
    {
        using var orderProbe69 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("CircularImportUsageValidator.cs:70");
        orderProbe69.At(71);
        if (node is Identifier name)
            _genericReferenceNames.Add(name);
        orderProbe69.At(73);
        foreach (var child in node.GetChildNodes())
        {
            if (child != null)
                CollectTypeArgumentNames(child);
        }
    }

    public override void VisitIdentifier(Identifier node)
    {
        using var orderProbe80 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("CircularImportUsageValidator.cs:81");
        orderProbe80.At(82);
        if (_deferredSymbols?.Contains(node.Name) == true && !_genericReferenceNames.Contains(node))
        {
            using var orderProbe82 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("CircularImportUsageValidator.cs:83");
            orderProbe82.At(84);
            var symbol = Context.SemanticInfo.GetIdentifierSymbol(node);
            orderProbe82.At(85);
            if (symbol is TypeSymbol)
            {
                AddError(
                    $"Circular import of '{node.Name}' requires type-annotation-only usage, " +
                    $"but '{node.Name}' is used at runtime (line {node.LineStart}). " +
                    $"Move '{node.Name}' to a non-circular import or restructure to break the cycle.",
                    node.LineStart, node.ColumnStart,
                    code: DiagnosticCodes.Semantic.CircularImportRuntimeUsage,
                    span: node.Span);
            }
        }

        orderProbe80.At(97);
        base.VisitIdentifier(node);
    }

    public override void VisitClassDef(ClassDef node)
    {
        using var orderProbe100 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("CircularImportUsageValidator.cs:101");
        orderProbe100.At(102);
        CheckBaseClassesForCircularImport(node.Name, node.BaseClasses, node.LineStart, node.ColumnStart, node.Span);
        orderProbe100.At(103);
        base.VisitClassDef(node);
    }

    public override void VisitStructDef(StructDef node)
    {
        using var orderProbe106 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("CircularImportUsageValidator.cs:107");
        orderProbe106.At(108);
        CheckBaseClassesForCircularImport(node.Name, node.BaseClasses, node.LineStart, node.ColumnStart, node.Span);
        orderProbe106.At(109);
        base.VisitStructDef(node);
    }

    public override void VisitInterfaceDef(InterfaceDef node)
    {
        using var orderProbe112 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("CircularImportUsageValidator.cs:113");
        orderProbe112.At(114);
        CheckBaseClassesForCircularImport(node.Name, node.BaseInterfaces, node.LineStart, node.ColumnStart, node.Span);
        orderProbe112.At(115);
        base.VisitInterfaceDef(node);
    }

    private void CheckBaseClassesForCircularImport(
        string typeName, IReadOnlyList<TypeAnnotation> bases,
        int? line, int? column, Text.TextSpan? span)
    {
        foreach (var baseClass in bases)
        {
            if (_deferredSymbols?.Contains(baseClass.Name) == true)
            {
                AddError(
                    $"Cannot use '{baseClass.Name}' from a circular import as a base type for '{typeName}'. " +
                    $"Base types require full type information at compile time. " +
                    $"Move '{baseClass.Name}' to a non-circular import or restructure to break the cycle.",
                    line, column,
                    code: DiagnosticCodes.Semantic.CircularImportBaseClass,
                    span: span);
            }
        }
    }
}
