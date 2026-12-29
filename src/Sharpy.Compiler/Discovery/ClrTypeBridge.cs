using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Reflection;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Semantic.Registry;
using Sharpy.Compiler.Shared;
using TypeParameterDef = Sharpy.Compiler.Parser.Ast.TypeParameterDef;
using TypeParameterVariance = Sharpy.Compiler.Parser.Ast.TypeParameterVariance;

namespace Sharpy.Compiler.Discovery;

/// <summary>
/// The single owned component for the CLR&lt;-&gt;Sharpy type boundary.
///
/// <para>
/// This facade owns both directions of the boundary:
/// </para>
/// <list type="bullet">
///   <item><description>
///     <b>CLR <see cref="Type"/> -&gt; <see cref="SemanticType"/></b> via
///     <see cref="MapClrTypeToSemanticType"/> — how discovery/semantic analysis reads reflected
///     .NET types back into the Sharpy type system.
///   </description></item>
///   <item><description>
///     <b><see cref="SemanticType"/> name -&gt; C# fully-qualified type name (string)</b> via
///     <see cref="TryGetCSharpTypeName"/> — the seam code generation consumes to emit type names.
///     The bridge deals only in <em>names</em>; Roslyn <c>SyntaxFactory</c> construction stays in CodeGen.
///   </description></item>
/// </list>
///
/// <para>
/// All type special-casing lives in the nested <see cref="SpecialCases"/> registry: the
/// <see cref="PrimitiveCatalog"/> primitives (delegated to, never duplicated), the
/// Sharpy-collection correspondence (Sharpy name &lt;-&gt; C# name &lt;-&gt; CLR generic definition),
/// the <c>"Sharpy"</c>-namespace rule, the <c>NdArray</c> special case, and the
/// <c>KeyValuePair</c>-&gt;tuple mapping. Anything that special-cases a type by identity belongs
/// there, so drift across the compiler is impossible by construction.
/// </para>
///
/// Thread-safe for concurrent use.
/// </summary>
[ThreadSafe]
internal class ClrTypeBridge
{
    private readonly ConcurrentDictionary<Type, SemanticType> _typeCache = new();

    /// <summary>
    /// The single registry of type special cases owned by <see cref="ClrTypeBridge"/>.
    /// Every identity-based special case (primitives, Sharpy collections, the <c>"Sharpy"</c>
    /// namespace rule, NdArray, KeyValuePair) is defined here exactly once.
    /// </summary>
    internal static class SpecialCases
    {
        // ---- Sharpy generic CLR definitions (FullName of the open generic) --------------------
        // Centralizes the FullName string literals the forward mapper matches against, so the
        // CLR-side identity of each Sharpy collection lives in exactly one place.
        internal const string SharpyListFullName = CSharpTypeNames.SharpyList + "`1";
        internal const string SharpyDictFullName = CSharpTypeNames.SharpyDict + "`2";
        internal const string SharpySetFullName = CSharpTypeNames.SharpySet + "`1";
        internal const string SharpyFrozenSetFullName = CSharpTypeNames.SharpyFrozenSet + "`1";
        internal const string SharpyFrozenDictFullName = CSharpTypeNames.SharpyFrozenDict + "`2";
        internal const string SharpyOptionalFullName = CSharpTypeNames.SharpyOptional + "`1";
        internal const string SharpyResultFullName = CSharpTypeNames.SharpyResult + "`2";
        internal const string SharpyNdArrayFullName = CSharpTypeNames.SharpyNdArray + "`1";
        internal const string DictItemsViewFullName = "Sharpy.DictItemsView`2";
        internal const string DictKeyViewFullName = "Sharpy.DictKeyView`2";
        internal const string DictValuesViewFullName = "Sharpy.DictValuesView`2";
        internal const string KeyValuePairFullName = "System.Collections.Generic.KeyValuePair`2";

        /// <summary>
        /// The open wrapper a Sharpy collection name denotes (<c>list</c> → <c>Sharpy.List`1</c>), or
        /// null for any other name. These are the names the bridge collapses CLR collections onto.
        /// </summary>
        internal static string? SharpyCollectionFullName(string name) => name switch
        {
            BuiltinNames.List => SharpyListFullName,
            BuiltinNames.Dict => SharpyDictFullName,
            BuiltinNames.Set => SharpySetFullName,
            BuiltinNames.FrozenSet => SharpyFrozenSetFullName,
            BuiltinNames.FrozenDict => SharpyFrozenDictFullName,
            _ => null,
        };

        /// <summary>
        /// The reserved runtime namespace for Sharpy.Core / stdlib CLR types. Types in this
        /// namespace (or a sub-namespace of it) are Sharpy runtime types, not user code.
        /// </summary>
        internal const string SharpyNamespace = "Sharpy";

        /// <summary>
        /// The Sharpy collection <em>wrapper</em> types constructed as <c>new Sharpy.X&lt;T&gt;(...)</c>
        /// — the exact set the emitter's collection-constructor lowering recognizes (this absorbed the
        /// former <c>CSharpTypeNames.FromSharpyName</c>). Deliberately excludes <c>bytes</c>,
        /// <c>tuple</c>, and template, which have bespoke construction paths.
        /// </summary>
        private static readonly ImmutableDictionary<string, string> _wrapperCollectionCSharpNames =
            new Dictionary<string, string>
            {
                [BuiltinNames.List] = CSharpTypeNames.SharpyList,
                [BuiltinNames.Dict] = CSharpTypeNames.SharpyDict,
                [BuiltinNames.Set] = CSharpTypeNames.SharpySet,
                [BuiltinNames.DefaultDict] = CSharpTypeNames.SharpyDefaultDict,
                ["DefaultDict"] = CSharpTypeNames.SharpyDefaultDict,
                [BuiltinNames.FrozenDict] = CSharpTypeNames.SharpyFrozenDict,
                ["FrozenDict"] = CSharpTypeNames.SharpyFrozenDict,
                [BuiltinNames.FrozenSet] = CSharpTypeNames.SharpyFrozenSet,
                ["FrozenSet"] = CSharpTypeNames.SharpyFrozenSet,
            }.ToImmutableDictionary();

        /// <summary>
        /// Reverse direction: Sharpy builtin/collection type name -&gt; fully-qualified C# type name.
        /// The single source for the collection correspondence that previously lived in
        /// <c>CSharpTypeNames.FromSharpyName</c> and <c>TypeSyntaxMapper</c>'s static map. This is the
        /// superset of <see cref="_wrapperCollectionCSharpNames"/> plus the collection-shaped builtins
        /// that appear in type annotations (<c>bytes</c>, template, <c>tuple</c>); it is derived from
        /// the wrapper set so no name literal is written twice.
        /// Primitives are <em>not</em> listed here — they are delegated to <see cref="PrimitiveCatalog"/>.
        /// </summary>
        private static readonly ImmutableDictionary<string, string> _collectionCSharpNames =
            _wrapperCollectionCSharpNames
                .Add(BuiltinNames.Bytes, CSharpTypeNames.SharpyBytes)
                .Add(BuiltinNames.Template, CSharpTypeNames.SharpyTemplate)
                .Add(BuiltinNames.Tuple, "System.ValueTuple");

        /// <summary>
        /// Returns the fully-qualified C# type name for a Sharpy collection type name (as used in a
        /// type annotation), or <c>null</c> when the name is not a known collection.
        /// </summary>
        internal static string? TryGetCSharpCollectionName(string sharpyName)
            => _collectionCSharpNames.GetValueOrDefault(sharpyName);

        /// <summary>
        /// Returns the fully-qualified C# type name for a Sharpy collection <em>wrapper</em>
        /// constructed via <c>new Sharpy.X&lt;T&gt;(...)</c> (list/dict/set/defaultdict/frozendict),
        /// or <c>null</c> otherwise. This is the set the emitter's collection-constructor lowering
        /// keys off (formerly <c>CSharpTypeNames.FromSharpyName</c>).
        /// </summary>
        internal static string? TryGetWrapperCollectionName(string sharpyName)
            => _wrapperCollectionCSharpNames.GetValueOrDefault(sharpyName);

        /// <summary>
        /// Returns true when the CLR namespace is the reserved Sharpy runtime namespace
        /// (<c>"Sharpy"</c>) or a sub-namespace of it. This is the single home of the
        /// <c>"Sharpy"</c>-namespace rule.
        /// </summary>
        internal static bool IsSharpyNamespace(string? ns)
            => ns == SharpyNamespace || (ns != null && ns.StartsWith(SharpyNamespace + ".", StringComparison.Ordinal));
    }

    /// <summary>
    /// Reverse direction: maps a Sharpy builtin/collection type name to its fully-qualified C#
    /// type name (e.g. <c>"int" -&gt; "int"</c>, <c>"list" -&gt; "Sharpy.List"</c>). Primitives are
    /// delegated to <see cref="PrimitiveCatalog"/>; collections come from
    /// <see cref="SpecialCases"/>. Returns <c>null</c> for names with no builtin C# correspondence
    /// (i.e. user-defined types, which CodeGen resolves through the symbol table).
    /// </summary>
    /// <remarks>
    /// This is the seam Phase 3.2 wires code generation onto so that <c>TypeSyntaxMapper</c> and
    /// <c>CSharpTypeNames.FromSharpyName</c> source their name mapping from the bridge instead of
    /// re-declaring it.
    /// </remarks>
    public static string? TryGetCSharpTypeName(string sharpyName)
    {
        var primitive = PrimitiveCatalog.GetByName(sharpyName);
        if (primitive != null)
            return primitive.CSharpName;

        return SpecialCases.TryGetCSharpCollectionName(sharpyName);
    }

    /// <summary>
    /// Map a CLR type to a Sharpy SemanticType.
    /// </summary>
    /// <remarks>
    /// The overload index cache key now includes compiler identity
    /// (<c>AssemblyIdentity.CompilerVersion</c>), so a rebuilt compiler automatically
    /// invalidates every index (#1313). Manual <c>CurrentCacheFormatVersion</c> bumps are
    /// still needed for *shape* changes (new/removed serialized fields), but mapping changes
    /// here are covered structurally and no longer require a bump.
    /// </remarks>
    public SemanticType MapClrTypeToSemanticType(Type clrType)
    {
        // Use GetOrAdd for thread-safe caching
        return _typeCache.GetOrAdd(clrType, MapTypeInternal);
    }

    /// <summary>
    /// Maps a reflected type appearing in PARAMETER position, where an <c>IEnumerable&lt;T&gt;</c>
    /// keeps its own identity instead of collapsing onto <c>list[T]</c> (#1450).
    /// </summary>
    /// <remarks>
    /// <para>Position matters because the two directions want opposite things. A RETURNED
    /// <c>IEnumerable&lt;T&gt;</c> becomes <c>list[T]</c> so the value is an ordinary Sharpy
    /// collection with Sharpy methods (#1354's owner decision governs that direction). A PARAMETER
    /// must stay as WIDE as .NET declared it: collapsing it narrowed the accepted set from "any
    /// <c>IEnumerable&lt;int&gt;</c>" to "a Sharpy list", so a synthesized forwarder emitted
    /// <c>IntList(Sharpy.List&lt;int&gt;)</c>, a CLR <c>List&lt;int&gt;</c> argument matched no
    /// overload, C# fell back to the <c>int</c> one, and the result was CS1503 behind SPY0908.
    /// Axiom 1 decides: .NET says this position takes any sequence.</para>
    ///
    /// <para>Sharpy callers lose nothing — <c>Sharpy.List&lt;T&gt;</c> implements
    /// <c>IEnumerable&lt;T&gt;</c>, so a list literal binds exactly as before. The identity is
    /// carried the way <c>IOrderedEnumerable&lt;T&gt;</c> carries its own (a <see cref="GenericType"/>
    /// with the CLR <c>GenericDefinition</c>), so <c>TryGetClrType</c> reconstructs the real
    /// interface and the emitter writes the .NET type rather than a Sharpy wrapper.</para>
    /// </remarks>
    public SemanticType MapClrParameterTypeToSemanticType(Type clrType)
    {
        if (clrType.IsGenericType
            && !clrType.IsGenericTypeDefinition
            && clrType.GetGenericTypeDefinition() == typeof(IEnumerable<>))
        {
            return ClrGeneric(clrType.GetGenericTypeDefinition(), clrType.GetGenericArguments());
        }

        return MapClrTypeToSemanticType(clrType);
    }

    public SemanticType MapPropertyType(PropertyInfo property)
        => ClrDeclaredNullability.Apply(
            MapClrTypeToSemanticType(ClrTypeHelper.ValueTypeOf(property.PropertyType)),
            ClrDeclaredNullability.Describe(property));

    public SemanticType MapFieldType(FieldInfo field)
        => ClrDeclaredNullability.Apply(
            MapClrTypeToSemanticType(field.FieldType),
            ClrDeclaredNullability.Describe(field));

    public SemanticType MapReturnType(MethodInfo method)
        => ClrDeclaredNullability.Apply(
            MapClrTypeToSemanticType(ClrTypeHelper.ValueTypeOf(method.ReturnType)),
            ClrDeclaredNullability.DescribeReturn(method));

    public SemanticType MapParameterType(ParameterInfo parameter)
        => ClrDeclaredNullability.Apply(
            MapClrParameterTypeToSemanticType(parameter.ParameterType),
            ClrDeclaredNullability.DescribeArgument(parameter));

    private SemanticType MapTypeInternal(Type clrType)
    {
        // Handle generic type parameters (e.g., T in List<T>)
        if (clrType.IsGenericParameter)
        {
            return new TypeParameterType { Name = clrType.Name };
        }

        // Check PrimitiveCatalog first for primitive types
        var primitiveInfo = PrimitiveCatalog.GetByClrType(clrType);
        if (primitiveInfo != null)
        {
            // Return the appropriate SemanticType singleton or create BuiltinType
            return primitiveInfo.SharpyName switch
            {
                BuiltinNames.Int32 => SemanticType.Int,
                BuiltinNames.Int64 => SemanticType.Long,
                BuiltinNames.Float32 => SemanticType.Float32,
                BuiltinNames.Float64 => SemanticType.Double,
                BuiltinNames.Bool => SemanticType.Bool,
                BuiltinNames.Str => SemanticType.Str,
                BuiltinNames.Void or BuiltinNames.None => SemanticType.Void,
                BuiltinNames.Object => SemanticType.Object,
                _ => new BuiltinType { Name = primitiveInfo.SharpyName, ClrType = clrType }
            };
        }

        // Handle arrays
        if (clrType.IsArray)
        {
            var elementType = clrType.GetElementType();
            if (elementType == null)
                return new UnmappedClrType { ClrTypeName = clrType.FullName ?? clrType.Name, ClrType = clrType };

            var arrayName = BuiltinNames.Array;
            return new GenericType
            {
                Name = arrayName,
                TypeArguments = new List<SemanticType>
                {
                    MapClrTypeToSemanticType(elementType)
                }
            };
        }

        // Handle nullable value types
        var underlyingNullable = Nullable.GetUnderlyingType(clrType);
        if (underlyingNullable != null)
        {
            return new NullableType
            {
                UnderlyingType = MapClrTypeToSemanticType(underlyingNullable)
            };
        }

        // Handle Sharpy.Core types that extend Iterator<T> (like RangeIterator)
        // These are iterable types that yield elements of a specific type
        var iteratorElementType = ClrTypeHelper.GetIteratorElementType(clrType);
        if (iteratorElementType != null)
        {
            return new BuiltinType
            {
                Name = clrType.Name,
                ClrType = clrType
            };
        }

        // Handle non-generic Task
        if (clrType == typeof(System.Threading.Tasks.Task))
            return new TaskType { ResultType = null };

        // Handle generic types
        if (clrType.IsGenericType)
        {
            return MapGenericType(clrType);
        }

        // Handle enums. A CLR enum IS its own type at the Sharpy surface — the same
        // UserDefinedType a `DayOfWeek` annotation and a `DayOfWeek.Monday` value already resolve
        // to, so a member read of one (`DateTime.now.day_of_week`) compares and binds against
        // them (#1705). Mapping it onto its underlying `int32` instead described the value as
        // something it is not: the member seam then had to DECLINE enums to stay honest, and the
        // decline surfaced as `object` in value position (SPY0222/SPY0220 on programs that ran).
        // The symbol is the bridge's cached per-CLR-type one, so every enum member read shares one
        // symbol; assignability against the registry's own symbol for the same enum holds through
        // the ClrType identity arm in UserDefinedType.IsAssignableTo.
        if (clrType.IsEnum)
        {
            return new UserDefinedType
            {
                Name = clrType.Name,
                Symbol = GetOrCreateClrDefinitionSymbol(clrType)
            };
        }

        // Non-generic CLR class/struct/delegate: map to UserDefinedType with CLR type info
        if (clrType.IsClass || clrType.IsValueType)
        {
            var symbol = new TypeSymbol
            {
                Name = clrType.Name,
                Kind = SymbolKind.Type,
                TypeKind = KindOf(clrType),
                ClrType = clrType,
                Interfaces = BuildInterfaceList(clrType)
            };

            if (symbol.TypeKind == TypeKind.Delegate)
            {
                var invoke = SynthesizeDelegateInvoke(clrType);
                if (invoke != null)
                    symbol.Methods.Add(invoke);
            }

            return new UserDefinedType
            {
                Name = clrType.Name,
                Symbol = symbol
            };
        }

        return new UnmappedClrType { ClrTypeName = clrType.FullName ?? clrType.Name, ClrType = clrType };
    }

    /// <summary>
    /// Maps a closed CLR generic to its Sharpy form, stamping the result with the CLR generic
    /// definition it came from (<see cref="GenericType.ClrOriginTypeName"/>).
    ///
    /// <para>
    /// The stamp is applied HERE, to whatever <see cref="MapGenericTypeCore"/> returns, rather than
    /// inside each arm. Eight arms currently collapse a CLR type onto a Sharpy collection name —
    /// <c>List/IList/ICollection/Sharpy.List</c>, <c>Dictionary/IDictionary/Sharpy.Dict</c>,
    /// <c>HashSet/ISet/Sharpy.Set</c>, <c>Sharpy.FrozenSet</c>, <c>Sharpy.FrozenDict</c>,
    /// <c>IReadOnlyList/IReadOnlyCollection</c>, <c>IReadOnlyDictionary</c> and <c>IEnumerable</c> —
    /// and stamping one and not its siblings is the
    /// parallel-site defect this provenance exists to close (#1145, #1260). Wrapping the whole switch
    /// makes the sweep exhaustive by construction: a future arm is stamped whether or not its author
    /// knows provenance exists.
    /// </para>
    ///
    /// <para>
    /// The count above is descriptive, not load-bearing — the wrapper is what guarantees coverage, and
    /// the arm SET is tracked by probing this method rather than by any hand-written list (see
    /// <c>ClrBridgeArmProbe</c> in the tests). Three arms were added without updating the prose that
    /// claimed to enumerate them, which is exactly why nothing downstream is allowed to depend on it.
    /// </para>
    /// </summary>
    private SemanticType MapGenericType(Type clrType)
    {
        var mapped = MapGenericTypeCore(clrType);

        // Only GenericType can carry provenance, and only a name-collapsing mapping needs it: the
        // arms that produce a distinct shape (TupleType, FunctionType, TaskType, Optional, Result)
        // lose no CLR identity, and `object` means the bridge already gave up.
        return mapped is GenericType generic
            ? generic with { ClrOriginTypeName = clrType.GetGenericTypeDefinition().FullName }
            : mapped;
    }

    // Answers of MapsToSharpyBuiltin, memoized per generic definition. The probe constructs a
    // throwaway instantiation, so caching keeps the member seam's per-access question cheap.
    private static readonly ConcurrentDictionary<Type, bool> _mapsToSharpyBuiltinCache = new();

    /// <summary>
    /// Whether instantiations of <paramref name="genericDefinition"/> are COLLAPSED by this bridge
    /// onto a Sharpy builtin collection (or onto <c>Task[T]</c>) rather than kept at their own CLR
    /// identity — i.e. whether the bridge, not raw reflection, owns what a member reference on such
    /// a receiver means (#1640).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The answer is PROBED from <see cref="MapGenericTypeCore"/> itself rather than restated: a
    /// throwaway instantiation is mapped and the result's shape is read. That is the point — the
    /// caller (<c>TypeChecker.IsExplicitlyMappedCollectionReceiver</c>) previously re-listed the
    /// bridge's arms behind a "keep in sync" comment, which is the hand-list defect #1640 names.
    /// A definition with no arm of its own reaches the general fallback, which keeps the CLR name
    /// (<c>Stack</c>, <c>Dictionary</c>) — so it answers false and its members are reflection-typed.
    /// </para>
    /// <para>
    /// <c>List&lt;T&gt;</c>, <c>Dictionary&lt;K,V&gt;</c> and <c>HashSet&lt;T&gt;</c> answer FALSE:
    /// since #1517 their arms keep the honest CLR identity (<c>Name = "List"</c> with a
    /// <c>GenericDefinition</c>), so a member on them is an ordinary CLR member. The Sharpy WRAPPERS
    /// (<c>Sharpy.List&lt;T&gt;</c> and friends) answer true, because <c>list</c>/<c>dict</c>/
    /// <c>set</c> have a Sharpy surface that owns their members' diagnostics.
    /// </para>
    /// </remarks>
    internal bool MapsToSharpyBuiltin(Type genericDefinition)
    {
        if (genericDefinition is not { IsGenericTypeDefinition: true })
            return false;

        return AssemblyVisibility.GetOrAddIfProcessStable(_mapsToSharpyBuiltinCache, genericDefinition, genericDefinition, definition =>
        {
            Type probe;
            try
            {
                probe = definition.MakeGenericType(
                    Enumerable.Repeat(typeof(object), definition.GetGenericArguments().Length).ToArray());
            }
            catch (Exception ex) when (ex is ArgumentException or TypeLoadException or NotSupportedException)
            {
                // A constrained definition (`where T : struct`) cannot be probed with `object`.
                // Every collapsing arm below is unconstrained, so "cannot probe" means "no arm".
                return false;
            }

            return MapGenericTypeCore(probe) switch
            {
                GenericType collapsed => collapsed.Name is BuiltinNames.List or BuiltinNames.Dict
                    or BuiltinNames.Set or BuiltinNames.FrozenSet or BuiltinNames.FrozenDict,
                TaskType => true,
                _ => false
            };
        });
    }

    private SemanticType MapGenericTypeCore(Type clrType)
    {
        var genericDef = clrType.GetGenericTypeDefinition();
        var typeArgs = clrType.GetGenericArguments();

        // Sharpy.List<T> — the Sharpy wrapper IS list.
        if (genericDef.FullName == SpecialCases.SharpyListFullName)
        {
            return NamedGeneric(BuiltinNames.List, typeArgs);
        }

        // Concrete SCG List<T> — honest identity (#1517).
        if (genericDef == typeof(List<>))
        {
            return ClrGeneric(genericDef, typeArgs);
        }

        // IList<T>, ICollection<T> — interfaces stay assimilated (Design Decision 1, #1517).
        if (genericDef == typeof(IList<>) ||
            genericDef == typeof(ICollection<>))
        {
            return NamedGeneric(BuiltinNames.List, typeArgs);
        }

        // Sharpy.Dict<K, V> — the Sharpy wrapper IS dict.
        if (genericDef.FullName == SpecialCases.SharpyDictFullName)
        {
            return NamedGeneric(BuiltinNames.Dict, typeArgs);
        }

        // Concrete Dictionary<K,V> — honest identity (#1517).
        if (genericDef == typeof(Dictionary<,>))
        {
            return ClrGeneric(genericDef, typeArgs);
        }

        // IDictionary<K,V> — interface stays assimilated.
        if (genericDef == typeof(IDictionary<,>))
        {
            return NamedGeneric(BuiltinNames.Dict, typeArgs);
        }

        // Sharpy.Set<T> — the Sharpy wrapper IS set.
        if (genericDef.FullName == SpecialCases.SharpySetFullName)
        {
            return NamedGeneric(BuiltinNames.Set, typeArgs);
        }

        // Concrete HashSet<T> — honest identity (#1517).
        if (genericDef == typeof(HashSet<>))
        {
            return ClrGeneric(genericDef, typeArgs);
        }

        // ISet<T> — interface stays assimilated.
        if (genericDef == typeof(ISet<>))
        {
            return NamedGeneric(BuiltinNames.Set, typeArgs);
        }

        // Sharpy.FrozenSet<T>
        if (genericDef.FullName == SpecialCases.SharpyFrozenSetFullName)
        {
            return NamedGeneric(BuiltinNames.FrozenSet, typeArgs);
        }

        // Sharpy.FrozenDict<K, V> (#1310)
        if (genericDef.FullName == SpecialCases.SharpyFrozenDictFullName)
        {
            return NamedGeneric(BuiltinNames.FrozenDict, typeArgs);
        }

        // IReadOnlyList<T>, IReadOnlyCollection<T>, or ReadOnlyCollection<T>
        if (genericDef == typeof(IReadOnlyList<>) ||
            genericDef == typeof(IReadOnlyCollection<>) ||
            genericDef == typeof(System.Collections.ObjectModel.ReadOnlyCollection<>))
        {
            return NamedGeneric(BuiltinNames.List, typeArgs);
        }

        // IReadOnlyDictionary<K, V>
        if (genericDef == typeof(IReadOnlyDictionary<,>))
        {
            return NamedGeneric(BuiltinNames.Dict, typeArgs);
        }

        // IOrderedEnumerable<T> — kept as ITSELF, not collapsed onto list[T] (#1390).
        // Must precede IEnumerable because IOrderedEnumerable extends IEnumerable.
        //
        // The #1332 arm mapped it to list[T] like every other sequence. That is the one collapse the
        // Sharpy wrapper cannot honour: `Sharpy.List<T>` implements IEnumerable/IList/ICollection, so
        // materializing any of those into it loses nothing an extension method could want — but it is
        // NOT an IOrderedEnumerable<T>, and `ThenBy`/`ThenByDescending` accept nothing else. Calling the
        // ordered sequence a list therefore made `xs = lst.order_by(f)` bind a Sharpy list (#1251) and
        // left `xs.then_by(g)` with no receiver any `ThenBy` overload accepts — CS0411 behind SPY0908,
        // against ParallelEnumerable's overload, which is merely the candidate C# names when none fit.
        //
        // Carrying the CLR definition (the IComparer/IEqualityComparer and Sharpy-interface precedents
        // below and above) keeps the identity: TryGetClrType reconstructs IOrderedEnumerable<T> from
        // GenericDefinition, so `then_by` binds on a slotted receiver exactly as it does mid-chain, and
        // the materialization ring leaves the value alone because its name is not a collection's.
        if (genericDef == typeof(IOrderedEnumerable<>))
        {
            return ClrGeneric(genericDef, typeArgs);
        }

        // IEnumerable<T>
        if (genericDef == typeof(IEnumerable<>))
        {
            // Note: IEnumerable<T> is mapped to list for simplicity, losing lazy evaluation semantics.
            // This is a known limitation - iterables are treated as eager lists in the type system.
            return NamedGeneric(BuiltinNames.List, typeArgs);
        }

        // Task<T>
        if (genericDef == typeof(System.Threading.Tasks.Task<>))
        {
            return new TaskType
            {
                ResultType = MapClrTypeToSemanticType(typeArgs[0])
            };
        }

        // Sharpy.Optional<T>
        if (genericDef.FullName == SpecialCases.SharpyOptionalFullName)
        {
            return new OptionalType
            {
                UnderlyingType = MapClrTypeToSemanticType(typeArgs[0])
            };
        }

        // Sharpy.Result<T, E>
        if (genericDef.FullName == SpecialCases.SharpyResultFullName)
        {
            return new ResultType
            {
                OkType = MapClrTypeToSemanticType(typeArgs[0]),
                ErrorType = MapClrTypeToSemanticType(typeArgs[1])
            };
        }

        // The dict views (Sharpy.DictKeyView / DictItemsView / DictValuesView).
        //
        // GenericDefinition is what makes the EXPRESSION path (`d.keys()`, mapped here) agree with
        // the ANNOTATION path (`x: DictKeyView[str, int]`, built by TypeResolver, which sets it from
        // the resolved symbol). Everything downstream that reconstructs the closed CLR type —
        // GetClrType -> ClrTypeHelper.TryConstructClosedGeneric, and so operator resolution — reads
        // GenericDefinition and nothing else. Omitting it here is why `d.keys() | e.keys()` was
        // refused (SPY0222) while the annotation-typed spelling of the same value was accepted:
        // one type value carried the CLR identity and the other didn't (#1496).
        //
        // Same shape as the NdArray and Sharpy-interface arms; the standing agreement sweep
        // (AnnotationExpressionPathAgreementConformanceTests) is what keeps the two paths honest.
        var viewName = genericDef.FullName switch
        {
            SpecialCases.DictItemsViewFullName => BuiltinNames.DictItemsView,
            SpecialCases.DictKeyViewFullName => BuiltinNames.DictKeyView,
            SpecialCases.DictValuesViewFullName => BuiltinNames.DictValuesView,
            _ => null
        };
        if (viewName != null)
        {
            return ClrGeneric(genericDef, typeArgs, viewName);
        }

        // KeyValuePair<K, V> -> tuple[K, V]
        if (genericDef.FullName == SpecialCases.KeyValuePairFullName)
        {
            return new TupleType
            {
                ElementTypes = new List<SemanticType>
                {
                    MapClrTypeToSemanticType(typeArgs[0]),
                    MapClrTypeToSemanticType(typeArgs[1])
                }
            };
        }

        // IComparer<T> — preserve as CLR interface type
        if (genericDef == typeof(IComparer<>))
        {
            return NamedGeneric("IComparer", typeArgs);
        }

        // IEqualityComparer<T> — preserve as CLR interface type
        if (genericDef == typeof(IEqualityComparer<>))
        {
            return NamedGeneric("IEqualityComparer", typeArgs);
        }

        // Tuple types
        if (genericDef.FullName?.StartsWith("System.Tuple") == true ||
            genericDef.FullName?.StartsWith("System.ValueTuple") == true)
        {
            return new TupleType
            {
                ElementTypes = typeArgs
                    .Select(MapClrTypeToSemanticType)
                    .ToList()
            };
        }

        // Func<T1,...,TResult> -> FunctionType
        if (genericDef.FullName?.StartsWith("System.Func`") == true)
        {
            // Last type arg is the return type, rest are parameter types
            var paramTypes = typeArgs.Take(typeArgs.Length - 1)
                .Select(MapClrTypeToSemanticType)
                .ToList();
            var returnType = MapClrTypeToSemanticType(typeArgs[typeArgs.Length - 1]);
            return new FunctionType
            {
                ParameterTypes = paramTypes,
                ReturnType = returnType
            };
        }

        // Action<T1,...> -> FunctionType with void return
        if (genericDef.FullName?.StartsWith("System.Action`") == true)
        {
            var paramTypes = typeArgs
                .Select(MapClrTypeToSemanticType)
                .ToList();
            return new FunctionType
            {
                ParameterTypes = paramTypes,
                ReturnType = SemanticType.Void
            };
        }

        // NdArray<T> — first-class stdlib generic backed by CLR; needs GenericDefinition
        // so GetClrType can construct closed generics for operator resolution (#968, #971).
        if (genericDef.FullName == SpecialCases.SharpyNdArrayFullName)
        {
            var defSymbol = new TypeSymbol
            {
                Name = "NdArray",
                Kind = SymbolKind.Type,
                TypeKind = TypeKind.Class,
                ClrType = genericDef
            };
            return new GenericType
            {
                Name = "NdArray",
                TypeArguments = new List<SemanticType>
                {
                    MapClrTypeToSemanticType(typeArgs[0])
                },
                GenericDefinition = defSymbol
            };
        }

        // A generic interface Sharpy.Core owns, with no arm of its own above. Mapping it to `object`
        // is a silent degradation: nothing fails until a user calls a member on the result, which is
        // how #1210 surfaced with FrozenSet. `IReverseEnumerable<T>` — the `__reversed__` protocol
        // contract — was the one such interface left, and it kept the CoreGenericTypeMapping guard's
        // last allowlist entry alive (#1242).
        // General fallback (#1640): every unmapped CLR generic maps to an honest GenericType
        // so the type-checker can resolve member types via reflection on the closed CLR type
        // (BclMemberTypeOnBuiltinReceiver) and the absence proof (IsConstructedClrGenericReceiver)
        // can fire. GenericDefinition carries the CLR definition, so TryGetClrType can construct
        // the closed type for operator and overload resolution.
        return ClrGeneric(genericDef, typeArgs);
    }

    /// <summary>
    /// A <see cref="GenericType"/> that carries only <paramref name="name"/>, with every type
    /// argument mapped in order.
    /// </summary>
    private GenericType NamedGeneric(string name, Type[] typeArgs) => new()
    {
        Name = name,
        TypeArguments = typeArgs.Select(MapClrTypeToSemanticType).ToList()
    };

    /// <summary>
    /// A <see cref="GenericType"/> that keeps the CLR identity of <paramref name="genericDef"/>
    /// through its <c>GenericDefinition</c>. Named after the definition unless
    /// <paramref name="name"/> is given.
    /// </summary>
    private GenericType ClrGeneric(Type genericDef, Type[] typeArgs, string? name = null) => new()
    {
        Name = name ?? ClrNameHelper.StripArity(genericDef.Name),
        TypeArguments = typeArgs.Select(MapClrTypeToSemanticType).ToList(),
        GenericDefinition = GetOrCreateClrDefinitionSymbol(genericDef)
    };

    /// <summary>
    /// Cache of minimal interface TypeSymbols keyed by the open-generic (or non-generic)
    /// CLR interface definition, so all mapped types implementing the same interface share
    /// one definition symbol.
    /// </summary>
    private readonly ConcurrentDictionary<Type, TypeSymbol> _interfaceSymbolCache = new();

    /// <summary>
    /// Types whose interface lists are currently being built on this thread. Guards against
    /// infinite recursion through self-referential interface arguments
    /// (e.g., <c>Foo : IEquatable&lt;Foo&gt;</c>) and indirect cycles between types.
    /// </summary>
    [ThreadStatic]
    private static HashSet<Type>? _interfaceListInProgress;

    /// <summary>
    /// True for a concrete CLR delegate type: one derived from <see cref="MulticastDelegate"/>,
    /// not <see cref="Delegate"/> or <see cref="MulticastDelegate"/> themselves.
    /// </summary>
    internal static bool IsClrDelegateType(Type clrType)
        => typeof(MulticastDelegate).IsAssignableFrom(clrType)
           && clrType != typeof(Delegate)
           && clrType != typeof(MulticastDelegate);

    /// <summary>The <see cref="TypeKind"/> of a CLR type.</summary>
    internal static TypeKind KindOf(Type clrType)
        => IsClrDelegateType(clrType) ? TypeKind.Delegate
            : clrType.IsInterface ? TypeKind.Interface
            : clrType.IsEnum ? TypeKind.Enum
            : clrType.IsValueType ? TypeKind.Struct
            : TypeKind.Class;

    /// <summary>Gives the symbol of a CLR delegate its <c>Invoke</c>; does nothing to any other symbol.</summary>
    internal static void AddDelegateInvoke(TypeSymbol symbol)
    {
        if (symbol is { TypeKind: TypeKind.Delegate, ClrType: { } clrType }
            && new ClrTypeBridge().SynthesizeDelegateInvoke(clrType) is { } invoke)
            symbol.Methods.Add(invoke);
    }

    /// <summary>
    /// The single synthesis site for a CLR delegate's <c>Invoke</c> <see cref="FunctionSymbol"/>
    /// (#1512): every symbol marked <see cref="TypeKind.Delegate"/> obtains its Invoke here.
    /// </summary>
    internal FunctionSymbol? SynthesizeDelegateInvoke(Type clrType)
    {
        var invokeMethod = clrType.GetMethod("Invoke");
        if (invokeMethod == null)
            return null;

        var parameters = new List<ParameterSymbol>();
        foreach (var param in invokeMethod.GetParameters())
        {
            parameters.Add(new ParameterSymbol
            {
                Name = param.Name ?? $"arg{param.Position}",
                Type = MapParameterType(param),
                HasDefault = param.HasDefaultValue
            });
        }

        return new FunctionSymbol
        {
            Name = "Invoke",
            Kind = SymbolKind.Function,
            ReturnType = invokeMethod.ReturnType == typeof(void)
                ? SemanticType.Void
                : MapReturnType(invokeMethod),
            Parameters = parameters,
            AccessLevel = AccessLevel.Public,
            ClrMethod = invokeMethod
        };
    }

    /// <summary>
    /// Builds the interface list for a CLR type with resolved type arguments (#827).
    /// All public CLR interfaces are enumerated; generic interfaces carry
    /// ResolvedTypeArguments. Non-generic duplicates of generic forms (IEnumerable vs
    /// IEnumerable&lt;T&gt;) are filtered out.
    /// </summary>
    private List<InterfaceReference> BuildInterfaceList(Type clrType)
    {
        var result = new List<InterfaceReference>();

        _interfaceListInProgress ??= new HashSet<Type>();
        if (!_interfaceListInProgress.Add(clrType))
            return result; // Re-entrant on the same type — break the cycle

        try
        {
            foreach (var iface in PublicInterfacesOf(clrType))
            {
                if (!iface.IsGenericType)
                {
                    result.Add(new InterfaceReference
                    {
                        Definition = GetOrCreateClrDefinitionSymbol(iface)
                    });
                    continue;
                }

                var resolvedArgs = iface.GetGenericArguments()
                    .Select(arg => MapInterfaceArgument(arg, clrType))
                    .ToImmutableArray();

                result.Add(new InterfaceReference
                {
                    Definition = GetOrCreateClrDefinitionSymbol(iface.GetGenericTypeDefinition()),
                    ResolvedTypeArguments = resolvedArgs
                });
            }

            return result;
        }
        finally
        {
            _interfaceListInProgress.Remove(clrType);
        }
    }

    /// <summary>
    /// Maps a CLR interface type argument to a SemanticType. Self-referential arguments
    /// (e.g., <c>Foo</c> in <c>Foo : IEquatable&lt;Foo&gt;</c>) and types whose interface
    /// lists are currently being built map to a shallow UserDefinedType to avoid recursing
    /// back through <see cref="MapTypeInternal"/>.
    /// </summary>
    private SemanticType MapInterfaceArgument(Type arg, Type declaringType)
    {
        if (arg == declaringType || (_interfaceListInProgress?.Contains(arg) == true))
            return new UserDefinedType { Name = arg.Name };

        return MapClrTypeToSemanticType(arg);
    }

    /// <summary>
    /// Finds or creates the TypeSymbol for a CLR type definition, cached per CLR definition so all
    /// users share one symbol. Type parameters follow the discovery naming convention (T0, T1, ...)
    /// with CLR variance preserved; <see cref="TypeSymbol.TypeKind"/> is read off the CLR type
    /// rather than assumed, so the same helper serves interfaces and the concrete definitions
    /// (the dict views) whose arms also need to carry a <c>GenericDefinition</c>.
    /// </summary>
    internal TypeSymbol GetOrCreateClrDefinitionSymbol(Type clrDef)
    {
        return _interfaceSymbolCache.GetOrAdd(clrDef, def =>
        {
            var typeParams = ClrTypeParameterDefs(def);

            var sym = new TypeSymbol
            {
                Name = ClrNameHelper.StripArity(def.Name),
                Kind = SymbolKind.Type,
                TypeKind = KindOf(def),
                ClrType = def,
                TypeParameters = typeParams,
                AccessLevel = AccessLevel.Public
            };

            AddDelegateInvoke(sym);

            // A nested definition records its declaring chain so the denoted type carries the
            // enclosing type (`Environment.SpecialFolder` knows `Environment`). Emission still reads
            // the reflected FullName for the `global::`-qualified spelling; this is the symbol-level
            // record downstream passes key on (#1864).
            if (def.DeclaringType is { } declaring)
                sym.DeclaringType = GetOrCreateClrDefinitionSymbol(declaring);

            return sym;
        });
    }

    /// <summary>
    /// Returns true when the interface (or its generic definition) is publicly visible.
    /// </summary>
    private static bool IsPublicInterface(Type iface)
    {
        var def = iface.IsGenericType ? iface.GetGenericTypeDefinition() : iface;
        return def.IsVisible;
    }

    /// <summary>
    /// The public interfaces of a CLR type. When both generic and non-generic forms share a stripped
    /// name (IEnumerable vs IEnumerable&lt;T&gt;), only the generic form — the non-generic form
    /// carries no additional information and would create an ambiguous duplicate reference.
    /// </summary>
    internal static List<Type> PublicInterfacesOf(Type clrType)
    {
        var interfaces = clrType.GetInterfaces().Where(IsPublicInterface).ToList();
        var genericNames = new HashSet<string>(
            interfaces
                .Where(i => i.IsGenericType)
                .Select(i => ClrNameHelper.StripArity(i.GetGenericTypeDefinition().Name)));
        genericNames.Clear();
        interfaces.RemoveAll(i => !i.IsGenericType && genericNames.Contains(i.Name));
        return interfaces;
    }

    /// <summary>
    /// The type parameters of a generic CLR type definition under the discovery naming convention
    /// (T0, T1, ...) with CLR variance preserved; empty for any other type and for null.
    /// </summary>
    internal static List<TypeParameterDef> ClrTypeParameterDefs(Type? definition)
    {
        var typeParams = new List<TypeParameterDef>();
        if (definition is { IsGenericTypeDefinition: true })
        {
            foreach (var arg in definition.GetGenericArguments())
                typeParams.Add(new TypeParameterDef { Name = $"T{typeParams.Count}", Variance = GetClrVariance(arg) });
        }

        return typeParams;
    }

    /// <summary>
    /// Reads the declared CLR variance (out/in) of a generic parameter.
    /// </summary>
    internal static TypeParameterVariance GetClrVariance(Type genericParameter)
    {
        return (genericParameter.GenericParameterAttributes & GenericParameterAttributes.VarianceMask) switch
        {
            GenericParameterAttributes.Covariant => TypeParameterVariance.Covariant,
            GenericParameterAttributes.Contravariant => TypeParameterVariance.Contravariant,
            _ => TypeParameterVariance.None
        };
    }
}
