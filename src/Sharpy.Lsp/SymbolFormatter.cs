using System.Text;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Shared;

namespace Sharpy.Lsp;

/// <summary>
/// Formats symbols and types as markdown hover text.
/// </summary>
internal static class SymbolFormatter
{
    public static string FormatSymbol(Symbol symbol)
    {
        return symbol switch
        {
            VariableSymbol v => FormatVariable(v),
            FunctionSymbol f => FormatFunction(f),
            TypeSymbol t => FormatType(t),
            ModuleSymbol m => $"(module) {m.Name}",
            TypeAliasSymbol a => $"(type alias) {a.Name}",
            _ => symbol.Name
        };
    }

    /// <summary>
    /// Formats a symbol as a markdown code block with optional documentation text below.
    /// Prefers Symbol.Documentation (populated from source docstrings or XML docs via the
    /// discovery pipeline), falling back to DunderDocumentation and ModuleDocumentation.
    /// </summary>
    public static string FormatSymbolWithDocs(Symbol symbol)
    {
        var documentation = symbol.Documentation;
        // Fall back to dunder documentation if no explicit docs
        if (string.IsNullOrEmpty(documentation) && symbol is FunctionSymbol fs
            && fs.Name.StartsWith("__") && fs.Name.EndsWith("__"))
        {
            documentation = DunderDocumentation.GetDocumentation(fs.Name);
        }
        // Fall back to module summaries if no explicit docs
        if (string.IsNullOrEmpty(documentation) && symbol is ModuleSymbol ms)
        {
            documentation = ModuleDocumentation.GetSummary(ms.Name);
        }

        return WithDocs(FormatSymbol(symbol), documentation);
    }

    /// <summary>The signature as a markdown code block, with the documentation (if any) as a paragraph below it.</summary>
    private static string WithDocs(string signature, string? documentation)
    {
        var block = $"```sharpy\n{signature}\n```";
        return string.IsNullOrEmpty(documentation) ? block : $"{block}\n\n{documentation}";
    }

    /// <summary>A symbol's documentation as markdown content, or null when it has none.</summary>
    internal static MarkupContent? DocumentationMarkup(string? documentation) =>
        string.IsNullOrEmpty(documentation) ? null : new MarkupContent { Kind = MarkupKind.Markdown, Value = documentation };

    public static string FormatTypeInfo(SemanticType type)
    {
        return type.GetDisplayName();
    }

    private static string FormatVariable(VariableSymbol v)
    {
        var typeStr = v.Type?.GetDisplayName() ?? "unknown";
        string prefix;
        if (v.Name == PythonNames.Self)
            prefix = "(self)";
        else if (v.IsConstant)
            prefix = "(constant)";
        else if (v.IsModuleProperty)
        {
            // A module-level property is a VariableSymbol carrying accessor flags (#844), so it
            // rendered as "(variable) count: int" — which says the wrong thing twice: the value is
            // computed on each read, and a getter-only property cannot be assigned. Hover is where
            // a reader finds that out (#851).
            prefix = v.HasPropertySetter ? "(property)" : "(property, read-only)";
        }
        else
            prefix = "(variable)";

        var name = v.IsNameBacktickEscaped ? $"`{v.Name}`" : v.Name;
        return $"{prefix} {name}: {typeStr}";
    }

    /// <summary>
    /// Formats a parameter as hover text (for parameters at declaration sites).
    /// </summary>
    public static string FormatParameter(string name, SemanticType? type, string? className = null)
    {
        if (name == "self" && className != null)
            return $"(self) self: {className}";
        if (name == "self")
            return "(self) self";
        if (name == "cls" && className != null)
            return $"(cls) cls: type[{className}]";

        var typeStr = type?.GetDisplayName() ?? "unknown";
        return $"(parameter) {name}: {typeStr}";
    }

    /// <summary>
    /// Formats a parameter with markdown code block wrapper.
    /// </summary>
    public static string FormatParameterWithDocs(string name, SemanticType? type, string? className = null)
    {
        var sig = FormatParameter(name, type, className);
        return $"```sharpy\n{sig}\n```";
    }

    private static string FormatFunction(FunctionSymbol f)
    {
        var sb = new StringBuilder();
        var isMethod = f.DeclaringFilePath != null && f.Parameters.Count > 0
            && f.Parameters[0].Name == "self";
        sb.Append(isMethod ? "(method) " : "(function) ");
        if (f.IsAsync)
            sb.Append("async ");
        sb.Append("def ");
        sb.Append(f.Name);
        sb.Append('(');

        for (var i = 0; i < f.Parameters.Count; i++)
        {
            if (i > 0)
                sb.Append(", ");
            var p = f.Parameters[i];
            sb.Append(p.Name);
            if (p.Type != null)
            {
                sb.Append(": ");
                sb.Append(p.Type.GetDisplayName());
            }
        }

        sb.Append(')');

        if (f.ReturnType != null && f.ReturnType is not VoidType)
        {
            sb.Append(" -> ");
            sb.Append(f.ReturnType.GetDisplayName());
        }

        return sb.ToString();
    }

    public static string FormatPropertyWithDocs(PropertySymbol prop) =>
        WithDocs($"(property) {prop.Name}: {prop.Type?.GetDisplayName() ?? "unknown"}", prop.Documentation);

    private static string FormatType(TypeSymbol t)
    {
        var keyword = t.TypeKind switch
        {
            TypeKind.Class => "class",
            TypeKind.Struct => "struct",
            TypeKind.Interface => "interface",
            TypeKind.Enum => "enum",
            TypeKind.Union => "union",
            TypeKind.Delegate => "delegate",
            _ => "type"
        };
        return $"({keyword}) {t.Name}";
    }
}
