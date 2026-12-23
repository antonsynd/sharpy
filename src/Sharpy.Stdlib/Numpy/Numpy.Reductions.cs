using System;

namespace Sharpy
{
    /// <summary>
    /// Provides NumPy-equivalent array reduction functions (sum, min, max, mean, variance, etc.).
    /// </summary>
    public static partial class Numpy
    {
        // -- Full reductions (collapse the entire array to a scalar) -----------------

        /// <summary>Sum of all elements.</summary>
        public static double Sum(NdArray<double> a) => ReduceAll(a, 0.0, (acc, x) => acc + x);

        /// <summary>Minimum element. Throws when <paramref name="a"/> is empty.</summary>
        public static double Min(NdArray<double> a)
        {
            RequireNonEmpty(a, nameof(Min));
            return ReduceAll(a, double.PositiveInfinity, System.Math.Min);
        }

        /// <summary>Maximum element. Throws when <paramref name="a"/> is empty.</summary>
        public static double Max(NdArray<double> a)
        {
            RequireNonEmpty(a, nameof(Max));
            return ReduceAll(a, double.NegativeInfinity, System.Math.Max);
        }

        /// <summary>Arithmetic mean. Throws when <paramref name="a"/> is empty.</summary>
        public static double Mean(NdArray<double> a)
        {
            RequireNonEmpty(a, nameof(Mean));
            return Sum(a) / a.Size;
        }

        /// <summary>Population variance (ddof = 0). Throws when <paramref name="a"/> is empty.</summary>
        public static double Var(NdArray<double> a)
        {
            RequireNonEmpty(a, nameof(Var));
            double m = Mean(a);
            double sumSq = 0.0;
            var iter = new BroadcastedIterator<double>(a, a.Shape);
            for (int i = 0; i < a.Size; i++)
            {
                double d = iter.Current - m;
                sumSq += d * d;
                iter.MoveNext();
            }

            return sumSq / a.Size;
        }

        /// <summary>Population standard deviation (ddof = 0). Throws when <paramref name="a"/> is empty.</summary>
        public static double Std(NdArray<double> a) => System.Math.Sqrt(Var(a));

        /// <summary>Median of all elements. Throws when <paramref name="a"/> is empty.</summary>
        public static double Median(NdArray<double> a)
        {
            RequireNonEmpty(a, nameof(Median));

            var copy = new double[a.Size];
            var iter = new BroadcastedIterator<double>(a, a.Shape);
            for (int i = 0; i < a.Size; i++)
            {
                copy[i] = iter.Current;
                iter.MoveNext();
            }

            return MedianInPlace(copy);
        }

        // -- Along-axis reductions (produce an array with one less dimension) -------

        /// <summary>Sum along <paramref name="axis"/>, removing that dimension.</summary>
        public static NdArray<double> Sum(NdArray<double> a, int axis) =>
            ReduceAlongAxis(a, axis, slice => Fold(slice, 0.0, (acc, x) => acc + x));

        /// <summary>Minimum along <paramref name="axis"/>, removing that dimension.</summary>
        public static NdArray<double> Min(NdArray<double> a, int axis)
        {
            RequireNonEmptyAxis(a, axis, nameof(Min));
            return ReduceAlongAxis(a, axis, slice => Fold(slice, double.PositiveInfinity, System.Math.Min));
        }

        /// <summary>Maximum along <paramref name="axis"/>, removing that dimension.</summary>
        public static NdArray<double> Max(NdArray<double> a, int axis)
        {
            RequireNonEmptyAxis(a, axis, nameof(Max));
            return ReduceAlongAxis(a, axis, slice => Fold(slice, double.NegativeInfinity, System.Math.Max));
        }

        /// <summary>Mean along <paramref name="axis"/>, removing that dimension.</summary>
        public static NdArray<double> Mean(NdArray<double> a, int axis)
        {
            RequireNonEmptyAxis(a, axis, nameof(Mean));
            return ReduceAlongAxis(a, axis, MeanOf);
        }

        /// <summary>Population variance along <paramref name="axis"/>, removing that dimension.</summary>
        public static NdArray<double> Var(NdArray<double> a, int axis)
        {
            RequireNonEmptyAxis(a, axis, nameof(Var));
            return ReduceAlongAxis(a, axis, VarianceOf);
        }

        /// <summary>Population standard deviation along <paramref name="axis"/>.</summary>
        public static NdArray<double> Std(NdArray<double> a, int axis)
        {
            var v = Var(a, axis);
            return Sqrt(v);
        }

        /// <summary>Median along <paramref name="axis"/>, removing that dimension.</summary>
        public static NdArray<double> Median(NdArray<double> a, int axis)
        {
            RequireNonEmptyAxis(a, axis, nameof(Median));
            return ReduceAlongAxis(a, axis, MedianInPlace);
        }

        // -- Internal helpers -------------------------------------------------------

        private static void RequireNonEmpty(NdArray<double> a, string opName)
        {
            if (a == null)
            {
                throw new ArgumentNullException(nameof(a));
            }

            if (a.Size == 0)
            {
                throw new ValueError(
                    $"zero-size array to reduction operation {opName} which has no identity");
            }
        }

        private static void RequireNonEmptyAxis(NdArray<double> a, int axis, string opName)
        {
            if (a == null)
            {
                throw new ArgumentNullException(nameof(a));
            }

            int normalized = NormalizeAxis(axis, a.Shape.Length);
            if (a.Shape[normalized] == 0)
            {
                throw new ValueError(
                    $"zero-size array to reduction operation {opName} which has no identity");
            }
        }

        private static double ReduceAll(NdArray<double> a, double seed, Func<double, double, double> step)
        {
            if (a == null)
            {
                throw new ArgumentNullException(nameof(a));
            }

            double acc = seed;
            var iter = new BroadcastedIterator<double>(a, a.Shape);
            for (int i = 0; i < a.Size; i++)
            {
                acc = step(acc, iter.Current);
                iter.MoveNext();
            }

            return acc;
        }

        internal static int NormalizeAxis(int axis, int ndim)
        {
            int a = axis < 0 ? axis + ndim : axis;
            if (a < 0 || a >= ndim)
            {
                // numpy raises AxisError, a ValueError (and IndexError) subclass (#2461).
                throw new ValueError($"axis {axis} is out of bounds for array of dimension {ndim}");
            }

            return a;
        }

        private static int[] ShapeWithoutAxis(int[] shape, int axis)
        {
            var result = new int[shape.Length - 1];
            for (int i = 0, j = 0; i < shape.Length; i++)
            {
                if (i == axis)
                {
                    continue;
                }

                result[j++] = shape[i];
            }

            return result;
        }

        // Gather each 1-D slice along `axis`, in row-major order of the remaining axes, and reduce
        // it to one output element. The slice buffer is reused, so `reduceSlice` may overwrite it.
        private static NdArray<double> ReduceAlongAxis(
            NdArray<double> a, int axis, Func<double[], double> reduceSlice)
        {
            if (a == null)
            {
                throw new ArgumentNullException(nameof(a));
            }

            int normalizedAxis = NormalizeAxis(axis, a._shape.Length);
            int[] outShape = ShapeWithoutAxis(a._shape, normalizedAxis);
            var outData = new double[ProductOfShapeChecked(outShape)];

            // With no output element there is no slice to gather, however long the axis is.
            var slice = new double[outData.Length == 0 ? 0 : a._shape[normalizedAxis]];
            int stride = a._strides[normalizedAxis];

            // View of the first element of every slice.
            var heads = new NdArray<double>(
                a._data, outShape, ShapeWithoutAxis(a._strides, normalizedAxis), a._offset);
            var head = new BroadcastedIterator<double>(heads, outShape);
            for (int i = 0; i < outData.Length; i++)
            {
                for (int k = 0; k < slice.Length; k++)
                {
                    slice[k] = a._data[head.Offset + k * stride];
                }

                outData[i] = reduceSlice(slice);
                head.MoveNext();
            }

            return new NdArray<double>(outData, outShape);
        }

        private static double Fold(double[] values, double seed, Func<double, double, double> step)
        {
            double acc = seed;
            foreach (double x in values)
            {
                acc = step(acc, x);
            }

            return acc;
        }

        private static double MeanOf(double[] values) =>
            Fold(values, 0.0, (acc, x) => acc + x) / values.Length;

        // Two-pass: mean, then sum of squared deviations.
        private static double VarianceOf(double[] values)
        {
            double m = MeanOf(values);
            double sumSq = 0.0;
            foreach (double x in values)
            {
                double d = x - m;
                sumSq += d * d;
            }

            return sumSq / values.Length;
        }

        // Sorts `values` in place.
        private static double MedianInPlace(double[] values)
        {
            System.Array.Sort(values);
            int n = values.Length;
            if ((n & 1) == 1)
            {
                return values[n / 2];
            }

            return 0.5 * (values[n / 2 - 1] + values[n / 2]);
        }
    }
}
