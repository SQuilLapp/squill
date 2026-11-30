namespace Squill.Presentation.Panels;

/// <summary>Reads script folders from disk for the Files panel and the rename source.</summary>
internal static class ScriptTree
{
    /// <summary>The most entries listed in one folder, and the most files collected in one search.</summary>
    public const int MaxEntries = 5000;

    /// <summary>Lists the sub-folders then the <c>.sql</c> files of a folder, each group sorted by name.</summary>
    /// <param name="folder">The folder to list.</param>
    /// <param name="truncated">Set when more than <see cref="MaxEntries"/> entries exist.</param>
    /// <returns>The entries, folders first; empty when the folder cannot be read.</returns>
    public static List<(string Path, bool IsFolder)> List(string folder, out bool truncated)
    {
        truncated = false;
        try
        {
            var folders = Directory.EnumerateDirectories(folder).Where(d => !IsHidden(d)).Order(StringComparer.OrdinalIgnoreCase).Select(p => (p, true));
            var files = Directory.EnumerateFiles(folder, "*.sql").Order(StringComparer.OrdinalIgnoreCase).Select(p => (p, false));
            var all = folders.Concat(files).Take(MaxEntries + 1).ToList();
            truncated = all.Count > MaxEntries;
            return truncated ? all[..MaxEntries] : all;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Collects every <c>.sql</c> file under the folders.</summary>
    /// <param name="roots">The folders to search.</param>
    /// <param name="max">Stops after this many files.</param>
    /// <returns>The full paths.</returns>
    public static List<string> AllFiles(IEnumerable<string> roots, int max)
    {
        List<string> found = [];
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
        foreach (var root in roots)
        {
            if (!Directory.Exists(root))
                continue;
            foreach (var file in Directory.EnumerateFiles(root, "*.sql", options))
            {
                if (found.Count >= max)
                    return found;
                found.Add(file);
            }
        }

        return found;
    }

    private static bool IsHidden(string path) => (new DirectoryInfo(path).Attributes & FileAttributes.Hidden) != 0 || Path.GetFileName(path).StartsWith('.');
}
