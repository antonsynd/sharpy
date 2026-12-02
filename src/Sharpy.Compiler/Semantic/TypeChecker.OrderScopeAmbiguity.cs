namespace Sharpy.Compiler.Semantic;

/// <summary>
/// TypeChecker partial class: the ONE SPY0619 text (rule N2, plan-777361 D9). N2 has two producers: the class-body rule
/// (plan-777361 D3, <c>DescribeOrderScopeAmbiguity</c> in TypeChecker.ClassScopeRule) and the load-time read of a builtin
/// its module redeclares (plan-777361 D6, R-LJ; <c>TryRefuseLoadTimeReadOfRedeclaredBuiltin</c> in
/// TypeChecker.Expressions). Each producer supplies its own words for the two readings, and both use this one sentence.
/// </summary>
internal partial class TypeChecker
{
    /// <summary>
    /// The SPY0619 sentence. It names the read's position, then scope's reading (<paramref name="scopeReading"/>), then the
    /// binding Python's top-to-bottom reading finds (<paramref name="outerBinding"/>, read as <paramref name="outerReading"/>).
    /// It says why Python reads that binding: <paramref name="unboundHolder"/> has not bound the name yet. Then it says what
    /// scope reads (<paramref name="scopeTarget"/>), and ends with the steer.
    /// </summary>
    private static string OrderScopeAmbiguityText(
        string name, string phrase, string scopeReading, string outerBinding, string outerReading,
        string unboundHolder, string scopeTarget, string steer)
        => $"'{name}' is ambiguous in {phrase}: {scopeReading}, and {outerBinding} is in scope. Python reads {outerReading} "
            + $"here, because {unboundHolder} has not bound '{name}' yet; scope reads {scopeTarget}. {steer}";
}
