namespace PcHealth.Core.Cleaners;

/// <summary>
/// Shared scanning for cleaners that remove files from known folders. A
/// subclass lists its targets; this class walks them without following links,
/// skips files that are too new, and reports what it found.
/// </summary>
public abstract class FolderCleaner : ICleaner
{
    private readonly Func<DateTime> _utcNow;
    private IReadOnlyList<ScanTarget> _targets = [];

    protected FolderCleaner(KnownFolders folders, Func<DateTime>? utcNow = null)
    {
        Folders = folders;
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
    }

    protected KnownFolders Folders { get; }

    public abstract string Id { get; }
    public abstract string Name { get; }
    public abstract string Description { get; }

    /// <summary>Files changed more recently than this are left alone.</summary>
    public TimeSpan MinimumAge { get; init; }

    /// <summary>
    /// The targets found by the last scan. Empty before the first scan, so
    /// nothing can be removed without scanning first.
    /// </summary>
    public IReadOnlyList<ScanTarget> Targets => _targets;

    /// <summary>Works out the folders to look in. Called at the start of every scan.</summary>
    protected abstract IEnumerable<ScanTarget> DiscoverTargets();

    /// <summary>Extra notes for the user, e.g. "Chrome is open, so some files are in use."</summary>
    protected virtual IEnumerable<string> Warnings() => [];

    public Task<ScanResult> ScanAsync(CancellationToken cancellationToken) =>
        Task.Run(() => Scan(cancellationToken), cancellationToken);

    private ScanResult Scan(CancellationToken cancellationToken)
    {
        var targets = DiscoverTargets()
            .Where(t => t.NormalizedFolder is not null && Directory.Exists(t.NormalizedFolder))
            .ToList();
        _targets = targets;

        var items = new List<ScanItem>();
        var warnings = Warnings().ToList();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var cutoff = _utcNow() - MinimumAge;

        foreach (var target in targets)
        {
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = target.Recurse,
                IgnoreInaccessible = true,
                // Never follow links or junctions into other parts of the disk,
                // and never touch files Windows marks as system files.
                AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System,
            };

            try
            {
                foreach (var path in Directory.EnumerateFiles(target.NormalizedFolder!, target.Pattern, options))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!seen.Add(path))
                    {
                        continue;
                    }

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

                    if (!SafetyGuard.IsSafeToRemove(path, targets, out _))
                    {
                        continue;
                    }

                    items.Add(new ScanItem(Id, info.FullName, info.Length, info.LastWriteTimeUtc, target.Label));
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                warnings.Add($"Could not fully read {target.Folder}: {ex.Message}");
            }
        }

        return new ScanResult(Id, Name, items, warnings);
    }

    protected static string AdminWarning(string what) =>
        $"{what} need administrator rights. Use \"Restart as administrator\" to include them.";

    protected static bool IsElevated => Environment.IsPrivilegedProcess;
}
