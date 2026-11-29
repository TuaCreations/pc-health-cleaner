namespace PcHealth.Core.Insights;

public sealed record LargeFile(string Path, long SizeBytes, DateTime LastWriteUtc);

/// <summary>
/// Finds the biggest files under a folder. Read-only: it never removes
/// anything, it just shows where the space went.
/// </summary>
public static class LargeFileFinder
{
    public static IReadOnlyList<LargeFile> Find(
        string root,
        long minimumBytes,
        int maxResults,
        CancellationToken cancellationToken = default)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System,
        };

        // Keep only the top results as we go, so huge drives don't use lots of memory.
        var top = new PriorityQueue<LargeFile, long>();
        try
        {
            foreach (var info in new DirectoryInfo(root).EnumerateFiles("*", options))
            {
                cancellationToken.ThrowIfCancellationRequested();
                long size;
                try
                {
                    size = info.Length;
                }
                catch
                {
                    continue;
                }
                if (size < minimumBytes)
                {
                    continue;
                }

                top.Enqueue(new LargeFile(info.FullName, size, info.LastWriteTimeUtc), size);
                if (top.Count > maxResults)
                {
                    top.Dequeue();
                }
            }
        }
        catch (DirectoryNotFoundException)
        {
            return [];
        }

        var results = new List<LargeFile>(top.Count);
        while (top.Count > 0)
        {
            results.Add(top.Dequeue());
        }
        results.Reverse();
        return results;
    }
}
