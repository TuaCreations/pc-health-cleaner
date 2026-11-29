using PcHealth.Core;

namespace PcHealth.Core.Tests;

/// <summary>A throwaway folder that is deleted when the test finishes.</summary>
public sealed class TempDir : IDisposable
{
    public TempDir()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "pchealth-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string File(string relative, string contents = "x", DateTime? lastWriteUtc = null)
    {
        // Normalize "a/b" to the platform separator so paths match what Windows returns.
        var full = System.IO.Path.GetFullPath(System.IO.Path.Combine(Path, relative));
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        System.IO.File.WriteAllText(full, contents);
        if (lastWriteUtc is not null)
        {
            System.IO.File.SetLastWriteTimeUtc(full, lastWriteUtc.Value);
        }
        return full;
    }

    /// <summary>
    /// Windows only allows symbolic links with Developer Mode or admin rights.
    /// Returns false (and the test passes trivially) when that is not available.
    /// </summary>
    public static bool TryCreateSymlink(string link, string target)
    {
        try
        {
            Directory.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public void Dispose()
    {
        try { Directory.Delete(Path, recursive: true); } catch { }
    }
}

public sealed class RecordingRemover : IFileRemover
{
    public List<string> Removed { get; } = [];
    public string Mode => "Test";

    public void Remove(string path)
    {
        Removed.Add(path);
        File.Delete(path);
    }
}

public sealed class FixedCleaner(string root, params ScanItem[] items) : ICleaner
{
    public string Id => "fixed";
    public string Name => "Fixed";
    public string Description => "Test cleaner";
    public IReadOnlyList<ScanTarget> Targets { get; } = [new ScanTarget(root, "test")];

    public Task<ScanResult> ScanAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new ScanResult(Id, Name, items, []));
}
