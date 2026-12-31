using System.IO.Compression;

namespace Sharpy
{
    /// <summary>
    /// The one mapping from a python compression level to a .NET one, shared by <c>gzip</c> and
    /// <c>zlib</c> (each packaging assembly compiles it in). It checks no range: what a level outside
    /// -1 to 9 means is each caller's own verdict, and <c>GzipFile</c> passes any value through.
    /// </summary>
    internal static class CompressionLevels
    {
        internal static CompressionLevel FromPython(int level)
        {
            if (level == -1)
            {
                return CompressionLevel.Optimal;
            }

            if (level == 0)
            {
                return CompressionLevel.NoCompression;
            }

            if (level <= 3)
            {
                return CompressionLevel.Fastest;
            }

#if NET10_0_OR_GREATER
            if (level <= 6)
            {
                return CompressionLevel.Optimal;
            }

            return CompressionLevel.SmallestSize;
#else
            return CompressionLevel.Optimal;
#endif
        }
    }
}
