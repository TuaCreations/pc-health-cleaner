namespace PcHealth.Core;

/// <summary>
/// The rules every removal must pass. Kept in one small class so they are easy
/// to read and easy to test.
/// </summary>
public static class SafetyGuard
{
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>Convenience overload: each root allows every file beneath it.</summary>
    public static bool IsSafeToRemove(string path, IEnumerable<string> allowedRoots, out string? reason) =>
        IsSafeToRemove(path, allowedRoots.Select(r => new ScanTarget(r, "")), out reason);

    /// <summary>
    /// True when <paramref name="path"/> is covered by one of the targets
    /// (strictly inside its folder, matching its pattern) and nothing between
    /// the folder and the file is a symbolic link or junction that could point
    /// somewhere else.
    /// </summary>
    public static bool IsSafeToRemove(string path, IEnumerable<ScanTarget> targets, out string? reason)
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

        var target = targets.FirstOrDefault(t => t.Covers(full));
        if (target is null)
        {
            reason = "Outside the folders this cleaner is allowed to touch.";
            return false;
        }

        // Walk from the file up to the target folder. If anything on the way
        // (including the file itself) is a link, the real target could be anywhere.
        var root = target.NormalizedFolder!;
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
            return File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);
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
}
