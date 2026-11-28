namespace PcHealth.Core.Cleaners;

/// <summary>
/// The thumbnail and icon caches File Explorer keeps. Windows rebuilds them as
/// you browse folders. Clearing them also fixes wrong or blank thumbnails.
/// </summary>
public sealed class ThumbnailCacheCleaner : FolderCleaner
{
    public ThumbnailCacheCleaner(KnownFolders? folders = null, Func<DateTime>? utcNow = null)
        : base(folders ?? KnownFolders.Current, utcNow)
    {
    }

    public override string Id => "thumbnail-cache";
    public override string Name => "Thumbnail cache";
    public override string Description =>
        "Picture previews File Explorer saves so folders open faster. Windows rebuilds them as needed, " +
        "and clearing them fixes blank or wrong thumbnails. Explorer keeps some in use, so those are skipped.";

    protected override IEnumerable<ScanTarget> DiscoverTargets()
    {
        var explorer = Path.Combine(Folders.LocalAppData, "Microsoft", "Windows", "Explorer");
        yield return new ScanTarget(explorer, "Thumbnail cache", "thumbcache_*.db", Recurse: false);
        yield return new ScanTarget(explorer, "Icon cache", "iconcache_*.db", Recurse: false);
    }
}
