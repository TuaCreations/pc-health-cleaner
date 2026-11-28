using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using PcHealth.Core;

namespace PcHealth.App;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }
        field = value;
        Raise(name);
        return true;
    }

    protected void Raise([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class RelayCommand(Func<Task> execute, Func<bool>? canExecute = null) : ICommand
{
    private bool _running;

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => !_running && (canExecute?.Invoke() ?? true);

    public async void Execute(object? parameter)
    {
        _running = true;
        CommandManager.InvalidateRequerySuggested();
        try
        {
            await execute();
        }
        finally
        {
            _running = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }
}

/// <summary>One file on the review screen. Selected by default; untick to keep it.</summary>
public sealed class ItemViewModel(ScanItem item, Action onChanged) : ObservableObject
{
    private bool _isSelected = true;

    public ScanItem Item { get; } = item;
    public string Path => Item.Path;
    public string Size => Format.Bytes(Item.SizeBytes);
    public string Reason => Item.Reason;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (Set(ref _isSelected, value))
            {
                onChanged();
            }
        }
    }
}

/// <summary>Everything one cleaner found, shown as a group the user can expand.</summary>
public sealed class GroupViewModel : ObservableObject
{
    private readonly Action _onChanged;
    private bool _updating;

    public GroupViewModel(ScanResult result, string description, Action onChanged)
    {
        _onChanged = onChanged;
        Name = result.CleanerName;
        Description = description;
        Warnings = string.Join(Environment.NewLine, result.Warnings);
        Items = new ObservableCollection<ItemViewModel>(
            result.Items
                .OrderByDescending(i => i.SizeBytes)
                .Select(i => new ItemViewModel(i, ItemChanged)));
    }

    public string Name { get; }
    public string Description { get; }
    public string Warnings { get; }
    public bool HasWarnings => Warnings.Length > 0;
    public ObservableCollection<ItemViewModel> Items { get; }

    public int SelectedCount => Items.Count(i => i.IsSelected);
    public long SelectedBytes => Items.Where(i => i.IsSelected).Sum(i => i.Item.SizeBytes);

    public string Summary =>
        Items.Count == 0
            ? "Nothing to clean"
            : $"{SelectedCount:N0} of {Items.Count:N0} files selected, {Format.Bytes(SelectedBytes)}";

    /// <summary>Tick or untick the whole group at once.</summary>
    public bool? AllSelected
    {
        get
        {
            int selected = SelectedCount;
            return selected == 0 ? false : selected == Items.Count ? true : null;
        }
        set
        {
            _updating = true;
            foreach (var item in Items)
            {
                item.IsSelected = value ?? false;
            }
            _updating = false;
            ItemChanged();
        }
    }

    private void ItemChanged()
    {
        if (_updating)
        {
            return;
        }
        Raise(nameof(SelectedCount));
        Raise(nameof(SelectedBytes));
        Raise(nameof(Summary));
        Raise(nameof(AllSelected));
        _onChanged();
    }
}

public static class Format
{
    public static string Bytes(long bytes)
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
