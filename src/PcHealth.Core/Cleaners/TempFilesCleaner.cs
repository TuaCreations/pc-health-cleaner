namespace PcHealth.Core.Cleaners;

/// <summary>
/// Finds old files in the user's temp folder and the Windows temp folder.
/// Only files untouched for <see cref="MinimumAge"/> are offered, so anything
/// a running program is still using is left alone.
/// </summary>
public sealed class TempFilesCleaner : ICleaner
{
    private readonly IReadOnlyList<string> _roots;
    private readonly Func<DateTime> _utcNow;

    public TempFilesCleaner()
        : this(DefaultRoots(), () => DateTime.UtcNow)
    {
    }

    internal TempFilesCleaner(IReadOnlyList<string> roots, Func<DateTime> utcNow)
    {
        _roots = roots;
        _utcNow = utcNow;
    }

    public string Id => "temp-files";
    public string Name => "Temporary files";
    public string Description =>
        "Leftover files that programs and Windows wrote to temp folders and never cleaned up. " +
        "Only files older than 2 days are included.";

    public TimeSpan MinimumAge { get; init; } = TimeSpan.FromDays(2);

    public IReadOnlyList<string> AllowedRoots => _roots;

    public static IReadOnlyList<string> DefaultRoots()
    {
        var roots = new List<string> { Path.GetTempPath() };
        var windowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (!string.IsNullOrEmpty(windowsDir))
        {
            roots.Add(Path.Combine(windowsDir, "Temp"));
        }
        return roots
            .Select(r => Path.TrimEndingDirectorySeparator(Path.GetFullPath(r)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public Task<ScanResult> ScanAsync(CancellationToken cancellationToken) =>
        Task.Run(() => Scan(cancellationToken), cancellationToken);

    private ScanResult Scan(CancellationToken cancellationToken)
    {
        var items = new List<ScanItem>();
        var warnings = new List<string>();
        var cutoff = _utcNow() - MinimumAge;

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            // Never follow links or junctions into other parts of the disk.
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System,
        };

        foreach (var root in _roots)
        {
            if (!Directory.Exists(root))
            {
                continue;
            }

            try
            {
                foreach (var path in Directory.EnumerateFiles(root, "*", options))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    FileInfo info;
                    try
                    {
                        info = new FileInfo(path);
                        if (info.LastWriteTimeUtc > cutoff)
                        {
                            continue;
                        }
                    }
                    catch (Exception)
                    {
                        continue;
                    }

                    if (!SafetyGuard.IsSafeToRemove(path, _roots, out _))
                    {
                        continue;
                    }

                    items.Add(new ScanItem(
                        Id,
                        info.FullName,
                        info.Length,
                        info.LastWriteTimeUtc,
                        $"Not changed since {info.LastWriteTime:d}"));
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                warnings.Add($"Could not fully read {root}: {ex.Message}");
            }
        }

        return new ScanResult(Id, Name, items, warnings);
    }
}
