using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using PcHealth.Core;
using PcHealth.Core.Cleaners;
using PcHealth.Core.Health;
using PcHealth.Core.Insights;

namespace PcHealth.App;

public sealed class DuplicateFileViewModel : ObservableObject
{
    private readonly Func<DuplicateFileViewModel, bool, bool> _canChange;
    private bool _remove;

    public DuplicateFileViewModel(LargeFile file, bool suggestedKeep, Func<DuplicateFileViewModel, bool, bool> canChange)
    {
        File = file;
        SuggestedKeep = suggestedKeep;
        _remove = !suggestedKeep;
        _canChange = canChange;
        ShowCommand = new RelayCommand(() =>
        {
            SystemInfo.ShowInExplorer(file.Path);
            return Task.CompletedTask;
        });
    }

    public LargeFile File { get; }
    public bool SuggestedKeep { get; }
    public string Name => System.IO.Path.GetFileName(File.Path);
    public string Folder => System.IO.Path.GetDirectoryName(File.Path) ?? "";
    public string Modified => File.LastWriteUtc.ToLocalTime().ToString("d");
    public ICommand ShowCommand { get; }

    /// <summary>Ticked = send this copy to the Recycle Bin.</summary>
    public bool Remove
    {
        get => _remove;
        set
        {
            if (value != _remove && _canChange(this, value))
            {
                _remove = value;
            }
            Raise();
            Raise(nameof(StateLabel));
        }
    }

    public string StateLabel => Remove ? "REMOVE" : "KEEP";
}

public sealed class DuplicateGroupViewModel : ObservableObject
{
    public DuplicateGroupViewModel(DuplicateGroup group, Action<string> report, Action changed)
    {
        Group = group;
        var keep = group.Keep;
        Files = new ObservableCollection<DuplicateFileViewModel>(
            group.Files
                .OrderByDescending(f => f == keep)
                .ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
                .Select(f => new DuplicateFileViewModel(f, f == keep, (file, remove) =>
                {
                    // Never let every copy be ticked for removal.
                    if (remove && Files!.Count(x => x.Remove || x == file) == Files.Count)
                    {
                        report("At least one copy has to stay. Untick another copy first if you'd rather keep this one.");
                        return false;
                    }
                    changed();
                    return true;
                })));
    }

    public DuplicateGroup Group { get; }
    public ObservableCollection<DuplicateFileViewModel> Files { get; }
    public string Title => Files.First().Name;
    public string Summary =>
        $"{Group.Files.Count} copies · {HealthRules.FormatBytes(Group.SizeBytes)} each · {HealthRules.FormatBytes(Group.WastedBytes)} extra";
}

public sealed class DuplicatesViewModel : ObservableObject
{
    private readonly ActionLog _log = new(ActionLog.DefaultDirectory);
    private readonly DuplicateFilesCleaner _cleaner = new();
    private readonly CleanEngine _engine;
    private string _status =
        "Find files with exactly the same contents, even when the names differ. One copy of each is always kept, " +
        "and removed copies go to the Recycle Bin.";
    private bool _busy;
    private int _minimumMb = 1;

    public DuplicatesViewModel()
    {
        _engine = new CleanEngine([_cleaner], new RecycleBinRemover(), _log);
        _cleaner.Progress = new Progress<string>(message => Status = message);
        FindCommand = new RelayCommand(FindAsync, () => !Busy);
        ChooseFolderCommand = new RelayCommand(ChooseFolder, () => !Busy);
        RemoveCommand = new RelayCommand(RemoveAsync, () => !Busy && SelectedCount > 0);
    }

    public ObservableCollection<DuplicateGroupViewModel> Groups { get; } = [];
    public ICommand FindCommand { get; }
    public ICommand ChooseFolderCommand { get; }
    public ICommand RemoveCommand { get; }
    public IReadOnlyList<int> SizeOptions { get; } = [1, 10, 100, 500];

    public string Folder
    {
        get => _cleaner.Folder;
        set
        {
            _cleaner.Folder = value;
            Raise();
        }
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

    private IEnumerable<DuplicateFileViewModel> Selected => Groups.SelectMany(g => g.Files).Where(f => f.Remove);
    public int SelectedCount => Selected.Count();
    public string SelectionSummary =>
        Groups.Count == 0 ? "—" : $"{SelectedCount:N0} · {HealthRules.FormatBytes(Selected.Sum(f => f.File.SizeBytes))}";

    private Task ChooseFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { InitialDirectory = Folder, Title = "Choose a folder to search for duplicates" };
        if (dialog.ShowDialog() == true)
        {
            Folder = dialog.FolderName;
        }
        return Task.CompletedTask;
    }

    private async Task FindAsync()
    {
        Busy = true;
        Groups.Clear();
        SelectionChanged();
        try
        {
            _cleaner.MinimumBytes = MinimumMb * 1024L * 1024;
            await _engine.ScanAsync();
            foreach (var group in _cleaner.Groups.Take(500))
            {
                Groups.Add(new DuplicateGroupViewModel(group, msg => Status = msg, SelectionChanged));
            }
            SelectionChanged();
            Status = Groups.Count == 0
                ? $"No duplicate files over {MinimumMb:N0} MB found in {Folder}."
                : $"Found {_cleaner.Groups.Count:N0} sets of copies. The oldest copy of each is marked Keep. " +
                  "Change any you like, then press Remove selected.";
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

    private async Task RemoveAsync()
    {
        var chosen = Selected.Select(f => f.File).ToList();
        var paths = chosen.Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!DuplicateFilesCleaner.KeepsOneOfEach(Groups.Select(g => g.Group), paths))
        {
            Status = "Every set needs at least one copy kept. Nothing was removed.";
            return;
        }

        var answer = MessageBox.Show(
            $"Send {chosen.Count:N0} duplicate copies ({HealthRules.FormatBytes(chosen.Sum(f => f.SizeBytes))}) to the Recycle Bin?\n\n" +
            "One copy of each file stays where it is.",
            "Remove duplicates",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        Busy = true;
        try
        {
            var items = chosen.Select(f => new ScanItem(_cleaner.Id, f.Path, f.SizeBytes, f.LastWriteUtc, "Duplicate")).ToList();
            var report = await Task.Run(() => _engine.Clean(items));
            Status =
                $"Moved {report.RemovedCount:N0} copies ({HealthRules.FormatBytes(report.RemovedBytes)}) to the Recycle Bin. " +
                (report.SkippedCount > 0 ? $"Skipped {report.SkippedCount:N0} that were in use or had changed." : "");
            Groups.Clear();
            SelectionChanged();
        }
        catch (Exception ex)
        {
            Status = $"Remove stopped: {ex.Message}";
        }
        finally
        {
            Busy = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private void SelectionChanged()
    {
        Raise(nameof(SelectedCount));
        Raise(nameof(SelectionSummary));
        CommandManager.InvalidateRequerySuggested();
    }
}
