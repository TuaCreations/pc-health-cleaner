using System.Text.Json;

namespace PcHealth.Core;

/// <summary>
/// Writes one JSON line per action to a daily log file, so there is always a
/// record of what was removed, what was skipped and why.
/// </summary>
public sealed class ActionLog
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };
    private readonly object _gate = new();

    public ActionLog(string directory)
    {
        Directory = directory;
    }

    public string Directory { get; }

    public static string DefaultDirectory =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PcHealthCleaner",
            "logs");

    public string CurrentFile => Path.Combine(Directory, $"{DateTime.Now:yyyy-MM-dd}.log");

    public void Write(string action, object details)
    {
        var line = JsonSerializer.Serialize(new
        {
            time = DateTimeOffset.Now,
            action,
            details,
        }, JsonOptions);

        lock (_gate)
        {
            System.IO.Directory.CreateDirectory(Directory);
            File.AppendAllText(CurrentFile, line + Environment.NewLine);
        }
    }
}
