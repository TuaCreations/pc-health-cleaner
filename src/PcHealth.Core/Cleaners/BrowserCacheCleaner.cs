using System.Diagnostics;

namespace PcHealth.Core.Cleaners;

/// <summary>
/// Cached web pages, images and scripts for Chrome, Edge, Brave and Firefox.
/// Only cache folders are touched: never history, passwords, cookies,
/// bookmarks or open tabs. Browsers rebuild the cache as you browse.
/// </summary>
public sealed class BrowserCacheCleaner : FolderCleaner
{
    private static readonly (string Name, string Process, string[] UserDataPath)[] Chromium =
    [
        ("Chrome", "chrome", ["Google", "Chrome", "User Data"]),
        ("Edge", "msedge", ["Microsoft", "Edge", "User Data"]),
        ("Brave", "brave", ["BraveSoftware", "Brave-Browser", "User Data"]),
    ];

    // Folders inside each Chromium profile that hold only disposable cache data.
    private static readonly string[][] ChromiumProfileCaches =
    [
        ["Cache"],
        ["Code Cache"],
        ["GPUCache"],
        ["Service Worker", "CacheStorage"],
    ];

    // Folders directly under "User Data" that are shared caches.
    private static readonly string[] ChromiumSharedCaches = ["ShaderCache", "GrShaderCache", "GraphiteDawnCache"];

    public BrowserCacheCleaner(KnownFolders? folders = null, Func<DateTime>? utcNow = null)
        : base(folders ?? KnownFolders.Current, utcNow)
    {
        // Skip anything written in the last hour so an open browser isn't disturbed.
        MinimumAge = TimeSpan.FromHours(1);
    }

    public override string Id => "browser-cache";
    public override string Name => "Browser caches";
    public override string Description =>
        "Copies of web pages, images and scripts saved by Chrome, Edge, Brave and Firefox. " +
        "History, passwords, cookies and bookmarks are never touched. Sites may load a little slower the first time afterwards.";

    protected override IEnumerable<ScanTarget> DiscoverTargets()
    {
        foreach (var browser in Chromium)
        {
            var userData = Path.Combine([Folders.LocalAppData, .. browser.UserDataPath]);
            if (!Directory.Exists(userData))
            {
                continue;
            }

            foreach (var shared in ChromiumSharedCaches)
            {
                yield return new ScanTarget(Path.Combine(userData, shared), $"{browser.Name} cache");
            }

            foreach (var profile in ChromiumProfiles(userData))
            {
                var label = $"{browser.Name} cache ({Path.GetFileName(profile)})";
                foreach (var cache in ChromiumProfileCaches)
                {
                    yield return new ScanTarget(Path.Combine([profile, .. cache]), label);
                }
            }
        }

        var firefoxProfiles = Path.Combine(Folders.LocalAppData, "Mozilla", "Firefox", "Profiles");
        if (Directory.Exists(firefoxProfiles))
        {
            foreach (var profile in SafeDirectories(firefoxProfiles))
            {
                var label = $"Firefox cache ({Path.GetFileName(profile)})";
                yield return new ScanTarget(Path.Combine(profile, "cache2"), label);
                yield return new ScanTarget(Path.Combine(profile, "startupCache"), label);
                yield return new ScanTarget(Path.Combine(profile, "thumbnails"), label);
            }
        }
    }

    protected override IEnumerable<string> Warnings()
    {
        var open = Chromium.Select(b => (b.Name, b.Process))
            .Append(("Firefox", "firefox"))
            .Where(b => IsRunning(b.Item2))
            .Select(b => b.Item1)
            .ToList();

        if (open.Count > 0)
        {
            yield return $"{string.Join(", ", open)} {(open.Count == 1 ? "is" : "are")} open, so some cache files are in use " +
                         "and will be skipped. Close the browser for a fuller clean.";
        }
    }

    private static IEnumerable<string> ChromiumProfiles(string userData) =>
        SafeDirectories(userData).Where(d =>
        {
            var name = Path.GetFileName(d);
            return name == "Default" || name.StartsWith("Profile ", StringComparison.Ordinal) || name == "Guest Profile";
        });

    private static IEnumerable<string> SafeDirectories(string folder)
    {
        try
        {
            return Directory.EnumerateDirectories(folder)
                .Where(d => !SafetyGuard.IsReparsePoint(d))
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    private static bool IsRunning(string processName)
    {
        try
        {
            var processes = Process.GetProcessesByName(processName);
            foreach (var p in processes)
            {
                p.Dispose();
            }
            return processes.Length > 0;
        }
        catch
        {
            return false;
        }
    }
}
