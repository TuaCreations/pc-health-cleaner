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
public sealed class MainViewModel : ObservableObject
{
    private readonly ActionLog _log = new(ActionLog.DefaultDirectory);
    private readonly IReadOnlyList<ICleaner> _cleaners = [new TempFilesCleaner()];
    private string _status = "Press Scan to see what can be cleaned. Nothing is removed until you review it.";
    private bool _useRecycleBin = true;
    private bool _busy;

    public MainViewModel()
    {
        ScanCommand = new RelayCommand(ScanAsync, () => !Busy);
        CleanCommand = new RelayCommand(CleanAsync, () => !Busy && TotalSelectedCount > 0);
        OpenLogCommand = new RelayCommand(OpenLogFolder);
    }

    public ObservableCollection<GroupViewModel> Groups { get; } = [];

    public ICommand ScanCommand { get; }
    public ICommand CleanCommand { get; }
    public ICommand OpenLogCommand { get; }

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
        get => _useRecycleBin;
        set => Set(ref _useRecycleBin, value);
    }

    public int TotalSelectedCount => Groups.Sum(g => g.SelectedCount);
    public long TotalSelectedBytes => Groups.Sum(g => g.SelectedBytes);
    public string SelectionSummary =>
        Groups.Count == 0 ? "" : $"Selected: {TotalSelectedCount:N0} files, {Format.Bytes(TotalSelectedBytes)}";

    private CleanEngine CreateEngine() =>
        new(_cleaners, UseRecycleBin ? new RecycleBinRemover() : new PermanentFileRemover(), _log);

    private async Task ScanAsync()
    {
        Busy = true;
        Status = "Scanning...";
        Groups.Clear();
        try
        {
            var results = await CreateEngine().ScanAsync();
            foreach (var result in results)
            {
                var description = _cleaners.First(c => c.Id == result.CleanerId).Description;
                Groups.Add(new GroupViewModel(result, description, SelectionChanged));
            }
            SelectionChanged();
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
            var engine = CreateEngine();
            var report = await Task.Run(() => engine.Clean(approved));
            Status =
                $"Done. Removed {report.RemovedCount:N0} files ({Format.Bytes(report.RemovedBytes)}). " +
                (report.SkippedCount > 0
                    ? $"Skipped {report.SkippedCount:N0} that were in use or had changed. Details are in the log."
                    : "");
            Groups.Clear();
            SelectionChanged();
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

    private Task OpenLogFolder()
    {
        Directory.CreateDirectory(_log.Directory);
        Process.Start(new ProcessStartInfo(_log.Directory) { UseShellExecute = true });
        return Task.CompletedTask;
    }

    private void SelectionChanged()
    {
        Raise(nameof(TotalSelectedCount));
        Raise(nameof(TotalSelectedBytes));
        Raise(nameof(SelectionSummary));
        CommandManager.InvalidateRequerySuggested();
    }
}
