using System.Diagnostics.CodeAnalysis;

namespace Sharpy
{
    /// <summary>
    /// Operator overloads for List&lt;T&gt;.
    /// Includes equality, comparison, concatenation, repetition, and truthiness operators.
    /// </summary>
    public sealed partial class List<T>
    {
        #region Equality Operators

        /// <summary>
        /// Determines whether two lists are equal by comparing elements.
        /// </summary>
        /// <remarks>
        /// Returns true for both lists if they contain the same elements,
        /// even if they are not the same list reference.
        /// </remarks>
        public static bool operator ==(List<T>? left, List<T>? right)
        {
            if (ReferenceEquals(left, right))
            {
                return true;
            }

            return left?.Equals(right) ?? false;
        }

        /// <summary>
        /// Determines whether two lists are not equal.
        /// </summary>
        public static bool operator !=(List<T>? left, List<T>? right)
        {
            return !(left == right);
        }

        #endregion

        #region Comparison Operators (Lexicographical)

        /// <summary>
        /// Determines whether the left list is lexicographically less than the right list.
        /// </summary>
        public static bool operator <(List<T>? left, List<T>? right)
        {
            return TryFirstDifference(left, right, "<", out var leftElem, out var rightElem)
                ? Operator.Lt(leftElem, rightElem)
                : left._list.Count < right._list.Count;
        }

        /// <summary>
        /// Determines whether the left list is lexicographically less than or equal to the right list.
        /// </summary>
        public static bool operator <=(List<T>? left, List<T>? right)
        {
            return TryFirstDifference(left, right, "<=", out var leftElem, out var rightElem)
                ? Operator.Lt(leftElem, rightElem)
                : left._list.Count <= right._list.Count;
        }

        /// <summary>
        /// Determines whether the left list is lexicographically greater than the right list.
        /// </summary>
        public static bool operator >(List<T>? left, List<T>? right)
        {
            return TryFirstDifference(left, right, ">", out var leftElem, out var rightElem)
                ? Operator.Gt(leftElem, rightElem)
                : left._list.Count > right._list.Count;
        }

        /// <summary>
        /// Determines whether the left list is lexicographically greater than or equal to the right list.
        /// </summary>
        public static bool operator >=(List<T>? left, List<T>? right)
        {
            return TryFirstDifference(left, right, ">=", out var leftElem, out var rightElem)
                ? Operator.Gt(leftElem, rightElem)
                : left._list.Count >= right._list.Count;
        }

        /// <summary>
        /// Finds the first position where the two lists hold unequal elements, which decides their
        /// order. Returns false when the shorter list is a prefix of the longer one.
        /// </summary>
        /// <exception cref="TypeError">Thrown if either list is null.</exception>
        private static bool TryFirstDifference(
            [NotNull] List<T>? left, [NotNull] List<T>? right, string op, out T leftElem, out T rightElem)
        {
            if (left is null || right is null)
            {
                throw TypeError.OpNotSupported(op, left, right);
            }

            var minLen = System.Math.Min(left._list.Count, right._list.Count);

            for (int i = 0; i < minLen; i++)
            {
                leftElem = left._list[i];
                rightElem = right._list[i];

                if (!Operator.Eq(leftElem, rightElem))
                {
                    return true;
                }
            }

            leftElem = default!;
            rightElem = default!;
            return false;
        }

        #endregion

        #region Concatenation Operators

        /// <summary>
        /// Concatenates two lists, returning a new list.
        /// </summary>
        public static List<T> operator +(List<T>? left, List<T>? right)
        {
            // CPython's texts, through the python type names (#2035): `None + [1]` is the binary
            // operator's refusal, `[1] + None` list's own.
            if (left is null)
            {
                throw TypeError.UnsupportedOperand("+", left, right);
            }

            if (right is null)
            {
                throw TypeError.CanOnlyNot("concatenate", PyFormat.PyTypeName(left), PyFormat.PyTypeName(right), "to", PyFormat.PyTypeName(left));
            }

            // Presize to the combined length so neither AddRange reallocates.
            var res = new List<T>();
            res._list.Capacity = left._list.Count + right._list.Count;
            res._list.AddRange(left._list);
            res._list.AddRange(right._list);

            return res;
        }

        #endregion

        #region Repetition Operators

        /// <summary>
        /// Repeats a list a specified number of times, returning a new list.
        /// </summary>
        public static List<T> operator *(List<T>? left, int count)
        {
            if (left is null)
            {
                throw TypeError.UnsupportedOperand("*", left, count);
            }

            var res = new List<T>();

            if (count <= 0)
            {
                return res;
            }

            for (int i = 0; i < count; ++i)
            {
                res.Extend(left);
            }

            return res;
        }

        /// <summary>
        /// Repeats a list a specified number of times, returning a new list.
        /// </summary>
        public static List<T> operator *(int count, List<T>? right)
        {
            if (right is null)
            {
                throw TypeError.UnsupportedOperand("*", count, right);
            }

            return right * count;
        }

        #endregion

        #region Truthiness Operators

        /// <summary>
        /// Returns true if the list is not null and not empty.
        /// </summary>
        public static bool operator true(List<T>? list)
        {
            return list is not null && list._list.Count > 0;
        }

        /// <summary>
        /// Returns true if the list is null or empty.
        /// </summary>
        public static bool operator false(List<T>? list)
        {
            return list is null || list._list.Count == 0;
        }

        #endregion
    }
}
