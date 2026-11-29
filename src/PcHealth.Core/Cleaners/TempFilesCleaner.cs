namespace PcHealth.Core.Cleaners;

/// <summary>
/// Old files in the user's temp folder and the Windows temp folder. Only files
/// untouched for 2 days are offered, so anything a running program is still
/// using is left alone.
/// </summary>
public sealed class TempFilesCleaner : FolderCleaner
{
    public TempFilesCleaner(KnownFolders? folders = null, Func<DateTime>? utcNow = null)
        : base(folders ?? KnownFolders.Current, utcNow)
    {
        MinimumAge = TimeSpan.FromDays(2);
    }

    public override string Id => "temp-files";
    public override string Name => "Temporary files";
    public override string Description =>
        "Leftover files that programs and Windows wrote to temp folders and never cleaned up. " +
        "Only files older than 2 days are included.";

    protected override IEnumerable<ScanTarget> DiscoverTargets()
    {
        yield return new ScanTarget(Folders.UserTemp, "Your temp folder");
        yield return new ScanTarget(Path.Combine(Folders.Windows, "Temp"), "Windows temp folder");
    }

    protected override IEnumerable<string> Warnings()
    {
        if (!IsElevated && OperatingSystem.IsWindows())
        {
            yield return AdminWarning("Most files in the Windows temp folder");
        }
    }
}
