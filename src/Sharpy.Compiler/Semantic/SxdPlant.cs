namespace Sharpy.Compiler.Semantic;

internal static class SxdPlant
{
    private static readonly System.Collections.Generic.HashSet<string> Ids =
        new((System.Environment.GetEnvironmentVariable("SXD_PLANT") ?? "").Split('|'), System.StringComparer.Ordinal);
    internal static bool Off(string id) => Ids.Contains(id);
}
