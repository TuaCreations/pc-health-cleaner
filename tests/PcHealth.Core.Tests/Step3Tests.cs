using PcHealth.Core.Health;
using PcHealth.Core.Insights;
using PcHealth.Core.Startup;

namespace PcHealth.Core.Tests;

public class HealthRuleTests
{
    private const long GB = 1024L * 1024 * 1024;

    [Theory]
    [InlineData(500, 200, HealthStatus.Good)]
    [InlineData(500, 50, HealthStatus.Warning)]     // 10%
    [InlineData(500, 4, HealthStatus.Problem)]      // under 5 GB
    [InlineData(2000, 90, HealthStatus.Problem)]    // 4.5%
    [InlineData(100, 14, HealthStatus.Warning)]     // 14%, under 15 GB
    public void Drive_space_thresholds(long totalGb, long freeGb, HealthStatus expected) =>
        Assert.Equal(expected, HealthRules.DriveSpace("C:", totalGb * GB, freeGb * GB).Status);

    [Theory]
    [InlineData(0, HealthStatus.Good)]
    [InlineData(1, HealthStatus.Warning)]
    [InlineData(2, HealthStatus.Problem)]
    [InlineData(null, HealthStatus.Info)]
    public void Drive_health_maps_windows_status(int? status, HealthStatus expected) =>
        Assert.Equal(expected, HealthRules.DriveHealth("Disk 0", status, "SSD").Status);

    [Theory]
    [InlineData("Balanced", HealthStatus.Good)]
    [InlineData("High performance", HealthStatus.Good)]
    [InlineData("Power saver", HealthStatus.Warning)]
    [InlineData(null, HealthStatus.Info)]
    public void Power_plan(string? plan, HealthStatus expected) =>
        Assert.Equal(expected, HealthRules.PowerPlan(plan).Status);

    [Theory]
    [InlineData(3, HealthStatus.Good)]
    [InlineData(31, HealthStatus.Warning)]
    [InlineData(60, HealthStatus.Problem)]
    public void Windows_update_age(int daysAgo, HealthStatus expected)
    {
        var today = new DateTime(2026, 11, 28);
        Assert.Equal(expected, HealthRules.WindowsUpdate(today.AddDays(-daysAgo), today).Status);
    }

    [Fact]
    public void Uptime_warns_after_two_weeks()
    {
        Assert.Equal(HealthStatus.Good, HealthRules.Uptime(TimeSpan.FromDays(3)).Status);
        Assert.Equal(HealthStatus.Warning, HealthRules.Uptime(TimeSpan.FromDays(20)).Status);
    }

    [Theory]
    [InlineData(50, HealthStatus.Good)]
    [InlineData(85, HealthStatus.Warning)]
    [InlineData(95, HealthStatus.Problem)]
    public void Memory_thresholds(int percent, HealthStatus expected) =>
        Assert.Equal(expected, HealthRules.Memory(percent, 16 * GB).Status);

    [Fact]
    public void Parses_powercfg_output()
    {
        const string output = "Power Scheme GUID: 381b4222-f694-41f0-9685-ff5bb260df2e  (Balanced)\r\n";
        Assert.Equal("Balanced", PowerCfg.ParseActiveScheme(output));
        Assert.Null(PowerCfg.ParseActiveScheme("garbage"));
    }
}

public class StartupApprovalTests
{
    [Fact]
    public void Missing_value_means_enabled() => Assert.True(StartupApproval.IsEnabled(null));

    [Theory]
    [InlineData((byte)0x02, true)]
    [InlineData((byte)0x06, true)]
    [InlineData((byte)0x03, false)]
    [InlineData((byte)0x07, false)]
    public void Reads_task_manager_flag(byte first, bool enabled) =>
        Assert.Equal(enabled, StartupApproval.IsEnabled([first, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]));

    [Fact]
    public void Round_trips_enable_and_disable()
    {
        var now = new DateTime(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);
        var disabled = StartupApproval.DisabledValue(now);
        Assert.False(StartupApproval.IsEnabled(disabled));
        Assert.Equal(now, DateTime.FromFileTimeUtc(BitConverter.ToInt64(disabled, 4)));
        Assert.True(StartupApproval.IsEnabled(StartupApproval.EnabledValue()));
    }

    [Theory]
    [InlineData("\"C:\\Program Files\\App\\app.exe\" --minimized", "C:\\Program Files\\App\\app.exe")]
    [InlineData("C:\\Tools\\tool.exe /background", "C:\\Tools\\tool.exe")]
    [InlineData("C:\\Program Files\\Some App\\run.exe -silent", "C:\\Program Files\\Some App\\run.exe")]
    [InlineData("rundll32.dll,Entry", "rundll32.dll,Entry")]
    [InlineData("", null)]
    public void Extracts_executable_path(string command, string? expected) =>
        Assert.Equal(expected, StartupApproval.ExecutablePath(command));
}

public class InsightTests
{
    [Fact]
    public void Large_file_finder_returns_biggest_first_and_respects_limits()
    {
        using var dir = new TempDir();
        dir.File("small.txt", new string('a', 10));
        dir.File("a/medium.bin", new string('b', 2_000));
        dir.File("b/c/big.bin", new string('c', 5_000));
        dir.File("huge.bin", new string('d', 9_000));

        var results = LargeFileFinder.Find(dir.Path, minimumBytes: 1_000, maxResults: 2);

        Assert.Equal(["huge.bin", "big.bin"], results.Select(r => Path.GetFileName(r.Path)));
    }

    [Fact]
    public void Process_usage_groups_by_name_and_scales_cpu()
    {
        var samples = new[]
        {
            ("chrome", TimeSpan.FromMilliseconds(500), 100L),
            ("Chrome", TimeSpan.FromMilliseconds(500), 200L),
            ("notepad", TimeSpan.Zero, 50L),
        };

        var usage = ProcessUsage.Group(samples, TimeSpan.FromSeconds(1), processorCount: 4);

        var chrome = usage.Single(u => u.Name.Equals("chrome", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(2, chrome.Instances);
        Assert.Equal(25.0, chrome.CpuPercent);   // 1 second of CPU over 1 second x 4 cores
        Assert.Equal(300L, chrome.MemoryBytes);
    }
}

public class HealthReportTests
{
    [Fact]
    public void Report_lists_checks_problems_first_and_escapes_text()
    {
        var html = PcHealth.Core.Health.HealthReport.BuildHtml(
            "MOM-<PC>",
            "Windows 11",
            new DateTime(2026, 11, 28, 18, 0, 0),
            [
                HealthRules.Uptime(TimeSpan.FromDays(1)),
                HealthRules.DriveSpace("C:", 100L << 30, 2L << 30),
            ],
            [new AppUsage("chrome", 12, 3.5, 2L << 30)],
            ["OneDrive", "Steam & Co"],
            "1.0.0");

        Assert.Contains("MOM-&lt;PC&gt;", html);
        Assert.DoesNotContain("MOM-<PC>", html);
        Assert.Contains("Steam &amp; Co", html);
        Assert.Contains("1 problem to fix", html);
        Assert.True(html.IndexOf("Free space on C:", StringComparison.Ordinal) < html.IndexOf("Time since restart", StringComparison.Ordinal));
        Assert.Contains("chrome (12)", html);
    }
}
