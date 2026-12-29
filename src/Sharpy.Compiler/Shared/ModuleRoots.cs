using System.Diagnostics.CodeAnalysis;

namespace Sharpy.Compiler.Shared;

/// <summary>
/// The folders module names are spelled below: the source tree, and the folders outside it that
/// modules are imported from (#3000). <see cref="ModuleIdentifiers"/> turns a file's place below one of
/// them into its C# names, so none of the names holds a folder above a root: the same sources give the
/// same names on every machine.
///
/// <para>The outside folders are numbered from 1: first every <c>-m</c> folder in the order given (one
/// inside the tree keeps its number, though the tree names its files), then the own folder of every
/// source file that lies below none of them, in the order of the source files. A file gets there by a
/// relative import that climbs out of a <c>-m</c> folder, by an import found in the working directory,
/// or as a <c>&lt;SpyFile&gt;</c> of a project.</para>
/// </summary>
internal sealed class ModuleRoots
{
    /// <summary>The number of a file inside the tree (<see cref="Locate"/>).</summary>
    public const int InTree = -1;

    /// <summary>
    /// The number of an outside file that no root is known for: it is not a source file of the
    /// compilation, so nothing with this name is emitted.
    /// </summary>
    public const int Unknown = 0;

    private readonly List<string> _outside = new();

    private ModuleRoots(string tree) => Tree = tree;

    /// <summary>The common source directory (<c>ProjectCompiler.ComputeSourceRootPath</c>).</summary>
    public string Tree { get; }

    /// <summary>The folders of the source files that lie neither in the tree nor below a <c>-m</c> folder.</summary>
    public IReadOnlyList<string> StrayFolders { get; private init; } = Array.Empty<string>();

    /// <summary>The tree alone; null for no tree (a single file, the REPL).</summary>
    [return: NotNullIfNotNull(nameof(tree))]
    public static implicit operator ModuleRoots?(string? tree)
        => string.IsNullOrEmpty(tree) ? null : new ModuleRoots(tree);

    /// <param name="tree">The common source directory.</param>
    /// <param name="modulePaths">The <c>-m</c> folders, in order; relative ones to the working directory.</param>
    /// <param name="sourceFiles">Every source file of the compilation, in order.</param>
    public static ModuleRoots? Of(string tree, IEnumerable<string> modulePaths, IEnumerable<string> sourceFiles)
    {
        if (string.IsNullOrEmpty(tree))
            return null;

        var strays = new List<string>();
        var roots = new ModuleRoots(tree) { StrayFolders = strays };
        roots._outside.AddRange(modulePaths.Select(Path.GetFullPath));
        foreach (var file in sourceFiles)
        {
            if (roots.Locate(file).Root != Unknown)
                continue;
            var folder = Path.GetDirectoryName(Path.GetFullPath(file)) ?? file;
            strays.Add(folder);
            roots._outside.Add(folder);
        }

        return roots;
    }

    /// <summary>
    /// The root a file lies below and the source spellings of the directories between the two. Of
    /// several outside roots the first counts, as in import resolution.
    /// </summary>
    public (int Root, List<string> Directories) Locate(string filePath)
    {
        if (DirectoriesBelow(Tree, filePath) is { } inTree)
            return (InTree, inTree);

        for (var i = 0; i < _outside.Count; i++)
        {
            if (DirectoriesBelow(_outside[i], filePath) is { } outside)
                return (i + 1, outside);
        }

        return (Unknown, new List<string>());
    }

    /// <summary>
    /// The directories between the root and the file; null for a file that is not below the root: its
    /// relative path climbs (<c>..</c>), or there is none (another drive on Windows).
    /// </summary>
    private static List<string>? DirectoriesBelow(string root, string filePath)
    {
        var relative = Path.GetRelativePath(root, filePath);
        var parts = relative.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
        if (Path.IsPathRooted(relative) || parts.FirstOrDefault() == "..")
            return null;
        return parts.SkipLast(1).ToList();
    }
}
