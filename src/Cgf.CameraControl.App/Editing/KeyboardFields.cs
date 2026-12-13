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

public static class KeyboardKeyValidation
{
    internal static bool ValidKey(string value) =>
        value.Length > 0 &&
        char.IsLetter(value[0]) &&
        Enum.TryParse<Key>(value, true, out var key) &&
        key != Key.None &&
        Enum.IsDefined(key);

    internal static Key? ParseKey(string value) =>
        ValidKey(value) ? Enum.Parse<Key>(value, true) : null;
}

public abstract partial class KeyRowsField : Field
{
    protected KeyRowsField(ILocalizer strings, string key, string label, string valueLabel)
        : base(strings, key, label)
    {
        ValueLabel = valueLabel;
    }

    public string ValueLabel { get; }

    public IObservable<string> ValueCaption => Strings[ValueLabel];

    public ObservableCollection<KeyRow> Rows { get; } = [];

    protected override string? CheckText()
    {
        if (Rows.Any(row => !KeyboardKeyValidation.ValidKey(row.Key)))
        {
            return Strings.Text("edit.keyRequired");
        }

        if (Rows.Select(row => Enum.Parse<Key>(row.Key, true)).Distinct().Count() != Rows.Count)
        {
            return Strings.Text("edit.keyDuplicate");
        }

        return CheckValues();
    }

    protected abstract string? CheckValues();

    protected abstract void Apply(IEnumerable<KeyRow> rows);

    [RelayCommand]
    private void AddRow()
    {
        Add(string.Empty, string.Empty);
        Save();
    }

    [RelayCommand]
    private void RemoveRow(KeyRow row)
    {
        row.PropertyChanged -= OnRowChanged;
        Rows.Remove(row);
        Save();
    }

    protected void Add(string key, string value)
    {
        var row = new KeyRow { Key = key, Value = value };
        row.PropertyChanged += OnRowChanged;
        Rows.Add(row);
    }

    protected void Detach(KeyRow row) => row.PropertyChanged -= OnRowChanged;

    protected void Attach(KeyRow row) => row.PropertyChanged += OnRowChanged;

    protected void Save() => Write(() => Apply(Rows));

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(KeyRow.Key) or nameof(KeyRow.Value))
        {
            Save();
        }
    }
}

public sealed class KeyboardInputsField : KeyRowsField
{
    private readonly KeyboardConfiguration _keyboard;

    public KeyboardInputsField(ILocalizer strings, KeyboardConfiguration keyboard)
        : base(strings, "keys.input", "edit.inputBindings", "edit.input")
    {
        _keyboard = keyboard;
        foreach (var (key, input) in keyboard.Keys.Input ?? new Dictionary<string, int>())
        {
            Add(key, Format(input));
        }

        Ready();
    }

    protected override string? CheckValues() =>
        Rows.Any(row => Number(row.Value) is not >= 0) ? Strings.Text("edit.inputRequired") : null;

    protected override void Apply(IEnumerable<KeyRow> rows)
    {
        var bindings = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            if (!string.IsNullOrWhiteSpace(row.Key) && Number(row.Value) is { } input)
            {
                bindings.TryAdd(row.Key, input);
            }
        }

        _keyboard.Keys = _keyboard.Keys with { Input = bindings };
    }

    private static int? Number(string value) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.CurrentUICulture, out var number) ? number : null;
}

public sealed class KeyboardFunctionsField : KeyRowsField
{
    private readonly KeyboardConfiguration _keyboard;

    public KeyboardFunctionsField(ILocalizer strings, KeyboardConfiguration keyboard)
        : base(strings, "keys.function", "edit.functionBindings", "edit.functionName")
    {
        _keyboard = keyboard;
        foreach (var (key, name) in keyboard.Keys.Function ?? new Dictionary<string, string>())
        {
            Add(key, name);
        }

        Ready();
    }

    public void Rename(IReadOnlyDictionary<string, string?> renames)
    {
        foreach (var row in Rows.ToList())
        {
            if (row.Value is null || !renames.TryGetValue(row.Value, out var newName))
            {
                continue;
            }

            Detach(row);
            if (newName is null)
            {
                Rows.Remove(row);
            }
            else
            {
                row.Value = newName;
                Attach(row);
            }
        }

        Save();
    }

    protected override string? CheckValues() =>
        Rows.Any(row => string.IsNullOrWhiteSpace(row.Value)) ? Strings.Text("edit.functionNameRequired") : null;

    protected override void Apply(IEnumerable<KeyRow> rows)
    {
        var bindings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows.Where(row => !string.IsNullOrWhiteSpace(row.Key) && !string.IsNullOrWhiteSpace(row.Value)))
        {
            bindings.TryAdd(row.Key, row.Value);
        }

        _keyboard.Keys = _keyboard.Keys with { Function = bindings };
    }
}

public sealed partial class KeyRow : ViewModelBase
{
    [ObservableProperty]
    public partial string Key { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Value { get; set; } = string.Empty;
}
