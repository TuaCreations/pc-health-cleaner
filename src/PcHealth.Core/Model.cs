namespace PcHealth.Core;

/// <summary>
/// One file that a cleaner found and proposes to remove. Nothing is removed
/// until the user has seen this item and left it selected.
/// </summary>
public sealed record ScanItem(
    string CleanerId,
    string Path,
    long SizeBytes,
    DateTime LastWriteUtc,
    string Reason);

/// <summary>Everything one cleaner found during a scan.</summary>
public sealed record ScanResult(
    string CleanerId,
    string CleanerName,
    IReadOnlyList<ScanItem> Items,
    IReadOnlyList<string> Warnings)
{
    public long TotalBytes => Items.Sum(i => i.SizeBytes);
}

public enum CleanOutcome
{
    Removed,
    SkippedChanged,
    SkippedMissing,
    SkippedUnsafe,
    SkippedLocked,
    Failed,
}

public sealed record CleanItemResult(ScanItem Item, CleanOutcome Outcome, string? Detail = null);

public sealed record CleanReport(IReadOnlyList<CleanItemResult> Results)
{
    public int RemovedCount => Results.Count(r => r.Outcome == CleanOutcome.Removed);
    public long RemovedBytes => Results.Where(r => r.Outcome == CleanOutcome.Removed).Sum(r => r.Item.SizeBytes);
    public int SkippedCount => Results.Count(r => r.Outcome != CleanOutcome.Removed);
}
