using System.Diagnostics;
using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;

namespace PcHealth.App;

/// <summary>Reads system facts from Windows for the Health page. Every call is read-only.</summary>
public static class SystemInfo
{
    public static (int PercentInUse, long TotalBytes) Memory()
    {
        var status = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        return GlobalMemoryStatusEx(ref status) ? ((int)status.dwMemoryLoad, (long)status.ullTotalPhys) : (0, 0);
    }

    public static TimeSpan Uptime() => TimeSpan.FromMilliseconds(Environment.TickCount64);

    /// <summary>Physical disks with the health Windows reports for them.</summary>
    public static IReadOnlyList<(string Name, int? Health, string? MediaType)> PhysicalDisks()
    {
        var disks = new List<(string, int?, string?)>();
        try
        {
            using var searcher = new ManagementObjectSearcher(
                @"root\Microsoft\Windows\Storage",
                "SELECT FriendlyName, HealthStatus, MediaType FROM MSFT_PhysicalDisk");
            foreach (ManagementObject disk in searcher.Get())
            {
                using (disk)
                {
                    var name = disk["FriendlyName"]?.ToString() ?? "Disk";
                    int? health = disk["HealthStatus"] is ushort h && h <= 2 ? h : null;
                    string? media = disk["MediaType"] is ushort m
                        ? m switch { 3 => "HDD", 4 => "SSD", 5 => "SCM", _ => null }
                        : null;
                    disks.Add((name, health, media));
                }
            }
        }
        catch
        {
            // Storage WMI isn't available on every edition; the check shows "not reported".
        }
        return disks;
    }

    /// <summary>When the most recent Windows update was installed, if Windows says.</summary>
    public static DateTime? LastUpdateInstalled()
    {
        DateTime? latest = null;
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT InstalledOn FROM Win32_QuickFixEngineering");
            foreach (ManagementObject fix in searcher.Get())
            {
                using (fix)
                {
                    var text = fix["InstalledOn"]?.ToString();
                    if (TryParseDate(text, out var date) && (latest is null || date > latest))
                    {
                        latest = date;
                    }
                }
            }
        }
        catch
        {
        }
        return latest;
    }

    public static string? ActivePowerPlan()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("powercfg", "/getactivescheme")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            if (process is null)
            {
                return null;
            }
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit(5000);
            return Core.Health.PowerCfg.ParseActiveScheme(output);
        }
        catch
        {
            return null;
        }
    }

    public static void OpenUri(string uri) =>
        Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });

    public static void ShowInExplorer(string path) =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });

    private static bool TryParseDate(string? text, out DateTime date)
    {
        date = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }
        // Windows stores this as M/d/yyyy regardless of language, but older entries vary.
        return DateTime.TryParseExact(text, ["M/d/yyyy", "MM/dd/yyyy", "yyyyMMdd"], CultureInfo.InvariantCulture,
                   DateTimeStyles.None, out date)
               || DateTime.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.None, out date);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);
}
