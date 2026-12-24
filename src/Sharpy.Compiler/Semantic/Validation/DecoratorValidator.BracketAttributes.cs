using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Discovery;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// DecoratorValidator partial: bracket-attribute (<c>@[...]</c>) name resolution (#1427).
/// </summary>
internal partial class DecoratorValidator
{
    /// <summary>
    /// .NET namespaces the current module brings into scope by importing them, in their C#
    /// spelling. Recomputed per module in <see cref="Validate"/>.
    /// </summary>
    private IReadOnlyList<string> _importedClrNamespaces = Array.Empty<string>();

    /// <summary>
    /// The attribute resolver, held per VALIDATOR rather than reached statically, so its absence
    /// verdicts die with this compilation instead of outliving the facts they summarize (#1493).
    /// ValidationPipelineFactory.CreateDefault builds a fresh DecoratorValidator per compilation,
    /// which is what makes instance lifetime the right scope. Built on first use over the
    /// compilation's <see cref="SemanticContext.Visibility"/> (#2250).
    /// </summary>
    private ClrAttributeResolver? _attributeResolverInstance;

    private ClrAttributeResolver AttributeResolver
        => _attributeResolverInstance ??= new ClrAttributeResolver(Context.Visibility);

    /// <summary>
    /// Module-name prefixes the emitter treats as .NET framework namespaces — the only imports
    /// that produce a plain <c>using Namespace;</c> rather than a using-alias, and therefore the
    /// only ones that can make an unqualified attribute name resolve. Mirrors
    /// <c>RoslynEmitter.IsNetFrameworkNamespace</c>.
    /// </summary>
    private static readonly string[] NetFrameworkModulePrefixes =
    {
        "system",
        "microsoft",
        "windows",
        "xamarin",
        "mono",
        "netstandard",
    };

    /// <summary>
    /// Collects the C# namespaces the module's imports bring into scope. Deliberately
    /// over-collects (aliased and named imports are included even though the emitter turns some
    /// of them into using-aliases): every extra namespace can only make the bracket-attribute
    /// check more permissive, and a false refusal is the failure mode that matters.
    /// </summary>
    private static IReadOnlyList<string> CollectImportedClrNamespaces(Module module)
    {
        using var orderProbe53 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.BracketAttributes.cs:54");
        orderProbe53.At(55);
        var namespaces = new List<string>();

        void AddModule(string moduleName)
        {
            using var orderProbe57 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.BracketAttributes.cs:58");
            orderProbe57.At(59);
            if (string.IsNullOrEmpty(moduleName) || !IsNetFrameworkModule(moduleName))
                return;
            orderProbe57.At(61);
            var converted = ConvertModuleNameToNamespace(moduleName);
            orderProbe57.At(62);
            if (converted.Length > 0 && !namespaces.Contains(converted, StringComparer.Ordinal))
                namespaces.Add(converted);
        }

        orderProbe53.At(66);
        foreach (var bodyStatement in module.Body)
        {
            // An import can carry decorators, in which case the parser wraps it — scan through
            // the wrapper or a decorated import silently stops counting (#1124/#1125).
            switch (bodyStatement.UnwrapDecorated())
            {
                case ImportStatement import:
                    foreach (var alias in import.Names)
                        AddModule(alias.Name);
                    break;
                case FromImportStatement fromImport:
                    AddModule(fromImport.Module);
                    break;
                default:
                    // walker-default-contract: any kind not listed above is deliberately ignored by
                    // this walker (rostered in DispatchSiteInventoryTests).
                    break;
            }
        }

        orderProbe53.At(86);
        return namespaces;
    }

    private static bool IsNetFrameworkModule(string moduleName)
    {
        using var orderProbe89 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.BracketAttributes.cs:90");
        orderProbe89.At(91);
        var firstPart = moduleName.Split('.')[0].ToLowerInvariant();
        orderProbe89.At(92);
        return Array.IndexOf(NetFrameworkModulePrefixes, firstPart) >= 0;
    }

    /// <summary>
    /// A dotted CLR import name spelled per part through <see cref="NameMangler.ToNamespacePart"/>,
    /// the rule the emitter applies to a CLR import: "system.io" -> "System.IO" (the emitter's own
    /// <c>ConvertModuleNameToNamespace</c> copy was retired onto <c>ModuleIdentifiers</c>, #1948).
    /// Shared with <c>UnusedImportValidator</c> (#1429) so both sides of the bracket-attribute
    /// import-use match agree on the C# spelling of an import.
    /// </summary>
    internal static string ConvertModuleNameToNamespace(string moduleName)
    {
        using var orderProbe102 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.BracketAttributes.cs:103");
        orderProbe102.At(104);
        var parts = moduleName.Split('.', StringSplitOptions.RemoveEmptyEntries);
        orderProbe102.At(105);
        return string.Join(".", parts.Select(NameMangler.ToNamespacePart));
    }

    /// <summary>
    /// The C# name the emitter will write for a bracket attribute — the same per-part mangling
    /// <c>RoslynEmitter.MangleBracketPart</c> applies, joined with dots. Returns null when the
    /// decorator has no name parts (a parse error the parser has already reported).
    /// </summary>
    private static string? MangledBracketAttributeName(Decorator decorator)
    {
        using var orderProbe113 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.BracketAttributes.cs:114");
        orderProbe113.At(115);
        if (decorator.QualifiedParts.Length == 0)
            return null;

        orderProbe113.At(118);
        var parts = new string[decorator.QualifiedParts.Length];
        orderProbe113.At(119);
        for (var i = 0; i < decorator.QualifiedParts.Length; i++)
        {
            using var orderProbe119 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.BracketAttributes.cs:120");
            orderProbe119.At(121);
            var isEscaped = decorator.BacktickEscapedParts.Length > i && decorator.BacktickEscapedParts[i];
            orderProbe119.At(122);
            parts[i] = NameCasing.ResolveType(decorator.QualifiedParts[i], isEscaped);
        }

        orderProbe113.At(125);
        return string.Join(".", parts);
    }

    /// <summary>
    /// Refuses a bracket attribute whose name denotes no type at all (#1427).
    ///
    /// The emitted attribute name is resolved against the types this compilation declares and the
    /// CLR types the generated file can see (<see cref="ClrAttributeResolver"/> owns the
    /// reflection — validators do none). Only a name that resolves nowhere is refused; a name
    /// that resolves to something which is not an attribute class is left to C#, because the
    /// failure mode this check must not have is rejecting a program that compiles today.
    /// </summary>
    private void ValidateBracketAttributeResolves(Decorator decorator)
    {
        using var orderProbe137 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.BracketAttributes.cs:138");
        orderProbe137.At(139);
        var mangled = MangledBracketAttributeName(decorator);
        orderProbe137.At(140);
        if (mangled == null)
            return;

        orderProbe137.At(143);
        if (ResolvesToDeclaredType(decorator, mangled))
            return;

        // The proof now includes the project's own references (#1492), so a type living only in a
        // .spyproj <Reference> resolves here instead of being refused by a proof that never looked
        // where it lives.
        orderProbe137.At(149);
        AttributeResolver.SetReferenceClosure(Context.ReferenceClosure);

        orderProbe137.At(151);
        if (AttributeResolver.ResolvesToClrType(mangled, _importedClrNamespaces))
        {
            using var orderProbe151 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.BracketAttributes.cs:152");
            // Resolves as a CLR attribute. If it resolves ONLY through one of the file's imported
            // namespaces (no bare or always-in-scope spelling does), record that namespace so
            // UnusedImportValidator counts the import that brings it into scope as used (#1429). A
            // name reachable via an always-in-scope namespace records nothing, so a redundant import
            // there is still (correctly) reported unused.
            orderProbe151.At(158);
            var requiredImport = AttributeResolver.RequiredImportNamespace(mangled, _importedClrNamespaces);
            orderProbe151.At(159);
            if (requiredImport != null)
                Context.SemanticInfo.SetBracketAttributeResolvedNamespace(decorator, requiredImport);
            orderProbe151.At(161);
            return;
        }

        // Nothing this compilation can see declares it. Refusing is only sound when the absence
        // was actually PROVED — and it is not when the project carries a reference that could not
        // be reduced to a probe-able path before Phase 5 (an unresolved PackageReference, a
        // Reference whose file is not there yet). Those assemblies may well declare the attribute,
        // and Phase 7 will consume them.
        //
        // Scoped deliberately, NOT blanket: a project whose every reference was probed still gets
        // the full refusal below. A blanket "has references, so stop refusing" would reopen the
        // #1146 leak — CS0246 behind SPY0908 instead of a clean diagnostic — for every project
        // with any reference at all. The negative cell in BracketAttributeResolutionTests pins
        // this distinction (#1492).
        orderProbe137.At(175);
        if (AttributeResolver.HasUnprobedReferences)
            return;

        orderProbe137.At(178);
        var attempted = $"'{mangled}' or '{mangled}Attribute'";
        orderProbe137.At(179);
        var message =
            $"Bracket attribute '@[{decorator.Name}]' names no attribute type that is in scope: " +
            $"looked for {attempted}.";

        // '@[abstract]' and its siblings are one keystroke from the Sharpy modifier decorators,
        // and bracket syntax deliberately does NOT mean the decorator (#1373) — say so, because
        // the mangled-name message alone reads as a spelling problem.
        orderProbe137.At(186);
        if (AllKnownDecorators.Contains(decorator.Name))
        {
            message += $" Did you mean the '@{decorator.Name}' decorator? " +
                       "Bracket syntax is a .NET attribute pass-through, never a Sharpy modifier.";
        }
        else
        {
            message += " Check the spelling, or import the namespace that declares the attribute.";
        }

        orderProbe137.At(196);
        AddError(
            message,
            decorator.LineStart,
            decorator.ColumnStart,
            code: DiagnosticCodes.Validation.UnknownBracketAttribute,
            span: decorator.Span);
    }

    /// <summary>
    /// True when the attribute name denotes a type this compilation declares or imports — a
    /// Sharpy-authored <c>Attribute</c> subclass, for instance. Both the written name and the
    /// mangled spelling are tried, since a bracket attribute may name the class either way
    /// (<c>@[my_tag_attribute]</c> and <c>@[MyTagAttribute]</c> both emit <c>MyTagAttribute</c>).
    /// </summary>
    private bool ResolvesToDeclaredType(Decorator decorator, string mangled)
    {
        using var orderProbe210 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.BracketAttributes.cs:211");
        orderProbe210.At(212);
        foreach (var candidate in new[] { decorator.Name, mangled, mangled + "Attribute" })
        {
            if (Context.SymbolTable.LookupType(candidate) != null)
                return true;
        }

        // A qualified spelling may name a type through a module prefix the symbol table holds
        // under its bare name; the last segment is the type itself.
        orderProbe210.At(220);
        var lastDot = mangled.LastIndexOf('.');
        orderProbe210.At(221);
        if (lastDot >= 0 && lastDot < mangled.Length - 1)
        {
            using var orderProbe221 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DecoratorValidator.BracketAttributes.cs:222");
            orderProbe221.At(223);
            var lastPart = mangled.Substring(lastDot + 1);
            orderProbe221.At(224);
            if (Context.SymbolTable.LookupType(lastPart) != null
                || Context.SymbolTable.LookupType(lastPart + "Attribute") != null)
            {
                return true;
            }
        }

        orderProbe210.At(231);
        return false;
    }
}
