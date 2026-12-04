namespace Sharpy.Compiler.Tests.Conformance;

/// <summary>
/// The generated pool's size per family × tag × rule, a literal. <c>coveragePercent</c> is cells run over cells generated, so a
/// generator that drops half an axis still reads 100, and an arm retagged from must-refuse to the more forgiving must-refuse-or-throw
/// moves no verdict. Both move a count here. The table reads the generator and never the compiler, so a plan draining the allowlist
/// does not touch it; one that changes the generator re-takes it in the commit that does.
/// </summary>
public partial class NameResolutionDifferentialTests
{
    private static readonly IReadOnlyDictionary<(Family Family, SharpyTag Tag, string Rule), int> GeneratedCensus =
        new Dictionary<(Family, SharpyTag, string), int>
        {
            [(Family.Local, SharpyTag.MustRefuse, "N5")] = 153,
            [(Family.Local, SharpyTag.MustRefuse, "N5-declared-later")] = 186,
            [(Family.Local, SharpyTag.MustRefuse, "N5-self")] = 3,
            [(Family.Local, SharpyTag.MustRefuse, "S2")] = 169,
            [(Family.Local, SharpyTag.MustRefuse, "S3")] = 38,
            [(Family.Local, SharpyTag.MustRun, "#1974")] = 6,
            [(Family.Local, SharpyTag.MustRun, "N1")] = 50,
            [(Family.Local, SharpyTag.MustRun, "N1-innermost")] = 504,
            [(Family.Local, SharpyTag.MustRun, "N5")] = 114,
            [(Family.Local, SharpyTag.MustRun, "N5-block-scope")] = 97,
            [(Family.Local, SharpyTag.MustRun, "R-BM")] = 26,
            [(Family.Read, SharpyTag.MayRefuse, "kind:SPY0340")] = 71,
            [(Family.Read, SharpyTag.MustRefuse, "N1-arity")] = 6,
            [(Family.Read, SharpyTag.MustRefuse, "N1-methods")] = 296,
            [(Family.Read, SharpyTag.MustRefuse, "N1-type-error")] = 568,
            [(Family.Read, SharpyTag.MustRefuse, "N2")] = 1135,
            [(Family.Read, SharpyTag.MustRefuse, "N2-module")] = 36,
            [(Family.Read, SharpyTag.MustRefuse, "R-KG")] = 15,
            [(Family.Read, SharpyTag.MustRefuse, "R-KT")] = 12,
            [(Family.Read, SharpyTag.MustRefuse, "R1(b)")] = 45,
            [(Family.Read, SharpyTag.MustRefuse, "SPY0401")] = 299,
            [(Family.Read, SharpyTag.MustRefuse, "kind:SPY0212")] = 4,
            [(Family.Read, SharpyTag.MustRefuse, "kind:SPY0290")] = 302,
            [(Family.Read, SharpyTag.MustRefuse, "kind:enum-member-constant")] = 14,
            [(Family.Read, SharpyTag.MustRefuse, "kind:instance-at-initializer")] = 422,
            [(Family.Read, SharpyTag.MustRefuse, "kind:result-wrap")] = 2,
            [(Family.Read, SharpyTag.MustRefuseOrThrow, "N3-cycle")] = 193,
            [(Family.Read, SharpyTag.MustRun, "A3")] = 32,
            [(Family.Read, SharpyTag.MustRun, "N1")] = 930,
            [(Family.Read, SharpyTag.MustRun, "N1+N3")] = 81,
            [(Family.Read, SharpyTag.MustRun, "N1-innermost")] = 189,
            [(Family.Read, SharpyTag.MustRun, "N1-nesting")] = 148,
            [(Family.Read, SharpyTag.MustRun, "N3")] = 109,
            [(Family.Read, SharpyTag.MustRun, "N7")] = 918,
            [(Family.Read, SharpyTag.MustRun, "Q-T5(a)")] = 34,
            [(Family.Read, SharpyTag.MustRun, "R-Y")] = 410,
            [(Family.Seed, SharpyTag.MayRefuse, "seed")] = 1,
            [(Family.Seed, SharpyTag.MustRefuse, "seed")] = 63,
            [(Family.Seed, SharpyTag.MustRefuseOrThrow, "seed")] = 4,
            [(Family.Seed, SharpyTag.MustRun, "seed")] = 98,
            [(Family.Seed, SharpyTag.Unruled, "seed")] = 2,
            [(Family.Store, SharpyTag.MustRefuse, "N5")] = 90,
            [(Family.Store, SharpyTag.MustRefuse, "S2-walrus")] = 25,
            [(Family.Store, SharpyTag.MustRefuse, "N6")] = 854,
            [(Family.Store, SharpyTag.MustRefuse, "N6-declaration")] = 408,
            [(Family.Store, SharpyTag.MustRefuse, "N6-type-kind")] = 1316,
            [(Family.Store, SharpyTag.MustRefuse, "R-SY")] = 60,
            [(Family.Store, SharpyTag.MustRefuse, "R-KU")] = 9,
            [(Family.Store, SharpyTag.MustRefuse, "SPY0606")] = 48,
            [(Family.Store, SharpyTag.MustRefuse, "kind:SPY0225")] = 723,
            [(Family.Store, SharpyTag.MustRefuse, "kind:SPY0389")] = 302,
            [(Family.Store, SharpyTag.MustRefuse, "kind:SPY0290")] = 13,
            [(Family.Store, SharpyTag.MustRefuse, "kind:SPY0606")] = 10,
            [(Family.Store, SharpyTag.MustRun, "#1974")] = 132,
            [(Family.Store, SharpyTag.MustRun, "N1")] = 48,
            [(Family.Store, SharpyTag.MustRun, "N1-innermost")] = 342,
            [(Family.Store, SharpyTag.MustRun, "N5")] = 26,
            [(Family.Store, SharpyTag.MustRun, "N6")] = 2165,
            [(Family.Store, SharpyTag.MustRun, "N6-inline-out")] = 392,
            [(Family.Store, SharpyTag.MustRun, "N6-same-function")] = 12,
            [(Family.Store, SharpyTag.MustRun, "N7")] = 67,
            [(Family.Store, SharpyTag.MustRun, "R-BM")] = 619,
            [(Family.Store, SharpyTag.MustRun, "R-TA")] = 152,
            [(Family.TypeMember, SharpyTag.MustRun, "P52")] = 450,
        };

    internal static IEnumerable<string> CensusFailures(IReadOnlyList<NameCell> pool)
    {
        var measured = pool.GroupBy(c => (c.Family, c.Tag, c.Rule)).ToDictionary(g => g.Key, g => g.Count());
        foreach (var key in measured.Keys.Union(GeneratedCensus.Keys).OrderBy(k => k.ToString(), StringComparer.Ordinal))
        {
            int pinned = GeneratedCensus.GetValueOrDefault(key);
            int generated = measured.GetValueOrDefault(key);
            if (pinned != generated)
                yield return $"Census: {key.Family} × {key.Tag} × {key.Rule} is pinned at {pinned} and generates {generated}";
        }
    }
}
