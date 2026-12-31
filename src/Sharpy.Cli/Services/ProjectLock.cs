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
    /// <summary>How long a compile waits without a word, and the compile server at all.</summary>
    internal static readonly TimeSpan ShortWait = TimeSpan.FromSeconds(2);

    static readonly TimeSpan Limit = TimeSpan.FromMinutes(5);

    /// <summary>The wait of a command: it says what it waits for, and false means that it has refused.</summary>
    public static bool TakeOrRefuse(string project, out IDisposable? held)
    {
        if (TryTake(project, ShortWait, out held))
            return true;

        Console.Error.WriteLine($"sharpyc: another sharpyc is compiling {Path.GetFileName(project)}; waiting for it to finish.");
        if (TryTake(project, Limit, out held))
            return true;

        Console.Error.WriteLine($"Error: it has not finished in {Limit.TotalMinutes:F0} minutes; not compiling beside it. Stop it, or the 'sharpyc server' that does it.");
        return false;
    }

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
                var name = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(IdentityOf(project))));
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

    /// <summary>
    /// One text for all spellings of a project's path: links followed, letter case and Unicode form levelled.
    /// Where the file system does tell <c>app</c> from <c>APP</c>, two projects share a lock and one waits
    /// for the other, which costs time and no output.
    /// </summary>
    internal static string IdentityOf(string project)
    {
        var path = Path.GetFullPath(project);
        try
        {
            path = WithoutLinks(path, depth: 0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Links in a circle, or a folder that may not be read: the path as it is written.
        }

        return path.Normalize(NormalizationForm.FormC).ToUpperInvariant();
    }

    static string WithoutLinks(string path, int depth)
    {
        if (depth > 40)
            throw new IOException($"too many links in '{path}'");
        if (Path.GetDirectoryName(path) is not { } parent)
            return path;

        var here = Path.Combine(WithoutLinks(parent, depth), Path.GetFileName(path));
        return new FileInfo(here).LinkTarget is { } target
            ? WithoutLinks(Path.GetFullPath(target, Path.GetDirectoryName(here)!), depth + 1)
            : here;
    }

    // Windows: sharing or lock violation. Unix: EAGAIN, 11 on Linux and 35 on macOS.
    static bool IsHeldBySomebody(IOException ex) =>
        OperatingSystem.IsWindows() ? (ex.HResult & 0xFFFF) is 32 or 33 : ex.HResult is 11 or 35;
}
