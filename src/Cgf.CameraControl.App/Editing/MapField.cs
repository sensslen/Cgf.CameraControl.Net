using System.Collections.ObjectModel;
using System.Globalization;
using Cgf.CameraControl.App.Localization;
using Cgf.CameraControl.App.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Cgf.CameraControl.App.Editing;

/// A number to a number, which is what `cameraMap` is: a mixer input on the left, the camera behind
/// it on the right. Rows rather than a text box, because the thing being edited is a list of pairs and
/// a JSON object typed by hand is a syntax error waiting to be reported against the whole entry.
public sealed partial class MapField : Field
{
    private readonly Action<IReadOnlyDictionary<int, int>> _write;

    public MapField(
        ILocalizer strings,
        string key,
        string label,
        string leftLabel,
        string rightLabel,
        Func<IReadOnlyDictionary<int, int>> read,
        Action<IReadOnlyDictionary<int, int>> write)
        : base(strings, key, label)
    {
        LeftLabel = leftLabel;
        RightLabel = rightLabel;
        _write = write;

        foreach (var (input, camera) in read())
        {
            Add(Format(input), Format(camera));
        }

        Ready();
    }

    public string LeftLabel { get; }

    public string RightLabel { get; }

    public IObservable<string> LeftCaption => Strings[LeftLabel];

    public IObservable<string> RightCaption => Strings[RightLabel];

    public ObservableCollection<MapRow> Rows { get; } = [];

    /// The camera instances this map names, for the document to check against the cameras that exist.
    public IEnumerable<int> Targets => Rows.Select(row => Number(row.Value)).OfType<int>();

    /// A map holds one camera per input, so a repeated input has nowhere to go in the record.
    protected override string? CheckText()
    {
        var keys = Rows.Select(row => Number(row.Key)).OfType<int>().ToList();
        return Rows.Any(row => Number(row.Key) is null || Number(row.Value) is null)
            ? Strings.Text("edit.mapNeedsNumbers")
            : keys.Count != keys.Distinct().Count()
                ? Strings.Text("edit.mapRepeatsAnInput")
                : null;
    }

    private static int? Number(string text) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentUICulture, out var parsed) ? parsed : null;

    /// A new row is proposed rather than left blank: the lowest input nothing has taken, and the
    /// camera of the same number, which is how every desk that has not been rearranged is wired.
    [RelayCommand]
    private void AddRow() => AddInput(null);

    public void AddInput(int? camera)
    {
        var taken = Rows.Select(row => Number(row.Key)).OfType<int>().ToHashSet();
        var input = Enumerable.Range(1, taken.Count + 1).First(number => !taken.Contains(number));
        Add(
            input.ToString(CultureInfo.CurrentUICulture),
            (camera ?? input).ToString(CultureInfo.CurrentUICulture));
        Save();
    }

    [RelayCommand]
    private void RemoveRow(MapRow row)
    {
        row.PropertyChanged -= OnRowChanged;
        Rows.Remove(row);
        for (var index = 0; index < Rows.Count; index++)
        {
            Rows[index].Position = index + 1;
        }

        Save();
    }

    private void Add(string key, string value)
    {
        var row = new MapRow { Key = key, Value = value, Position = Rows.Count + 1 };
        row.PropertyChanged += OnRowChanged;
        Rows.Add(row);
    }

    private void OnRowChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MapRow.Key) or nameof(MapRow.Value))
        {
            Save();
        }
    }

    /// Rebuilt whole rather than patched, because a row whose left side changed has moved to a
    /// different key and there is nothing to patch.
    private void Save()
    {
        var map = new Dictionary<int, int>();
        foreach (var row in Rows)
        {
            if (Number(row.Key) is { } input && Number(row.Value) is { } camera)
            {
                map.TryAdd(input, camera);
            }
        }

        Write(() => _write(map));
    }
}

public sealed partial class MapRow : ViewModelBase
{
    [ObservableProperty]
    public partial int Position { get; set; }

    [ObservableProperty]
    public partial string Key { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Value { get; set; } = string.Empty;
}
