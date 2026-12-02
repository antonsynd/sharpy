using System.Runtime.CompilerServices;

namespace Sharpy.Compiler.Semantic;

/// <summary>
/// Centralizes type hierarchy traversal logic — walking base types, collecting interfaces,
/// searching for members up the inheritance chain, etc. All methods are static and stateless.
/// </summary>
internal static class TypeHierarchyService
{
    /// <summary>
    /// Returns the full base type chain for a type (excluding the type itself),
    /// walking from immediate parent to the root. Uses the binding for in-progress
    /// resolution when provided, falling back to materialized symbol properties.
    /// </summary>
    internal static IReadOnlyList<TypeSymbol> GetAllBaseTypes(
        TypeSymbol type, SemanticBinding? binding = null)
    {
        var result = new List<TypeSymbol>();
        var visited = new HashSet<TypeSymbol>(ReferenceEqualityComparer.Instance);
        visited.Add(type);

        var current = ResolveBaseType(type, binding);
        while (current != null && visited.Add(current))
        {
            result.Add(current);
            current = ResolveBaseType(current, binding);
        }

        return result;
    }

    /// <summary>
    /// Returns the transitive closure of all interfaces implemented by a type,
    /// including interfaces inherited from base classes and interfaces that extend
    /// other interfaces. Uses BFS and <see cref="ReferenceEqualityComparer"/> for dedup.
    /// </summary>
    internal static IReadOnlySet<TypeSymbol> GetAllInterfaces(
        TypeSymbol type, SemanticBinding? binding = null)
    {
        var result = new HashSet<TypeSymbol>(ReferenceEqualityComparer.Instance);
        var queue = new Queue<TypeSymbol>();

        // Seed: walk the full base chain (including the type itself) and enqueue direct interfaces
        var visited = new HashSet<TypeSymbol>(ReferenceEqualityComparer.Instance);
        visited.Add(type);
        EnqueueDirectInterfaces(type, binding, queue);

        var current = ResolveBaseType(type, binding);
        while (current != null && visited.Add(current))
        {
            EnqueueDirectInterfaces(current, binding, queue);
            current = ResolveBaseType(current, binding);
        }

        // BFS through interface inheritance
        while (queue.Count > 0)
        {
            var iface = queue.Dequeue();
            if (!result.Add(iface))
                continue;

            EnqueueDirectInterfaces(iface, binding, queue);
        }

        return result;
    }

    /// <summary>
    /// Determines whether <paramref name="derived"/> inherits from or implements
    /// <paramref name="baseType"/> by walking the base class chain and interface set.
    /// </summary>
    internal static bool InheritsFrom(
        TypeSymbol? derived, TypeSymbol? baseType, SemanticBinding? binding = null)
    {
        if (derived == null || baseType == null)
            return false;

        var visited = new HashSet<TypeSymbol>(ReferenceEqualityComparer.Instance);
        visited.Add(derived);

        // Walk base class chain
        var current = ResolveBaseType(derived, binding);
        while (current != null && visited.Add(current))
        {
            if (IsSameType(current, baseType))
                return true;
            current = ResolveBaseType(current, binding);
        }

        // Check all interfaces transitively (base class interfaces + interface inheritance)
        foreach (var iface in GetAllInterfaces(derived, binding))
        {
            if (IsSameType(iface, baseType))
                return true;
        }

        // CLR fallback: when both symbols have CLR type metadata (e.g., module-discovered types
        // like StringIO and TextWriter), use reflection to check inheritance. This covers cases
        // where BaseType isn't set on TypeSymbols created from CLR discovery.
        if (derived.ClrType != null && baseType.ClrType != null)
        {
            if (baseType.ClrType.IsAssignableFrom(derived.ClrType))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Generic member search up the type hierarchy. Searches the type itself first,
    /// then walks base classes, then interfaces. Returns the first match and its owning type.
    /// </summary>
    /// <typeparam name="T">The member type (must be a reference type).</typeparam>
    /// <param name="type">The type to start searching from.</param>
    /// <param name="name">The member name to search for.</param>
    /// <param name="memberSelector">Function that retrieves the relevant member collection from a TypeSymbol.</param>
    /// <param name="searchInterfaces">Whether to also search interfaces after base classes.</param>
    /// <param name="binding">Optional semantic binding for in-progress resolution.</param>
    internal static (T? member, TypeSymbol? owner) FindMember<T>(
        TypeSymbol type,
        string name,
        Func<TypeSymbol, IEnumerable<T>> memberSelector,
        bool searchInterfaces = false,
        SemanticBinding? binding = null) where T : class
    {
        var visited = new HashSet<TypeSymbol>(ReferenceEqualityComparer.Instance);

        // Search the type itself and its base chain
        var current = type;
        while (current != null && visited.Add(current))
        {
            var member = FindByName(memberSelector(current), name);
            if (member != null)
                return (member, current);
            current = ResolveBaseType(current, binding);
        }

        // Search interfaces if requested
        if (searchInterfaces)
        {
            foreach (var iface in GetAllInterfaces(type, binding))
            {
                var member = FindByName(memberSelector(iface), name);
                if (member != null)
                    return (member, iface);
            }
        }

        return (null, null);
    }

    /// <summary>
    /// Finds a field by name in the type's base class hierarchy (fields are not on interfaces).
    /// </summary>
    internal static (VariableSymbol? field, TypeSymbol? owner) FindField(
        TypeSymbol type, string name, SemanticBinding? binding = null)
    {
        return FindMember<VariableSymbol>(type, name, t => t.Fields, searchInterfaces: false, binding);
    }

    /// <summary>
    /// Finds a property by name in the type's hierarchy, including interfaces. Only own-namespace
    /// properties answer (R-JH, #2390): an explicit-interface implementation (<c>property
    /// IShape.area</c>) is not a member of the type's namespace, and the interface property it
    /// implements is not reached through the type either — C# reaches it only through the interface
    /// (<c>q.area</c> on such a class is CS1061), so the interface walk skips an interface member
    /// the type's chain implements explicitly.
    /// </summary>
    internal static (PropertySymbol? property, TypeSymbol? owner) FindProperty(
        TypeSymbol type, string name, SemanticBinding? binding = null)
    {
        var explicitlyImplemented = ExplicitlyImplementedInterfaces(type, name, binding);
        return FindMember<PropertySymbol>(
            type, name,
            t => explicitlyImplemented.Contains(t.Name) && t.TypeKind == TypeKind.Interface
                ? Enumerable.Empty<PropertySymbol>()
                : t.Properties.Where(p => p.ExplicitInterface == null),
            searchInterfaces: true, binding);
    }

    /// <summary>The interfaces whose property <paramref name="name"/> <paramref name="type"/> or a base
    /// class implements explicitly (<c>property IShape.area</c>), by the name the declaration spelled.</summary>
    private static HashSet<string> ExplicitlyImplementedInterfaces(
        TypeSymbol type, string name, SemanticBinding? binding)
    {
        var interfaces = new HashSet<string>(StringComparer.Ordinal);
        var visited = new HashSet<TypeSymbol>(ReferenceEqualityComparer.Instance);
        for (var current = type; current != null && visited.Add(current); current = ResolveBaseType(current, binding))
            interfaces.UnionWith(current.Properties.Where(p => p.ExplicitInterface != null && p.Name == name).Select(p => p.ExplicitInterface!));
        return interfaces;
    }

    /// <summary>
    /// Finds a method by name in the type's hierarchy, including interfaces.
    /// </summary>
    internal static (FunctionSymbol? method, TypeSymbol? owner) FindMethod(
        TypeSymbol type, string name, SemanticBinding? binding = null)
    {
        return FindMember<FunctionSymbol>(type, name, t => t.Methods, searchInterfaces: true, binding);
    }

    /// <summary>
    /// The first type on <paramref name="type"/>'s base-class chain, the type itself first, that
    /// DECLARES <paramref name="name"/> as any member kind — a field, an own-namespace property, an
    /// event, a method or a nested type — or null when none does. Python's attribute lookup walks the
    /// MRO by name and stops at the first class whose namespace holds it, whatever it holds; a member
    /// of one kind on a subclass hides a member of another kind on a base (plan-775c50).
    /// </summary>
    internal static TypeSymbol? FirstDeclaringType(TypeSymbol type, string name, SemanticBinding? binding = null)
    {
        var visited = new HashSet<TypeSymbol>(ReferenceEqualityComparer.Instance);
        for (var current = type; current != null && visited.Add(current); current = ResolveBaseType(current, binding))
        {
            // The one membership predicate claims every kind, a nested type included (plan-777361 D3).
            if (TypeBodyMembership.DescribeMemberOf(current, name, reachableThroughSelf: false, isInherited: false) != null)
                return current;
        }

        return null;
    }

    /// <summary>
    /// The nested type <paramref name="name"/> names through <paramref name="type"/>, by the MRO-by-name
    /// rule of <see cref="FirstDeclaringType"/>: a nested type a base declares is reached through a
    /// subclass (<c>L.s.z</c> of <c>class M: class s</c>, <c>class L(M)</c>), unless a class nearer
    /// the subclass declares the name as another member.
    /// </summary>
    internal static TypeSymbol? FindNestedType(TypeSymbol type, string name, SemanticBinding? binding = null)
        => FirstDeclaringType(type, name, binding)?.NestedTypes.FirstOrDefault(n => n.Name == name);

    /// <summary>
    /// The static or const field <paramref name="name"/> binds through <paramref name="type"/>, by the
    /// MRO-by-name rule of <see cref="FirstDeclaringType"/>: the name binds a field only when the FIRST
    /// declaration on the chain is a static or const field. A subclass's property, method or nested
    /// type of that name hides the base's field, so <c>D.s</c> is then not the base's value.
    /// </summary>
    internal static (VariableSymbol? field, TypeSymbol? owner) FindStaticValueField(
        TypeSymbol type, string name, SemanticBinding? binding = null)
    {
        if (FirstDeclaringType(type, name, binding) is not { } owner
            || FindByName(owner.Fields, name) is not { } field
            || !(field.IsStatic || field.IsConstant))
            return (null, null);
        return (field, owner);
    }

    /// <summary>
    /// Returns the ancestor chain for a <see cref="SemanticType"/>, from most specific to
    /// least specific. For <see cref="UserDefinedType"/> walks the symbol's base type chain.
    /// Always terminates with <see cref="SemanticType.Object"/> if not already present.
    /// </summary>
    internal static IReadOnlyList<SemanticType> GetAncestorChain(
        SemanticType type, SemanticBinding? binding = null)
    {
        var chain = new List<SemanticType> { type };

        if (type is UserDefinedType udt && udt.Symbol != null)
        {
            var visited = new HashSet<TypeSymbol>(ReferenceEqualityComparer.Instance);
            visited.Add(udt.Symbol);

            var current = ResolveBaseType(udt.Symbol, binding);
            while (current != null && visited.Add(current))
            {
                chain.Add(new UserDefinedType
                {
                    Name = current.Name,
                    Symbol = current
                });
                current = ResolveBaseType(current, binding);
            }
        }

        // Add object as ultimate base if not already there
        if (!ReferenceEquals(chain[^1], SemanticType.Object))
        {
            chain.Add(SemanticType.Object);
        }

        return chain;
    }

    /// <summary>
    /// Collects all methods from a type and its full base class chain, producing a merged
    /// view where derived methods override base methods of the same name.
    /// </summary>
    internal static Dictionary<string, FunctionSymbol> CollectAllMethods(
        TypeSymbol type, SemanticBinding? binding = null)
    {
        var result = new Dictionary<string, FunctionSymbol>();
        var visited = new HashSet<TypeSymbol>(ReferenceEqualityComparer.Instance);

        var current = type;
        while (current != null && visited.Add(current))
        {
            foreach (var method in current.Methods)
            {
                // Only add if not already present (prefer most derived implementation)
                result.TryAdd(method.Name, method);
            }
            current = ResolveBaseType(current, binding);
        }

        return result;
    }

    // ─── Private helpers ──────────────────────────────────────────────

    /// <summary>
    /// Checks whether two TypeSymbol instances represent the same logical type.
    /// Uses reference equality as the fast path. For cross-module type identity,
    /// uses (DefiningModule, Name) or (DefiningFilePath, Name) when available.
    /// Does NOT fall back to name-only comparison to avoid false positives.
    /// </summary>
    internal static bool IsSameType(TypeSymbol a, TypeSymbol b)
    {
        if (ReferenceEquals(a, b))
            return true;

        // Same CLR backing type == same logical type, even when the Sharpy spellings differ. A
        // from-import alias of a registry-owned type is a renamed COPY (CreateReExportedTypeSymbol's
        // `with { Name = alias }`) that preserves ClrType, so `from sharpy import ISized as IS` makes
        // the parameter type "IS" and the synthesized ISized interface two distinct symbols with the
        // same ClrType — the un-aliased spelling binds one symbol, the alias another, and identity
        // must see through the rename or `Bag` (which synthesizes ISized via __len__) is not an `IS`
        // (SPY0220, #1863 sibling, b17). This is the same same-ClrType-is-same-type rule
        // UserDefinedType.IsAssignableTo already applies for the nullable-struct overloads (#890).
        if (a.ClrType != null && a.ClrType == b.ClrType)
            return true;

        // Cross-module: both have DefiningModule set. A name is compared WITH its declaring types: a
        // module's `C` and its `Outer.C` are two types of one name (plan-775c50).
        if (a.DefiningModule != null && b.DefiningModule != null)
            return a.DefiningModule == b.DefiningModule && SameNestedName(a, b);

        // Same-project cross-file: both have DefiningFilePath set
        if (a.DefiningFilePath != null && b.DefiningFilePath != null)
            return a.DefiningFilePath == b.DefiningFilePath && SameNestedName(a, b);

        // Neither symbol has module/file context: a CLR-discovered type (e.g., Exception, List<T>),
        // or a source type of an entry file analyzed WITHOUT path identity — AnalyzeDocument and
        // the path-less Analyze null the entry file's paths (#1087, NullifyEntryFilePath), so its
        // types arrive here too. The name is compared with its declaring types, as in the two
        // branches above: a module's `T` and its `Host.T` stay two types whether or not the file
        // carries a path, so the editor reports the SPY0220 compile reports (P78 a1 control).
        if (a.DefiningModule == null && a.DefiningFilePath == null
            && b.DefiningModule == null && b.DefiningFilePath == null)
            return SameNestedName(a, b);

        // Mixed context (one has module/file, the other doesn't) — conservative false
        return false;
    }

    /// <summary>Whether two symbols carry one name under one chain of declaring types.</summary>
    private static bool SameNestedName(TypeSymbol a, TypeSymbol b)
    {
        TypeSymbol? x = a, y = b;
        for (; x != null && y != null; x = x.DeclaringType, y = y.DeclaringType)
        {
            if (x.Name != y.Name)
                return false;
        }

        return x == null && y == null;
    }

    /// <summary>
    /// Whether two enum symbols name ONE enum declaration, for the decisions that pick between the
    /// enum's native operator and a boxed comparison (#2669 <c>is</c>: <c>EnumHelpers.Identity</c>;
    /// #2670 <c>==</c>: <c>object.Equals</c>). One
    /// declaration is reached through more than one symbol: an import clone (same
    /// <see cref="Symbol.DeclarationRoot"/>), and — for a CLR enum — the symbol an import binds
    /// against the one the bridge builds for a member's or property's type
    /// (<c>ex.SocketErrorCode == SocketError.TimedOut</c>), which share only their
    /// <see cref="TypeSymbol.ClrType"/>. <see cref="IsSameType"/> is the identity authority for the
    /// second; comparing the symbols by reference called that pair two different enums and boxed a
    /// same-type comparison.
    /// </summary>
    internal static bool IsSameEnumDeclaration(TypeSymbol a, TypeSymbol b)
        => ReferenceEquals(a.DeclarationRoot(), b.DeclarationRoot()) || IsSameType(a, b);

    /// <summary>
    /// Whether <see cref="IsSameType"/>'s answer for these two symbols is AUTHORITATIVE — that is,
    /// whether both carry the same KIND of identity context, so a <c>false</c> means "different
    /// declarations" rather than "not enough information to tell".
    ///
    /// <para>Only the mixed-context branch of <see cref="IsSameType"/> is undecided: a
    /// CLR-discovered definition (no module, no file) compared against a source-declared or
    /// re-exported one. Callers that want to keep a name comparison as a last resort must gate it on
    /// this returning false, so the fallback speaks only where identity genuinely cannot (#1330).
    /// Gating it any more loosely re-admits the bug the comparator exists to prevent: two modules
    /// each declaring <c>interface Holder[T]</c> are different declarations, both carry
    /// <c>DefiningFilePath</c>, and no name comparison may override that.</para>
    /// </summary>
    internal static bool HasComparableIdentityContext(TypeSymbol a, TypeSymbol b)
        => ReferenceEquals(a, b)
           || (a.DefiningModule != null && b.DefiningModule != null)
           || (a.DefiningFilePath != null && b.DefiningFilePath != null)
           || (a.DefiningModule == null && a.DefiningFilePath == null
               && b.DefiningModule == null && b.DefiningFilePath == null);

    /// <summary>
    /// Resolves the base type for a symbol, checking the binding first then the symbol property.
    /// </summary>
    private static TypeSymbol? ResolveBaseType(TypeSymbol symbol, SemanticBinding? binding)
        => binding?.GetBaseType(symbol) ?? symbol.BaseType;

    /// <summary>
    /// Returns the direct interfaces for a symbol (non-transitive), checking the binding first
    /// then the symbol property. Returns the TypeSymbol definitions (unwraps InterfaceReference).
    /// </summary>
    internal static IReadOnlyList<TypeSymbol> GetDirectInterfaces(TypeSymbol symbol, SemanticBinding? binding = null)
    {
        IReadOnlyList<InterfaceReference>? refs = null;
        if (binding != null)
            refs = binding.GetInterfaces(symbol);

        var interfaces = refs ?? (IReadOnlyList<InterfaceReference>)symbol.Interfaces;
        var result = new List<TypeSymbol>(interfaces.Count);
        foreach (var iface in interfaces)
        {
            result.Add(iface.Definition);
        }
        return result;
    }

    /// <summary>
    /// Enqueues direct interface TypeSymbols from a type into the BFS queue.
    /// Delegates to <see cref="GetDirectInterfaces"/> to avoid duplicate logic.
    /// </summary>
    private static void EnqueueDirectInterfaces(
        TypeSymbol symbol, SemanticBinding? binding, Queue<TypeSymbol> queue)
    {
        foreach (var iface in GetDirectInterfaces(symbol, binding))
        {
            queue.Enqueue(iface);
        }
    }

    /// <summary>
    /// Finds a named item in a sequence using the Name property via pattern matching.
    /// Works for VariableSymbol, FunctionSymbol, and PropertySymbol.
    /// </summary>
    private static T? FindByName<T>(IEnumerable<T> items, string name) where T : class
    {
        foreach (var item in items)
        {
            var itemName = item switch
            {
                VariableSymbol v => v.Name,
                FunctionSymbol f => f.Name,
                PropertySymbol p => p.Name,
                _ => null
            };
            if (itemName == name)
                return item;
        }
        return null;
    }
}
