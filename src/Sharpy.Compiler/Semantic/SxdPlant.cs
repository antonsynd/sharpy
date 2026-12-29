namespace Sharpy.Compiler.Semantic;

internal static class SxdPlant
{
    private static readonly string? Id = System.Environment.GetEnvironmentVariable("SXD_PLANT");
    internal static bool Off(string id) => Id == id;
}
