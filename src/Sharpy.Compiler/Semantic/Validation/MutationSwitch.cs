namespace Sharpy.Compiler.Semantic.Validation;

internal static class MutationSwitch
{
    private static readonly int Off = int.Parse(System.Environment.GetEnvironmentVariable("SLV_MUTANT") ?? "-1", System.Globalization.CultureInfo.InvariantCulture);

    public static bool On(int site) => site != Off;
}
