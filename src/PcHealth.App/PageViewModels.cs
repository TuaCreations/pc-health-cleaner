using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using PcHealth.Core;
using PcHealth.Core.Health;
using PcHealth.Core.Insights;

namespace PcHealth.App;

/// <summary>The window: a row of tabs and the page that's open.</summary>
public sealed class ShellViewModel : ObservableObject
{
    private object _currentPage;

    public ShellViewModel()
    {
        var log = new ActionLog(ActionLog.DefaultDirectory);
        var startup = new StartupService(log);
        Cleanup = new CleanupViewModel();
        Startup = new StartupViewModel(startup);
        Health = new HealthViewModel(startup);
        LargeFiles = new LargeFilesViewModel();
        Duplicates = new DuplicatesViewModel();
        Pages = [new("Cleanup", Cleanup), new("Startup", Startup), new("Health", Health), new("Large files", LargeFiles), new("Duplicates", Duplicates)];
        _currentPage = Pages[0];
    }

    public CleanupViewModel Cleanup { get; }
    public StartupViewModel Startup { get; }
    public HealthViewModel Health { get; }
    public LargeFilesViewModel LargeFiles { get; }
    public DuplicatesViewModel Duplicates { get; }

    public IReadOnlyList<PageTab> Pages { get; }

    public object CurrentPage
    {
        get => _currentPage;
        set
        {
            if (Set(ref _currentPage, value) && value is PageTab tab && tab.Page is IAutoLoad auto)
            {
                auto.LoadOnce();
            }
        }
    }

    public string ModeLabel => WindowsShell.IsElevated ? "ADMIN" : "STANDARD";
}

public sealed record PageTab(string Title, object Page);

/// <summary>Pages that fill themselves in the first time they're opened.</summary>
public interface IAutoLoad
{
    void LoadOnce();
}

// ---------------------------------------------------------------- Startup

public sealed class StartupItemViewModel : ObservableObject
{
    private readonly StartupService _service;
    private readonly Action<string> _report;
    private StartupEntry _entry;

    public StartupItemViewModel(StartupEntry entry, StartupService service, Action<string> report)
    {
        _entry = entry;
        _service = service;
        _report = report;
    }

    public string Name => _entry.Name;
    public string Publisher => _entry.Publisher ?? "Unknown publisher";
    public string Location => _entry.Location;
    public string Command => _entry.Command;
    public bool NeedsAdmin => _entry.NeedsAdmin && !WindowsShell.IsElevated;

    public bool IsEnabled
    {
        get => _entry.IsEnabled;
        set
        {
            if (value == _entry.IsEnabled)
            {
                return;
            }
            try
            {
                _service.SetEnabled(_entry, value);
                _entry = _entry with { IsEnabled = value };
                _report(value ? $"{Name} will start with Windows again." : $"{Name} won't start with Windows anymore. You can turn it back on any time.");
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
            {
                _report($"Changing {Name} needs administrator rights. Use Restart as admin on the Cleanup tab.");
            }
            catch (Exception ex)
            {
                _report($"Couldn't change {Name}: {ex.Message}");
            }
            Raise();
            Raise(nameof(StateLabel));
        }
    }

    public string StateLabel => IsEnabled ? "ON" : "OFF";
}

public sealed class StartupViewModel : ObservableObject, IAutoLoad
{
    private readonly StartupService _service;
    private string _status = "";
    private bool _loaded;

    public StartupViewModel(StartupService service)
    {
        _service = service;
        RefreshCommand = new RelayCommand(() => { Load(); return Task.CompletedTask; });
    }

    public ObservableCollection<StartupItemViewModel> Items { get; } = [];
    public ICommand RefreshCommand { get; }

    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    public string Summary => $"{Items.Count(i => i.IsEnabled)} on · {Items.Count(i => !i.IsEnabled)} off";

    public void LoadOnce()
    {
        if (!_loaded)
        {
            Load();
        }
    }

    private void Load()
    {
        _loaded = true;
        Items.Clear();
        foreach (var entry in _service.List())
        {
            var item = new StartupItemViewModel(entry, _service, msg => Status = msg);
            item.PropertyChanged += (_, _) => Raise(nameof(Summary));
            Items.Add(item);
        }
        Raise(nameof(Summary));
        Status = Items.Count == 0
            ? "No startup programs found."
            : "Turn off anything you don't need the moment you sign in. Nothing is uninstalled, and you can turn it back on any time.";
    }
}

// ---------------------------------------------------------------- Health

public sealed class HealthItemViewModel(HealthCheckResult result)
{
    public HealthCheckResult Result { get; } = result;
    public string Title => Result.Title;
    public string Summary => Result.Summary;
    public string? Advice => Result.Advice;
    public bool HasAdvice => !string.IsNullOrEmpty(Result.Advice);
    public HealthStatus Status => Result.Status;
    public string StatusLabel => Result.Status switch
    {
        HealthStatus.Good => "GOOD",
        HealthStatus.Warning => "CHECK",
        HealthStatus.Problem => "FIX",
        _ => "INFO",
    };
    public bool HasAction => Result.ActionUri is not null;
    public string? ActionLabel => Result.ActionLabel;
    public ICommand ActionCommand => new RelayCommand(() =>
    {
        if (Result.ActionUri is not null)
        {
            SystemInfo.OpenUri(Result.ActionUri);
        }
        return Task.CompletedTask;
    });
}

public sealed class AppUsageViewModel(AppUsage usage)
{
    public string Name => usage.Instances > 1 ? $"{usage.Name} ({usage.Instances})" : usage.Name;
    public string Cpu => $"{usage.CpuPercent:0.0}%";
    public string Memory => HealthRules.FormatBytes(usage.MemoryBytes);
    public double CpuPercent => usage.CpuPercent;
    public long MemoryBytes => usage.MemoryBytes;
}

public sealed class HealthViewModel : ObservableObject, IAutoLoad
{
    private readonly StartupService _startup;
    private bool _busy;
    private bool _loaded;
    private string _headline = "Run a check to see how this PC is doing.";
    private List<HealthCheckResult> _lastChecks = [];
    private List<AppUsage> _lastApps = [];

    public HealthViewModel(StartupService startup)
    {
        _startup = startup;
        RefreshCommand = new RelayCommand(RefreshAsync, () => !Busy);
        SaveReportCommand = new RelayCommand(SaveReport, () => !Busy && _lastChecks.Count > 0);
    }

    public ICommand SaveReportCommand { get; }

    public ObservableCollection<HealthItemViewModel> Checks { get; } = [];
    public ObservableCollection<AppUsageViewModel> TopApps { get; } = [];
    public ICommand RefreshCommand { get; }

    public bool Busy
    {
        get => _busy;
        private set => Set(ref _busy, value);
    }

    public string Headline
    {
        get => _headline;
        private set => Set(ref _headline, value);
    }

    public void LoadOnce()
    {
        if (!_loaded)
        {
            RefreshCommand.Execute(null);
        }
    }

    private async Task RefreshAsync()
    {
        _loaded = true;
        Busy = true;
        Headline = "Checking...";
        try
        {
            var usageTask = ProcessUsage.SampleAsync(TimeSpan.FromSeconds(1.5));
            var checks = await Task.Run(GatherChecks);
            var usage = await usageTask;

            Checks.Clear();
            foreach (var check in checks.OrderByDescending(c => c.Status))
            {
                Checks.Add(new HealthItemViewModel(check));
            }

            TopApps.Clear();
            _lastChecks = checks;
            _lastApps = usage
                .Where(u => !u.Name.Equals("Idle", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(u => u.MemoryBytes)
                .Take(10)
                .ToList();
            foreach (var app in _lastApps)
            {
                TopApps.Add(new AppUsageViewModel(app));
            }

            int problems = checks.Count(c => c.Status == HealthStatus.Problem);
            int warnings = checks.Count(c => c.Status == HealthStatus.Warning);
            Headline = (problems, warnings) switch
            {
                (0, 0) => "Everything looks healthy.",
                (0, _) => $"{warnings} thing{(warnings == 1 ? "" : "s")} worth a look.",
                _ => $"{problems} problem{(problems == 1 ? "" : "s")} to fix" +
                     (warnings > 0 ? $" and {warnings} to check." : "."),
            };
        }
        catch (Exception ex)
        {
            Headline = $"Check failed: {ex.Message}";
        }
        finally
        {
            Busy = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private Task SaveReport()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save health report",
            FileName = $"PC Health Report - {Environment.MachineName} - {DateTime.Now:yyyy-MM-dd}.html",
            Filter = "Web page (*.html)|*.html",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
        };
        if (dialog.ShowDialog() != true)
        {
            return Task.CompletedTask;
        }

        try
        {
            var html = HealthReport.BuildHtml(
                Environment.MachineName,
                SystemInfo.WindowsVersion(),
                DateTime.Now,
                _lastChecks,
                _lastApps,
                _startup.List().Where(e => e.IsEnabled).Select(e => e.Name),
                SystemInfo.AppVersion);
            File.WriteAllText(dialog.FileName, html);
            SystemInfo.OpenUri(dialog.FileName);
        }
        catch (Exception ex)
        {
            Headline = $"Couldn't save the report: {ex.Message}";
        }
        return Task.CompletedTask;
    }

    private List<HealthCheckResult> GatherChecks()
    {
        var checks = new List<HealthCheckResult>();

        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.IsReady && drive.DriveType == DriveType.Fixed)
                {
                    checks.Add(HealthRules.DriveSpace(drive.Name.TrimEnd('\\'), drive.TotalSize, drive.AvailableFreeSpace));
                }
            }
            catch
            {
            }
        }

        foreach (var (name, health, media) in SystemInfo.PhysicalDisks())
        {
            checks.Add(HealthRules.DriveHealth(name, health, media));
        }

        var (memoryPercent, memoryTotal) = SystemInfo.Memory();
        if (memoryTotal > 0)
        {
            checks.Add(HealthRules.Memory(memoryPercent, memoryTotal));
        }

        checks.Add(HealthRules.PowerPlan(SystemInfo.ActivePowerPlan()));
        checks.Add(HealthRules.WindowsUpdate(SystemInfo.LastUpdateInstalled(), DateTime.Today));
        checks.Add(HealthRules.Uptime(SystemInfo.Uptime()));
        checks.Add(HealthRules.StartupPrograms(_startup.List().Count(e => e.IsEnabled)));

        return checks;
    }
}

// ---------------------------------------------------------------- Large files

public sealed class LargeFileViewModel(LargeFile file)
{
    public string Path => file.Path;
    public string Name => System.IO.Path.GetFileName(file.Path);
    public string Folder => System.IO.Path.GetDirectoryName(file.Path) ?? "";
    public string Size => HealthRules.FormatBytes(file.SizeBytes);
    public string Modified => file.LastWriteUtc.ToLocalTime().ToString("d");
    public ICommand ShowCommand => new RelayCommand(() =>
    {
        SystemInfo.ShowInExplorer(file.Path);
        return Task.CompletedTask;
    });
}

public sealed class LargeFilesViewModel : ObservableObject
{
    private string _folder = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private string _status = "Find the biggest files in a folder. Nothing is deleted from here: use Show to open the file's folder and decide for yourself.";
    private bool _busy;
    private int _minimumMb = 500;

    public LargeFilesViewModel()
    {
        FindCommand = new RelayCommand(FindAsync, () => !Busy);
        ChooseFolderCommand = new RelayCommand(ChooseFolder, () => !Busy);
    }

    public ObservableCollection<LargeFileViewModel> Files { get; } = [];
    public ICommand FindCommand { get; }
    public ICommand ChooseFolderCommand { get; }
    public IReadOnlyList<int> SizeOptions { get; } = [100, 250, 500, 1000, 5000];

    public string Folder
    {
        get => _folder;
        set => Set(ref _folder, value);
    }

    public int MinimumMb
    {
        get => _minimumMb;
        set => Set(ref _minimumMb, value);
    }

    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    public bool Busy
    {
        get => _busy;
        private set => Set(ref _busy, value);
    }

    private Task ChooseFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { InitialDirectory = Folder, Title = "Choose a folder to search" };
        if (dialog.ShowDialog() == true)
        {
            Folder = dialog.FolderName;
        }
        return Task.CompletedTask;
    }

    private async Task FindAsync()
    {
        Busy = true;
        Status = $"Searching {Folder}...";
        Files.Clear();
        try
        {
            var folder = Folder;
            long minimum = MinimumMb * 1024L * 1024;
            var results = await Task.Run(() => LargeFileFinder.Find(folder, minimum, maxResults: 100));
            foreach (var file in results)
            {
                Files.Add(new LargeFileViewModel(file));
            }
            Status = results.Count == 0
                ? $"No files over {MinimumMb:N0} MB in {folder}."
                : $"{results.Count} files over {MinimumMb:N0} MB, {HealthRules.FormatBytes(results.Sum(r => r.SizeBytes))} in total. Biggest first.";
        }
        catch (Exception ex)
        {
            Status = $"Search failed: {ex.Message}";
        }
        finally
        {
            Busy = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }
}
