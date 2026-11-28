namespace PcHealth.Core;

/// <summary>
/// A cleaner looks for one kind of junk (temp files, browser cache, ...).
/// Cleaners only scan. They never delete anything themselves: removal always
/// goes through <see cref="CleanEngine"/>, which re-checks every item.
/// </summary>
public interface ICleaner
{
    /// <summary>Stable id, used in logs and settings.</summary>
    string Id { get; }

    /// <summary>Name shown to the user.</summary>
    string Name { get; }

    /// <summary>One sentence explaining what this cleaner removes and why it is safe.</summary>
    string Description { get; }

    /// <summary>
    /// Folders this cleaner is allowed to remove files from. The engine refuses
    /// to remove any file outside these folders, whatever the scan returned.
    /// </summary>
    IReadOnlyList<string> AllowedRoots { get; }

    Task<ScanResult> ScanAsync(CancellationToken cancellationToken);
}
