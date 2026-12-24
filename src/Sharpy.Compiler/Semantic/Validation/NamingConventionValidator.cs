extern alias SharpyRT;

using Sharpy.Compiler.Shared;
using NameForm = SharpyRT::Sharpy.NameForm;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Text;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Warns about identifiers that violate Sharpy naming conventions (SPY0453).
/// Two independent checks run per identifier:
/// <list type="number">
/// <item>Consecutive underscores (e.g., <c>foo__bar</c>), which may cause name
/// mangling collisions or be passed through as unrecognized forms.</item>
/// <item>Per-identifier-kind casing convention from the language spec
/// (e.g., methods should be <c>snake_case</c>, classes <c>PascalCase</c>,
/// enum values <c>SCREAMING_SNAKE_CASE</c>).</item>
/// </list>
/// A single identifier may receive both warnings (e.g., <c>foo__Bar</c>).
/// Exempts dunder names (<c>__init__</c>), backtick-escaped literals
/// (<c>`foo__bar`</c>), and the <c>self</c>/<c>cls</c> parameters.
/// </summary>
internal sealed class NamingConventionValidator : ValidatingAstWalker
{
    public override string Name => "NamingConvention";
    public override int Order => 55; // After ModuleLevelValidator (50), before DecoratorValidator (60)

    /// <summary>
    /// Classifies an identifier so the validator can pick the expected casing convention.
    /// </summary>
    private enum IdentifierCategory
    {
        Method,
        Parameter,
        Variable,
        Constant,
        Type,
        EnumValue,
        Property,
        Event,
        UnionCase,
    }

    public override void VisitFunctionDef(FunctionDef node)
    {
        using var orderProbe46 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("NamingConventionValidator.cs:47");
        orderProbe46.At(48);
        CheckName(node.Name, node.LineStart, node.ColumnStart, node.Span, isBacktickEscaped: node.IsNameBacktickEscaped);
        orderProbe46.At(49);
        CheckConvention(node.Name, node.LineStart, node.ColumnStart, node.Span, IdentifierCategory.Method, isBacktickEscaped: node.IsNameBacktickEscaped);
        orderProbe46.At(50);
        ValidateParameters(node.Parameters);
        orderProbe46.At(51);
        base.VisitFunctionDef(node);
    }

    public override void VisitClassDef(ClassDef node)
    {
        using var orderProbe54 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("NamingConventionValidator.cs:55");
        orderProbe54.At(56);
        CheckName(node.Name, node.LineStart, node.ColumnStart, node.Span, isBacktickEscaped: node.IsNameBacktickEscaped);
        orderProbe54.At(57);
        CheckConvention(node.Name, node.LineStart, node.ColumnStart, node.Span, IdentifierCategory.Type, isBacktickEscaped: node.IsNameBacktickEscaped);
        orderProbe54.At(58);
        base.VisitClassDef(node);
    }

    public override void VisitStructDef(StructDef node)
    {
        using var orderProbe61 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("NamingConventionValidator.cs:62");
        orderProbe61.At(63);
        CheckName(node.Name, node.LineStart, node.ColumnStart, node.Span, isBacktickEscaped: node.IsNameBacktickEscaped);
        orderProbe61.At(64);
        CheckConvention(node.Name, node.LineStart, node.ColumnStart, node.Span, IdentifierCategory.Type, isBacktickEscaped: node.IsNameBacktickEscaped);
        orderProbe61.At(65);
        base.VisitStructDef(node);
    }

    public override void VisitInterfaceDef(InterfaceDef node)
    {
        using var orderProbe68 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("NamingConventionValidator.cs:69");
        orderProbe68.At(70);
        CheckName(node.Name, node.LineStart, node.ColumnStart, node.Span, isBacktickEscaped: node.IsNameBacktickEscaped);
        orderProbe68.At(71);
        CheckConvention(node.Name, node.LineStart, node.ColumnStart, node.Span, IdentifierCategory.Type, isBacktickEscaped: node.IsNameBacktickEscaped);
        orderProbe68.At(72);
        base.VisitInterfaceDef(node);
    }

    public override void VisitEnumDef(EnumDef node)
    {
        using var orderProbe75 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("NamingConventionValidator.cs:76");
        orderProbe75.At(77);
        CheckName(node.Name, node.LineStart, node.ColumnStart, node.Span, isBacktickEscaped: node.IsNameBacktickEscaped);
        orderProbe75.At(78);
        CheckConvention(node.Name, node.LineStart, node.ColumnStart, node.Span, IdentifierCategory.Type, isBacktickEscaped: node.IsNameBacktickEscaped);

        orderProbe75.At(80);
        foreach (var member in node.Members)
        {
            using var orderProbe80 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("NamingConventionValidator.cs:81");
            orderProbe80.At(82);
            CheckName(member.Name, member.LineStart, member.ColumnStart, member.Span, isBacktickEscaped: member.IsNameBacktickEscaped);
            orderProbe80.At(83);
            CheckConvention(member.Name, member.LineStart, member.ColumnStart, member.Span, IdentifierCategory.EnumValue, isBacktickEscaped: member.IsNameBacktickEscaped);
        }

        orderProbe75.At(86);
        base.VisitEnumDef(node);
    }

    public override void VisitUnionDef(UnionDef node)
    {
        using var orderProbe89 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("NamingConventionValidator.cs:90");
        orderProbe89.At(91);
        CheckName(node.Name, node.LineStart, node.ColumnStart, node.Span, isBacktickEscaped: node.IsNameBacktickEscaped);
        orderProbe89.At(92);
        CheckConvention(node.Name, node.LineStart, node.ColumnStart, node.Span, IdentifierCategory.Type, isBacktickEscaped: node.IsNameBacktickEscaped);

        orderProbe89.At(94);
        foreach (var caseDef in node.Cases)
        {
            using var orderProbe94 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("NamingConventionValidator.cs:95");
            orderProbe94.At(96);
            CheckName(caseDef.Name, caseDef.LineStart, caseDef.ColumnStart, caseDef.Span);
            orderProbe94.At(97);
            CheckConvention(caseDef.Name, caseDef.LineStart, caseDef.ColumnStart, caseDef.Span, IdentifierCategory.UnionCase);

            orderProbe94.At(99);
            foreach (var field in caseDef.Fields)
            {
                if (!string.IsNullOrEmpty(field.Name))
                {
                    using var orderProbe101 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("NamingConventionValidator.cs:102");
                    orderProbe101.At(103);
                    CheckName(field.Name, field.LineStart, field.ColumnStart, field.Span);
                    orderProbe101.At(104);
                    CheckConvention(field.Name, field.LineStart, field.ColumnStart, field.Span, IdentifierCategory.Variable);
                }
            }
        }

        orderProbe89.At(109);
        base.VisitUnionDef(node);
    }

    public override void VisitDelegateDef(DelegateDef node)
    {
        using var orderProbe112 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("NamingConventionValidator.cs:113");
        orderProbe112.At(114);
        CheckName(node.Name, node.LineStart, node.ColumnStart, node.Span, isBacktickEscaped: node.IsNameBacktickEscaped);
        orderProbe112.At(115);
        CheckConvention(node.Name, node.LineStart, node.ColumnStart, node.Span, IdentifierCategory.Type, isBacktickEscaped: node.IsNameBacktickEscaped);
        orderProbe112.At(116);
        ValidateParameters(node.Parameters);
        orderProbe112.At(117);
        base.VisitDelegateDef(node);
    }

    public override void VisitVariableDeclaration(VariableDeclaration node)
    {
        using var orderProbe120 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("NamingConventionValidator.cs:121");
        orderProbe120.At(122);
        CheckName(node.Name, node.LineStart, node.ColumnStart, node.Span, isBacktickEscaped: node.IsNameBacktickEscaped);
        // `const` declarations are constants (SCREAMING_SNAKE_CASE); everything else
        // (locals, module-level variables, class/struct fields) is snake_case.
        orderProbe120.At(125);
        var category = node.IsConst ? IdentifierCategory.Constant : IdentifierCategory.Variable;
        orderProbe120.At(126);
        CheckConvention(node.Name, node.LineStart, node.ColumnStart, node.Span, category, isBacktickEscaped: node.IsNameBacktickEscaped);
        orderProbe120.At(127);
        base.VisitVariableDeclaration(node);
    }

    public override void VisitPropertyDef(PropertyDef node)
    {
        using var orderProbe130 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("NamingConventionValidator.cs:131");
        orderProbe130.At(132);
        CheckName(node.Name, node.LineStart, node.ColumnStart, node.Span, isBacktickEscaped: node.IsNameBacktickEscaped);
        orderProbe130.At(133);
        CheckConvention(node.Name, node.LineStart, node.ColumnStart, node.Span, IdentifierCategory.Property, isBacktickEscaped: node.IsNameBacktickEscaped);
        orderProbe130.At(134);
        base.VisitPropertyDef(node);
    }

    public override void VisitEventDef(EventDef node)
    {
        using var orderProbe137 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("NamingConventionValidator.cs:138");
        orderProbe137.At(139);
        CheckName(node.Name, node.LineStart, node.ColumnStart, node.Span, isBacktickEscaped: node.IsNameBacktickEscaped);
        orderProbe137.At(140);
        CheckConvention(node.Name, node.LineStart, node.ColumnStart, node.Span, IdentifierCategory.Event, isBacktickEscaped: node.IsNameBacktickEscaped);
        orderProbe137.At(141);
        base.VisitEventDef(node);
    }

    public override void VisitForStatement(ForStatement node)
    {
        using var orderProbe144 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("NamingConventionValidator.cs:145");
        orderProbe144.At(146);
        CheckForTarget(node.Target);
        orderProbe144.At(147);
        base.VisitForStatement(node);
    }

    public override void VisitTryStatement(TryStatement node)
    {
        using var orderProbe150 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("NamingConventionValidator.cs:151");
        orderProbe150.At(152);
        foreach (var handler in node.Handlers)
        {
            if (handler.Name != null)
            {
                using var orderProbe154 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("NamingConventionValidator.cs:155");
                orderProbe154.At(156);
                CheckName(handler.Name, handler.LineStart, handler.ColumnStart, handler.Span);
                orderProbe154.At(157);
                CheckConvention(handler.Name, handler.LineStart, handler.ColumnStart, handler.Span, IdentifierCategory.Variable);
            }
        }

        orderProbe150.At(161);
        base.VisitTryStatement(node);
    }

    public override void VisitWithStatement(WithStatement node)
    {
        using var orderProbe164 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("NamingConventionValidator.cs:165");
        orderProbe164.At(166);
        foreach (var item in node.Items)
        {
            if (item.Target is Identifier id)
            {
                using var orderProbe168 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("NamingConventionValidator.cs:169");
                orderProbe168.At(170);
                CheckName(id.Name, id.LineStart, id.ColumnStart, item.Span);
                orderProbe168.At(171);
                CheckConvention(id.Name, id.LineStart, id.ColumnStart, item.Span, IdentifierCategory.Variable);
            }
        }

        orderProbe164.At(175);
        base.VisitWithStatement(node);
    }

    private void ValidateParameters(System.Collections.Immutable.ImmutableArray<Parameter> parameters)
    {
        foreach (var param in parameters)
        {
            using var orderProbe180 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("NamingConventionValidator.cs:181");
            orderProbe180.At(182);
            CheckName(param.Name, param.LineStart, param.ColumnStart, param.Span, isBacktickEscaped: param.IsNameBacktickEscaped);
            orderProbe180.At(183);
            CheckConvention(param.Name, param.LineStart, param.ColumnStart, param.Span, IdentifierCategory.Parameter, isBacktickEscaped: param.IsNameBacktickEscaped);
        }
    }

    private void CheckForTarget(Expression target)
    {
        switch (target)
        {
            case Identifier id:
                CheckName(id.Name, id.LineStart, id.ColumnStart, id.Span, isBacktickEscaped: id.IsNameBacktickEscaped);
                CheckConvention(id.Name, id.LineStart, id.ColumnStart, id.Span, IdentifierCategory.Variable, isBacktickEscaped: id.IsNameBacktickEscaped);
                break;
            case TupleLiteral tuple:
                foreach (var element in tuple.Elements)
                    CheckForTarget(element);
                break;
            default:
                // walker-default-contract: any kind not listed above is deliberately ignored by
                // this walker (rostered in DispatchSiteInventoryTests).
                break;
        }
    }

    /// <summary>
    /// Collapses consecutive underscores in a name to single underscores.
    /// Preserves leading/trailing underscore patterns (e.g., _foo__bar -> _foo_bar).
    /// </summary>
    private static string CollapseConsecutiveUnderscores(string name)
    {
        using var orderProbe210 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("NamingConventionValidator.cs:211");
        orderProbe210.At(212);
        var sb = new System.Text.StringBuilder(name.Length);
        orderProbe210.At(213);
        var lastWasUnderscore = false;
        orderProbe210.At(214);
        foreach (var ch in name)
        {
            if (ch == '_')
            {
                using var orderProbe216 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("NamingConventionValidator.cs:217");
                orderProbe216.At(218);
                if (!lastWasUnderscore)
                    sb.Append(ch);
                orderProbe216.At(220);
                lastWasUnderscore = true;
            }
            else
            {
                using var orderProbe222 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("NamingConventionValidator.cs:223");
                orderProbe222.At(224);
                sb.Append(ch);
                orderProbe222.At(225);
                lastWasUnderscore = false;
            }
        }
        orderProbe210.At(228);
        return sb.ToString();
    }

    /// <summary>
    /// Checks a single name for consecutive underscores and emits SPY0453 if found.
    /// Skips dunder names and backtick-escaped literals.
    /// </summary>
    private void CheckName(string name, int line, int column, TextSpan? span, bool isBacktickEscaped = false)
    {
        using var orderProbe235 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("NamingConventionValidator.cs:236");
        orderProbe235.At(237);
        if (string.IsNullOrEmpty(name))
            return;

        // Skip backtick-escaped literals — user explicitly opted into the name
        orderProbe235.At(241);
        if (isBacktickEscaped)
            return;

        // Skip dunder names (__init__, __str__, etc.)
        orderProbe235.At(245);
        if (name.StartsWith("__") && name.EndsWith("__") && name.Length > 4)
            return;

        // Strip _ or __ prefix for the body check
        orderProbe235.At(249);
        var body = name;
        orderProbe235.At(250);
        if (body.StartsWith("__"))
            body = body[2..];
        else if (body.StartsWith("_"))
            body = body[1..];

        // Strip trailing underscores
        orderProbe235.At(256);
        body = body.TrimEnd('_');

        orderProbe235.At(258);
        if (string.IsNullOrEmpty(body))
            return;

        orderProbe235.At(261);
        if (NameFormDetector.HasConsecutiveUnderscores(body))
        {
            using var orderProbe261 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("NamingConventionValidator.cs:262");
            orderProbe261.At(263);
            var suggestedName = CollapseConsecutiveUnderscores(name);
            orderProbe261.At(264);
            var data = new Dictionary<string, string> { { "suggestedName", suggestedName } };
            orderProbe261.At(265);
            AddWarning(
                $"Identifier '{name}' contains consecutive underscores, which may cause name mangling collisions. Use backtick escaping or rename.",
                line, column,
                code: DiagnosticCodes.Validation.NamingConventionWarning,
                span: span,
                data: data);
        }
    }

    /// <summary>
    /// Checks that a name follows the expected casing convention for its identifier kind
    /// and emits SPY0453 with a suggested rename if it does not. This is independent of the
    /// consecutive-underscore check — a name may trigger both.
    /// Skips dunder names, backtick-escaped literals, and the <c>self</c>/<c>cls</c> parameters.
    /// </summary>
    private void CheckConvention(string name, int line, int column, TextSpan? span,
        IdentifierCategory category, bool isBacktickEscaped = false)
    {
        using var orderProbe281 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("NamingConventionValidator.cs:282");
        orderProbe281.At(283);
        if (string.IsNullOrEmpty(name))
            return;

        // Skip backtick-escaped literals — user explicitly opted into the name
        orderProbe281.At(287);
        if (isBacktickEscaped)
            return;

        // Skip dunder names (__init__, __str__, etc.)
        orderProbe281.At(291);
        if (name.StartsWith("__") && name.EndsWith("__") && name.Length > 4)
            return;

        // self/cls are conventional Python receiver names — always exempt
        orderProbe281.At(295);
        if (category == IdentifierCategory.Parameter && (name == "self" || name == "cls"))
            return;

        // Strip leading _ or __ prefix (privacy markers) before detecting the form,
        // since `_my_var` is valid snake_case once the marker is removed.
        orderProbe281.At(300);
        var body = name;
        orderProbe281.At(301);
        if (body.StartsWith("__"))
            body = body[2..];
        else if (body.StartsWith("_"))
            body = body[1..];

        // Strip trailing underscores
        orderProbe281.At(307);
        body = body.TrimEnd('_');

        orderProbe281.At(309);
        if (string.IsNullOrEmpty(body))
            return;

        orderProbe281.At(312);
        var rule = GetConventionRule(category);
        orderProbe281.At(313);
        var form = NameFormDetector.Detect(body);

        orderProbe281.At(315);
        if (Array.IndexOf(rule.AllowedForms, form) >= 0)
            return;

        orderProbe281.At(318);
        var suggestedName = rule.Suggest(name);
        orderProbe281.At(319);
        var data = new Dictionary<string, string> { { "suggestedName", suggestedName } };
        orderProbe281.At(320);
        AddWarning(
            $"Identifier '{name}' should use {rule.Convention} for {rule.KindLabel}. Consider renaming to '{suggestedName}'.",
            line, column,
            code: DiagnosticCodes.Validation.NamingConventionWarning,
            span: span,
            data: data);
    }

    private readonly record struct ConventionRule(
        NameForm[] AllowedForms,
        string Convention,
        string KindLabel,
        Func<string, string> Suggest);

    private static readonly NameForm[] _snakeForms = { NameForm.SnakeCase, NameForm.SingleWordLower };
    private static readonly NameForm[] _pascalForms = { NameForm.PascalCase, NameForm.SingleWordUpper };
    private static readonly NameForm[] _screamingForms = { NameForm.ScreamingSnakeCase, NameForm.SingleWordUpper };

    private static ConventionRule GetConventionRule(IdentifierCategory category) => category switch
    {
        IdentifierCategory.Method =>
            new ConventionRule(_snakeForms, "snake_case", "methods and functions", NameMangler.ToSnakeCase),
        IdentifierCategory.Parameter =>
            new ConventionRule(_snakeForms, "snake_case", "parameters", NameMangler.ToSnakeCase),
        IdentifierCategory.Variable =>
            new ConventionRule(_snakeForms, "snake_case", "variables", NameMangler.ToSnakeCase),
        IdentifierCategory.Property =>
            new ConventionRule(_snakeForms, "snake_case", "properties", NameMangler.ToSnakeCase),
        IdentifierCategory.Event =>
            new ConventionRule(_snakeForms, "snake_case", "events", NameMangler.ToSnakeCase),
        IdentifierCategory.Constant =>
            new ConventionRule(_screamingForms, "SCREAMING_SNAKE_CASE", "constants", NameMangler.ToScreamingSnakeCase),
        IdentifierCategory.EnumValue =>
            new ConventionRule(_screamingForms, "SCREAMING_SNAKE_CASE", "enum values", NameMangler.ToScreamingSnakeCase),
        IdentifierCategory.Type =>
            new ConventionRule(_pascalForms, "PascalCase", "types", NameMangler.ToPascalCase),
        IdentifierCategory.UnionCase =>
            new ConventionRule(_pascalForms, "PascalCase", "tagged union cases", NameMangler.ToPascalCase),
        _ => new ConventionRule(_snakeForms, "snake_case", "identifiers", NameMangler.ToSnakeCase),
    };
}
