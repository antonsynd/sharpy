using System.Globalization;
using FluentAssertions;
using Xunit;

namespace Sharpy.Core.Tests;

/// <summary>
/// What <c>max</c>, <c>min</c>, <c>sorted</c> and the ordering operators answer for value types, written down
/// before their comparison stopped boxing (#2999) and unchanged by it: which of two equal values wins, NaN and
/// signed zero, whose <c>CompareTo</c> is called and with which operands, and what is refused.
/// </summary>
public class OrderingSemanticsTests
{
    private const double Nan = double.NaN;

    /// <summary>
    /// Values, the index of their max, the index of their min. An index tells 0.0 from -0.0. Where CPython
    /// 3.15.3 differs the row says so: .NET's <c>CompareTo</c> puts NaN below every number, while python's
    /// <c>&lt;</c> and <c>&gt;</c> are false for it.
    /// </summary>
    public static TheoryData<double[], int, int> Winners => new()
    {
        { new[] { 1.0, 2.0 }, 1, 0 },
        { new[] { 2.0, 1.0 }, 0, 1 },
        { new[] { 0.0, -0.0 }, 0, 0 },
        { new[] { -0.0, 0.0 }, 0, 0 },
        { new[] { Nan, 1.0 }, 1, 0 },                          // python: max 0, min 0
        { new[] { 1.0, Nan }, 0, 1 },                          // python: max 0, min 0
        { new[] { Nan, -Nan }, 0, 0 },
        { new[] { Nan, double.NegativeInfinity }, 1, 0 },      // python: max 0, min 0
        { new[] { double.PositiveInfinity, Nan }, 0, 1 },      // python: max 0, min 0
        { new[] { 1.0, Nan, 2.0 }, 2, 1 },                     // python: max 2, min 0
        { new[] { Nan, 2.0, 1.0 }, 1, 0 },                     // python: max 0, min 0
        { new[] { 5.0, 2.0, 8.0, 1.0, 8.0, 1.0 }, 2, 3 },
    };

    [Theory]
    [MemberData(nameof(Winners))]
    public void MaxMin_Double_EveryFormPicksTheSameWinner(double[] values, int max, int min)
    {
        double[] rest = values.Skip(2).ToArray();
        int[] indices = Enumerable.Range(0, values.Length).ToArray();

        // Bits, because -0.0 == 0.0 and NaN != NaN.
        Bits(Builtins.Max(values[0], values[1], rest)).Should().Be(Bits(values[max]));
        Bits(Builtins.Max(values)).Should().Be(Bits(values[max]));
        Bits(Builtins.Max(values, 99.0)).Should().Be(Bits(values[max]));
        Builtins.Max(indices, i => values[i]).Should().Be(max);
        Builtins.Max(indices, i => (float)values[i], -1).Should().Be(max);

        Bits(Builtins.Min(values[0], values[1], rest)).Should().Be(Bits(values[min]));
        Bits(Builtins.Min(values)).Should().Be(Bits(values[min]));
        Bits(Builtins.Min(values, 99.0)).Should().Be(Bits(values[min]));
        Builtins.Min(indices, i => values[i]).Should().Be(min);
        Builtins.Min(indices, i => (float)values[i], -1).Should().Be(min);
    }

    [Theory]
    [InlineData(1.0, 2.0, true, true, false, false)]
    [InlineData(2.0, 1.0, false, false, true, true)]
    [InlineData(0.0, -0.0, false, true, false, true)]
    [InlineData(Nan, 1.0, true, true, false, false)]     // python: all four False
    [InlineData(1.0, Nan, false, false, true, true)]     // python: all four False
    [InlineData(Nan, Nan, false, true, false, true)]     // python: all four False
    public void Operators_Double(double left, double right, bool lt, bool le, bool gt, bool ge)
    {
        (Operator.Lt(left, right), Operator.Le(left, right), Operator.Gt(left, right), Operator.Ge(left, right))
            .Should().Be((lt, le, gt, ge));
    }

    [Fact]
    public void MaxMin_OtherNumbers()
    {
        (Builtins.Max(int.MinValue, int.MaxValue), Builtins.Min(int.MinValue, int.MaxValue))
            .Should().Be((int.MaxValue, int.MinValue));
        (Builtins.Max(0UL, ulong.MaxValue), Builtins.Min(0UL, ulong.MaxValue)).Should().Be((ulong.MaxValue, 0UL));
        (Builtins.Max((byte)0, (byte)255), Builtins.Min((byte)0, (byte)255)).Should().Be(((byte)255, (byte)0));
        (Builtins.Max(false, true), Builtins.Min(false, true)).Should().Be((true, false));

        // Equal decimals that print differently: the first one wins, in both.
        Builtins.Max(1.0m, 1.00m).ToString(CultureInfo.InvariantCulture).Should().Be("1.0");
        Builtins.Min(1.00m, 1.0m).ToString(CultureInfo.InvariantCulture).Should().Be("1.00");
    }

    [Fact]
    public void Sorted_Double_OrderAndTies()
    {
        BitsOf(Builtins.Sorted(new[] { 1.0, Nan, -0.0, 0.0, -1.0 }))
            .Should().Equal(BitsOf(new[] { Nan, -1.0, -0.0, 0.0, 1.0 }));
        BitsOf(Builtins.Sorted(new[] { 0.0, -0.0 })).Should().Equal(BitsOf(new[] { 0.0, -0.0 }));
    }

    private static long Bits(double value) => BitConverter.DoubleToInt64Bits(value);

    private static long[] BitsOf(IEnumerable<double> values) => values.Select(Bits).ToArray();

    // ── User types ──────────────────────────────────────────────────────────────────────────────────

    /// <summary>Records each comparison. The typed one is explicit, and the untyped one must never run.</summary>
    private readonly struct Tagged : IComparable<Tagged>, IComparable
    {
        [ThreadStatic]
        public static System.Collections.Generic.List<string>? Calls;

        private readonly int _rank;
        public readonly string Tag;

        public Tagged(int rank, string tag) => (_rank, Tag) = (rank, tag);

        int IComparable<Tagged>.CompareTo(Tagged other)
        {
            Calls!.Add(Tag + other.Tag);
            return _rank.CompareTo(other._rank);
        }

        int IComparable.CompareTo(object? other) => throw new NotSupportedException("the untyped CompareTo ran");
    }

    [Fact]
    public void Struct_IsAskedOncePerComparison_NewValueFirst_AndTheFirstOfEqualsWins()
    {
        var (a, b, c, d) = (new Tagged(1, "a"), new Tagged(2, "b"), new Tagged(2, "c"), new Tagged(1, "d"));

        Tagged.Calls = new();
        Builtins.Max(a, b, c, d).Tag.Should().Be("b");
        Tagged.Calls.Should().Equal("ba", "cb", "db");

        Tagged.Calls = new();
        Builtins.Min(new[] { a, b, c, d }).Tag.Should().Be("a");
        Tagged.Calls.Should().Equal("ba", "ca", "da");

        Tagged.Calls = new();
        Operator.Lt(a, b).Should().BeTrue();
        Operator.Ge(b, c).Should().BeTrue();
        Tagged.Calls.Should().Equal("ab", "bc");

        IEnumerable<Tagged> sorted = Builtins.Sorted(new[] { b, a, c, d });
        sorted.Select(t => t.Tag).Should().Equal("a", "d", "b", "c");
    }

    private struct Untyped : IComparable
    {
        public int Rank;

        public int CompareTo(object? other) => Rank.CompareTo(((Untyped)other!).Rank);
    }

    private readonly struct Raises : IComparable<Raises>
    {
        public int CompareTo(Raises other) => throw new ValueError("from CompareTo");
    }

    private struct Unordered
    {
    }

    private enum Level
    {
        Low = -1,
        High = 1,
    }

    private class Animal : IComparable<Animal>
    {
        public int Size;

        public int CompareTo(Animal? other) => Size.CompareTo(other!.Size);
    }

    /// <summary>Comparable only through its base class: <c>IComparable&lt;in T&gt;</c> is contravariant.</summary>
    private sealed class Dog : Animal
    {
    }

    [Fact]
    public void OtherWaysToBeComparable()
    {
        Builtins.Max(new Untyped { Rank = 1 }, new Untyped { Rank = 2 }).Rank.Should().Be(2);
        Builtins.Sorted(new[] { new Untyped { Rank = 2 }, new Untyped { Rank = 1 } })[0].Rank.Should().Be(1);
        Builtins.Max(Level.Low, Level.High).Should().Be(Level.High);
        Builtins.Min(new Dog { Size = 3 }, new Dog { Size = 2 }).Size.Should().Be(2);
        Builtins.Sorted(new[] { new Dog { Size = 3 }, new Dog { Size = 2 } })[0].Size.Should().Be(2);
        Assert.Throws<ValueError>(() => Builtins.Max(new Raises(), new Raises())).Message
            .Should().Be("from CompareTo");
    }

    [Fact]
    public void Refusals()
    {
        Assert.Throws<TypeError>(() => Builtins.Max(new Unordered(), new Unordered())).Message
            .Should().Be("'>' not supported between instances of 'Unordered' and 'Unordered'");

        // Nullable<T> implements neither interface, so two present values are refused as well, where
        // Comparer<int?>.Default would order them.
        Assert.Throws<TypeError>(() => Builtins.Max<int?>(1, 2)).Message
            .Should().Be("'>' not supported between instances of 'int' and 'int'");
        Assert.Throws<TypeError>(() => Builtins.Min(new int?[] { 1, null })).Message
            .Should().Be("'<' not supported between instances of 'NoneType' and 'int'");
        Assert.Throws<TypeError>(() => Builtins.Sorted(new int?[] { 2, 1 }));
    }
}
