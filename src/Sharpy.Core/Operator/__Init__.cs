using System;

namespace Sharpy
{
    [SharpyModule("operator")]
    public static partial class Operator
    {
        /// <summary>
        /// Whether values of <typeparamref name="T"/> are compared through
        /// <see cref="System.Collections.Generic.Comparer{T}.Default"/>, which calls the same
        /// <see cref="IComparable{T}.CompareTo"/> as a cast to the interface does, without boxing (#2999).
        /// Such a type is never null: <see cref="Nullable{T}"/> does not implement the interface. Every other
        /// type keeps the cast: <c>Comparer&lt;T&gt;.Default</c> would order what is refused here (a nullable
        /// number) and skip the comparison of an object with itself.
        /// </summary>
        internal static bool OrdersItselfUnboxed<T>()
        {
            return typeof(T).IsValueType && TypedOrder<T>.Exists;
        }

        /// <summary>Kept per type, because the test costs more than the comparison under Unity's Mono.</summary>
        private static class TypedOrder<T>
        {
            internal static readonly bool Exists = typeof(IComparable<T>).IsAssignableFrom(typeof(T));
        }
    }
}
