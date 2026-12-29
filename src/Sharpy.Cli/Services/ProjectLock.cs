using System.Security.Cryptography;
using System.Text;

namespace Sharpy.Cli.Services;

/// <summary>
/// One compile of a project at a time, whichever process does it. A client that is stopped leaves its
/// compile running in the compile server; the same command run again wrote the same files beside it, and
/// the older compile could finish last. Taken before the project is read, so that whoever comes last
/// reads the newest sources. It is a lock on an empty file of the user, not the file itself: the system
/// lets go of it when the process ends, however it ends.
/// </summary>
internal static class ProjectLock
{
    /// <summary>How long a compile waits for another one of its project before it gives up.</summary>
    internal static readonly TimeSpan Limit = TimeSpan.FromMinutes(5);

    /// <summary>
    /// False if somebody still has the lock after <paramref name="limit"/>. Where no lock can be made (a
    /// home that cannot be written) it is true with <paramref name="held"/> null: that must not keep a
    /// project from being compiled.
    /// </summary>
    public static bool TryTake(string project, TimeSpan limit, out IDisposable? held)
    {
        held = null;
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            try
            {
                var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".sharpy", "locks");
                Directory.CreateDirectory(directory);
                var name = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(project))));
                held = new FileStream(Path.Combine(directory, name), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                return true;
            }
            catch (IOException ex) when (IsHeldBySomebody(ex))
            {
                if (waited.Elapsed >= limit)
                    return false;
                Thread.Sleep(50);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return true;
            }
        }
    }

    // Windows: sharing or lock violation. Unix: EAGAIN, 11 on Linux and 35 on macOS.
    static bool IsHeldBySomebody(IOException ex) =>
        OperatingSystem.IsWindows() ? (ex.HResult & 0xFFFF) is 32 or 33 : ex.HResult is 11 or 35;
}
