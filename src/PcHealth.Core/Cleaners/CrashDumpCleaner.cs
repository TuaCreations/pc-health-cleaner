namespace PcHealth.Core.Cleaners;

/// <summary>
/// Memory dumps and error reports Windows saves when a program or the whole
/// system crashes. They're only useful to developers debugging that crash,
/// and a full system dump can be several gigabytes.
/// </summary>
public sealed class CrashDumpCleaner : FolderCleaner
{
    public CrashDumpCleaner(KnownFolders? folders = null, Func<DateTime>? utcNow = null)
        : base(folders ?? KnownFolders.Current, utcNow)
    {
        // Keep a fresh crash around for a day in case someone wants to look at it.
        MinimumAge = TimeSpan.FromDays(1);
    }

    public override string Id => "crash-dumps";
    public override string Name => "Crash dumps and error reports";
    public override string Description =>
        "Snapshots Windows saves when a program or the system crashes, plus queued error reports. " +
        "They're only used for debugging. Reports from the last day are kept.";

    protected override IEnumerable<ScanTarget> DiscoverTargets()
    {
        yield return new ScanTarget(Path.Combine(Folders.LocalAppData, "CrashDumps"), "Program crash dumps", "*.dmp");
        yield return new ScanTarget(Path.Combine(Folders.Windows, "Minidump"), "System crash dumps", "*.dmp");
        // Exactly one file, not the whole Windows folder.
        yield return new ScanTarget(Folders.Windows, "Full system crash dump", "MEMORY.DMP", Recurse: false);

        foreach (var root in new[] { Folders.LocalAppData, Folders.ProgramData })
        {
            var wer = Path.Combine(root, "Microsoft", "Windows", "WER");
            yield return new ScanTarget(Path.Combine(wer, "ReportArchive"), "Old error reports");
            yield return new ScanTarget(Path.Combine(wer, "ReportQueue"), "Queued error reports");
            yield return new ScanTarget(Path.Combine(wer, "Temp"), "Error report temp files");
        }
    }

    protected override IEnumerable<string> Warnings()
    {
        if (!IsElevated && OperatingSystem.IsWindows())
        {
            yield return AdminWarning("System crash dumps and shared error reports");
        }
    }
}
