namespace PcHealth.Core;

/// <summary>
/// How a file actually gets removed. The Windows app uses the Recycle Bin;
/// tests use a fake.
/// </summary>
public interface IFileRemover
{
    /// <summary>Short label for logs, e.g. "RecycleBin" or "Permanent".</summary>
    string Mode { get; }

    void Remove(string path);
}

/// <summary>Deletes for good. Only used when the user turns off the Recycle Bin option.</summary>
public sealed class PermanentFileRemover : IFileRemover
{
    public string Mode => "Permanent";

    public void Remove(string path) => File.Delete(path);
}
