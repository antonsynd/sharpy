using System.Collections.Immutable;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic.Registry;

namespace Sharpy.Compiler.Semantic;

/// <summary>
/// Represents a resolved type during semantic analysis.
///
/// <para><b>Closed Hierarchy:</b></para>
/// <para>
/// This type hierarchy is CLOSED — all leaf types are sealed to enable exhaustive
/// pattern matching. When switching on SemanticType, ensure all concrete types are
/// handled to avoid silent fallthrough bugs when new types are added.
/// </para>
///
/// <para><b>Design Invariants:</b></para>
/// <list type="bullet">
/// <item><description>
/// SemanticType is IMMUTABLE - once created, it never changes.
/// </description></item>
/// <item><description>
/// SemanticType represents TYPE USAGE, not TYPE DECLARATION.
/// For declarations, see TypeSymbol.
/// </description></item>
/// <item><description>
/// User-defined types (UserDefinedType) always reference their declaring TypeSymbol.
/// </description></item>
/// <item><description>
/// Generic types (GenericType) contain resolved type arguments, not parameters.
/// </description></item>
/// </list>
///
/// <para><b>Relationship to Other Types:</b></para>
/// <list type="bullet">
/// <item><description>
/// TypeAnnotation (AST) → resolved by TypeResolver → SemanticType
/// </description></item>
/// <item><description>
/// TypeSymbol (Symbol) → used by → UserDefinedType.Symbol
/// </description></item>
/// </list>
///
/// <para><b>Future Extensions (v0.2.x):</b></para>
/// <list type="bullet">
/// <item><description>
/// UnionType - for tagged unions / ADTs
/// </description></item>
/// <item><description>
/// TaskType - for async functions returning Task&lt;T&gt;
/// </description></item>
/// </list>
/// </summary>
public abstract record SemanticType : ITypeInfo
{
    // Singleton instances for common types
    /// <summary>
    /// <paramref name="type"/> with every nullable-REFERENCE annotation removed — the top level and
    /// each nested type-argument, array-element and tuple-item position.
    ///
    /// <para>An invariant type-argument position compares two types for IDENTITY, and a
    /// nullable-reference annotation is not part of a type's identity at runtime:
    /// <c>Sharpy.List&lt;string?&gt;</c> and <c>Sharpy.List&lt;string&gt;</c> are ONE CLR type and C#
    /// reports at most a nullability warning between them (Axiom 1). Every position that asks the
    /// identity question must ask it of the erased forms, or the same pair is identical at one
    /// position and different at another — which is what refused
    /// <c>(dict[str, object]) -&gt; object</c> at a <c>(dict[str, object | None]) -&gt; object</c>
    /// delegate formal while accepting <c>list[str | None]</c> at a <c>list[str]</c> argument slot
    /// on the same build (#1848).</para>
    ///
    /// <para>A VALUE payload is NOT erased: <c>int | None</c> is <c>Nullable&lt;int&gt;</c>, a
    /// genuinely different runtime type from <c>int</c>, and .NET declares no implicit conversion
    /// between them. Covariance (<c>list[Dog]</c> vs <c>list[Animal]</c>) and value widening
    /// (<c>list[int8]</c> vs <c>list[int]</c>) are untouched — this erases an annotation, never a
    /// type.</para>
    /// </summary>
    public static SemanticType EraseNullableReferenceAnnotations(SemanticType type) => type switch
    {
        NullableType { UnderlyingType: { IsValueType: false } underlying }
            => EraseNullableReferenceAnnotations(underlying),
        GenericType generic
            => generic with { TypeArguments = generic.TypeArguments.ConvertAll(EraseNullableReferenceAnnotations) },
        TupleType tuple
            => tuple with { ElementTypes = tuple.ElementTypes.ConvertAll(EraseNullableReferenceAnnotations) },
        _ => type
    };

    public static readonly SemanticType Unknown = new UnknownType();
    public static readonly SemanticType Void = new VoidType();
    // Names are the CANONICAL spellings from docs/language_specification/primitive_types.md.
    // `int` is an alias for `int32` and `float` is an alias for `float64` (#1356).
    public static readonly SemanticType Int = new BuiltinType { Name = "int32", ClrType = typeof(int) };
    public static readonly SemanticType Long = new BuiltinType { Name = "int64", ClrType = typeof(long) };
    // Per spec: Sharpy 'float64' maps to C# 'double' (64-bit), 'float32' maps to C# 'float' (32-bit)
    public static readonly SemanticType Double = new BuiltinType { Name = "float64", ClrType = typeof(double) };
    /// <summary>
    /// The spelling <c>float</c> is an ALIAS for <c>float64</c> (spec), not a second type. This is
    /// the same object as <see cref="Double"/> so <c>Float == Double</c> is true (#1356).
    /// </summary>
    public static readonly SemanticType Float = Double;
    public static readonly SemanticType Float32 = new BuiltinType { Name = "float32", ClrType = typeof(float) };
    // CLR numeric types without direct Sharpy syntax — used by PrimitiveCatalog promotion and CLR interop
    public static readonly SemanticType SByte = new BuiltinType { Name = "int8", ClrType = typeof(sbyte) };
    public static readonly SemanticType Byte = new BuiltinType { Name = "uint8", ClrType = typeof(byte) };
    public static readonly SemanticType Short = new BuiltinType { Name = "int16", ClrType = typeof(short) };
    public static readonly SemanticType UShort = new BuiltinType { Name = "uint16", ClrType = typeof(ushort) };
    public static readonly SemanticType UInt = new BuiltinType { Name = "uint32", ClrType = typeof(uint) };
    public static readonly SemanticType ULong = new BuiltinType { Name = "uint64", ClrType = typeof(ulong) };
    public static readonly SemanticType Decimal = new BuiltinType { Name = "decimal", ClrType = typeof(decimal) };
    public static readonly SemanticType Bool = new BuiltinType { Name = "bool", ClrType = typeof(bool) };
    public static readonly SemanticType Str = new BuiltinType { Name = "str", ClrType = typeof(string) };
    public static readonly SemanticType Object = new UserDefinedType { Name = "object" };

    /// <summary>
    /// Singleton for the "could not map" bridge fallback. Carries no CLR identity (the defensive
    /// arms that produce it have no useful type to carry). Structurally distinct from
    /// <see cref="Object"/>: <see cref="IsObjectReceiver"/> uses reference equality to the
    /// <see cref="Object"/> singleton, and <c>UnmappedClrType</c> is a different record type
    /// entirely, so the #1389 refusal stays off unmapped receivers by construction (#1534).
    /// </summary>
    public static readonly SemanticType UnmappedClr = new UnmappedClrType { ClrTypeName = "" };

    /// <summary>
    /// Check if this type is assignable to another type
    /// </summary>
    public virtual bool IsAssignableTo(SemanticType other)
    {
        // All types are assignable to object (and to the unmapped-CLR sentinel, which displays as object)
        if (other is UserDefinedType { Name: "object" } or UnmappedClrType)
            return true;

        return this.Equals(other);
    }

    /// <summary>
    /// One canonical identity for this type — total over the 20 leaves, no display-string fallback.
    /// <see cref="Equals(object?)"/> agrees with it on every leaf: two types are equal iff their
    /// canonical keys are equal. Dictionary/set/cache lookups on <see cref="SemanticType"/> are
    /// correct by construction when this property is (#1718).
    /// </summary>
    public abstract string CanonicalKey { get; }

    /// <summary>
    /// True for the two shapes that represent <c>object</c> at the semantic level:
    /// <see cref="UserDefinedType"/> with <c>Name == "object"</c> and <see cref="UnmappedClrType"/>.
    /// Replaces the emitter's <c>IsObjectType</c> string comparison (#1718).
    /// </summary>
    public virtual bool IsObjectLike => false;

    /// <summary>
    /// Build a qualified key for a <see cref="TypeSymbol"/>: module prefix + declaring-type chain + name.
    /// Shared by <see cref="UserDefinedType"/>, <see cref="UnionType"/>, <see cref="SelfType"/>,
    /// and <see cref="GenericFunctionType"/>.
    /// </summary>
    /// <summary>
    /// The one qualified identity of a declared type: the module it was defined in, else the
    /// file it was declared in, then the declaring-type chain, then its name — the same three-way
    /// rule <c>TypeHierarchyService.IsSameType</c> applies (module for imported symbols, file for
    /// same-project source symbols, bare name only for CLR-discovered definitions). Keying on the
    /// module alone let two same-named classes from two project files collapse into one identity:
    /// their overload twins were reported as one CLR signature (SPY0701) and every call to either
    /// was ambiguous (SPY0353) (#1718, #1721).
    /// </summary>
    internal static string BuildQualifiedTypeKey(TypeSymbol symbol)
    {
        var module = symbol.DefiningModule ?? symbol.DefiningFilePath ?? "";
        var sb = new System.Text.StringBuilder();
        if (module.Length > 0)
        {
            sb.Append(module);
            sb.Append('.');
        }
        var chain = new List<string>();
        var current = symbol.DeclaringType;
        while (current != null)
        {
            chain.Add(current.Name);
            current = current.DeclaringType;
        }
        chain.Reverse();
        foreach (var part in chain)
        {
            sb.Append(part);
            sb.Append('.');
        }
        sb.Append(symbol.Name);
        return sb.ToString();
    }

    /// <summary>
    /// Get a human-readable name for this type
    /// </summary>
    public abstract string GetDisplayName();

    // ITypeInfo implementation
    string ITypeInfo.DisplayName => GetDisplayName();

    /// <summary>
    /// Whether this type can hold null values. Override in NullableType.
    /// </summary>
    public virtual bool IsNullable => false;

    /// <summary>
    /// Whether this is a value type. Override in BuiltinType and UserDefinedType.
    /// </summary>
    public virtual bool IsValueType => false;

    /// <summary>
    /// The CLR type, if known. Override in BuiltinType.
    /// </summary>
    public virtual Type? ClrType { get => null; }

    /// <summary>
    /// The declaring TypeSymbol. Override in UserDefinedType.
    /// </summary>
    public virtual TypeSymbol? DeclaringSymbol => null;

    /// <summary>
    /// Check if this type is assignable to another ITypeInfo.
    /// </summary>
    public virtual bool IsAssignableTo(ITypeInfo other)
    {
        if (other is SemanticType semanticType)
            return this.IsAssignableTo(semanticType);
        return false;
    }

    /// <summary>
    /// Create a nullable version of this type.
    /// </summary>
    public virtual ITypeInfo MakeNullable()
    {
        if (this is NullableType)
            return this;
        return new NullableType { UnderlyingType = this };
    }

    /// <summary>
    /// Unwrap nullable type. Returns the underlying type if nullable, otherwise this.
    /// </summary>
    public virtual ITypeInfo UnwrapNullable()
    {
        if (this is NullableType nullable)
            return nullable.UnderlyingType;
        return this;
    }
}

/// <summary>
/// Unknown type (used for error recovery)
/// </summary>
public sealed record UnknownType : SemanticType
{
    public override string CanonicalKey => "<unknown>";
    public override string GetDisplayName() => "<?>";

    public override bool IsAssignableTo(SemanticType other) => true; // Allow anything to avoid cascading errors
}

/// <summary>
/// Void type (for functions that don't return a value)
/// </summary>
public sealed record VoidType : SemanticType
{
    public override string CanonicalKey => "void";
    public override string GetDisplayName() => "None";

    public override bool IsAssignableTo(SemanticType other)
    {
        if (other is NullableType)
            return true;

        return base.IsAssignableTo(other);
    }
}

/// <summary>
/// Built-in primitive type
/// </summary>
public sealed record BuiltinType : SemanticType
{
    public string Name { get; init; } = string.Empty;
    public new Type? ClrType { get; init; }

    public override string CanonicalKey => Name;
    public override string GetDisplayName() => Name;

    public override bool IsValueType => ClrType?.IsValueType ?? false;

    public override bool IsAssignableTo(SemanticType other)
    {
        if (base.IsAssignableTo(other))
            return true;

        // Use PrimitiveCatalog for implicit conversion rules
        var thisInfo = PrimitiveCatalog.GetPrimitiveInfo(this);
        var otherInfo = PrimitiveCatalog.GetPrimitiveInfo(other);

        if (thisInfo != null && otherInfo != null)
        {
            return PrimitiveCatalog.CanImplicitlyConvert(thisInfo, otherInfo);
        }

        return false;
    }
}

/// <summary>
/// Generic type with type arguments (e.g., list[int])
/// </summary>
public sealed record GenericType : SemanticType
{
    public string Name { get; init; } = string.Empty;
    public List<SemanticType> TypeArguments { get; init; } = new();
    public TypeSymbol? GenericDefinition { get; init; }

    /// <summary>
    /// The full name of the CLR generic definition this type was MAPPED FROM, when it was produced by
    /// <see cref="Discovery.ClrTypeBridge"/> rather than written in Sharpy source — e.g.
    /// <c>System.Collections.Generic.IEnumerable`1</c> for the <c>list[int]</c> that a CLR
    /// <c>IEnumerable&lt;int&gt;</c> formal becomes. Null for every type spelled in Sharpy.
    ///
    /// <para>
    /// The bridge's collapse is deliberately lossy — <c>List&lt;T&gt;</c>, <c>IList&lt;T&gt;</c>,
    /// <c>IReadOnlyList&lt;T&gt;</c> and <c>IEnumerable&lt;T&gt;</c> all become <c>list[T]</c>, and its
    /// own comment admits it. Provenance is what lets a later question be answered against the CLR type
    /// the user's code actually meets: a CLR <c>List[int]</c> actual satisfies such a formal exactly
    /// when .NET says it does, and nothing else is widened (#1260, #1252). A <c>list[int]</c> the user
    /// WROTE carries no origin, which is what keeps Sharpy-native parameters strict.
    /// </para>
    ///
    /// <para>
    /// DELIBERATELY not part of <see cref="Equals(GenericType?)"/> or <see cref="GetHashCode"/>. For
    /// types that the bridge COLLAPSES (interfaces, Sharpy wrappers), a mapped <c>list[int]</c> and a
    /// written <c>list[int]</c> are the same SHARPY type and splitting them would fracture every cache,
    /// substitution and dictionary keyed on <c>SemanticType</c>. For types the bridge keeps HONEST
    /// (concrete <c>HashSet</c>, <c>Dictionary</c>, SCG <c>List</c> — #1517), the name itself differs,
    /// and provenance serves the same purpose: tracing the CLR definition for assignability.
    /// Assignability reads this field; identity must not. Do not "complete" the equality by adding it.
    /// </para>
    /// </summary>
    public string? ClrOriginTypeName { get; init; }

    /// <summary>
    /// Where a Sharpy-declared <see cref="GenericDefinition"/> lives, as the incremental cache carried
    /// it — the generic twin of <see cref="UserDefinedType.CacheOrigin"/> (#2027): set only by the
    /// cache decoder, whose decode is definition-less, and read by the post-restore relink pass that
    /// binds <see cref="GenericDefinition"/> from it. Null for every type analysis produced. Not part
    /// of equality, like <see cref="ClrOriginTypeName"/>.
    /// </summary>
    public string? CacheOrigin { get; init; }

    public override string CanonicalKey
    {
        get
        {
            var args = string.Join(",", TypeArguments.Select(t => t.CanonicalKey));
            return $"{Name}[{args}]";
        }
    }

    public override string GetDisplayName()
    {
        var args = string.Join(", ", TypeArguments.Select(t => t.GetDisplayName()));
        return $"{Name}[{args}]";
    }

    /// <summary>
    /// Whether two generic types name the same declaration. The written name usually settles it, but
    /// one declaration can have more than one legal spelling — a nested type is <c>Registry.Entry</c>
    /// when qualified and <c>Entry</c> from inside its enclosing class — so a matching
    /// <see cref="GenericDefinition"/> symbol is authoritative when both carry one (#1193).
    /// </summary>
    private bool NamesSameDeclarationAs(GenericType other)
        => Name == other.Name
           || (GenericDefinition != null && ReferenceEquals(GenericDefinition, other.GenericDefinition));

    public override bool IsAssignableTo(SemanticType other)
    {
        if (other is GenericType otherGeneric
            && NamesSameDeclarationAs(otherGeneric)
            && TypeArguments.Count == otherGeneric.TypeArguments.Count)
        {
            // Check covariance/contravariance rules here in future
            // For now, check if type arguments match exactly
            for (int i = 0; i < TypeArguments.Count; i++)
            {
                // UnknownType acts as wildcard — allows empty collection literals
                // (dict[<?>,<?>], list[<?>], set[<?>]) to be assigned to any
                // compatible annotated type.
                if (TypeArguments[i] is UnknownType || otherGeneric.TypeArguments[i] is UnknownType)
                    continue;
                // Identity modulo the nullable-reference ANNOTATION, which no runtime type carries
                // (#1848) — see EraseNullableReferenceAnnotations. Widening and variance stay
                // refused: only the annotation is erased, on both sides, at every depth.
                if (!EraseNullableReferenceAnnotations(TypeArguments[i])
                        .Equals(EraseNullableReferenceAnnotations(otherGeneric.TypeArguments[i])))
                    return false;
            }
            return true;
        }

        return base.IsAssignableTo(other);
    }

    // Override Equals and GetHashCode to compare TypeArguments by content
    // This improves cache effectiveness in operator validation.
    //
    // ClrOriginTypeName is deliberately absent from both — see its own remarks. Because equality here
    // is user-defined rather than compiler-synthesized, adding an init-only property does NOT change
    // equality or hashing; that omission is the intended behavior, not an oversight.
    public bool Equals(GenericType? other)
    {
        if (other is null)
            return false;
        if (ReferenceEquals(this, other))
            return true;

        if (Name != other.Name || TypeArguments.Count != other.TypeArguments.Count)
            return false;

        if (!EqualityComparer<TypeSymbol?>.Default.Equals(GenericDefinition, other.GenericDefinition))
            return false;

        for (int i = 0; i < TypeArguments.Count; i++)
        {
            if (!TypeArguments[i].Equals(other.TypeArguments[i]))
                return false;
        }

        return true;
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Name);
        hash.Add(GenericDefinition);
        foreach (var arg in TypeArguments)
        {
            hash.Add(arg);
        }
        return hash.ToHashCode();
    }
}

/// <summary>
/// User-defined type (class, struct, interface)
/// </summary>
public sealed record UserDefinedType : SemanticType
{
    public string Name { get; init; } = string.Empty;
    public TypeSymbol? Symbol { get; init; }

    /// <summary>
    /// Where the declaring symbol lives, as the incremental cache carried it (#2027): set only by the
    /// cache decoder, whose decode is symbol-less, and read by the post-restore relink pass that binds
    /// <see cref="Symbol"/> from it. Null for every type analysis produced. Not part of equality
    /// (<see cref="Equals(UserDefinedType?)"/> compares <see cref="SemanticType.CanonicalKey"/>).
    /// </summary>
    public string? CacheOrigin { get; init; }

    public override string CanonicalKey
    {
        get
        {
            if (Name == "object")
                return "object";
            if (Symbol == null)
                return Name;
            return BuildQualifiedTypeKey(Symbol);
        }
    }

    public override bool IsObjectLike => Name == "object";

    public override string GetDisplayName() => Name;

    public bool Equals(UserDefinedType? other)
    {
        if (other is null)
            return false;
        if (ReferenceEquals(this, other))
            return true;
        return CanonicalKey == other.CanonicalKey;
    }

    public override int GetHashCode() => CanonicalKey.GetHashCode(StringComparison.Ordinal);

    public override bool IsValueType => Symbol?.TypeKind == TypeKind.Struct;

    public override TypeSymbol? DeclaringSymbol => Symbol;

    public override Type? ClrType => Symbol?.ClrType;

    /// <remarks>
    /// Note: This method reads Symbol.BaseType and Symbol.Interfaces directly rather than
    /// going through SemanticBinding, because SemanticType is a data type without access to
    /// the binding store. This is safe because materialization (MaterializeInheritance) copies
    /// data from SemanticBinding onto Symbol properties at the inheritance freeze point, which
    /// occurs before type checking when this method is called.
    /// </remarks>
    public override bool IsAssignableTo(SemanticType other)
    {
        if (base.IsAssignableTo(other))
            return true;

        // CLR-backed "object" placeholder (from ClrTypeBridge collapsing unknown
        // generics) is assignable to a GenericType whose definition matches the
        // backing Symbol. This lets e.g. Counter.__add__ return type (stored as
        // "object" with CounterSymbol) be assigned to Counter[str] (#955).
        if (Name == "object" && Symbol != null
            && other is GenericType gt
            && (ReferenceEquals(gt.GenericDefinition, Symbol)
                || string.Equals(gt.Name, Symbol.Name, StringComparison.Ordinal)))
        {
            return true;
        }

        // UserDefinedType is assignable to SelfType if it matches the declaring class
        if (other is SelfType selfType && selfType.DeclaringType != null && Symbol != null)
        {
            if (TypeHierarchyService.IsSameType(Symbol, selfType.DeclaringType)
                || TypeHierarchyService.InheritsFrom(Symbol, selfType.DeclaringType))
                return true;
        }

        if (other is UserDefinedType otherUdt)
        {
            if (Symbol != null && otherUdt.Symbol != null)
            {
                // Two user-defined types backed by the same CLR type are the same type, even
                // when their Sharpy names differ — e.g. the builtin `bytes` (registered with
                // ClrType = Sharpy.Bytes) versus a CLR-discovered `Bytes` struct (the underlying
                // type of a `Bytes?` parameter). This makes hmac.new(bytes, bytes?, str) and
                // similar nullable-struct overloads resolve (#890).
                if (Symbol.ClrType != null && Symbol.ClrType == otherUdt.Symbol.ClrType)
                    return true;

                // Same-type check using module-qualified identity
                if (TypeHierarchyService.IsSameType(Symbol, otherUdt.Symbol))
                    return true;

                // Inheritance/interface check using full hierarchy walk
                return TypeHierarchyService.InheritsFrom(Symbol, otherUdt.Symbol);
            }

            if (Symbol != null && otherUdt.Symbol == null)
            {
                // Target symbol is null (e.g., CLR types without resolved symbols) —
                // walk base chain comparing names
                if (Symbol.Name == otherUdt.Name)
                    return true;
                var current = Symbol.BaseType;
                while (current != null)
                {
                    if (current.Name == otherUdt.Name)
                        return true;
                    current = current.BaseType;
                }
            }

            // Our Symbol is null (e.g., CLR types, imported function return types
            // without resolved symbols) — fall back to name comparison.
            if (Symbol == null && Name == otherUdt.Name)
                return true;
        }

        // bytes is implicitly convertible to array[byte] for CLR interop (#941)
        // Note: CLR byte maps to Sharpy uint8 (SemanticType.Byte.Name == "uint8")
        if (Name == "bytes" && other is GenericType { Name: "array" } arrayType
            && arrayType.TypeArguments.Count == 1
            && arrayType.TypeArguments[0] is BuiltinType bt
            && (bt.Name == "uint8" || bt.Name == "byte"))
        {
            return true;
        }

        return false;
    }

}

/// <summary>
/// Optional type (T? → Optional[T]).
/// This is a SAFE tagged union, distinct from NullableType (C# nullable interop).
///
/// <para><b>Semantic Meaning:</b></para>
/// <list type="bullet">
/// <item><description>Represents Sharpy's native optional value</description></item>
/// <item><description>Maps to Sharpy.Optional&lt;T&gt; struct</description></item>
/// <item><description>Zero heap allocation</description></item>
/// <item><description>Uses Some(value) / None() cases</description></item>
/// </list>
/// </summary>
public sealed record OptionalType : SemanticType
{
    /// <summary>
    /// The underlying type T in Optional[T].
    /// </summary>
    public SemanticType UnderlyingType { get; init; } = SemanticType.Unknown;

    public override string CanonicalKey => $"{UnderlyingType.CanonicalKey}?";
    public override string GetDisplayName() => $"{UnderlyingType.GetDisplayName()}?";

    /// <summary>
    /// Optional types can hold an empty value (None) which is conceptually similar to null.
    /// </summary>
    public override bool IsNullable => true;

    public override bool IsValueType => true; // Optional<T> is a struct

    public override bool IsAssignableTo(SemanticType other)
    {
        // OptionalType is assignable to same OptionalType
        if (other is OptionalType otherOpt)
            return UnderlyingType.IsAssignableTo(otherOpt.UnderlyingType);

        // OptionalType is NOT assignable to NullableType or raw type
        // (explicit conversion needed)

        return base.IsAssignableTo(other);
    }

    public override ITypeInfo MakeNullable()
    {
        // Optional<T> | None → NullableType wrapping OptionalType
        return new NullableType { UnderlyingType = this };
    }

    public override ITypeInfo UnwrapNullable()
    {
        // OptionalType is not a nullable type in the C# sense
        return this;
    }
}

/// <summary>
/// Result type (T !E → Result[T, E]).
/// This is a SAFE tagged union for error handling.
///
/// <para><b>Semantic Meaning:</b></para>
/// <list type="bullet">
/// <item><description>Represents Sharpy's native result/error type</description></item>
/// <item><description>Maps to Sharpy.Result&lt;T, E&gt; struct</description></item>
/// <item><description>Zero heap allocation</description></item>
/// <item><description>Uses Ok(value) / Err(error) cases</description></item>
/// </list>
/// </summary>
public sealed record ResultType : SemanticType
{
    /// <summary>
    /// The success type T in Result[T, E].
    /// </summary>
    public SemanticType OkType { get; init; } = SemanticType.Unknown;

    /// <summary>
    /// The error type E in Result[T, E].
    /// </summary>
    public SemanticType ErrorType { get; init; } = SemanticType.Unknown;

    /// <summary>
    public override string CanonicalKey => $"{OkType.CanonicalKey}!{ErrorType.CanonicalKey}";

    /// <c>int32 !str</c> — the ANNOTATION spelling — but only when BOTH sides are known. A bare
    /// <c>Ok(1)</c> knows one side and leaves the other <see cref="UnknownType"/>, and printing
    /// <c>int32 !&lt;?&gt;</c> leaks a placeholder into a message the reader cannot act on: it is not
    /// a type they can write. The partially-known form names the family and marks the open side
    /// with <c>_</c> instead (plan-ebd58b Decision 3).
    /// </summary>
    public override string GetDisplayName()
    {
        var okKnown = OkType is not UnknownType;
        var errorKnown = ErrorType is not UnknownType;

        if (okKnown && errorKnown)
            return $"{OkType.GetDisplayName()} !{ErrorType.GetDisplayName()}";

        var ok = okKnown ? OkType.GetDisplayName() : "_";
        var error = errorKnown ? ErrorType.GetDisplayName() : "_";
        return $"Result[{ok}, {error}]";
    }

    public override bool IsValueType => true; // Result<T, E> is a struct

    public override bool IsAssignableTo(SemanticType other)
    {
        // ResultType is assignable to same ResultType with compatible types
        if (other is ResultType otherResult)
            return OkType.IsAssignableTo(otherResult.OkType)
                && ErrorType.IsAssignableTo(otherResult.ErrorType);

        return base.IsAssignableTo(other);
    }

    public override ITypeInfo MakeNullable()
    {
        // Result<T, E> | None → NullableType wrapping ResultType
        return new NullableType { UnderlyingType = this };
    }
}

/// <summary>
/// C# nullable type (T | None).
/// This represents .NET nullable reference types or Nullable&lt;T&gt; for value types.
///
/// <para><b>Semantic Meaning:</b></para>
/// <list type="bullet">
/// <item><description>Used for .NET interop when APIs return/accept null</description></item>
/// <item><description>Maps to C# T? (nullable reference) or Nullable&lt;T&gt;</description></item>
/// <item><description>NOT the same as OptionalType (T? Sharpy syntax)</description></item>
/// </list>
///
/// <para><b>Distinction from OptionalType:</b></para>
/// <list type="bullet">
/// <item><description>NullableType: C# null semantics, for .NET interop</description></item>
/// <item><description>OptionalType: Safe tagged union, for Sharpy-native code</description></item>
/// </list>
/// </summary>
public sealed record NullableType : SemanticType
{
    public SemanticType UnderlyingType { get; init; } = SemanticType.Unknown;

    public override string CanonicalKey => $"{UnderlyingType.CanonicalKey}|None";
    public override string GetDisplayName() => $"{UnderlyingType.GetDisplayName()} | None";

    public override bool IsNullable => true;

    public override bool IsValueType => UnderlyingType is SemanticType st && st.IsValueType;

    public override bool IsAssignableTo(SemanticType other)
    {
        // `T | None` into a plain `T` is this type's documented looseness — "allowed; throws at
        // runtime on None" (tagged_unions_optional.md) — but only where .NET performs it. A
        // REFERENCE payload is that case: `string?` IS `string` at runtime, C# binds the call, and a
        // null fails with the NullReferenceException the spec describes.
        //
        // A VALUE payload is `Nullable<T>`, and .NET declares NO implicit conversion from it to its
        // underlying type. Answering yes here handed Roslyn an `int?` for an `int` formal, and the
        // resulting CS1503 was reported to the user as a compiler bug (#1399) — the same shape
        // OptionalType refuses next door (#1397). The caller narrows (`if x is not None`), coalesces
        // (`x ?? 0`), or converts with `maybe`, which is what the spec's own "only reference types
        // and Nullable<T>" row means by type safety.
        //
        // Only a value-typed target is refused: C# boxes `int?` to `object` and to every interface
        // `int` implements, so those conversions are real and stay accepted. A nullable target is
        // decided by the lifted rule below, not here.

        if (other is not NullableType && UnderlyingType.IsValueType && other.IsValueType)
            return false;

        // Nullable T is assignable to T (implicit unwrapping)
        if (UnderlyingType.IsAssignableTo(other))
            return true;

        // Nullable T is assignable to Nullable T
        if (other is NullableType otherNullable)
            return UnderlyingType.IsAssignableTo(otherNullable.UnderlyingType);

        return base.IsAssignableTo(other);
    }
}

/// <summary>
/// Function type (for lambdas and delegates).
/// </summary>
/// <remarks>
/// When creating from a parameter list (<see cref="ParameterSymbol"/>), prefer
/// <see cref="FromParameters"/> — it computes <see cref="OptionalParameterCount"/> and
/// <see cref="VariadicParameterIndex"/> automatically. Use the record initializer only for
/// type annotations, CLR type mapping, and deserialization where no parameter metadata exists.
/// </remarks>
public sealed record FunctionType : SemanticType
{
    public List<SemanticType> ParameterTypes { get; init; } = new();
    public SemanticType ReturnType { get; init; } = SemanticType.Void;

    /// <summary>
    /// Number of trailing parameters that have default values and can be omitted at call sites.
    /// For example, a lambda <c>(x: int, y: int = 10) -> x + y</c> has OptionalParameterCount = 1.
    /// The required parameter count is <c>ParameterTypes.Count - OptionalParameterCount</c>.
    /// </summary>
    public int OptionalParameterCount { get; init; } = 0;

    /// <summary>
    /// When true, argument validation is skipped (used for .NET types with multiple
    /// constructor overloads where we can't do proper overload resolution).
    /// The C# compiler will handle overload resolution at compile time.
    /// </summary>
    public bool SkipArgumentValidation { get; init; } = false;

    /// <summary>
    /// Index of the variadic parameter (params T[]), if any. Null when the function is not variadic.
    /// When set, the parameter at this index accepts zero or more trailing arguments, each of which
    /// must be assignable to the element type of the (array) parameter type.
    /// </summary>
    public int? VariadicParameterIndex { get; init; }

    /// <summary>
    /// Creates a <see cref="FunctionType"/> from a parameter list, automatically computing
    /// <see cref="OptionalParameterCount"/> and <see cref="VariadicParameterIndex"/>.
    /// </summary>
    /// <param name="parameters">The full parameter list (including self, if present).</param>
    /// <param name="returnType">The function's return type.</param>
    /// <param name="skipLeading">Number of leading parameters to skip (e.g., 1 to skip self).</param>
    public static FunctionType FromParameters(
        IReadOnlyList<ParameterSymbol> parameters,
        SemanticType returnType,
        int skipLeading = 0)
    {
        var effectiveParams = skipLeading > 0
            ? parameters.Skip(skipLeading).ToList()
            : (IReadOnlyList<ParameterSymbol>)parameters;
        var variadicIndex = VariadicIndexOf(effectiveParams);

        return new FunctionType
        {
            ParameterTypes = effectiveParams.Select(p => p.Type).ToList(),
            ReturnType = returnType,
            VariadicParameterIndex = variadicIndex,
            OptionalParameterCount = effectiveParams.Count(p => p.HasDefault && !p.IsVariadic)
        };
    }

    /// <summary>
    /// The index of the first variadic parameter, or null if none. Every positional argument at or after it binds to
    /// that parameter.
    /// </summary>
    internal static int? VariadicIndexOf(IReadOnlyList<ParameterSymbol> parameters)
    {
        for (int i = 0; i < parameters.Count; i++)
        {
            if (parameters[i].IsVariadic)
                return i;
        }
        return null;
    }

    public override string CanonicalKey
    {
        get
        {
            var paramKeys = string.Join(",", ParameterTypes.Select(t => t.CanonicalKey));
            var sb = new System.Text.StringBuilder();
            sb.Append('(');
            sb.Append(paramKeys);
            sb.Append(")->");
            sb.Append(ReturnType.CanonicalKey);
            if (SkipArgumentValidation)
                sb.Append("/skip");
            if (OptionalParameterCount > 0)
            {
                sb.Append('/');
                sb.Append(OptionalParameterCount);
                sb.Append("opt");
            }
            if (VariadicParameterIndex != null)
            {
                sb.Append("/*");
                sb.Append(VariadicParameterIndex.Value);
            }
            return sb.ToString();
        }
    }

    public override string GetDisplayName()
    {
        var parts = new List<string>(ParameterTypes.Count);
        for (int i = 0; i < ParameterTypes.Count; i++)
        {
            var paramType = ParameterTypes[i];
            if (VariadicParameterIndex == i)
            {
                parts.Add($"params {paramType.GetDisplayName()}");
            }
            else
            {
                parts.Add(paramType.GetDisplayName());
            }
        }
        var params_ = string.Join(", ", parts);
        return $"({params_}) -> {ReturnType.GetDisplayName()}";
    }

    public override bool IsAssignableTo(SemanticType other)
    {
        if (other is FunctionType otherFunc
            && ParameterTypes.Count == otherFunc.ParameterTypes.Count)
        {
            // Parameter types: contravariant (other's param assignable to this param)
            for (int i = 0; i < ParameterTypes.Count; i++)
            {
                if (!ParameterTypes[i].IsAssignableTo(otherFunc.ParameterTypes[i])
                    && !otherFunc.ParameterTypes[i].IsAssignableTo(ParameterTypes[i]))
                    return false;
            }
            // Return type: covariant
            if (!ReturnType.IsAssignableTo(otherFunc.ReturnType))
                return false;
            return true;
        }
        return base.IsAssignableTo(other);
    }

    // Override Equals and GetHashCode to compare ParameterTypes by content
    public bool Equals(FunctionType? other)
    {
        if (other is null)
            return false;
        if (ReferenceEquals(this, other))
            return true;

        if (ParameterTypes.Count != other.ParameterTypes.Count)
            return false;

        for (int i = 0; i < ParameterTypes.Count; i++)
        {
            if (!ParameterTypes[i].Equals(other.ParameterTypes[i]))
                return false;
        }

        return ReturnType.Equals(other.ReturnType)
            && SkipArgumentValidation == other.SkipArgumentValidation
            && OptionalParameterCount == other.OptionalParameterCount
            && VariadicParameterIndex == other.VariadicParameterIndex;
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var param in ParameterTypes)
        {
            hash.Add(param);
        }
        hash.Add(ReturnType);
        hash.Add(SkipArgumentValidation);
        hash.Add(OptionalParameterCount);
        hash.Add(VariadicParameterIndex);
        return hash.ToHashCode();
    }

    /// <summary>
    /// Returns true if any parameter type or the return type is UnknownType,
    /// indicating the type was not fully resolved (e.g., bare lambda without context).
    /// </summary>
    public bool HasUnresolvedTypes()
    {
        return ParameterTypes.Any(p => p is UnknownType)
            || ReturnType is UnknownType;
    }
}

/// <summary>
/// Tuple type
/// </summary>
public sealed record TupleType : SemanticType
{
    public List<SemanticType> ElementTypes { get; init; } = new();

    /// <summary>
    /// Element names for named tuples. Null means unnamed (backward compatible).
    /// When present, must have the same count as ElementTypes.
    /// </summary>
    public ImmutableArray<string?>? ElementNames { get; init; }

    /// <summary>
    /// Whether this is a named tuple (has element names).
    /// </summary>
    public bool IsNamed => ElementNames != null && ElementNames.Value.Length > 0;

    /// <summary>
    /// A tuple emits as <c>System.ValueTuple&lt;…&gt;</c>, which is a struct — so <c>tuple[…] | None</c>
    /// is a <c>Nullable&lt;ValueTuple&lt;…&gt;&gt;</c> and every seam that asks "does dereferencing
    /// this wrapper need <c>.Value</c>?" must get <c>true</c> here (#1792). Answering <c>false</c>
    /// (the base default before this) made the narrowing seam emit the null-forgiving <c>v!.Item1</c>
    /// and the protocol-receiver seam emit nothing at all, both CS1061 behind SPY0908.
    /// </summary>
    public override bool IsValueType => true;

    public override string CanonicalKey
    {
        get
        {
            if (IsNamed)
            {
                var elements = ElementTypes.Select((e, i) =>
                    $"{ElementNames!.Value[i]}:{e.CanonicalKey}");
                return $"tuple[{string.Join(",", elements)}]";
            }
            return $"tuple[{string.Join(",", ElementTypes.Select(e => e.CanonicalKey))}]";
        }
    }

    public override string GetDisplayName()
    {
        if (IsNamed)
        {
            var elements = ElementTypes.Select((e, i) =>
                $"{ElementNames!.Value[i]}: {e.GetDisplayName()}");
            return $"tuple[{string.Join(", ", elements)}]";
        }
        var unnamed = string.Join(", ", ElementTypes.Select(e => e.GetDisplayName()));
        return $"tuple[{unnamed}]";
    }

    public override bool IsAssignableTo(SemanticType other)
    {
        if (other is TupleType otherTuple && ElementTypes.Count == otherTuple.ElementTypes.Count)
        {
            for (int i = 0; i < ElementTypes.Count; i++)
            {
                if (!ElementTypes[i].IsAssignableTo(otherTuple.ElementTypes[i]))
                    return false;
            }
            return true;
        }
        return base.IsAssignableTo(other);
    }

    // Override Equals and GetHashCode to compare ElementTypes by content
    public bool Equals(TupleType? other)
    {
        if (other is null)
            return false;
        if (ReferenceEquals(this, other))
            return true;

        if (ElementTypes.Count != other.ElementTypes.Count)
            return false;

        for (int i = 0; i < ElementTypes.Count; i++)
        {
            if (!ElementTypes[i].Equals(other.ElementTypes[i]))
                return false;
        }

        // Compare element names
        if (IsNamed != other.IsNamed)
            return false;
        if (IsNamed && other.IsNamed)
        {
            for (int i = 0; i < ElementNames!.Value.Length; i++)
            {
                if (ElementNames.Value[i] != other.ElementNames!.Value[i])
                    return false;
            }
        }

        return true;
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var elem in ElementTypes)
        {
            hash.Add(elem);
        }
        if (IsNamed)
        {
            foreach (var name in ElementNames!.Value)
            {
                hash.Add(name);
            }
        }
        return hash.ToHashCode();
    }
}

/// <summary>
/// Module type (for imported modules used as namespaces)
/// </summary>
public sealed record ModuleType : SemanticType
{
    public ModuleSymbol Symbol { get; init; } = null!;

    public override string CanonicalKey => $"module:{Symbol.Name}";
    public override string GetDisplayName() => $"module '{Symbol.Name}'";
}

/// <summary>
/// Type parameter type (e.g., T in class Box[T])
/// Used during type checking within generic classes/structs
/// </summary>
public sealed record TypeParameterType : SemanticType
{
    public string Name { get; init; } = string.Empty;
    public TypeSymbol? DeclaringType { get; init; }

    /// <summary>
    /// Constraint clauses for this type parameter (e.g., T: IComparable)
    /// </summary>
    public ImmutableArray<ConstraintClause> Constraints { get; init; }
        = ImmutableArray<ConstraintClause>.Empty;

    /// <summary>
    /// Variance annotation (None, Covariant, Contravariant) for delegate/interface type parameters.
    /// </summary>
    public TypeParameterVariance Variance { get; init; } = TypeParameterVariance.None;

    public override string CanonicalKey
    {
        get
        {
            if (Constraints.IsDefaultOrEmpty && Variance == TypeParameterVariance.None)
                return Name;

            var sb = new System.Text.StringBuilder(Name);
            if (!Constraints.IsDefaultOrEmpty)
            {
                sb.Append('{');
                sb.Append(string.Join(",", Constraints.Select(c => c switch
                {
                    TypeConstraint tc => tc.Type.Name,
                    ClassConstraint => "class",
                    StructConstraint => "struct",
                    NewConstraint => "new",
                    NotnullConstraint => "notnull",
                    _ => c.GetType().Name
                })));
                sb.Append('}');
            }
            if (Variance == TypeParameterVariance.Covariant)
                sb.Append('+');
            else if (Variance == TypeParameterVariance.Contravariant)
                sb.Append('-');
            return sb.ToString();
        }
    }

    public override string GetDisplayName() => Name;

    public bool Equals(TypeParameterType? other)
    {
        if (other is null)
            return false;
        if (ReferenceEquals(this, other))
            return true;
        return CanonicalKey == other.CanonicalKey;
    }

    public override int GetHashCode() => CanonicalKey.GetHashCode(StringComparison.Ordinal);

    public override bool IsAssignableTo(SemanticType other)
    {
        // Type parameters can be assigned to themselves
        if (other is TypeParameterType otherParam && Name == otherParam.Name)
            return true;

        // Type parameters can be assigned to object
        return base.IsAssignableTo(other);
    }
}

/// <summary>
/// Represents the Self type in class/struct/interface method return annotations.
/// Self resolves to the enclosing class type, enabling builder patterns and
/// covariant return types in subclasses.
/// </summary>
public sealed record SelfType : SemanticType
{
    /// <summary>
    /// The class/struct/interface in which Self appears.
    /// </summary>
    public TypeSymbol? DeclaringType { get; init; }

    public override string CanonicalKey =>
        DeclaringType != null ? $"Self:{BuildQualifiedTypeKey(DeclaringType)}" : "Self";
    public override string GetDisplayName() => "Self";

    public override bool IsAssignableTo(SemanticType other)
    {
        if (other is SelfType)
            return true;

        if (DeclaringType != null)
        {
            var selfAsUDT = new UserDefinedType { Name = DeclaringType.Name, Symbol = DeclaringType };
            return selfAsUDT.IsAssignableTo(other);
        }

        return base.IsAssignableTo(other);
    }
}

/// <summary>
/// Represents a generic function that has been instantiated with type arguments
/// (e.g., identity[int] from def identity[T](value: T) -> T)
/// This is an internal type used to pass type arguments from IndexAccess to FunctionCall
/// </summary>
public sealed record GenericFunctionType : SemanticType
{
    public FunctionSymbol FunctionSymbol { get; init; } = null!;
    public List<SemanticType> TypeArguments { get; init; } = new();

    public override string CanonicalKey
    {
        get
        {
            var args = string.Join(",", TypeArguments.Select(t => t.CanonicalKey));
            return $"{FunctionSymbol.Name}[{args}]";
        }
    }

    public bool Equals(GenericFunctionType? other)
    {
        if (other is null)
            return false;
        if (ReferenceEquals(this, other))
            return true;
        return CanonicalKey == other.CanonicalKey;
    }

    public override int GetHashCode() => CanonicalKey.GetHashCode(StringComparison.Ordinal);

    public override string GetDisplayName()
    {
        var typeArgs = string.Join(", ", TypeArguments.Select(t => t.GetDisplayName()));
        var paramTypes = string.Join(", ", FunctionSymbol.Parameters.Select(p => p.Type.GetDisplayName()));
        return $"{FunctionSymbol.Name}[{typeArgs}]({paramTypes}) -> {FunctionSymbol.ReturnType.GetDisplayName()}";
    }
}

/// <summary>
/// A bare builtin type-constructor reference used as a value (<c>f = int</c>, <c>f = dict</c>) —
/// the Sharpy analogue of a C# method group's "no natural type" (#1182).
///
/// <para>A builtin type name in value position denotes construction, not one callable:
/// <c>int</c> is an overload set, and <c>dict</c>/<c>list</c>/<c>set</c> have unbound type
/// arguments, so no single signature follows from the reference alone. This carrier holds the
/// classification while <c>CheckConstructorReference</c> decides what to do with it. Pinned against
/// an expected function type it becomes that concrete <see cref="FunctionType"/>; anywhere else it
/// is rejected (SPY0342).</para>
///
/// <para><b>NO BINDING EVER CARRIES THIS TYPE.</b> Until #1248 a third option existed — a name that
/// was only ever called became a call-only ALIAS that KEPT the carrier, and each call through it
/// resolved like a call of the builtin itself. That alias is retired: it was untyped by design, had
/// no runtime representation, emitted no C#, and was resolved where it was read rather than where it
/// was written. The carrier is now purely transient, living inside one method; a callee or a
/// variable typed as one is a checker bug, which <c>CheckFunctionCall</c> asserts and the emitter's
/// unreachable-carrier guard enforces.</para>
///
/// <para>Internal plumbing on the <see cref="GenericFunctionType"/> precedent (#1138): it is never
/// a first-class value, and it never reaches code generation as a declared type.</para>
/// </summary>
public sealed record ConstructorReferenceType : SemanticType
{
    /// <summary>
    /// The type name as written: a builtin (<c>int</c>, <c>str</c>, <c>dict</c>, <c>list</c>) or a
    /// user class/struct (#1211).
    /// </summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// The spelling to NAME in a diagnostic, which is not always <see cref="Name"/>: a
    /// builtins-qualified reference is written <c>builtins.dict</c> but must still emit and resolve
    /// as <c>dict</c> (#1382). Defaults to <see cref="Name"/>, so every bare reference is unchanged.
    /// </summary>
    /// <remarks>
    /// Kept separate rather than overloading <see cref="Name"/> because <see cref="Name"/> is read
    /// by codegen (<c>NameCasing.ResolveMethod</c> on the Conversion family) and by the builtin
    /// registry lookups — a qualified spelling in either would emit or resolve nothing.
    /// </remarks>
    public string? WrittenNameOverride { get; init; }

    /// <summary>The spelling a diagnostic should name this reference by.</summary>
    public string WrittenName => WrittenNameOverride ?? Name;

    /// <summary>The type symbol the name resolved to — the builtin registry's instance, or the user
    /// declaration's own symbol when the name is a user class or struct.</summary>
    public TypeSymbol Symbol { get; init; } = null!;

    /// <summary>Which C# shape a pinned reference emits as.</summary>
    public ConstructorReferenceFamily Family { get; init; }

    public override string CanonicalKey => $"ctor:{Name}";
    public override string GetDisplayName() => $"constructor reference to '{Name}'";

    public override TypeSymbol? DeclaringSymbol => Symbol;
}

/// <summary>
/// Represents a tagged union type (v0.2.x feature).
/// Example: Result[T, E] with cases Ok(T) and Err(E)
///
/// <para><b>This is a placeholder for future implementation.</b></para>
///
/// Usage pattern (v0.2.x):
/// <code>
/// type Result[T, E]:
///     Ok(value: T)
///     Err(error: E)
///
/// def divide(a: int, b: int) -> Result[int, str]:
///     if b == 0:
///         return Err("division by zero")
///     return Ok(a / b)
/// </code>
/// </summary>
public sealed record UnionType : SemanticType
{
    public string Name { get; init; } = string.Empty;
    public TypeSymbol? Symbol { get; init; }

    /// <summary>
    /// The union case types. Each case is itself a type.
    /// </summary>
    public List<SemanticType> CaseTypes { get; init; } = new();

    public override string CanonicalKey
    {
        get
        {
            var symbolKey = Symbol != null ? BuildQualifiedTypeKey(Symbol) : Name;
            var cases = string.Join(",", CaseTypes.Select(c => c.CanonicalKey));
            return CaseTypes.Count > 0 ? $"{symbolKey}{{{cases}}}" : symbolKey;
        }
    }

    public override string GetDisplayName() => Name;

    public bool Equals(UnionType? other)
    {
        if (other is null)
            return false;
        if (ReferenceEquals(this, other))
            return true;
        return CanonicalKey == other.CanonicalKey;
    }

    public override int GetHashCode() => CanonicalKey.GetHashCode(StringComparison.Ordinal);

    public override TypeSymbol? DeclaringSymbol => Symbol;

    public override bool IsAssignableTo(SemanticType other)
    {
        if (other is UnionType otherUnion && Name == otherUnion.Name)
            return true;
        return base.IsAssignableTo(other);
    }
}

/// <summary>
/// Represents an async Task type (v0.2.x feature).
/// Wraps the return type of async functions.
///
/// <para><b>This is a placeholder for future implementation.</b></para>
///
/// Usage pattern (v0.2.x):
/// <code>
/// async def fetch_data(url: str) -> str:
///     response = await http_get(url)
///     return response.body
/// </code>
/// </summary>
public sealed record TaskType : SemanticType
{
    /// <summary>
    /// The result type (T in Task&lt;T&gt;). Null for Task (void return).
    /// </summary>
    public SemanticType? ResultType { get; init; }

    public override string CanonicalKey =>
        ResultType != null ? $"Task[{ResultType.CanonicalKey}]" : "Task";

    public override string GetDisplayName()
    {
        if (ResultType == null)
            return "Task";
        return $"Task[{ResultType.GetDisplayName()}]";
    }

    /// <summary>
    /// Task&lt;T&gt; is assignable to Task (mirrors C# where Task&lt;T&gt; inherits Task).
    /// </summary>
    public override bool IsAssignableTo(SemanticType other)
    {
        if (other is TaskType otherTask)
        {
            // Task<T> → Task (non-generic) is always valid (C# inheritance)
            if (otherTask.ResultType == null)
                return true;
            // Task<T> → Task<U> requires T assignable to U
            if (ResultType != null)
                return ResultType.IsAssignableTo(otherTask.ResultType);
        }
        return base.IsAssignableTo(other);
    }

    public override Type? ClrType =>
        ResultType == null
            ? typeof(System.Threading.Tasks.Task)
            : null; // Generic Task<T> needs runtime resolution
}

/// <summary>
/// Compile-time LiteralString type (PEP 675).
/// A subtype of str that represents string literals known at compile time.
/// Emits as string in C# with no runtime distinction.
/// </summary>
public sealed record LiteralStringType : SemanticType
{
    public static readonly LiteralStringType Instance = new();

    public override string CanonicalKey => "LiteralString";
    public override string GetDisplayName() => "LiteralString";

    public override bool IsAssignableTo(SemanticType other)
    {
        if (other is LiteralStringType)
            return true;
        if (other is BuiltinType { Name: "str" })
            return true;
        return base.IsAssignableTo(other);
    }
}

/// <summary>
/// A CLR value whose type discovery could not map — <c>IEnumerable&lt;IGrouping&lt;K,T&gt;&gt;</c>
/// from a LINQ <c>group_by</c>, an unrecognized generic, a non-generic interface like
/// <c>IDictionary</c>. Carries the CLR identity the bridge failed to express so downstream
/// decisions (enumerability, absence proof) can consult it rather than guessing from <c>object</c>.
///
/// <para>
/// Displays as <c>object</c> and is assignability-compatible with <c>object</c> in both
/// directions, so no working program changes. The carried identity is for principled declining
/// and future enumerability, not for assignability — <see cref="TryGetClrType"/> must NOT
/// return the failed type, or the CLR reflection fallback in <c>IsAssignable</c> would change
/// answers.
/// </para>
/// </summary>
public sealed record UnmappedClrType : SemanticType
{
    public required string ClrTypeName { get; init; }
    public new Type? ClrType { get; init; }

    public override string CanonicalKey => "object";
    public override bool IsObjectLike => true;
    public override string GetDisplayName() => "object";

    public override bool IsValueType => false;
}
