namespace Squill.Platform.Git;

/// <summary>Parses the output of <c>git status --porcelain=v2 -z</c>.</summary>
internal static class GitPorcelain
{
    /// <summary>Turns porcelain v2 text into file statuses.</summary>
    /// <param name="output">The NUL separated output.</param>
    /// <param name="topLevel">Full path of the working tree root the relative paths belong to.</param>
    /// <returns>One entry per changed or untracked file; ignored files are skipped.</returns>
    internal static List<GitFileStatus> Parse(string output, string topLevel)
    {
        var files = new List<GitFileStatus>();
        var parts = output.Split('\0');
        for (var i = 0; i < parts.Length; i++)
        {
            var line = parts[i];
            if (line.Length < 3)
                continue;
            switch (line[0])
            {
                case '?':
                    files.Add(new GitFileStatus(Full(topLevel, line[2..]), '?'));
                    break;
                case '1' or 'u':
                {
                    // Ordinary entries have 8 fields before the path, conflicts 10.
                    var fields = line.Split(' ', line[0] == '1' ? 9 : 11);
                    files.Add(new GitFileStatus(Full(topLevel, fields[^1]), Letter(fields[1], line[0] == 'u')));
                    break;
                }

                case '2':
                {
                    var fields = line.Split(' ', 10);
                    files.Add(new GitFileStatus(Full(topLevel, fields[^1]), Letter(fields[1], false)));
                    i++; // the original path follows as its own NUL field.
                    break;
                }
            }
        }

        return files;
    }

    private static char Letter(string xy, bool conflict) =>
        conflict ? 'U' : xy[0] == 'A' ? 'A' : xy[1] != '.' ? xy[1] : xy[0];

    private static string Full(string topLevel, string relative) =>
        Path.GetFullPath(Path.Combine(topLevel, relative));
}
