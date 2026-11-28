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
    /// The exact folders and file patterns this cleaner may remove from. The
    /// engine refuses any file these do not cover, whatever the scan returned.
    /// </summary>
    IReadOnlyList<ScanTarget> Targets { get; }

    Task<ScanResult> ScanAsync(CancellationToken cancellationToken);
}
