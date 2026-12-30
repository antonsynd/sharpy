extern alias SharpyRT;

using System.Reflection;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic;

/// <summary>
/// TypeChecker partial class: whether C# could pass an argument to the DECLARED formal of a generic CLR
/// method, its type parameters read as the written type arguments (#3014).
///
/// <para>Reflection answers this only when every type argument has a CLR type that says the same. A class
/// of this program has none, <c>list[Own]</c> has one that says <c>List&lt;object&gt;</c>. So both sides are
/// compared by structure instead: a CLR type together with the Sharpy types its parameters stand for.</para>
///
/// <para>Only what is certain is a no. A wrong yes makes two overloads look possible where C# sees one, and
/// then the call can get the type of the other one without a message.</para>
/// </summary>
internal partial class TypeChecker
{
    /// <summary>A formal of a generic method as it is declared, and what its type parameters stand for.</summary>
    private sealed record WrittenClrFormal(Type Declared, SemanticType Spelled, IReadOnlyList<SemanticType> TypeArgs)
    {
        internal ClrShape Shape => new(Declared, TypeArgs);

        internal WrittenClrFormal Element => new(
            Declared.GetElementType()!,
            Spelled is GenericType { TypeArguments: [var element] } ? element : SemanticType.Unknown,
            TypeArgs);
    }

    /// <summary>
    /// A type by structure: <paramref name="Type"/>, whose generic parameters stand for
    /// <paramref name="Args"/> by position; or a class or struct of this program with its type arguments; or,
    /// with neither, one nothing is known of.
    /// </summary>
    private readonly record struct ClrShape(Type? Type, IReadOnlyList<SemanticType> Args, TypeSymbol? Program = null)
    {
        internal bool Unknown => Type == null && Program == null;

        internal bool IsValueType => Type?.IsValueType ?? Program?.TypeKind == TypeKind.Struct;

        internal ClrShape With(Type type) => new(type, Args);
    }

    private static readonly ClrShape UnknownClrShape = new(null, Array.Empty<SemanticType>());

    private bool CouldEnterWrittenFormal(ClrFormal formal, SemanticType argType, Expression? node)
    {
        var written = formal.Written!;
        var declared = written.Declared;

        if (node is ModifiedArgument { Modifier: var modifier })
        {
            // `ref` and `out` take the very type.
            return declared.IsByRef && (modifier == Parser.Ast.ParameterModifier.In
                || SameClrShape(ShapeOf(argType), written.Shape.With(declared.GetElementType()!)));
        }

        if (declared.IsByRef)
            return formal.Parameter?.IsIn == true;
        if (declared.IsPointer || declared == typeof(object))
            return true;
        if (argType is FunctionType function)
        {
            return declared.IsGenericMethodParameter
                ? ShapeOf(written.Spelled) is { Unknown: true } or { Type.IsClass: true, Type.IsSealed: false }
                : CouldBecomeDelegate(function, node, written.Shape);
        }

        if (declared.IsGenericMethodParameter)
            return true;
        if (declared == typeof(Type))
            return node == null || ReceiverDenotesType(node) || ConvertsByReference(ShapeOf(argType), written.Shape);

        return ConvertsByReference(ShapeOf(argType), written.Shape);
    }

    /// <summary>A function enters a delegate with as many parameters that returns something when it does; of
    /// the other types only those every delegate has.</summary>
    private bool CouldBecomeDelegate(FunctionType function, Expression? node, ClrShape formal)
    {
        var declared = formal.Type!;
        if (DelegateParametersOf(declared) is not { } parameters)
        {
            return declared.IsAssignableFrom(typeof(MulticastDelegate))
                || typeof(System.Linq.Expressions.Expression).IsAssignableFrom(declared);
        }

        if (parameters.Length != function.ParameterTypes.Count)
            return false;

        var lambda = node == null ? null : UnwrapParenthesized(node) as LambdaExpression;
        var returned = declared.GetMethod("Invoke")!.ReturnType;
        // The result of a call may be dropped in a lambda, but not another value, nor what a named function gives.
        if (returned == typeof(void))
            return function.ReturnType is UnknownType || function.ReturnType.Equals(SemanticType.Void) || lambda?.Body is FunctionCall;
        if (function.ReturnType.Equals(SemanticType.Void))
            return false;

        // A lambda converts what it returns; a named function has to match by reference.
        return lambda != null
            ? ConvertsByReference(ShapeOf(function.ReturnType), formal.With(returned))
            : VariesByReference(ShapeOf(function.ReturnType), formal.With(returned))
                && parameters.Zip(function.ParameterTypes).All(pair =>
                    VariesByReference(formal.With(pair.First.ParameterType), ShapeOf(pair.Second)));
    }

    private ClrShape ShapeOf(SemanticType type)
    {
        switch (type)
        {
            case TupleType { ElementTypes: { Count: >= 1 and <= 7 } elements }:
                return new ClrShape(
                    typeof(ValueTuple<>).Assembly.GetType($"System.ValueTuple`{elements.Count}"), elements);
            case NullableType { UnderlyingType: var payload }:
                {
                    var shape = ShapeOf(payload);
                    return shape.Type is { IsValueType: true } ? new ClrShape(typeof(Nullable<>), new[] { payload }) : shape;
                }
            case OptionalType { UnderlyingType: var payload }:
                return new ClrShape(typeof(SharpyRT::Sharpy.Optional<>), new[] { payload });
            case GenericType { Name: BuiltinNames.Array, TypeArguments: [_] elements }:
                return new ClrShape(typeof(IEnumerable<>).GetGenericArguments()[0].MakeArrayType(), elements);
            case GenericType generic when GenericDefinitionOf(generic) is { ClrType: null, TypeKind: TypeKind.Class or TypeKind.Struct } own:
                return new ClrShape(null, generic.TypeArguments, own);
            case GenericType generic:
                return TryGetClrType(generic) is { IsGenericType: true } closed
                        && closed.GetGenericArguments().Length == generic.TypeArguments.Count
                    ? new ClrShape(closed.GetGenericTypeDefinition(), generic.TypeArguments)
                    : UnknownClrShape;
            case UserDefinedType { Symbol: { ClrType: null, TypeKind: TypeKind.Class or TypeKind.Struct } symbol }:
                return new ClrShape(null, Array.Empty<SemanticType>(), symbol);
            case BuiltinType or UserDefinedType:
                return TryGetClrType(type) is { } clr && clr != typeof(void)
                    ? new ClrShape(clr, Array.Empty<SemanticType>())
                    : UnknownClrShape;
            default:
                return IsObjectType(type) && type is not UnmappedClrType
                    ? new ClrShape(typeof(object), Array.Empty<SemanticType>())
                    : UnknownClrShape;
        }
    }

    /// <summary>A generic parameter replaced by what it stands for.</summary>
    private ClrShape Resolved(ClrShape shape)
        => shape.Type is not { IsGenericParameter: true } parameter ? shape
            : parameter.GenericParameterPosition < shape.Args.Count ? ShapeOf(shape.Args[parameter.GenericParameterPosition])
            : UnknownClrShape;

    private static IEnumerable<ClrShape> ArgumentsOf(ClrShape shape)
        => shape.Type!.GetGenericArguments().Select(shape.With);

    private static bool SameDefinition(Type a, Type b)
        => a.IsGenericType && b.IsGenericType && a.GetGenericTypeDefinition() == b.GetGenericTypeDefinition();

    private bool SameClrShape(ClrShape first, ClrShape second)
    {
        var (a, b) = (Resolved(first), Resolved(second));
        if (a.Unknown || b.Unknown)
            return true;
        if (a.Type is not { } typeA || b.Type is not { } typeB)
            return ReferenceEquals(a.Program, b.Program) && a.Args.Zip(b.Args).All(pair => SameClrShape(ShapeOf(pair.First), ShapeOf(pair.Second)));
        if (typeA.HasElementType || typeB.HasElementType)
        {
            return typeA.IsArray == typeB.IsArray && typeA.IsByRef == typeB.IsByRef && typeA.IsPointer == typeB.IsPointer
                && (!typeA.IsArray || typeA.GetArrayRank() == typeB.GetArrayRank())
                && SameClrShape(a.With(typeA.GetElementType()!), b.With(typeB.GetElementType()!));
        }

        return SameDefinition(typeA, typeB)
            ? ArgumentsOf(a).Zip(ArgumentsOf(b), SameClrShape).All(same => same)
            : typeA == typeB;
    }

    /// <summary>
    /// Whether C# converts a value of <paramref name="from"/> to <paramref name="to"/> by identity, by
    /// reference or boxing, by an <c>op_Implicit</c>, or to a span. A conversion between two plain value types
    /// is a yes here: <see cref="ClrFormalVerdict"/> knows the numbers.
    /// </summary>
    private bool ConvertsByReference(ClrShape from, ClrShape to)
    {
        var (a, b) = (Resolved(from), Resolved(to));
        if (a.Unknown || b.Unknown || SameClrShape(a, b) || b.Type == typeof(object))
            return true;
        if (b.Type is { IsValueType: true } value && Nullable.GetUnderlyingType(value) is { } payload)
            return a.IsValueType && ConvertsByReference(a, b.With(payload));
        if (a.Type is { IsValueType: true } && b.Type is { IsValueType: true, IsByRefLike: false, IsGenericType: false })
            return !a.Type.IsGenericType && (a.Type == typeof(bool)) == (b.Type == typeof(bool));

        return SupertypesOf(a, out var complete).Any(super => EntersByVariance(super, b))
            || (!complete && b.Type is null or { IsInterface: true })
            || HasImplicitOperator(a, b)
            || EntersSpan(a, b);
    }

    /// <summary>The type itself, its base classes and its interfaces.</summary>
    /// <param name="complete">False when a class of this program may have interfaces that are not known here.</param>
    private static List<ClrShape> SupertypesOf(ClrShape shape, out bool complete)
    {
        complete = true;
        var result = new List<ClrShape>();
        var program = shape.Program;
        while (program != null)
        {
            // What a generic base class of the program is given is not followed: no arguments, no contradiction.
            result.Add(new ClrShape(null, ReferenceEquals(program, shape.Program) ? shape.Args : Array.Empty<SemanticType>(), program));
            // An interface of the program can extend others, and some dunder methods bring one of their own.
            complete &= program.Interfaces.Count == 0 && program.UnresolvedSynthesizedInterfaces.Count == 0;
            if (program.BaseType is { ClrType: { } clrBase })
                shape = new ClrShape(clrBase, program.BaseTypeRef?.ResolvedTypeArguments is { IsDefault: false } resolved ? resolved : Array.Empty<SemanticType>());
            program = program.BaseType is { ClrType: null } next ? next : null;
        }

        for (var type = shape.Type; type != null; type = type.BaseType)
            result.Add(shape.With(type));
        if (shape.Type != null)
            result.AddRange(shape.Type.GetInterfaces().Select(shape.With));
        return result;
    }

    private bool EntersByVariance(ClrShape super, ClrShape target)
    {
        if (super.Type is not { } from || target.Type is not { } to)
            return SameClrShape(super, target);
        if (from.IsArray && to.IsArray)
        {
            return from.GetArrayRank() == to.GetArrayRank()
                && VariesByReference(super.With(from.GetElementType()!), target.With(to.GetElementType()!));
        }

        if (!SameDefinition(from, to))
            return from == to;

        return to.GetGenericTypeDefinition().GetGenericArguments()
            .Zip(ArgumentsOf(super).Zip(ArgumentsOf(target)))
            .All(pair => (pair.First.GenericParameterAttributes & GenericParameterAttributes.VarianceMask) switch
            {
                GenericParameterAttributes.Covariant => VariesByReference(pair.Second.First, pair.Second.Second),
                GenericParameterAttributes.Contravariant => VariesByReference(pair.Second.Second, pair.Second.First),
                _ => SameClrShape(pair.Second.First, pair.Second.Second),
            });
    }

    /// <summary>Variance holds for reference conversions only: no boxing, no operator.</summary>
    private bool VariesByReference(ClrShape from, ClrShape to)
    {
        var (a, b) = (Resolved(from), Resolved(to));
        if (SameClrShape(a, b))
            return true;
        if (a.IsValueType || b.IsValueType)
            return false;
        return b.Type == typeof(object)
            || SupertypesOf(a, out var complete).Any(super => EntersByVariance(super, b))
            || (!complete && b.Type is null or { IsInterface: true });
    }

    /// <summary>Which of two formals is the narrower: by reference, or because one is the boxed other.</summary>
    private bool BoxesOrVaries(ClrShape from, ClrShape to)
    {
        var value = Resolved(from);
        if (value.Type is { } type && Nullable.GetUnderlyingType(type) is { } payload)
            value = Resolved(value.With(payload));
        return VariesByReference(from, to)
            || (value.IsValueType && !Resolved(to).IsValueType
                && (to.Type == typeof(object) || SupertypesOf(value, out _).Any(super => EntersByVariance(super, to))));
    }

    private bool HasImplicitOperator(ClrShape from, ClrShape to)
        => new[] { from, to }.Any(declaring => declaring.Type is { HasElementType: false } type
            && type.GetMethods(BindingFlags.Public | BindingFlags.Static).Any(m => m.Name == "op_Implicit"
                && SameClrShape(declaring.With(m.ReturnType), to)
                && ConvertsWithoutOperator(from, declaring.With(m.GetParameters()[0].ParameterType))));

    private bool ConvertsWithoutOperator(ClrShape from, ClrShape to)
        => SameClrShape(from, to) || VariesByReference(from, to)
            || (Resolved(from).Type is { IsValueType: true } && Resolved(to).Type is { IsValueType: true, IsGenericType: false });

    /// <summary>C#'s own conversions to a span: from an array, from another span, from <c>string</c>.</summary>
    private bool EntersSpan(ClrShape from, ClrShape to)
    {
        if (to.Type is not { IsGenericType: true } span
            || !(SameDefinition(span, typeof(ReadOnlySpan<int>)) || SameDefinition(span, typeof(Span<int>)))
            || from.Type is not { } type)
        {
            return false;
        }

        var element = ArgumentsOf(to).Single();
        var readOnly = SameDefinition(span, typeof(ReadOnlySpan<int>));
        if (type.IsSZArray)
        {
            var own = from.With(type.GetElementType()!);
            return readOnly ? VariesByReference(own, element) : SameClrShape(own, element);
        }

        return readOnly && (type == typeof(string)
            ? SameClrShape(new ClrShape(typeof(char), Array.Empty<SemanticType>()), element)
            : type.IsByRefLike && type.IsGenericType && VariesByReference(ArgumentsOf(from).First(), element));
    }
}
