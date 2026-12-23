using System;
using System.IO;

namespace Sharpy
{
    /// <summary>
    /// The file and directory steps shared by <c>gzip</c>, <c>tarfile</c> and <c>zipfile</c>: python's
    /// <c>open</c>, <c>os.makedirs</c> and <c>os.mkdir</c> as those modules call them, every refusal
    /// the classifier's (plan-638e8b D1). Each of the three packaging assemblies compiles it in.
    /// </summary>
    internal static class ArchiveFiles
    {
        /// <summary>python's <c>open(path, "rb")</c>.</summary>
        internal static FileStream OpenForRead(string path)
        {
            PathErrors.CheckNeedsFileToRead(path);
            try
            {
                return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                throw PathErrors.TranslateNeedsFileToRead(ex, path);
            }
        }

        /// <summary>python's <c>open</c> in a writing mode, which <paramref name="mode"/> and <paramref name="access"/> select.</summary>
        internal static FileStream OpenForWrite(string path, FileMode mode, FileAccess access = FileAccess.Write)
        {
            PathErrors.CheckNeedsFileToWrite(path);
            try
            {
                return new FileStream(path, mode, access, FileShare.None);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                throw PathErrors.TranslateNeedsFileToWrite(ex, path);
            }
        }

        /// <summary>python's <c>if upperdirs and not os.path.exists(upperdirs): os.makedirs(upperdirs)</c>.</summary>
        internal static void MakeUpperDirs(string? upperDirs)
        {
            if (string.IsNullOrEmpty(upperDirs) || Directory.Exists(upperDirs) || File.Exists(upperDirs))
            {
                return;
            }
            try
            {
                Directory.CreateDirectory(upperDirs!);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                throw PathErrors.TranslateCreatesDir(ex, upperDirs!);
            }
        }

        /// <summary>python's <c>os.mkdir</c>, an existing directory accepted.</summary>
        internal static void MakeDir(string path)
        {
            if (Directory.Exists(path))
            {
                return;
            }
            PathErrors.CheckCreatesDir(path);
            try
            {
                Directory.CreateDirectory(path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                throw PathErrors.TranslateCreatesDir(ex, path);
            }
        }
    }
}
