namespace PcHealth.Core.Cleaners;

/// <summary>
/// Installer files Windows Update downloaded and has already used. Windows
/// re-downloads anything it still needs. Files from the last 10 days are kept
/// so an update that is still in progress isn't disturbed.
/// </summary>
public sealed class WindowsUpdateCleaner : FolderCleaner
{
    public WindowsUpdateCleaner(KnownFolders? folders = null, Func<DateTime>? utcNow = null)
        : base(folders ?? KnownFolders.Current, utcNow)
    {
        MinimumAge = TimeSpan.FromDays(10);
    }

    public override string Id => "windows-update";
    public override string Name => "Windows Update leftovers";
    public override string Description =>
        "Update installers Windows downloaded and already applied. Windows downloads again anything it still needs. " +
        "Files from the last 10 days are kept so updates in progress aren't disturbed.";

    protected override IEnumerable<ScanTarget> DiscoverTargets()
    {
        yield return new ScanTarget(
            Path.Combine(Folders.Windows, "SoftwareDistribution", "Download"),
            "Downloaded update files");
        yield return new ScanTarget(
            Path.Combine(Folders.ProgramData, "Microsoft", "Windows", "DeliveryOptimization", "Cache"),
            "Delivery Optimization cache");
    }

    protected override IEnumerable<string> Warnings()
    {
        if (!IsElevated && OperatingSystem.IsWindows())
        {
            yield return AdminWarning("Windows Update files");
        }
    }
}
