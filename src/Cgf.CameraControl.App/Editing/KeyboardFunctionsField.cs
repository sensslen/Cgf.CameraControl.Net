using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia.Input;
using Cgf.CameraControl.App.Localization;
using Cgf.CameraControl.App.ViewModels;
using Cgf.CameraControl.Input.Sdl.Hmi.Gamepad.Shared;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Cgf.CameraControl.App.Editing;

public sealed partial class KeyboardFunctionsField : Field
{
    private readonly KeyboardConfiguration _keyboard;

    public KeyboardFunctionsField(ILocalizer strings, KeyboardConfiguration keyboard)
        : base(strings, "keys.function", "edit.functionBindings")
    {
        _keyboard = keyboard;
        foreach (var (key, name) in keyboard.Keys.Function ?? new Dictionary<string, string>())
        {
            Add(key, name);
        }

        Ready();
    }

    public ObservableCollection<KeyboardFunctionRow> Rows { get; } = [];

    protected override string? CheckText()
    {
        if (Rows.Any(row => !Enum.TryParse<Key>(row.Key, true, out var key) ||
                            key == Avalonia.Input.Key.None || !Enum.IsDefined(key)))
        {
            return Strings.Text("edit.keyRequired");
        }

        if (Rows.Select(row => Enum.Parse<Key>(row.Key, true)).Distinct().Count() != Rows.Count)
        {
            return Strings.Text("edit.keyDuplicate");
        }

        return Rows.Any(row => string.IsNullOrWhiteSpace(row.Name)) ? Strings.Text("edit.functionNameRequired") : null;
    }

    public void Rename(IReadOnlyDictionary<string, string?> renames)
    {
        foreach (var row in Rows.ToList())
        {
            if (!renames.TryGetValue(row.Name, out var newName))
            {
                continue;
            }

            if (newName is null)
            {
                row.PropertyChanged -= OnRowChanged;
                Rows.Remove(row);
            }
            else
            {
                row.PropertyChanged -= OnRowChanged;
                row.Name = newName;
                row.PropertyChanged += OnRowChanged;
            }
        }

        Save();
    }

    [RelayCommand]
    private void AddRow()
    {
        Add(string.Empty, string.Empty);
        Save();
    }

    [RelayCommand]
    private void RemoveRow(KeyboardFunctionRow row)
    {
        row.PropertyChanged -= OnRowChanged;
        Rows.Remove(row);
        Save();
    }

    private void Add(string key, string name)
    {
        var row = new KeyboardFunctionRow { Key = key, Name = name };
        row.PropertyChanged += OnRowChanged;
        Rows.Add(row);
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(KeyboardFunctionRow.Key) or nameof(KeyboardFunctionRow.Name))
        {
            Save();
        }
    }

    private void Save() => Write(() =>
    {
        var bindings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in Rows.Where(row => !string.IsNullOrWhiteSpace(row.Key) && !string.IsNullOrWhiteSpace(row.Name)))
        {
            bindings.TryAdd(row.Key, row.Name);
        }

        _keyboard.Keys = _keyboard.Keys with { Function = bindings };
    });
}

public sealed partial class KeyboardFunctionRow : ViewModelBase
{
    [ObservableProperty]
    public partial string Key { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;
}
