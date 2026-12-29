using Sharpy.Compiler.Shared;

namespace Sharpy.Cli.Services;

/// <summary>
/// Held by the compile server while it compiles a project. A client that is stopped leaves its compile
/// running there; the same command run again would write bin/, obj/ and --emit-cs-to beside it, so
/// <c>sharpyc project</c> waits first. It is a lock on an empty file of the user, not the file itself:
/// the system lets go of it when the server ends, however it ends.
/// </summary>
internal static class ProjectLock
{
    /// <summary>The lock, or null where none can be had: that must not keep a project from being compiled.</summary>
    public static IDisposable? TryTake(string project)
    {
        // A client that looks (IsHeld) has the file for a moment.
        for (var attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                var path = PathOf(project);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException)
            {
                Thread.Sleep(25);
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }

        return null;
    }

    public static bool IsHeld(string project)
    {
        try
        {
            using var file = new FileStream(PathOf(project), FileMode.Open, FileAccess.Read, FileShare.Read);
            return false;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or UnauthorizedAccessException)
        {
            return false;
        }
        catch (IOException)
        {
            return true;
        }
    }

    static string PathOf(string project) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".sharpy", "locks",
        FileContentIdentity.Sha256Of(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(project))));
}
