using System.Reflection;
using System.Reflection.Emit;
using FluentAssertions;
using Sharpy.TestInfrastructure;
using Xunit;

namespace Sharpy.Core.Tests;

/// <summary>
/// Comparing numbers and comparable structs allocates nothing (#2999): in a game, a box a call is garbage
/// in every frame.
/// </summary>
public class OrderingAllocationTests
{
    private const int Calls = 1_000;

    private readonly struct Rank : IComparable<Rank>
    {
        private readonly int _value;

        public Rank(int value) => _value = value;

        public int CompareTo(Rank other) => _value.CompareTo(other._value);
    }

    /// <summary>Bytes allocated by <see cref="Calls"/> calls, after one that may fill caches.</summary>
    private static long BytesOf(Action action)
    {
        action();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < Calls; i++)
        {
            action();
        }

        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    private static void AssertNoneAllocated<T>(T low, T high)
    {
        var bytes = new Dictionary<string, long>
        {
            ["max"] = BytesOf(() => Builtins.Max(low, high)),
            ["min"] = BytesOf(() => Builtins.Min(low, high)),
            ["<"] = BytesOf(() => Operator.Lt(low, high)),
            ["<="] = BytesOf(() => Operator.Le(low, high)),
            [">"] = BytesOf(() => Operator.Gt(low, high)),
            [">="] = BytesOf(() => Operator.Ge(low, high)),
            ["sorted"] = BytesOf(() => ComparerAdapter<T>.Instance.Compare(low, high)),
        };

        bytes.Where(entry => entry.Value != 0).Should().BeEmpty($"{typeof(T).Name} is compared without a box");
    }

    [Fact]
    public void Comparison_OfValueTypes_AllocatesNothing()
    {
        AssertNoneAllocated(1.0, 2.0);
        AssertNoneAllocated(1f, 2f);
        AssertNoneAllocated(1, 2);
        AssertNoneAllocated(1L, 2L);
        AssertNoneAllocated((byte)1, (byte)2);
        AssertNoneAllocated(1m, 2m);
        AssertNoneAllocated(new Rank(1), new Rank(2));
    }

    [Fact]
    public void MaxOfIterable_AllocatesNothingPerElement()
    {
        int[] two = { 1, 2 };
        int[] many = Enumerable.Range(0, 200).ToArray();

        BytesOf(() => Builtins.Max(many)).Should().Be(BytesOf(() => Builtins.Max(two)));
        BytesOf(() => Builtins.Min(many, v => -v)).Should().Be(BytesOf(() => Builtins.Min(two, v => -v)));
    }

    /// <summary>
    /// Strings and classes ask nothing new per comparison: whether a type orders itself is read from the per-type
    /// cache, <c>IsValueType</c> included. CoreCLR folds that question away, but Unity's Mono asks it at run time in
    /// the code all classes share, which cost about as much as the comparison itself. No test here can observe Mono,
    /// hence the look at the IL.
    /// </summary>
    [Fact]
    public void WhetherATypeOrdersItself_IsReadFromTheCacheAlone()
    {
        if (CoverageInstrumentation.IsInstrumented(typeof(Operator).Assembly))
        {
            return; // not the shipped IL
        }

        MethodInfo method = typeof(Operator).GetMethod(
            nameof(Operator.OrdersItselfUnboxed), BindingFlags.NonPublic | BindingFlags.Static)!;
        byte[] il = method.GetMethodBody()!.GetILAsByteArray()!;

        // Debug starts every method with a nop.
        il.First(op => op != OpCodes.Nop.Value).Should().Be(
            (byte)OpCodes.Ldsfld.Value, "nothing is computed before the cached answer: {0}", Convert.ToHexString(il));
    }

    /// <summary>Positive control: the measurement sees one box.</summary>
    [Fact]
    public void BytesOf_SeesABox()
    {
        object? sink = null;
        int value = 1;
        BytesOf(() => sink = value).Should().BeGreaterThanOrEqualTo(Calls * 16L);
        GC.KeepAlive(sink);
    }
}
