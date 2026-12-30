extern alias SharpyRT;

using System;
using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Discovery;

/// <summary>
/// Shared CLR type inspection helpers used by semantic analysis, code generation,
/// and validators.
/// </summary>
internal static class ClrTypeHelper
{
    /// <summary>
    /// The type a member's VALUE has (plan-775c50 D10): its CLR type, or a by-reference member's
    /// element — a <c>ref T</c> property, a <c>ref readonly T</c> one or a ref-returning method reads
    /// as a <c>T</c> (C# reads through the reference at every use). The one place a member's
    /// by-reference shape is dropped; it never says how the value is stored (a hand-written
    /// <c>public static ref int X</c> is Plain: <see cref="IsGuardedStorage"/> reads the attribute).
    /// A parameter keeps its by-reference type: <c>ref</c> / <c>out</c> is its passing mode.
    /// </summary>
    internal static Type ValueTypeOf(Type memberType)
        => memberType.IsByRef ? memberType.GetElementType()! : memberType;

    /// <summary>Whether a member is one the compiler added beside the user's (D10): it carries
    /// <c>[CompilerGenerated]</c>. Discovery exports no such member of a module.</summary>
    internal static bool IsCompilerGenerated(MemberInfo member)
        => member.CustomAttributes.Any(a => a.AttributeType.FullName == "System.Runtime.CompilerServices.CompilerGeneratedAttribute");

    /// <summary>Whether a value's recorded storage is Guarded (D10): its
    /// <c>Sharpy.SharpyStaticStorageAttribute</c> says so. No attribute is Plain, whatever the CLR shape.</summary>
    internal static bool IsGuardedStorage(MemberInfo member)
        => member.CustomAttributes.Any(a => a.AttributeType.FullName == "Sharpy.SharpyStaticStorageAttribute"
            && a.ConstructorArguments.Count == 1
            && Convert.ToInt32(a.ConstructorArguments[0].Value, System.Globalization.CultureInfo.InvariantCulture) == GuardedStorageKindValue);

    /// <summary>
    /// Whether C# reads the public static field <paramref name="clrName"/> of <paramref name="owner"/> as a constant
    /// (plan-777361 D8, #2432): a literal field (<c>const</c>, an enum's members included) is one everywhere; a
    /// <c>const decimal</c>, which metadata holds as a <c>static readonly</c> field carrying
    /// <c>DecimalConstantAttribute</c>, is one wherever a decimal can be one. Read by metadata (the attribute may come
    /// from a reference context's own core library); anything else, or no such field, is no constant.
    /// </summary>
    internal static ClrMemberConstancy StaticFieldConstancy(Type owner, string clrName)
    {
        var field = owner.GetField(clrName, BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy);
        if (field == null)
            return ClrMemberConstancy.NotConstant;
        if (field.IsLiteral)
            return ClrMemberConstancy.Literal;
        return field.IsInitOnly
            && field.CustomAttributes.Any(a => a.AttributeType.FullName == "System.Runtime.CompilerServices.DecimalConstantAttribute")
                ? ClrMemberConstancy.DecimalConstant
                : ClrMemberConstancy.NotConstant;
    }

    /// <summary><c>Sharpy.StaticStorageKind.Guarded</c>'s value, read by metadata (the attribute may come
    /// from a reference context's own Sharpy.Core).</summary>
    private const int GuardedStorageKindValue = 1;

    /// <summary>The <c>hasSweep</c> of a method's <c>Sharpy.SharpyLoadEntryAttribute</c>, or null when the
    /// method is no load entry (D10): the entry is found by the attribute, never by its name.</summary>
    internal static bool? LoadEntrySweep(MethodInfo method)
        => method.CustomAttributes.FirstOrDefault(a => a.AttributeType.FullName == "Sharpy.SharpyLoadEntryAttribute"
            && a.ConstructorArguments.Count == 1) is { } entry
            ? (bool)entry.ConstructorArguments[0].Value!
            : null;

    private static readonly ConcurrentDictionary<Type, bool> _paramsIndexerCache = new();

    // Caches (CLR type, Sharpy member name) -> original CLR method name.
    private static readonly ConcurrentDictionary<(Type, string), string?> _clrMethodNameCache = new();

    // Caches (CLR type, Sharpy member name) -> original CLR property name.
    private static readonly ConcurrentDictionary<(Type, string), string?> _clrPropertyNameCache = new();

    // Caches (CLR type, CLR generic definition full name) -> that definition within the type's
    // supertype closure, for provenance-scoped assignability (#1260).
    private static readonly ConcurrentDictionary<(Type, string), Type?> _originDefinitionCache = new();

    /// <summary>
    /// Whether <paramref name="clrType"/> carries Core's <c>[PythonBaseException]</c> marker: a type
    /// CPython roots at <c>BaseException</c> (<c>SystemExit</c>) that Sharpy roots at
    /// <see cref="System.Exception"/> (#2363). Matched by the attribute's full name, so a type loaded
    /// for inspection only answers the same as one loaded for execution.
    /// </summary>
    internal static bool IsPythonBaseExceptionType(Type clrType)
        => clrType.CustomAttributes.Any(a => a.AttributeType.FullName == typeof(SharpyRT::Sharpy.PythonBaseExceptionAttribute).FullName);

    /// <summary>
    /// Resolves the original CLR method name on <paramref name="clrType"/> whose reverse-mangled
    /// Sharpy form equals <paramref name="memberName"/> (e.g. <c>is_os_platform</c> ->
    /// <c>IsOSPlatform</c>), preserving acronym casing for directly-imported .NET types whose
    /// methods are not eagerly discovered (#705). Returns <c>null</c> when there is no unambiguous
    /// match. Lives here (not in the emitter) so code generation performs no reflection (#974); the
    /// TypeChecker materializes the result into <c>SemanticInfo</c> for the emitter to read.
    /// </summary>
    internal static string? ResolveClrMethodName(Type clrType, string memberName)
    {
        if (_clrMethodNameCache.TryGetValue((clrType, memberName), out var cached))
            return cached;

        const BindingFlags flags = BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance;
        var resolved = UniqueReverseMangledName(clrType.GetMethods(flags), memberName, ReverseNameContext.Method);

        AssemblyVisibility.SetIfProcessStable(_clrMethodNameCache, (clrType, memberName), clrType, resolved);
        return resolved;
    }

    /// <summary>
    /// The CLR name among <paramref name="members"/> whose reverse-mangled Sharpy form equals
    /// <paramref name="memberName"/>, or <c>null</c> when none matches or two distinct names do.
    /// </summary>
    private static string? UniqueReverseMangledName(
        MemberInfo[] members, string memberName, ReverseNameContext context)
    {
        string? resolved = null;
        foreach (var member in members)
        {
            // Indexers carry index parameters and are never accessed by member name.
            if (member is PropertyInfo prop && prop.GetIndexParameters().Length > 0)
                continue;

            // A CLR name already written verbatim (PascalCase) should be left untouched;
            // only match when the Sharpy (reverse-mangled) form equals the written name.
            if (NameMangler.ToSharpyName(member.Name, context) == memberName)
            {
                // An accessor or operator is not: `set_URL` must not hide the method SetURL (#2195).
                if (member is MethodInfo method && !IsCallableByName(method))
                    continue;

                // Ambiguous (multiple distinct CLR names map to this Sharpy name) — bail out.
                if (resolved != null && resolved != member.Name)
                    return null;

                resolved = member.Name;
            }
        }

        return resolved;
    }

    // Caches (CLR type, Sharpy member name) -> matching generic instance method definitions.
    private static readonly ConcurrentDictionary<(Type, string), ImmutableArray<MethodInfo>> _genericInstanceMethodCache = new();

    /// <summary>
    /// Returns the public instance generic-method <em>definitions</em> on <paramref name="clrType"/>
    /// whose reverse-mangled Sharpy name equals <paramref name="memberName"/> (same matching rule as
    /// <see cref="ResolveClrMethodName"/>). Used by the TypeChecker to resolve an explicit-type-argument
    /// reference <c>recv.method[T]</c> on a raw BCL type whose members were never eagerly discovered into
    /// its <see cref="TypeSymbol"/> (#1136). Reflection lives here (Discovery), never in the emitter
    /// (#974); the caller materializes the pick into a <see cref="FunctionSymbol"/> the emitter reads.
    /// Only generic-method <em>definitions</em> are returned (<c>IsGenericMethodDefinition</c>), since the
    /// reference supplies its own explicit type arguments; empty when none match.
    /// </summary>
    internal static ImmutableArray<MethodInfo> ResolveGenericInstanceMethods(Type clrType, string memberName)
    {
        if (_genericInstanceMethodCache.TryGetValue((clrType, memberName), out var cached))
            return cached;

        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;
        var named = clrType.GetMethods(flags)
            .Where(m => m.IsGenericMethodDefinition
                && NameMangler.ToSharpyName(m.Name, ReverseNameContext.Method) == memberName)
            .ToList();
        // Reflection also gives the methods that a `new` method of a derived class hides; C# does not see them.
        var matches = named
            .Where(m => !named.Any(other => HidesBySignature(other, m)))
            .ToImmutableArray();

        AssemblyVisibility.SetIfProcessStable(_genericInstanceMethodCache, (clrType, memberName), clrType, matches);
        return matches;
    }

    /// <summary>
    /// Whether <paramref name="method"/> hides <paramref name="inherited"/>: declared in a derived class with
    /// the same name, number of type parameters and parameters, in C#'s sense (the names of the type
    /// parameters do not count).
    /// </summary>
    private static bool HidesBySignature(MethodInfo method, MethodInfo inherited)
    {
        return method.DeclaringType!.IsSubclassOf(inherited.DeclaringType!)
            && method.Name == inherited.Name
            && method.GetGenericArguments().Length == inherited.GetGenericArguments().Length
            && method.GetParameters() is var own && inherited.GetParameters() is var others
            && own.Length == others.Length
            && own.Zip(others, (a, b) => a.IsOut == b.IsOut && SameType(a.ParameterType, b.ParameterType)).All(same => same);

        static bool SameType(Type a, Type b)
        {
            if (a.IsGenericMethodParameter && b.IsGenericMethodParameter)
                return a.GenericParameterPosition == b.GenericParameterPosition;
            if (a.HasElementType && b.HasElementType)
            {
                return a.IsByRef == b.IsByRef && a.IsPointer == b.IsPointer
                    && (!a.IsArray || !b.IsArray || a.GetArrayRank() == b.GetArrayRank())
                    && SameType(a.GetElementType()!, b.GetElementType()!);
            }

            return a == b
                || (a.IsGenericType && b.IsGenericType && a.GetGenericTypeDefinition() == b.GetGenericTypeDefinition()
                    && a.GetGenericArguments().Zip(b.GetGenericArguments(), SameType).All(same => same));
        }
    }

    // Caches CLR type -> every name a member reference on it could legitimately denote: each public
    // member's verbatim CLR name plus its reverse-mangled Sharpy form. A null value memoizes a
    // reflection failure (inconclusive), which callers must treat as "cannot prove absence".
    private static readonly ConcurrentDictionary<Type, FrozenSet<string>?> _memberNameSurfaceCache = new();

    /// <summary>
    /// Returns every name a Sharpy member reference on <paramref name="clrType"/> could denote — each
    /// public member's verbatim CLR name and its reverse-mangled Sharpy form (<c>ConvertAll</c> and
    /// <c>convert_all</c>), across methods, properties, fields, events, and nested types, including
    /// inherited and interface members. Returns <c>null</c> when reflection is inconclusive (type-load
    /// failure), which the caller must treat as "member might exist".
    ///
    /// <para>
    /// This is the affirmative half of the #1141 absence proof: a member name absent from this surface
    /// (and from the extension-method surface, see <see cref="GetExtensionMethodNames"/>) provably does
    /// not exist on the receiver, so the TypeChecker may reject it instead of letting the name-only
    /// interop channel emit it and leak a CS1061. Reflection lives here (Discovery), never in the
    /// emitter (#974). The set doubles as the candidate pool for a "did you mean" suggestion.
    /// </para>
    /// </summary>
    internal static IReadOnlySet<string>? GetMemberNameSurface(Type clrType)
    {
        return AssemblyVisibility.GetOrAddIfProcessStable(_memberNameSurfaceCache, clrType, clrType, static t =>
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                CollectMemberNames(t, names);
                // A receiver typed as an interface sees its inherited interface members, which
                // GetMembers does not flatten; for class receivers this adds nothing new.
                foreach (var iface in t.GetInterfaces())
                    CollectMemberNames(iface, names);
            }
            catch (Exception ex) when (ex is ReflectionTypeLoadException or TypeLoadException
                                          or FileNotFoundException or NotSupportedException)
            {
                return null;
            }

            return names.ToFrozenSet(StringComparer.Ordinal);
        });
    }

    /// <summary>
    /// What a VERBATIM name denotes on the public instance surface of <paramref name="clrType"/> —
    /// the class's own and inherited members plus every interface it implements (an explicit
    /// implementation such as Sharpy <c>List&lt;T&gt;</c>'s <c>IList&lt;T&gt;.IndexOf</c> is reached
    /// through the interface-cast lowering, so it IS on the surface). No mangling: this is the
    /// existence half of the backtick-escape verdict (#1888), asked separately from the TYPING half
    /// (<see cref="ClrMemberTypeResolver"/>), whose Inconclusive answer for a member it cannot describe
    /// faithfully must never be read as absence. Methods win over properties over fields, mirroring
    /// the resolver's order. <see cref="ClrInstanceMemberKind.Other"/> covers events, nested types,
    /// and a reflection failure — present, or possibly present, but not one of the three kinds.
    /// </summary>
    internal static ClrInstanceMemberKind FindPublicInstanceMemberVerbatim(Type clrType, string clrName)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;
        try
        {
            var kind = KindOf(clrType.GetMember(clrName, flags));
            if (kind != ClrInstanceMemberKind.None)
                return kind;

            foreach (var iface in clrType.GetInterfaces())
            {
                kind = KindOf(iface.GetMember(clrName, flags));
                if (kind != ClrInstanceMemberKind.None)
                    return kind;
            }

            return ClrInstanceMemberKind.None;
        }
        catch (Exception ex) when (ex is ReflectionTypeLoadException or TypeLoadException
                                      or FileNotFoundException or NotSupportedException)
        {
            return ClrInstanceMemberKind.Other;
        }

        static ClrInstanceMemberKind KindOf(MemberInfo[] members)
        {
            if (members.Length == 0)
                return ClrInstanceMemberKind.None;
            if (members.Any(m => m is MethodInfo { IsSpecialName: false }))
                return ClrInstanceMemberKind.Method;
            if (members.Any(m => m is PropertyInfo))
                return ClrInstanceMemberKind.Property;
            if (members.Any(m => m is FieldInfo))
                return ClrInstanceMemberKind.Field;
            return ClrInstanceMemberKind.Other;
        }
    }

    /// <summary>
    /// Whether C# lets a call name <paramref name="method"/>: not an operator, nor the accessor of a property
    /// or an event (CS0571). The <c>specialname</c> flag alone does not say so: a library can set it on an
    /// ordinary method, and the accessor of a property with parameters that is no indexer, which C# has no
    /// syntax for, is called by its name.
    /// </summary>
    internal static bool IsCallableByName(MethodInfo method)
    {
        if (!method.IsSpecialName)
            return true;

        if (method.Name.StartsWith("op_", StringComparison.Ordinal))
            return false;
        if (method.DeclaringType is not { } owner)
            return true;

        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
            | BindingFlags.Static | BindingFlags.DeclaredOnly;
        if (owner.GetProperties(flags).FirstOrDefault(p => p.GetAccessors(nonPublic: true).Any(IsTheMethod)) is { } property)
        {
            return property.GetIndexParameters().Length > 0
                && !owner.GetDefaultMembers().Any(indexer => indexer.Name == property.Name);
        }

        return !owner.GetEvents(flags).Any(e =>
            IsTheMethod(e.GetAddMethod(true)) || IsTheMethod(e.GetRemoveMethod(true)) || IsTheMethod(e.GetRaiseMethod(true)));

        // By token: an inherited method is another object than the one its declaring type gives.
        bool IsTheMethod(MethodInfo? accessor) => accessor?.MetadataToken == method.MetadataToken;
    }

    private static void CollectMemberNames(Type type, HashSet<string> names)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance
            | BindingFlags.Static | BindingFlags.FlattenHierarchy;
        foreach (var member in type.GetMembers(flags))
        {
            if (member is MethodInfo method && !IsCallableByName(method))
                continue;

            names.Add(member.Name);
            var context = member is MethodBase ? ReverseNameContext.Method : ReverseNameContext.Property;
            names.Add(NameMangler.ToSharpyName(member.Name, context));
        }
    }

    // Caches assembly -> the verbatim and reverse-mangled names of every extension method it declares.
    private static readonly ConcurrentDictionary<Assembly, FrozenSet<string>> _extensionMethodNameCache = new();

    /// <summary>
    /// Returns the verbatim and reverse-mangled names of every extension method declared in
    /// <paramref name="assembly"/>. The receiver-compatibility question is deliberately not asked:
    /// this is the permissive half of the #1141 absence proof — a name that any reachable extension
    /// method could supply is never claimed absent, so the name-only interop channel keeps its
    /// permissiveness (Anton's rule, #1141) and only names nothing can supply are rejected. Assemblies
    /// that cannot be inspected contribute no names.
    /// </summary>
    internal static IReadOnlySet<string> GetExtensionMethodNames(Assembly assembly)
    {
        return AssemblyVisibility.GetOrAddIfProcessStable(_extensionMethodNameCache, assembly, static asm =>
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var method in EnumerateExtensionMethods(asm))
            {
                names.Add(method.Name);
                names.Add(NameMangler.ToSharpyName(method.Name, ReverseNameContext.Method));
            }

            return names.ToFrozenSet(StringComparer.Ordinal);
        });
    }

    // Caches assembly -> its extension methods keyed by VERBATIM CLR name (no mangling).
    private static readonly ConcurrentDictionary<Assembly, FrozenDictionary<string, MethodInfo[]>>
        _extensionMethodsByVerbatimNameCache = new();

    /// <summary>
    /// The extension methods declared in <paramref name="assembly"/>, keyed by their VERBATIM CLR name
    /// — the other half of <see cref="GetExtensionMethodNames"/>, for the caller that must ask the
    /// receiver-compatibility question the name set deliberately does not: a backtick escape names a
    /// CLR member verbatim (#1888), so <c>xs.`count`</c> is not kept alive by <c>Enumerable.Count</c>
    /// (whose reverse-mangled name the set also carries), and <c>s.`Upper`</c> is alive only because
    /// <c>StringExtensions.Upper(this string)</c> accepts a <c>string</c>. Assemblies that cannot be
    /// inspected contribute nothing.
    /// </summary>
    internal static IReadOnlyDictionary<string, MethodInfo[]> GetExtensionMethodsByVerbatimName(Assembly assembly)
    {
        return AssemblyVisibility.GetOrAddIfProcessStable(_extensionMethodsByVerbatimNameCache, assembly, static asm =>
            EnumerateExtensionMethods(asm)
                .GroupBy(m => m.Name, StringComparer.Ordinal)
                .ToFrozenDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal));
    }

    /// <summary>
    /// Every public extension method <paramref name="assembly"/> declares. Extension methods live only
    /// in non-generic static classes, which the compiler marks with <c>[Extension]</c> at the class
    /// level — a cheap filter before enumerating methods. An assembly that cannot be inspected yields
    /// nothing.
    /// </summary>
    private static IEnumerable<MethodInfo> EnumerateExtensionMethods(Assembly assembly)
    {
        Type[] types;
        try
        {
            types = assembly.GetExportedTypes();
        }
        catch (Exception ex) when (ex is ReflectionTypeLoadException or TypeLoadException
                                      or FileNotFoundException or NotSupportedException)
        {
            yield break;
        }

        foreach (var type in types)
        {
            if (!type.IsSealed || !type.IsAbstract || type.IsGenericTypeDefinition)
                continue;
            if (!type.IsDefined(typeof(ExtensionAttribute), inherit: false))
                continue;

            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Static))
            {
                if (method.IsDefined(typeof(ExtensionAttribute), inherit: false))
                    yield return method;
            }
        }
    }

    /// <summary>
    /// Resolves the original CLR property name on <paramref name="clrType"/> whose reverse-mangled
    /// Sharpy form equals <paramref name="memberName"/>, mirroring <see cref="ResolveClrMethodName"/>
    /// for the property/field emission path. This lets a verbatim (backtick-escaped) spy-stdlib
    /// property such as socket's lowercase <c>type</c> survive to code generation instead of being
    /// forward-mangled to <c>Type</c> (CS1061, #1093). Indexers (which are never reached by member
    /// name) are skipped. Returns <c>null</c> when there is no unambiguous match. Reflection lives
    /// here (Discovery), never in the emitter (#974); the TypeChecker materializes the result into
    /// <c>SemanticInfo</c> for the emitter to read.
    /// </summary>
    internal static string? ResolveClrPropertyName(Type clrType, string memberName)
    {
        if (_clrPropertyNameCache.TryGetValue((clrType, memberName), out var cached))
            return cached;

        const BindingFlags flags = BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance;
        var resolved = UniqueReverseMangledName(clrType.GetProperties(flags), memberName, ReverseNameContext.Property);

        AssemblyVisibility.SetIfProcessStable(_clrPropertyNameCache, (clrType, memberName), clrType, resolved);
        return resolved;
    }

    /// <summary>
    /// Returns true when the CLR type backing <paramref name="type"/> exposes an indexer whose last
    /// parameter is a C# <c>params</c> array (e.g. numpy's <c>NdArray</c>), so a tuple index
    /// <c>a[1, 2]</c> can be spread into separate element-access arguments (#956). Used by the
    /// TypeChecker to materialize <c>IndexAccessLowering.ParamsSpread</c>; the emitter never reflects.
    /// </summary>
    internal static bool HasParamsIndexer(AssemblyVisibility visibility, SemanticType? type)
    {
        var clrType = type switch
        {
            UserDefinedType udt => udt.Symbol?.ClrType,
            BuiltinType bt => bt.ClrType,
            GenericType gt => TryConstructClosedGeneric(visibility, gt, t => t.ClrType ?? typeof(object)),
            _ => null
        };

        if (clrType == null)
            return false;

        if (_paramsIndexerCache.TryGetValue(clrType, out var cached))
            return cached;

        var result = false;
        foreach (var prop in clrType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var indexParams = prop.GetIndexParameters();
            if (indexParams.Length > 0 &&
                indexParams[indexParams.Length - 1].GetCustomAttribute<ParamArrayAttribute>() != null)
            {
                result = true;
                break;
            }
        }

        if (AssemblyVisibility.IsProcessStable(clrType))
            _paramsIndexerCache.TryAdd(clrType, result);
        return result;
    }

    // Caches (CLR type, Sharpy member name, arity) -> the matching overridable member's kind
    // (true = abstract, false = virtual), or null when none matches.
    private static readonly ConcurrentDictionary<(Type, string, int), bool?> _overridableMemberCache = new();

    /// <summary>
    /// Finds an abstract or virtual (non-sealed) instance method of <paramref name="clrType"/> named
    /// by the one forward member rule from <paramref name="sharpyMethodName"/>
    /// (<c>NameMangling.ToPascalCase</c>, R-CG: <c>compare</c> → <c>Compare</c>) whose parameter count
    /// equals <paramref name="arity"/>, and returns whether it is abstract (<c>true</c>) or virtual
    /// (<c>false</c>); <c>null</c> when none matches (#1122, #2138). The TypeChecker's override rule
    /// reads it for a CLR base whose members are not bridged into its <see cref="TypeSymbol"/> (a
    /// bare CLR-namespace import). Reflection lives here (Discovery), never in the emitter (#974).
    /// Members declared on <see cref="object"/> are excluded — those (ToString/Equals/GetHashCode)
    /// are handled by the dunder-override path.
    /// </summary>
    internal static bool? FindOverridableClrMember(Type clrType, string sharpyMethodName, int arity)
    {
        var key = (clrType, sharpyMethodName, arity);
        if (_overridableMemberCache.TryGetValue(key, out var cached))
            return cached;

        bool? result = null;
        var clrName = NameMangler.ToPascalCase(sharpyMethodName).TrimStart('@');
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;
        foreach (var method in clrType.GetMethods(flags))
        {
            // object.ToString/Equals/GetHashCode are handled by the dunder-override path.
            if (method.DeclaringType == typeof(object))
                continue;
            // Overridable only when abstract or virtual (IsVirtual covers both) and not sealed.
            if (!method.IsVirtual || method.IsFinal)
                continue;
            if (method.GetParameters().Length != arity)
                continue;
            if (method.Name == clrName)
            {
                result = method.IsAbstract;
                break;
            }
        }

        AssemblyVisibility.SetIfProcessStable(_overridableMemberCache, key, clrType, result);
        return result;
    }

    /// <summary>
    /// The CLR type a <see cref="GenericType"/> denotes, closed over its arguments' identities (the
    /// open definition when an argument has none). A definition recorded only by name
    /// (<see cref="GenericType.ClrOriginTypeName"/>) resolves against <paramref name="visibility"/> —
    /// the compilation's, never the process's (#2250).
    /// </summary>
    internal static Type? TryConstructClosedGeneric(
        AssemblyVisibility visibility, GenericType generic, Func<SemanticType, Type?> resolveClrType)
    {
        // Provenance has two channels and a GenericType may carry either one. TypeResolver's
        // ANNOTATION path sets GenericDefinition from the resolved symbol; the discovery path that
        // types an EXPRESSION (a discovered method's return type, e.g. `d.keys()`) sets
        // ClrOriginTypeName instead, because Sharpy.Core's own types are not in the module-symbol
        // table it looks GenericDefinition up in. Reading only the first channel meant the same
        // runtime type resolved to a CLR type when it was spelled in an annotation and to nothing
        // when it came from an expression — so CLR operator resolution accepted `x | y` and refused
        // `d.keys() | e.keys()` (#1496). Both channels answer the same question, so both are read
        // here, at the single funnel every CLR operator/member resolution already goes through.
        //
        // A type carrying NEITHER channel is the third state, not "no identity": the native form of a
        // collection (an unannotated binding, TypeChecker.NativeCollectionForm) or one the checker
        // built by name (a `*rest` list). `list[T]` IS Sharpy.List<T> by the language spec, so it has
        // the same operators as its annotated spelling. Treating it as unresolved refused
        // `c = d.copy(); c | w` while `d.copy() | w` and `c: dict[str, int] = d.copy()` compiled (#2449).
        var openDef = generic.GenericDefinition?.ClrType
            ?? ResolveOriginDefinition(visibility, generic)
            ?? ResolveNativeCollectionDefinition(visibility, generic);
        if (openDef == null || !openDef.IsGenericTypeDefinition)
            return openDef;

        var clrArgs = new Type[generic.TypeArguments.Count];
        for (int i = 0; i < generic.TypeArguments.Count; i++)
        {
            var arg = resolveClrType(generic.TypeArguments[i]);
            if (arg == null)
                return openDef;
            clrArgs[i] = arg;
        }

        try
        {
            return openDef.MakeGenericType(clrArgs);
        }
        catch (ArgumentException)
        {
            return openDef;
        }
    }

    /// <summary>
    /// The open generic definition a <see cref="GenericType"/> records in
    /// <see cref="GenericType.ClrOriginTypeName"/>, or null when it records none or the name no
    /// longer resolves. Arity is checked here so a name that resolves to a differently-shaped
    /// definition is rejected rather than blowing up inside <c>MakeGenericType</c>.
    /// </summary>
    internal static Type? ResolveOriginDefinition(AssemblyVisibility visibility, GenericType generic)
    {
        if (generic.ClrOriginTypeName is not { Length: > 0 } originName)
            return null;

        // Resolved against the compilation's visibility — the one origin resolver every channel that
        // stores a CLR identity as text shares, cached per name there (#1538, #2250).
        var resolved = visibility.ResolveType(originName);

        if (resolved is not { IsGenericTypeDefinition: true })
            return null;

        return resolved.GetGenericArguments().Length == generic.TypeArguments.Count
            ? resolved
            : null;
    }

    /// <summary>
    /// The Sharpy wrapper a provenance-free collection type denotes (#2449), or null when the type
    /// records a provenance of its own or does not spell a Sharpy collection. A recorded channel always
    /// wins: a definition or an origin says what the value is, and only their absence means "native".
    /// </summary>
    private static Type? ResolveNativeCollectionDefinition(AssemblyVisibility visibility, GenericType generic)
    {
        if (generic.GenericDefinition != null
            || generic.ClrOriginTypeName != null
            || ClrTypeBridge.SpecialCases.SharpyCollectionFullName(generic.Name) is not { } wrapperName)
        {
            return null;
        }

        return visibility.ResolveType(wrapperName) is { IsGenericTypeDefinition: true } wrapper
            && wrapper.GetGenericArguments().Length == generic.TypeArguments.Count
                ? wrapper
                : null;
    }

    /// <summary>
    /// Whether <paramref name="sourceClr"/> satisfies a formal that the bridge mapped from a CLR
    /// generic — answered by .NET itself, so the accepted set is exactly the set of calls C# binds.
    ///
    /// <para>
    /// The question this exists to answer: a CLR <c>IEnumerable&lt;int&gt;</c> parameter is SPELLED
    /// <c>list[int]</c> after <see cref="ClrTypeBridge"/> maps it, and comparing that spelling against a
    /// CLR <c>List&lt;int&gt;</c> actual by semantic identity refuses a call .NET binds natively
    /// (#1260). Rather than teach assignability a table of CLR sequence relationships — a second,
    /// weaker copy of .NET's rules, and the #1145 hazard — the formal remembers the CLR definition it
    /// came from and reflection answers.
    /// </para>
    ///
    /// <para>
    /// The open definition is recovered from <paramref name="sourceClr"/>'s own supertype closure
    /// rather than resolved from the stored name, so no assembly loading or name lookup is involved and
    /// a provenance string that survived a symbol-cache round-trip needs nothing rehydrated. A source
    /// that does not implement the origin at all simply has no matching definition, which is the
    /// correct <c>false</c>.
    /// </para>
    ///
    /// <para>
    /// Returns false for a formal with no provenance — every type written in Sharpy source. That is the
    /// scope guard: a user's <c>def f(xs: list[int])</c> stays strict, so no hidden copy or aliasing
    /// surprise can be introduced by this rule.
    /// </para>
    /// </summary>
    /// <param name="formal">The mapped formal; only its provenance and type arguments are read.</param>
    /// <param name="sourceClr">The actual argument's resolved CLR type.</param>
    /// <param name="resolveClrType">
    /// The caller's <c>SemanticType</c> -> CLR resolution (the TypeChecker's <c>TryGetClrType</c>), so
    /// this helper performs reflection but no semantic resolution.
    /// </param>
    internal static bool ClrOriginIsSatisfiedBy(
        GenericType formal, Type sourceClr, Func<SemanticType, Type?> resolveClrType)
    {
        if (formal.ClrOriginTypeName is not { Length: > 0 } originName)
            return false;

        var openDefinition = FindGenericDefinitionInClosure(sourceClr, originName);
        if (openDefinition == null
            || openDefinition.GetGenericArguments().Length != formal.TypeArguments.Count)
        {
            return false;
        }

        var clrArgs = new Type[formal.TypeArguments.Count];
        for (int i = 0; i < clrArgs.Length; i++)
        {
            var arg = resolveClrType(formal.TypeArguments[i]);
            if (arg == null)
                return false;
            clrArgs[i] = arg;
        }

        try
        {
            // IsAssignableFrom, not argument-by-argument equality, so declared CLR variance is honored:
            // List<string> satisfies IEnumerable<object> because IEnumerable<out T> says it does.
            return openDefinition.MakeGenericType(clrArgs).IsAssignableFrom(sourceClr);
        }
        catch (ArgumentException)
        {
            // Constraint violation — the origin cannot be constructed at these arguments, so nothing
            // could bind it either.
            return false;
        }
    }

    /// <summary>
    /// The open generic definition named <paramref name="definitionFullName"/> within
    /// <paramref name="type"/>'s own supertype closure: the type itself, its base chain, and every
    /// interface it implements. Null when the type has no such supertype.
    ///
    /// <para>
    /// Cached because the caller sits on assignability's failure path, which the checker takes often;
    /// the closure of a CLR type never changes, so the answer is stable for the process.
    /// </para>
    /// </summary>
    private static Type? FindGenericDefinitionInClosure(Type type, string definitionFullName)
        => AssemblyVisibility.GetOrAddIfProcessStable(
            _originDefinitionCache,
            (type, definitionFullName),
            type,
            key => FindGenericDefinitionInClosureUncached(key.Item1, key.Item2));

    private static Type? FindGenericDefinitionInClosureUncached(Type type, string definitionFullName)
    {
        foreach (var supertype in SupertypeClosureOf(type))
        {
            if (supertype.IsGenericType
                && DefinitionIsOrigin(supertype.GetGenericTypeDefinition(), definitionFullName))
            {
                return supertype.GetGenericTypeDefinition();
            }
        }

        return null;
    }

    /// <summary>
    /// A type's own supertype closure: the type itself, its base chain, then every interface it
    /// implements (including inherited ones — <see cref="Type.GetInterfaces"/> flattens). This is the
    /// ONE enumeration of "what a CLR type can be seen as": <see cref="FindGenericDefinitionInClosure"/>
    /// walks it for assignability, and <c>GenericTypeInferenceService.TryUnifyViaClrReflection</c> walks
    /// it (over an open definition) to bind type arguments through a provenance-carrying formal. Keeping
    /// both consumers on this method is the #1145 discipline — a second hand-rolled walk is how the two
    /// answers drift apart.
    /// <para>The type itself is yielded FIRST because a formal can name the actual's own definition
    /// rather than one of its interfaces (a CLR parameter typed <c>List&lt;T&gt;</c> against a
    /// <c>List[int]</c> actual).</para>
    /// </summary>
    internal static IEnumerable<Type> SupertypeClosureOf(Type type)
    {
        for (var current = type; current != null && current != typeof(object); current = current.BaseType)
            yield return current;

        foreach (var implemented in type.GetInterfaces())
            yield return implemented;
    }

    /// <summary>
    /// Whether <paramref name="definition"/> is the CLR definition a provenance stamp names. The rule —
    /// full-name equality on the OPEN definition — is deliberately the only spelling of this comparison
    /// (#1145): <see cref="FindGenericDefinitionInClosure"/> and the unification path both resolve a
    /// provenance string through here, so what satisfies one satisfies the other.
    /// </summary>
    internal static bool DefinitionIsOrigin(Type definition, string originFullName)
        => definition.FullName == originFullName;

    /// <summary>
    /// Returns <see langword="true"/> when <paramref name="clrType"/> has a public instance
    /// method named <c>Contains</c>, proving <c>__contains__</c>. Shared between
    /// <c>OverloadIndexBuilder.DiscoverTypeProtocols</c> and
    /// <c>ProtocolMembership.HasClrProtocol</c> so the two cannot diverge.
    /// </summary>
    internal static bool HasPublicContainsMethod(Type clrType)
        => clrType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Any(m => m.Name == "Contains");

    /// <summary>
    /// The needle slots of a CLR container (#2647): the parameter type of every public instance
    /// non-generic single-argument <c>Contains</c> overload of <paramref name="clrType"/>, distinct
    /// and in a stable order (by full name) so a diagnostic never depends on reflection order.
    /// The whole SET is the answer — <c>Bytes</c> declares <c>Contains(int)</c> and
    /// <c>Contains(Bytes)</c>, and a caller that takes the first one refuses the other's needle.
    /// </summary>
    internal static ImmutableArray<Type> GetContainsParameterTypes(Type clrType)
        => clrType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(m => m.Name == "Contains" && !m.IsGenericMethodDefinition)
            .Select(m => m.GetParameters())
            .Where(p => p.Length == 1 && !p[0].ParameterType.IsByRef && !p[0].ParameterType.IsPointer)
            .Select(p => p[0].ParameterType)
            .Distinct()
            .OrderBy(t => t.FullName ?? t.Name, StringComparer.Ordinal)
            .ToImmutableArray();

    /// <summary>
    /// Whether <paramref name="clrType"/> is a SUBSEQUENCE container: one of its
    /// <see cref="GetContainsParameterTypes"/> slots is the type itself
    /// (<c>string.Contains(string)</c>, <c>Bytes.Contains(Bytes)</c>). Python's <c>in</c> on such a
    /// container is a substring test that raises <c>TypeError</c> for a <c>None</c> needle instead
    /// of answering <c>False</c> (#2635). Decided by reflection, never by the type's name.
    /// </summary>
    internal static bool HasContainsOfOwnType(Type clrType)
        => GetContainsParameterTypes(clrType).Contains(clrType);

    /// <summary>
    /// Gets the element type if the given type is <c>Sharpy.Iterator&lt;T&gt;</c>
    /// or extends <c>Sharpy.Iterator&lt;T&gt;</c>. Returns <c>null</c> otherwise.
    /// </summary>
    public static Type? GetIteratorElementType(Type clrType)
    {
        var currentType = clrType;
        while (currentType != null)
        {
            if (currentType.IsGenericType &&
                currentType.GetGenericTypeDefinition().FullName == "Sharpy.Iterator`1")
            {
                return currentType.GetGenericArguments()[0];
            }
            currentType = currentType.BaseType;
        }
        return null;
    }
}

/// <summary>
/// What a verbatim name denotes on a CLR type's public instance surface
/// (<see cref="ClrTypeHelper.FindPublicInstanceMemberVerbatim"/>).
/// </summary>
internal enum ClrInstanceMemberKind
{
    /// <summary>No public instance member — own, inherited, or interface — spells the name.</summary>
    None,

    /// <summary>A method (one overload or a group).</summary>
    Method,

    /// <summary>A property.</summary>
    Property,

    /// <summary>A field.</summary>
    Field,

    /// <summary>Present but another kind (event, nested type), or reflection could not answer.</summary>
    Other,
}
