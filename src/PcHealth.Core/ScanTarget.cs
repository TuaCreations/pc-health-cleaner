using System.IO.Enumeration;

namespace PcHealth.Core;

/// <summary>
/// One exact place a cleaner may remove files from: a folder, a file name
/// pattern, and whether subfolders count. A target with Recurse = false and
/// Pattern = "MEMORY.DMP" allows exactly that one file and nothing else in
/// the folder.
/// </summary>
public sealed record ScanTarget(string Folder, string Label, string Pattern = "*", bool Recurse = true)
{
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>The folder as a full path with no trailing separator, or null if it is not a usable path.</summary>
    public string? NormalizedFolder
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Folder))
            {
                return null;
            }
            try
            {
                return Path.TrimEndingDirectorySeparator(Path.GetFullPath(Folder));
            }
            catch
            {
                return null;
            }
        }
    }

    /// <summary>
    /// True when <paramref name="fullPath"/> (already a full path) is strictly
    /// inside the folder, sits directly in it when Recurse is off, and its file
    /// name matches the pattern.
    /// </summary>
    public bool Covers(string fullPath)
    {
        var folder = NormalizedFolder;
        if (folder is null || !fullPath.StartsWith(folder + Path.DirectorySeparatorChar, PathComparison))
        {
            return false;
        }

        if (!Recurse && !string.Equals(Path.GetDirectoryName(fullPath), folder, PathComparison))
        {
            return false;
        }

        return FileSystemName.MatchesSimpleExpression(Pattern, Path.GetFileName(fullPath), ignoreCase: true);
    }
}
