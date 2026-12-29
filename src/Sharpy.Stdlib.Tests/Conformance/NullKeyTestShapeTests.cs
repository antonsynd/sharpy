using System.Reflection;
using System.Reflection.Emit;
using Sharpy.TestInfrastructure;
using Xunit;

namespace Sharpy.Stdlib.Tests.Conformance;

/// <summary>
/// The null test of a dictionary key branches (#2999). <c>key is null</c> on an unconstrained type parameter
/// compiles to <c>box; ldnull; ceq</c>. CoreCLR drops that box in optimized code, Unity's Mono only where a branch
/// follows, so a test returned as a value allocates 24 bytes a lookup there. No test here can observe Mono, hence
/// the look at the IL.
/// </summary>
public class NullKeyTestShapeTests
{
    [Theory]
    [InlineData(typeof(Dict<,>))]
    [InlineData(typeof(OrderedDict<,>))]
    public void IsNullKey_BranchesOnTheTest(Type dictionary)
    {
        if (CoverageInstrumentation.IsInstrumented(dictionary.Assembly))
        {
            return; // not the shipped IL
        }

        MethodInfo method = dictionary.GetMethod("IsNullKey", BindingFlags.NonPublic | BindingFlags.Static)!;
        byte[] il = method.GetMethodBody()!.GetILAsByteArray()!;

        int box = Array.IndexOf(il, (byte)OpCodes.Box.Value);
        Assert.True(box >= 0, "no box: the key is tested in another way, and this guard needs another look");

        // Past the box and its four-byte token: the test, then in Debug a store and a load, then the branch.
        byte[] rest = il[(box + 5)..];
        Assert.True(
            rest.Contains((byte)OpCodes.Brtrue_S.Value) || rest.Contains((byte)OpCodes.Brfalse_S.Value),
            $"{dictionary.Name}.IsNullKey returns `key is null` as a value: {Convert.ToHexString(il)}");
    }
}
