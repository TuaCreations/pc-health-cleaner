using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using PcHealth.Core;
using PcHealth.Core.Cleaners;

namespace PcHealth.App;

/// <summary>
/// Drives the main window: Scan, review the list, then Clean only what is
/// still ticked.
/// </summary>
public sealed class CleanupViewModel : ObservableObject
{
    private readonly ActionLog _log = new(ActionLog.DefaultDirectory);
    private readonly IReadOnlyList<ICleaner> _cleaners =
    [
        new TempFilesCleaner(),
        new BrowserCacheCleaner(),
        new WindowsUpdateCleaner(),
        new CrashDumpCleaner(),
        new ThumbnailCacheCleaner(),
    ];

    // One engine for the whole session, so the targets found by a scan are the
    // ones checked when cleaning.
    private readonly CleanEngine _engine;
    private readonly SwitchableRemover _remover = new();

    private string _status = "Press Scan to see what can be cleaned. Nothing is removed until you review it.";
    private bool _busy;
    private string _recycleBinSummary = "";
    private bool _recycleBinHasItems;

    public CleanupViewModel()
    {
        _engine = new CleanEngine(_cleaners, _remover, _log);
        ScanCommand = new RelayCommand(ScanAsync, () => !Busy);
        CleanCommand = new RelayCommand(CleanAsync, () => !Busy && TotalSelectedCount > 0);
        OpenLogCommand = new RelayCommand(OpenLogFolder);
        EmptyRecycleBinCommand = new RelayCommand(EmptyRecycleBinAsync, () => !Busy && _recycleBinHasItems);
        RestartAsAdminCommand = new RelayCommand(RestartAsAdmin);
        IsElevated = WindowsShell.IsElevated;
        RefreshRecycleBin();
    }

    public ObservableCollection<GroupViewModel> Groups { get; } = [];

    public ICommand ScanCommand { get; }
    public ICommand CleanCommand { get; }
    public ICommand OpenLogCommand { get; }
    public ICommand EmptyRecycleBinCommand { get; }
    public ICommand RestartAsAdminCommand { get; }

    public bool IsElevated { get; }
    public bool ShowAdminCard => !IsElevated;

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

    /// <summary>On by default, so anything removed can be restored.</summary>
    public bool UseRecycleBin
    {
        get => _remover.UseRecycleBin;
        set
        {
            _remover.UseRecycleBin = value;
            Raise();
        }
    }

    public string RecycleBinSummary
    {
        get => _recycleBinSummary;
        private set => Set(ref _recycleBinSummary, value);
    }

    public int TotalSelectedCount => Groups.Sum(g => g.SelectedCount);
    public long TotalSelectedBytes => Groups.Sum(g => g.SelectedBytes);
    public string SelectionSummary =>
        Groups.Count == 0 ? "—" : $"{TotalSelectedCount:N0} · {Format.Bytes(TotalSelectedBytes)}";

    public string FoundSummary
    {
        get
        {
            if (Groups.Count == 0)
            {
                return "—";
            }
            var items = Groups.SelectMany(g => g.Items).ToList();
            return $"{items.Count:N0} · {Format.Bytes(items.Sum(i => i.Item.SizeBytes))}";
        }
    }

    public string ModeLabel => IsElevated ? "ADMIN" : "STANDARD";

    private async Task ScanAsync()
    {
        Busy = true;
        Status = "Scanning...";
        Groups.Clear();
        try
        {
            var results = await _engine.ScanAsync();
            foreach (var result in results)
            {
                var description = _cleaners.First(c => c.Id == result.CleanerId).Description;
                Groups.Add(new GroupViewModel(result, description, SelectionChanged));
            }
            SelectionChanged();
            RefreshRecycleBin();
            Status = TotalSelectedCount == 0
                ? "All clean. Nothing worth removing was found."
                : "Review the list below. Untick anything you want to keep, then press Clean.";
        }
        catch (Exception ex)
        {
            Status = $"Scan failed: {ex.Message}";
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task CleanAsync()
    {
        var approved = Groups.SelectMany(g => g.Items).Where(i => i.IsSelected).Select(i => i.Item).ToList();
        var where = UseRecycleBin ? "to the Recycle Bin" : "permanently (they will NOT go to the Recycle Bin)";
        var answer = MessageBox.Show(
            $"Remove {approved.Count:N0} files ({Format.Bytes(approved.Sum(i => i.SizeBytes))}) {where}?",
            "Confirm clean",
            MessageBoxButton.YesNo,
            UseRecycleBin ? MessageBoxImage.Question : MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        Busy = true;
        Status = "Cleaning...";
        try
        {
            var report = await Task.Run(() => _engine.Clean(approved));
            Status =
                $"Done. Removed {report.RemovedCount:N0} files ({Format.Bytes(report.RemovedBytes)}). " +
                (report.SkippedCount > 0
                    ? $"Skipped {report.SkippedCount:N0} that were in use, protected or had changed. Details are in the log."
                    : "");
            Groups.Clear();
            SelectionChanged();
            RefreshRecycleBin();
        }
        catch (Exception ex)
        {
            Status = $"Clean stopped: {ex.Message}";
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task EmptyRecycleBinAsync()
    {
        var (bytes, items) = WindowsShell.QueryRecycleBin();
        var answer = MessageBox.Show(
            $"Permanently delete the {items:N0} items ({Format.Bytes(bytes)}) in the Recycle Bin?\n\n" +
            "This can't be undone. You can open the Recycle Bin first to check what's in it.",
            "Empty Recycle Bin",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        Busy = true;
        try
        {
            await Task.Run(WindowsShell.EmptyRecycleBin);
            _log.Write("empty-recycle-bin", new { items, bytes });
            Status = $"Emptied the Recycle Bin and freed {Format.Bytes(bytes)}.";
        }
        catch (Exception ex)
        {
            Status = $"Couldn't empty the Recycle Bin: {ex.Message}";
        }
        finally
        {
            Busy = false;
            RefreshRecycleBin();
        }
    }

    private Task RestartAsAdmin()
    {
        if (WindowsShell.RestartElevated())
        {
            Application.Current.Shutdown();
        }
        else
        {
            Status = "Stayed in normal mode. Some Windows files will be skipped.";
        }
        return Task.CompletedTask;
    }

    private Task OpenLogFolder()
    {
        Directory.CreateDirectory(_log.Directory);
        Process.Start(new ProcessStartInfo(_log.Directory) { UseShellExecute = true });
        return Task.CompletedTask;
    }

    private void RefreshRecycleBin()
    {
        var (bytes, items) = WindowsShell.QueryRecycleBin();
        _recycleBinHasItems = items > 0;
        RecycleBinSummary = items == 0 ? "Empty" : $"{items:N0} items · {Format.Bytes(bytes)}";
        CommandManager.InvalidateRequerySuggested();
    }

    private void SelectionChanged()
    {
        Raise(nameof(TotalSelectedCount));
        Raise(nameof(TotalSelectedBytes));
        Raise(nameof(SelectionSummary));
        Raise(nameof(FoundSummary));
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Lets the Recycle Bin option change without rebuilding the engine.</summary>
    private sealed class SwitchableRemover : IFileRemover
    {
        private readonly RecycleBinRemover _recycle = new();
        private readonly PermanentFileRemover _permanent = new();

        public bool UseRecycleBin { get; set; } = true;
        public string Mode => UseRecycleBin ? _recycle.Mode : _permanent.Mode;

        public void Remove(string path)
        {
            if (UseRecycleBin)
            {
                _recycle.Remove(path);
            }
            else
            {
                _permanent.Remove(path);
            }
        }
    }
}
