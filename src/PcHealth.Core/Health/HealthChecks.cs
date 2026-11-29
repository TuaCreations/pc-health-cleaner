namespace PcHealth.Core.Health;

public enum HealthStatus
{
    Good,
    Info,
    Warning,
    Problem,
}

/// <summary>
/// One line on the Health page: what was checked, how it looks, and, when
/// there's something to do, a button that opens the right Windows setting.
/// </summary>
public sealed record HealthCheckResult(
    string Title,
    HealthStatus Status,
    string Summary,
    string? Advice = null,
    string? ActionLabel = null,
    string? ActionUri = null);

/// <summary>
/// The rules that turn raw numbers into Good / Warning / Problem. Pure
/// functions, so every threshold is covered by tests.
/// </summary>
public static class HealthRules
{
    private const long GB = 1024L * 1024 * 1024;

    public static HealthCheckResult DriveSpace(string drive, long totalBytes, long freeBytes)
    {
        double percentFree = totalBytes > 0 ? 100.0 * freeBytes / totalBytes : 0;
        var summary = $"{FormatBytes(freeBytes)} free of {FormatBytes(totalBytes)} ({percentFree:0}%)";
        var title = $"Free space on {drive}";

        if (percentFree < 5 || freeBytes < 5 * GB)
        {
            return new(title, HealthStatus.Problem, summary,
                "Windows slows down and updates can fail when a drive is this full. Run a cleanup, then check Large files.",
                "Storage settings", "ms-settings:storagesense");
        }
        if (percentFree < 15 || freeBytes < 15 * GB)
        {
            return new(title, HealthStatus.Warning, summary,
                "Getting full. Keeping 15% free helps Windows run smoothly.",
                "Storage settings", "ms-settings:storagesense");
        }
        return new(title, HealthStatus.Good, summary);
    }

    /// <summary><paramref name="healthStatus"/> is the Windows storage health value: 0 healthy, 1 warning, 2 unhealthy.</summary>
    public static HealthCheckResult DriveHealth(string diskName, int? healthStatus, string? mediaType)
    {
        var title = $"Drive health: {diskName}";
        var kind = string.IsNullOrEmpty(mediaType) ? "" : $" ({mediaType})";
        return healthStatus switch
        {
            0 => new(title, HealthStatus.Good, $"Healthy{kind}"),
            1 => new(title, HealthStatus.Warning, $"Windows reports a warning{kind}",
                "The drive is reporting early signs of trouble. Back up anything important soon."),
            2 => new(title, HealthStatus.Problem, $"Windows reports this drive as unhealthy{kind}",
                "Back up your files now and plan to replace this drive."),
            _ => new(title, HealthStatus.Info, $"Health not reported{kind}"),
        };
    }

    public static HealthCheckResult PowerPlan(string? planName)
    {
        const string title = "Power plan";
        if (string.IsNullOrWhiteSpace(planName))
        {
            return new(title, HealthStatus.Info, "Couldn't read the power plan", null, "Power settings", "ms-settings:powersleep");
        }
        if (planName.Contains("saver", StringComparison.OrdinalIgnoreCase))
        {
            return new(title, HealthStatus.Warning, planName,
                "Power saver slows the processor down. On a desktop, Balanced is usually the better choice.",
                "Power settings", "ms-settings:powersleep");
        }
        return new(title, HealthStatus.Good, planName);
    }

    public static HealthCheckResult WindowsUpdate(DateTime? lastInstalled, DateTime today)
    {
        const string title = "Windows Update";
        if (lastInstalled is null)
        {
            return new(title, HealthStatus.Info, "Couldn't find when the last update was installed",
                null, "Open Windows Update", "ms-settings:windowsupdate");
        }

        int days = (int)(today.Date - lastInstalled.Value.Date).TotalDays;
        var summary = days == 0 ? "Last update installed today" : $"Last update installed {days} day{(days == 1 ? "" : "s")} ago";
        if (days > 45)
        {
            return new(title, HealthStatus.Problem, summary,
                "Updates fix security holes and bugs. Check that Windows Update isn't stuck or paused.",
                "Open Windows Update", "ms-settings:windowsupdate");
        }
        if (days > 30)
        {
            return new(title, HealthStatus.Warning, summary,
                "It's been a while. Check for updates.",
                "Open Windows Update", "ms-settings:windowsupdate");
        }
        return new(title, HealthStatus.Good, summary);
    }

    public static HealthCheckResult Uptime(TimeSpan uptime)
    {
        const string title = "Time since restart";
        int days = (int)uptime.TotalDays;
        var summary = days == 0 ? $"{(int)uptime.TotalHours} hours" : $"{days} day{(days == 1 ? "" : "s")}";
        if (days >= 14)
        {
            return new(title, HealthStatus.Warning, summary,
                "A restart finishes installing updates and clears out memory leaks. " +
                "Note: Shut down with Fast Startup on doesn't count as a restart.");
        }
        return new(title, HealthStatus.Good, summary);
    }

    public static HealthCheckResult Memory(int percentInUse, long totalBytes)
    {
        const string title = "Memory in use";
        var summary = $"{percentInUse}% of {FormatBytes(totalBytes)}";
        if (percentInUse >= 90)
        {
            return new(title, HealthStatus.Problem, summary,
                "Windows is running out of memory, which makes everything slow. See what's using it below, and close what you don't need.");
        }
        if (percentInUse >= 80)
        {
            return new(title, HealthStatus.Warning, summary, "Memory is getting tight. See what's using it below.");
        }
        return new(title, HealthStatus.Good, summary);
    }

    public static HealthCheckResult StartupPrograms(int enabledCount)
    {
        const string title = "Startup programs";
        var summary = $"{enabledCount} start with Windows";
        if (enabledCount > 15)
        {
            return new(title, HealthStatus.Warning, summary,
                "Lots of programs starting at sign-in slows down boot. Review them on the Startup tab.");
        }
        return new(title, HealthStatus.Good, summary);
    }

    public static string FormatBytes(long bytes)
    {
        string[] units = ["bytes", "KB", "MB", "GB", "TB"];
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return unit == 0 ? $"{bytes:N0} bytes" : $"{value:0.#} {units[unit]}";
    }
}
