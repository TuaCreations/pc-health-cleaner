using System.Security.Cryptography;

namespace PcHealth.Core.Insights;

/// <summary>A set of files with identical contents. <see cref="Keep"/> is the copy we suggest keeping.</summary>
public sealed record DuplicateGroup(long SizeBytes, string Hash, IReadOnlyList<LargeFile> Files)
{
    /// <summary>The oldest copy (most likely the original); ties go to the shortest path.</summary>
    public LargeFile Keep => Files
        .OrderBy(f => f.LastWriteUtc)
        .ThenBy(f => f.Path.Length)
        .ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
        .First();

    /// <summary>Space freed by removing every copy except one.</summary>
    public long WastedBytes => SizeBytes * (Files.Count - 1);
}

/// <summary>
/// Finds files whose contents are byte-for-byte identical, in three passes so
/// it stays fast: same size, then same fingerprint of the first 64 KB, then
/// same fingerprint of the whole file. File names don't matter.
/// Hidden and system folders (such as AppData) are skipped, because copies
/// there usually belong to programs.
/// </summary>
public static class DuplicateFinder
{
    private const int QuickHashBytes = 64 * 1024;

    public static IReadOnlyList<DuplicateGroup> Find(
        string root,
        long minimumBytes,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden,
        };

        // Pass 1: group by size. A file with a unique size can't have a copy.
        progress?.Report("Listing files...");
        var bySize = new Dictionary<long, List<LargeFile>>();
        try
        {
            foreach (var info in new DirectoryInfo(root).EnumerateFiles("*", options))
            {
                cancellationToken.ThrowIfCancellationRequested();
                long size;
                try { size = info.Length; } catch { continue; }
                if (size < minimumBytes)
                {
                    continue;
                }
                if (!bySize.TryGetValue(size, out var list))
                {
                    bySize[size] = list = [];
                }
                list.Add(new LargeFile(info.FullName, size, info.LastWriteTimeUtc));
            }
        }
        catch (DirectoryNotFoundException)
        {
            return [];
        }

        var candidates = bySize.Values.Where(l => l.Count > 1).ToList();
        var groups = new List<DuplicateGroup>();
        int done = 0;

        foreach (var sameSize in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report($"Comparing contents ({++done:N0} of {candidates.Count:N0} size groups)...");

            // Pass 2: quick fingerprint of the start of each file.
            foreach (var sameStart in GroupByHash(sameSize, f => HashFile(f.Path, QuickHashBytes, cancellationToken)))
            {
                // Pass 3: full fingerprint. Small files were already hashed in full.
                bool alreadyFull = sameStart.Key.Size <= QuickHashBytes;
                var full = alreadyFull
                    ? [new KeyValuePair<(long, string), List<LargeFile>>(sameStart.Key, sameStart.Value)]
                    : GroupByHash(sameStart.Value, f => HashFile(f.Path, long.MaxValue, cancellationToken));

                foreach (var same in full)
                {
                    groups.Add(new DuplicateGroup(same.Key.Size, same.Key.Hash, same.Value));
                }
            }
        }

        return groups.OrderByDescending(g => g.WastedBytes).ToList();
    }

    private static List<KeyValuePair<(long Size, string Hash), List<LargeFile>>> GroupByHash(
        IEnumerable<LargeFile> files, Func<LargeFile, string?> hash)
    {
        var map = new Dictionary<(long, string), List<LargeFile>>();
        foreach (var file in files)
        {
            var h = hash(file);
            if (h is null)
            {
                continue; // unreadable (in use, no permission): leave it out
            }
            var key = (file.SizeBytes, h);
            if (!map.TryGetValue(key, out var list))
            {
                map[key] = list = [];
            }
            list.Add(file);
        }
        return map.Where(kv => kv.Value.Count > 1).ToList();
    }

    internal static string? HashFile(string path, long maxBytes, CancellationToken cancellationToken)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[1 << 16];
            long remaining = maxBytes;
            int read;
            while (remaining > 0 && (read = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining))) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                sha.AppendData(buffer, 0, read);
                remaining -= read;
            }
            return Convert.ToHexString(sha.GetHashAndReset());
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }
}
