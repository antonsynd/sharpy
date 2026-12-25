using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Lexer;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Lowering;
using Sharpy.Compiler.Model;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Project;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Semantic.Registry;
using Linq = System.Linq.Expressions.Expression;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>
/// How <see cref="SemanticFacts"/> writes a value of a type, decided from the type alone. A type that no rule names is
/// <see cref="Shape.Unknown"/>: the always-on totality test walks every field below <see cref="Roots"/> and fails on
/// one, and so does a recording that meets one. Nothing is skipped without a row in <see cref="OmittedTypes"/> or
/// <see cref="OmittedFields"/>.
/// </summary>
internal static class SemanticFactShapes
{
    internal enum Shape
    {
        Unknown,

        /// <summary>Left out, for the reason its row gives.</summary>
        Omitted,

        /// <summary>A number, a string, an enum: written as text.</summary>
        Scalar,

        /// <summary>A reflection object: written by its full name.</summary>
        Clr,

        /// <summary>An object of the syntax tree: written as its place in the tree.</summary>
        Ast,
        Symbol,
        SemanticType,
        IrNode,

        /// <summary>A holder of stores: a section of its own, one line per entry of each field.</summary>
        Section,

        /// <summary>Key and value pairs.</summary>
        Map,
        Sequence,

        /// <summary>Any other type of the compiler, and tuples: written field by field.</summary>
        Composite,

        /// <summary>Declared as <see cref="object"/>: decided from the value while recording.</summary>
        Open,
    }

    /// <summary>
    /// One value an object holds, by the name its property or field has in the source. <paramref name="Field"/> is null for
    /// a property of a lowered node that computes its value.
    /// </summary>
    internal sealed record Slot(string Name, string Owner, Type Type, FieldInfo? Field, Func<object, object?> Read, string? Omitted);

    /// <summary>Where a record starts; everything a store can hold is reached from here through instance fields.</summary>
    internal static readonly Type[] Roots = [typeof(ProjectModel), typeof(ImportResolver)];

    private static readonly HashSet<Type> Sections =
    [
        typeof(ProjectModel), typeof(CompilationUnit), typeof(SemanticInfo), typeof(SemanticBinding), typeof(SymbolTable), typeof(Scope),
        typeof(LocalBindingLedger), typeof(IrCompilation), typeof(DependencyGraph), typeof(ImportResolver),
    ];

    internal static readonly IReadOnlyDictionary<Type, string> OmittedTypes = new Dictionary<Type, string>
    {
        [typeof(ICompilerLogger)] = "what it is given is recorded as the log",
        [typeof(CancellationToken)] = "holds no fact",
        [typeof(DiagnosticBag)] = "written by the diagnostics channel, as reported and as kept",
        [typeof(CompilationMetrics)] = "timings; its counts and phase names are written by the diagnostics channel",
        [typeof(ProjectConfig)] = "the input's configuration, stated in its header",
        [typeof(Microsoft.CodeAnalysis.SyntaxTree)] = "the emitted unit is a channel of its own",
        [typeof(BuiltinRegistry)] = "built before the program is read and frozen; written once per record",
        [typeof(ModuleRegistry)] = "built before the program is read; its symbols are written where a program reaches them",
    };

    /// <summary>Fields left out by name, as <c>Type.Name</c>, with the reason.</summary>
    internal static readonly IReadOnlyDictionary<string, string> OmittedFields = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["CompilationUnit.Tokens"] = "the lexer's, before Semantic/",
        ["CompilationUnit.SourceText"] = "the input itself",
        ["CompilationUnit.ContentHash"] = "of the input itself",
        ["CompilationUnit.CommentSpans"] = "the lexer's, before Semantic/",
        ["CompilationUnit.GeneratedCSharp"] = "the emitted unit is a channel of its own",
        ["Scope._kind"] = "a cache of the scope's name, filled by whoever asks first",
        ["Scope._kindClassified"] = "says whether that cache is filled",
        ["ImportResolver.IsCompiledSource"] = "a question the project compiler answers, no store",
        ["ImportResolver.OwnOverloadResolver"] = "a question the project compiler answers, no store",
        ["ImportResolver.OwnSymbolResolver"] = "a question the project compiler answers, no store",
        ["SemanticInfo._symbolTable"] = "the project's own table, a section of its own",
        ["Symbol._frozenAs"] = "names the symbol itself: set for the master builtins only",
    };

    private static readonly ConcurrentDictionary<Type, Shape> Shapes = new();
    private static readonly ConcurrentDictionary<Type, Slot[]> Slots = new();

    internal static Assembly Compiler => typeof(SemanticInfo).Assembly;

    internal static Shape ShapeOf(Type type) => Shapes.GetOrAdd(type, Classify);

    private static Shape Classify(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type == typeof(object))
            return Shape.Open;
        if (OmittedTypes.Keys.Any(o => o.IsAssignableFrom(type)))
            return Shape.Omitted;
        if (type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal) || type == typeof(BigInteger))
            return Shape.Scalar;
        if (typeof(MemberInfo).IsAssignableFrom(type) || typeof(ParameterInfo).IsAssignableFrom(type) || typeof(Assembly).IsAssignableFrom(type))
            return Shape.Clr;
        if (typeof(Symbol).IsAssignableFrom(type))
            return Shape.Symbol;
        if (typeof(SemanticType).IsAssignableFrom(type))
            return Shape.SemanticType;
        if (typeof(IrNode).IsAssignableFrom(type))
            return Shape.IrNode;
        if (type.Namespace == typeof(Node).Namespace && type is { IsClass: true, IsArray: false })
            return Shape.Ast;
        if (Sections.Contains(type))
            return Shape.Section;
        if (typeof(Delegate).IsAssignableFrom(type) || type.IsPointer)
            return Shape.Unknown;
        if (ElementsOf(type) is { } elements)
            return elements.Value is null ? Shape.Sequence : Shape.Map;
        if (type.Assembly == Compiler || typeof(ITuple).IsAssignableFrom(type) || IsGeneric(type, typeof(KeyValuePair<,>)))
            return Shape.Composite;
        return Shape.Unknown;
    }

    private static bool IsGeneric(Type type, Type definition) => type.IsGenericType && type.GetGenericTypeDefinition() == definition;

    /// <summary>The key and value type of a map, or the element type of a sequence; null for neither.</summary>
    internal static (Type Key, Type? Value)? ElementsOf(Type type)
    {
        var interfaces = type.GetInterfaces().Append(type).Where(i => i.IsInterface && i.IsGenericType).ToList();
        if (interfaces.FirstOrDefault(i => IsGeneric(i, typeof(IReadOnlyDictionary<,>)) || IsGeneric(i, typeof(IDictionary<,>))) is { } map)
            return (map.GetGenericArguments()[0], map.GetGenericArguments()[1]);
        if (interfaces.FirstOrDefault(i => IsGeneric(i, typeof(IEnumerable<>))) is { } sequence)
            return (sequence.GetGenericArguments()[0], null);
        return null;
    }

    /// <summary>
    /// True for a collection that enumerates in the order of its hash codes, which a string and an object draw anew in
    /// every process. A plain <see cref="Dictionary{TKey,TValue}"/> or <see cref="HashSet{T}"/> enumerates in the order
    /// of its writes and keeps it, and a <see cref="ConcurrentBag{T}"/> filled by the one thread of a compilation the
    /// reverse of its writes; those orders are the compiler's, and a changed one is a change.
    /// </summary>
    internal static bool IsHashOrdered(Type type) => type.IsGenericType
        && (type.GetGenericTypeDefinition() is var definition
            && (definition == typeof(ConcurrentDictionary<,>) || definition == typeof(ImmutableDictionary<,>) || definition == typeof(ImmutableHashSet<>))
            || type.Namespace == typeof(FrozenSet).Namespace)
        || type.BaseType is { } baseType && IsHashOrdered(baseType);

    internal static Slot[] SlotsOf(Type type) => Slots.GetOrAdd(type, ReadSlots);

    /// <remarks>
    /// The instance fields, whoever can see them. What <c>Lowering/</c> hands over is read through its public properties
    /// instead, in the order of their names, and through a field only where no property shows it: which record of the
    /// hierarchy stores a value, and whether <see cref="IrNode.Children"/> is stored or computed, is no fact about a program.
    /// </remarks>
    private static Slot[] ReadSlots(Type type)
    {
        var fields = FieldSlots(type);
        if (!IsLowered(type))
            return fields.ToArray();
        var shown = type.GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(p => p.GetIndexParameters().Length == 0)
            .Select(p => new Slot(p.Name, p.DeclaringType!.Name, p.PropertyType, fields.LastOrDefault(f => f.Name == p.Name)?.Field,
                Reader(i => Linq.Property(i, p), type), null)).ToList();
        return shown.Concat(fields.Where(f => shown.All(p => p.Name != f.Name))).OrderBy(s => s.Name, StringComparer.Ordinal).ToArray();
    }

    private static bool IsLowered(Type type) => type.Namespace == typeof(IrNode).Namespace;

    /// <summary>
    /// The questions a result of <c>Lowering/</c> answers about a node of the syntax tree: its public methods that take
    /// one and return something, such as <c>IrCompilation.IsGenerator</c>.
    /// </summary>
    internal static IEnumerable<MethodInfo> QuestionsOf(Type type) => !IsLowered(type) ? []
        : type.GetMethods(BindingFlags.Instance | BindingFlags.Public).Where(m => !m.IsSpecialName && m.ReturnType != typeof(void)
            && m.GetParameters() is [var node] && ShapeOf(node.ParameterType) == Shape.Ast).OrderBy(m => m.Name, StringComparer.Ordinal);

    private static List<Slot> FieldSlots(Type type)
    {
        var slots = new List<Slot>();
        for (var declaring = type; declaring is not null && declaring != typeof(object) && declaring != typeof(ValueType); declaring = declaring.BaseType)
        {
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            slots.InsertRange(0, declaring.GetFields(all).OrderBy(f => f.MetadataToken).Select(field =>
            {
                var name = field.Name.StartsWith('<') ? field.Name[1..field.Name.IndexOf('>')] : field.Name;
                return new Slot(name, declaring.Name, field.FieldType, field, Reader(i => Linq.Field(i, field), declaring), OmittedFields.GetValueOrDefault($"{declaring.Name}.{name}"));
            }));
        }

        return slots;
    }

    private static Func<object, object?> Reader(Func<Linq, Linq> member, Type holder)
    {
        var instance = Linq.Parameter(typeof(object));
        return Linq.Lambda<Func<object, object?>>(Linq.Convert(member(Linq.Convert(instance, holder)), typeof(object)), instance).Compile();
    }

    /// <summary>
    /// What the renderer could not write of anything reachable from <paramref name="roots"/>, each with the path that
    /// leads to it, and every row of the two tables of omissions that no reachable field uses.
    /// </summary>
    internal static List<string> TotalityProblems(IEnumerable<Type> roots, IReadOnlyCollection<string>? openFields = null)
    {
        openFields ??= [];
        var problems = new SortedSet<string>(StringComparer.Ordinal);
        var used = new HashSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<Type>();
        var queue = new Queue<(Type Type, string Path)>(roots.Select(r => (r, r.Name)));
        while (queue.TryDequeue(out var next))
        {
            var (type, path) = next;
            type = Nullable.GetUnderlyingType(type) ?? type;
            if (!seen.Add(type))
                continue;

            var shape = ShapeOf(type);
            switch (shape)
            {
                case Shape.Unknown:
                    problems.Add($"{path}: no rule writes a {type}");
                    break;
                case Shape.Omitted:
                    used.UnionWith(OmittedTypes.Keys.Where(o => o.IsAssignableFrom(type)).Select(o => o.Name));
                    break;
                case Shape.Map or Shape.Sequence:
                    var (key, value) = ElementsOf(type)!.Value;
                    foreach (var part in new[] { key, value }.OfType<Type>())
                    {
                        if (part != typeof(object))
                            queue.Enqueue((part, path + "[]"));
                        else if (!openFields.Contains(path))
                            problems.Add($"{path}: holds object, which says nothing about what is written");
                        else
                            used.Add(path);
                    }

                    break;
                case Shape.Symbol or Shape.SemanticType or Shape.IrNode or Shape.Section or Shape.Composite or Shape.Ast:
                    foreach (var concrete in ConcreteTypes(type))
                    {
                        foreach (var slot in SlotsOf(concrete))
                        {
                            var place = $"{slot.Owner}.{slot.Name}";
                            if (slot.Omitted is not null)
                                used.Add(place);
                            else if (slot.Type != typeof(object))
                                queue.Enqueue((slot.Type, place));
                            else if (!openFields.Contains(place))
                                problems.Add($"{place}: is an object, which says nothing about what is written");
                            else
                                used.Add(place);
                        }
                    }

                    break;
            }
        }

        return problems
            .Concat(OmittedTypes.Keys.Select(t => t.Name).Concat(OmittedFields.Keys).Concat(openFields).Except(used, StringComparer.Ordinal)
                .Order(StringComparer.Ordinal).Select(o => $"{o}: left out by a row that nothing reachable uses")).ToList();
    }

    /// <summary>The type itself and what a slot of that type can hold: every subclass or implementation in the compiler.</summary>
    private static IEnumerable<Type> ConcreteTypes(Type type) =>
        type.IsValueType || type.IsSealed || type.IsGenericType ? [type]
            : Compiler.GetTypes().Where(t => !t.IsInterface && !t.IsAbstract && !t.IsGenericTypeDefinition && type.IsAssignableFrom(t));

    /// <summary>Elements of any collection; the entries of a map come as <see cref="KeyValuePair{TKey,TValue}"/>.</summary>
    internal static IEnumerable<object?> Enumerate(object collection) => ((IEnumerable)collection).Cast<object?>();
}
