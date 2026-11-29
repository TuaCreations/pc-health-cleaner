using PcHealth.Core.Insights;

namespace PcHealth.Core.Cleaners;

/// <summary>
/// Lets duplicate removal go through <see cref="CleanEngine"/>, so it gets the
/// same re-checks, Recycle Bin and log as every other cleaner. The engine may
/// only remove files inside the folder that was searched.
/// </summary>
public sealed class DuplicateFilesCleaner : ICleaner
{
    private IReadOnlyList<ScanTarget> _targets = [];

    public string Id => "duplicates";
    public string Name => "Duplicate files";
    public string Description => "Extra copies of files with exactly the same contents.";
    public IReadOnlyList<ScanTarget> Targets => _targets;

    public IReadOnlyList<DuplicateGroup> Groups { get; private set; } = [];

    public string Folder { get; set; } = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public long MinimumBytes { get; set; } = 1024 * 1024;
    public IProgress<string>? Progress { get; set; }

    public Task<ScanResult> ScanAsync(CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            var folder = Folder;
            _targets = [new ScanTarget(folder, "Duplicate")];
            Groups = DuplicateFinder.Find(folder, MinimumBytes, Progress, cancellationToken);

            // Every copy except the suggested keeper, so the result lists what could be removed.
            var items = Groups
                .SelectMany(g => g.Files.Where(f => f != g.Keep))
                .Select(f => new ScanItem(Id, f.Path, f.SizeBytes, f.LastWriteUtc, "Duplicate"))
                .ToList();
            return new ScanResult(Id, Name, items, []);
        }, cancellationToken);

    /// <summary>
    /// True when the chosen removals leave at least one copy of every group.
    /// The app checks this before cleaning, so you can never lose the last copy.
    /// </summary>
    public static bool KeepsOneOfEach(IEnumerable<DuplicateGroup> groups, IReadOnlySet<string> pathsToRemove) =>
        groups.All(g => g.Files.Any(f => !pathsToRemove.Contains(f.Path)));
}
