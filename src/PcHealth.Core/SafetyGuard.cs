namespace PcHealth.Core;

/// <summary>
/// The rules every removal must pass. Kept in one small class so they are easy
/// to read and easy to test.
/// </summary>
public static class SafetyGuard
{
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>
    /// True when <paramref name="path"/> is strictly inside one of the allowed
    /// roots (never the root itself) and no folder on the way is a symbolic
    /// link or junction that could point somewhere else.
    /// </summary>
    public static bool IsSafeToRemove(string path, IEnumerable<string> allowedRoots, out string? reason)
    {
        string full;
        try
        {
            full = Path.GetFullPath(path);
        }
        catch (Exception ex)
        {
            reason = $"Invalid path: {ex.Message}";
            return false;
        }

        string? root = allowedRoots
            .Select(Normalize)
            .Where(r => r is not null)
            .FirstOrDefault(r => full.StartsWith(r! + Path.DirectorySeparatorChar, PathComparison));

        if (root is null)
        {
            reason = "Outside the folders this cleaner is allowed to touch.";
            return false;
        }

        // Walk from the file up to the root. If anything on the way (including
        // the file itself) is a link, the real target could be anywhere.
        string? current = full;
        while (current is not null && !string.Equals(current, root, PathComparison))
        {
            if (IsReparsePoint(current))
            {
                reason = "Path goes through a link or junction.";
                return false;
            }
            current = Path.GetDirectoryName(current);
        }

        reason = null;
        return true;
    }

    internal static bool IsReparsePoint(string path)
    {
        try
        {
            var attributes = File.GetAttributes(path);
            return attributes.HasFlag(FileAttributes.ReparsePoint);
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }
    }

    private static string? Normalize(string root)
    {
        if (string.IsNullOrWhiteSpace(root))
        {
            return null;
        }
        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        }
        catch
        {
            return null;
        }
    }
}
