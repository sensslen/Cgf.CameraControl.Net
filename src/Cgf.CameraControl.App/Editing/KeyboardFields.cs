using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using Avalonia.Input;
using Cgf.CameraControl.App.Localization;
using Cgf.CameraControl.App.ViewModels;
using Cgf.CameraControl.Input.Sdl.Hmi.Gamepad.Shared;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Cgf.CameraControl.App.Editing;

public sealed partial class KeyboardKeyField : Field
{
    private readonly Action<string?> _write;

    public KeyboardKeyField(ILocalizer strings, string key, string label, Func<string?> read, Action<string?> write)
        : base(strings, key, label)
    {
        _write = write;
        Value = read() ?? string.Empty;
        Ready();
    }

    [ObservableProperty]
    public partial string Value { get; set; } = string.Empty;

    internal static bool ValidKey(string value) =>
        Enum.TryParse<Key>(value, true, out var key) && key != Avalonia.Input.Key.None && Enum.IsDefined(key);

    protected override string? CheckText() =>
        Value.Length == 0 || ValidKey(Value) ? null : Strings.Text("edit.keyRequired");

    partial void OnValueChanged(string value) => Write(() => _write(value.Length == 0 ? null : value));
}

public sealed partial class KeyboardInputsField : Field
{
    private readonly KeyboardConfiguration _keyboard;

    public KeyboardInputsField(ILocalizer strings, KeyboardConfiguration keyboard)
        : base(strings, "keys.input", "edit.inputBindings")
    {
        _keyboard = keyboard;
        foreach (var (key, input) in keyboard.Keys.Input ?? new Dictionary<string, int>())
        {
            Add(key, Format(input));
        }

        Ready();
    }

    public ObservableCollection<KeyboardInputRow> Rows { get; } = [];

    protected override string? CheckText()
    {
        if (Rows.Any(row => !KeyboardKeyField.ValidKey(row.Key)))
        {
            return Strings.Text("edit.keyRequired");
        }

        if (Rows.Select(row => Enum.Parse<Key>(row.Key, true)).Distinct().Count() != Rows.Count)
        {
            return Strings.Text("edit.keyDuplicate");
        }

        return Rows.Any(row => Number(row.Input) is not >= 0) ? Strings.Text("edit.inputRequired") : null;
    }

    [RelayCommand]
    private void AddRow()
    {
        Add(string.Empty, string.Empty);
        Save();
    }

    [RelayCommand]
    private void RemoveRow(KeyboardInputRow row)
    {
        row.PropertyChanged -= OnRowChanged;
        Rows.Remove(row);
        Save();
    }

    private static int? Number(string value) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.CurrentUICulture, out var number) ? number : null;

    private void Add(string key, string input)
    {
        var row = new KeyboardInputRow { Key = key, Input = input };
        row.PropertyChanged += OnRowChanged;
        Rows.Add(row);
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(KeyboardInputRow.Key) or nameof(KeyboardInputRow.Input))
        {
            Save();
        }
    }

    private void Save() => Write(() =>
    {
        var bindings = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in Rows)
        {
            if (!string.IsNullOrWhiteSpace(row.Key) && Number(row.Input) is { } input)
            {
                bindings.TryAdd(row.Key, input);
            }
        }

        _keyboard.Keys = _keyboard.Keys with { Input = bindings };
    });
}

public sealed partial class KeyboardInputRow : ViewModelBase
{
    [ObservableProperty]
    public partial string Key { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Input { get; set; } = string.Empty;
}
