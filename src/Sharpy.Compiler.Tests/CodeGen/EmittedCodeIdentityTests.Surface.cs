using System.Reflection;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>The public surface of the emitter's, the lowering's and the semantic namespaces, as a list of lines.</summary>
public partial class EmittedCodeIdentityTests
{
    /// <summary>Attributes the compiler writes from what is listed otherwise, or from private code.</summary>
    private static readonly string[] SynthesizedAttributes =
    [
        "NullableAttribute", "NullableContextAttribute", "AsyncStateMachineAttribute", "IteratorStateMachineAttribute", "AsyncIteratorStateMachineAttribute",
    ];

    /// <summary>Members the surface is known to hold: a list without them was not read from the compiler.</summary>
    private static IEnumerable<string> MissingSurfaceControls(IReadOnlyList<string> surface) =>
        new[]
            {
                ("CodeGen.ICodeEmitter", "GenerateCompilationUnit"), ("CodeGen.EmittedTreePrecedence", "Violations"),
                ("Semantic.SemanticInfo", "GetExpressionType"), ("Semantic.SemanticBinding", "GetVariableType"),
            }
            .Where(c => !surface.Any(l => l.StartsWith($"Sharpy.Compiler.{c.Item1}: public", StringComparison.Ordinal)
                && l.Contains($" {c.Item2}(", StringComparison.Ordinal)))
            .Select(c => $"{c.Item1[(c.Item1.IndexOf('.') + 1)..]}.{c.Item2}");

    /// <summary>
    /// The exported types of the covered namespaces (<see cref="CoveredPrefixes"/>) with their base types, and the public and protected members each
    /// declares: signatures down to reference kinds, nullability, constraints and attributes, and constant values.
    /// </summary>
    private static List<string> PublicSurface(Assembly assembly) =>
        assembly.GetExportedTypes()
            .Where(t => CoveredPrefixes.Any(p => (t.Namespace + ".").StartsWith($"Sharpy.Compiler.{p.Replace('/', '.')}", StringComparison.Ordinal)))
            .SelectMany(t => MembersOf(t).Prepend(Describe(t))).OrderBy(l => l, StringComparer.Ordinal).ToList();

    private static string Describe(Type type)
    {
        var kind = type.IsInterface ? "interface" : type.IsEnum ? "enum" : type.IsValueType ? "struct" : "class";
        var modifiers = (kind, type.IsAbstract, type.IsSealed) switch
        {
            ("class", true, true) => "static ",
            ("class", true, false) => "abstract ",
            ("class", false, true) => "sealed ",
            _ => "",
        };
        var bases = type.GetInterfaces().Select(i => i.ToString()).OrderBy(i => i, StringComparer.Ordinal).ToList();
        if (type.BaseType is { } baseType)
            bases.Insert(0, baseType.ToString());
        return $"{modifiers}{kind} {type}" + (bases.Count == 0 ? "" : " : " + string.Join(", ", bases))
            + Constraints(type.GetGenericArguments()) + Attributes(type.CustomAttributes);
    }

    private static IEnumerable<string> MembersOf(Type type)
    {
        const BindingFlags declared = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static bool IsVisible(MethodBase? m) => m is not null && (m.IsPublic || m.IsFamily || m.IsFamilyOrAssembly);
        static string Access(bool isPublic, bool isStatic) => (isPublic ? "public" : "protected") + (isStatic ? " static" : "");
        var nullability = new NullabilityInfoContext();
        string Typed(ParameterInfo p) => $"{p.ParameterType}{Nullness(nullability.Create(p))}"
            + string.Concat(p.GetRequiredCustomModifiers().Select(m => $" modreq({m.Name})"));
        string Parameters(MethodBase m) => string.Join(", ", m.GetParameters().Select(p =>
            $"{(p.IsOut ? "out " : p.IsIn ? "in " : "")}{Typed(p)} {p.Name}{(p.HasDefaultValue ? $" = {p.RawDefaultValue ?? "null"}" : "")}{Attributes(p.CustomAttributes)}"));

        foreach (var method in type.GetMethods(declared).Where(IsVisible))
        {
            var dispatch = method.IsAbstract ? " abstract" : method.IsVirtual && !method.IsFinal ? " virtual" : "";
            var generics = method.GetGenericArguments();
            yield return $"{type}: {Access(method.IsPublic, method.IsStatic)}{dispatch} {Typed(method.ReturnParameter)} {method.Name}"
                + (generics.Length == 0 ? "" : $"<{string.Join(", ", generics.Select(a => a.Name))}>")
                + $"({Parameters(method)}){Constraints(generics)}{Attributes(method.ReturnParameter.CustomAttributes)}{Attributes(method.CustomAttributes)}";
        }

        foreach (var constructor in type.GetConstructors(declared).Where(c => IsVisible(c) && !c.IsStatic))
            yield return $"{type}: {Access(constructor.IsPublic, false)} .ctor({Parameters(constructor)}){Attributes(constructor.CustomAttributes)}";
        foreach (var property in type.GetProperties(declared).Where(p => p.GetAccessors(nonPublic: true).Any(IsVisible)))
            yield return $"{type}: property {property.PropertyType} {property.Name}{Attributes(property.CustomAttributes)}";
        foreach (var declaredEvent in type.GetEvents(declared).Where(e => IsVisible(e.AddMethod)))
            yield return $"{type}: event {declaredEvent.EventHandlerType} {declaredEvent.Name}{Attributes(declaredEvent.CustomAttributes)}";
        foreach (var field in type.GetFields(declared).Where(f => f.IsPublic || f.IsFamily || f.IsFamilyOrAssembly))
        {
            yield return $"{type}: {Access(field.IsPublic, field.IsStatic)}{(field.IsInitOnly ? " readonly" : "")} "
                + $"{field.FieldType}{Nullness(nullability.Create(field))} {field.Name}"
                + (field.IsLiteral ? $" = {field.GetRawConstantValue() ?? "null"}" : "") + Attributes(field.CustomAttributes);
        }
    }

    /// <summary>One mark per part of a type, in reading order: <c>?</c> may be null, <c>!</c> may not, <c>~</c> does not say.</summary>
    private static string Nullness(NullabilityInfo info) =>
        info.ReadState switch { NullabilityState.Nullable => "?", NullabilityState.NotNull => "!", _ => "~" }
        + (info.ElementType is { } element ? Nullness(element) : "") + string.Concat(info.GenericTypeArguments.Select(Nullness));

    private static string Constraints(Type[] parameters) => string.Concat(parameters.Where(p => p.IsGenericParameter)
        .Select(p => $" where {p.Name}: {p.GenericParameterAttributes} {string.Join(", ", p.GetGenericParameterConstraints().Select(c => c.ToString()))}"));

    private static string Attributes(IEnumerable<CustomAttributeData> attributes) => string.Concat(attributes
        .Where(a => !SynthesizedAttributes.Contains(a.AttributeType.Name, StringComparer.Ordinal)).Select(a => $" {a}").Order(StringComparer.Ordinal));
}
