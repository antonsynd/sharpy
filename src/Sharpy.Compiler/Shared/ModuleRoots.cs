using System.Diagnostics.CodeAnalysis;

namespace Sharpy.Compiler.Shared;

/// <summary>
/// The folders module names are spelled below: the source tree, and the folders outside it that
/// modules are imported from (#3000). <see cref="ModuleIdentifiers"/> turns a file's place below one of
/// them into its C# names, so none of the names holds a folder above a root.
///
/// <para>The outside folders are numbered from 1: first every <c>-m</c> folder in the order given (one
/// inside the tree keeps its number, though the tree names its files), then the own folder of every
/// source file that lies below none of them. A file gets there by a relative import that climbs out of
/// a <c>-m</c> folder, by an import found in the working directory, or as a <c>&lt;SpyFile&gt;</c> of a
/// project. A folder below an earlier one of these gets no number of its own.</para>
///
/// <para>Those folders are ordered by the way to them from the nearest <c>-m</c> folder (from the tree,
/// if there is none), not by their absolute paths: moving or renaming a folder above both changes no
/// number. A folder that shares no more than a distant parent with every root comes after the near
/// ones, and among such folders the order does depend on where they lie on the machine.</para>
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

    // A module whose dotted name an earlier root (the tree, then by number) publishes -> its own name.
    private readonly Dictionary<(int Root, string Name), string> _renamed = new();

    private ModuleRoots(string tree) => Tree = tree;

    /// <summary>The common source directory (<c>ProjectCompiler.ComputeSourceRootPath</c>).</summary>
    public string Tree { get; }

    /// <summary>The folders of the source files that lie neither in the tree nor below a <c>-m</c> folder.</summary>
    public IReadOnlyList<string> StrayFolders { get; private init; } = Array.Empty<string>();

    /// <summary>The names of the modules that are not published under their dotted name, sorted.</summary>
    public IEnumerable<string> RenamedModules => _renamed.Values.OrderBy(name => name, StringComparer.Ordinal);

    /// <summary>
    /// The name the assembly publishes a root's module under: its dotted name, or, where an earlier root
    /// publishes that one, the same with the root's number before it.
    /// </summary>
    public string PublishedName(int root, string name) => _renamed.GetValueOrDefault((root, name), name);

    /// <summary>The tree alone; null for no tree (a single file, the REPL).</summary>
    [return: NotNullIfNotNull(nameof(tree))]
    public static implicit operator ModuleRoots?(string? tree)
        => string.IsNullOrEmpty(tree) ? null : new ModuleRoots(tree);

    /// <param name="tree">The common source directory.</param>
    /// <param name="modulePaths">The <c>-m</c> folders, in order; relative ones to the working directory.</param>
    /// <param name="sourceFiles">Every source file of the compilation, in order.</param>
    /// <param name="isEntryPoint">Whether a file is an entry point: it is not published under its own name,
    /// so it takes that from no other module; its types are published under <c>__main__</c>.</param>
    public static ModuleRoots? Of(
        string tree, IEnumerable<string> modulePaths, IEnumerable<string> sourceFiles, Func<string, bool> isEntryPoint)
    {
        if (string.IsNullOrEmpty(tree))
            return null;

        var named = new ModuleRoots(tree);
        named._outside.AddRange(modulePaths.Select(Path.GetFullPath));
        var anchors = named._outside.Count > 0 ? named._outside : new List<string> { tree };
        var folders = sourceFiles
            .Where(file => named.Locate(file).Root == Unknown)
            .Select(file => Path.GetDirectoryName(Path.GetFullPath(file)) ?? file)
            .Distinct(StringComparer.Ordinal)
            .Select(folder => (Folder: folder, Way: WayFromTheNearest(anchors, folder)))
            .OrderBy(s => s.Way.Climbs).ThenBy(s => s.Way.Anchor).ThenBy(s => s.Way.Relative, StringComparer.Ordinal)
            .Select(s => s.Folder)
            .ToList();

        var strays = new List<string>();
        var roots = new ModuleRoots(tree) { StrayFolders = strays };
        roots._outside.AddRange(named._outside);
        foreach (var folder in folders)
        {
            // Below the folder of an earlier one: that one names its files.
            if (roots.Locate(Path.Combine(folder, "file")).Root != Unknown)
                continue;
            strays.Add(folder);
            roots._outside.Add(folder);
        }

        var modules = sourceFiles
            .Where(file => !isEntryPoint(file))
            .Select(file =>
            {
                var (root, directories) = roots.Locate(file);
                return (Root: root, Name: ModuleIdentifiers.DottedNameBelowARoot(directories, file));
            })
            .OrderBy(module => module.Root).ThenBy(module => module.Name, StringComparer.Ordinal)
            .ToList();
        var publishers = new Dictionary<string, int>(StringComparer.Ordinal);
        if (sourceFiles.Any(isEntryPoint))
            publishers.Add(ModuleIdentifiers.EntryPointModuleName, InTree);
        foreach (var (root, name) in modules)
            publishers.TryAdd(name, root);
        foreach (var (root, name) in modules.Where(module => publishers[module.Name] != module.Root))
        {
            // A folder of the sources may be called like the prefix.
            var prefix = ModuleIdentifiers.OutsideTreeSegment + root;
            while (publishers.ContainsKey($"{prefix}.{name}"))
                prefix = "_" + prefix;
            roots._renamed[(root, name)] = $"{prefix}.{name}";
        }

        return roots;
    }

    /// <summary>
    /// The way to a folder from the anchor with the fewest <c>..</c> to it, the first of several. Another
    /// drive (Windows) has no way, and is farther than any folder that has one.
    /// </summary>
    private static (int Climbs, int Anchor, string Relative) WayFromTheNearest(List<string> anchors, string folder)
        => anchors
            .Select((anchor, index) =>
            {
                var relative = Path.GetRelativePath(anchor, folder).Replace('\\', '/');
                var climbs = Path.IsPathRooted(relative)
                    ? int.MaxValue
                    : relative.Split('/').TakeWhile(part => part == "..").Count();
                return (climbs, index, relative);
            })
            .MinBy(way => (way.climbs, way.index));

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
