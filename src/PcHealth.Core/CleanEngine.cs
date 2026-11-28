namespace PcHealth.Core;

/// <summary>
/// Runs the "scan, review, then clean" flow. The engine is the only code that
/// removes files, and before each removal it checks again that:
///   1. the file is inside the cleaner's allowed folders and not behind a link,
///   2. the file still exists, and
///   3. the file has not changed since the user reviewed it.
/// Anything that fails a check is skipped and logged, never forced.
/// </summary>
public sealed class CleanEngine
{
    private readonly IReadOnlyDictionary<string, ICleaner> _cleaners;
    private readonly IFileRemover _remover;
    private readonly ActionLog _log;

    public CleanEngine(IEnumerable<ICleaner> cleaners, IFileRemover remover, ActionLog log)
    {
        _cleaners = cleaners.ToDictionary(c => c.Id);
        _remover = remover;
        _log = log;
    }

    public IEnumerable<ICleaner> Cleaners => _cleaners.Values;

    public async Task<IReadOnlyList<ScanResult>> ScanAsync(
        IEnumerable<string>? cleanerIds = null,
        CancellationToken cancellationToken = default)
    {
        var selected = cleanerIds is null
            ? _cleaners.Values.ToList()
            : cleanerIds.Select(id => _cleaners[id]).ToList();

        var results = new List<ScanResult>();
        foreach (var cleaner in selected)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ScanResult result;
            try
            {
                result = await cleaner.ScanAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                result = new ScanResult(cleaner.Id, cleaner.Name, [], [$"Scan failed: {ex.Message}"]);
            }

            results.Add(result);
            _log.Write("scan", new
            {
                cleaner = cleaner.Id,
                items = result.Items.Count,
                bytes = result.TotalBytes,
                warnings = result.Warnings,
            });
        }
        return results;
    }

    /// <summary>
    /// Removes only the items passed in, which should be exactly the items the
    /// user left selected on the review screen.
    /// </summary>
    public CleanReport Clean(IEnumerable<ScanItem> approvedItems, CancellationToken cancellationToken = default)
    {
        var results = new List<CleanItemResult>();
        foreach (var item in approvedItems)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = CleanOne(item);
            results.Add(result);
            _log.Write("clean", new
            {
                cleaner = item.CleanerId,
                path = item.Path,
                bytes = item.SizeBytes,
                outcome = result.Outcome.ToString(),
                mode = _remover.Mode,
                detail = result.Detail,
            });
        }

        var report = new CleanReport(results);
        _log.Write("clean-summary", new
        {
            removed = report.RemovedCount,
            removedBytes = report.RemovedBytes,
            skipped = report.SkippedCount,
        });
        return report;
    }

    private CleanItemResult CleanOne(ScanItem item)
    {
        if (!_cleaners.TryGetValue(item.CleanerId, out var cleaner))
        {
            return new(item, CleanOutcome.SkippedUnsafe, "Unknown cleaner.");
        }

        if (!SafetyGuard.IsSafeToRemove(item.Path, cleaner.AllowedRoots, out var reason))
        {
            return new(item, CleanOutcome.SkippedUnsafe, reason);
        }

        var info = new FileInfo(item.Path);
        if (!info.Exists)
        {
            return new(item, CleanOutcome.SkippedMissing, "Already gone.");
        }

        if (info.Length != item.SizeBytes || info.LastWriteTimeUtc != item.LastWriteUtc)
        {
            return new(item, CleanOutcome.SkippedChanged, "File changed after the scan, so it was left alone.");
        }

        try
        {
            _remover.Remove(item.Path);
            return new(item, CleanOutcome.Removed);
        }
        catch (IOException ex)
        {
            // Usually "in use by another program", which is normal for temp files.
            return new(item, CleanOutcome.SkippedLocked, ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            return new(item, CleanOutcome.SkippedLocked, ex.Message);
        }
        catch (Exception ex)
        {
            return new(item, CleanOutcome.Failed, ex.Message);
        }
    }
}
