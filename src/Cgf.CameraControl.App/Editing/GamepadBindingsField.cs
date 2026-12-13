using System.Collections.ObjectModel;
using Cgf.CameraControl.App.Localization;
using Cgf.CameraControl.App.Views;
using Cgf.CameraControl.Input.Sdl.Hmi.Gamepad.Shared;
using Cgf.CameraControl.Input.Sdl.Hmi.Gamepad.Shared.ConnectionChange;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Cgf.CameraControl.App.Editing;

public sealed partial class GamepadBindingsField : Field
{
    private readonly GamepadConfiguration _pad;
    private readonly Dictionary<(GamepadEditableControl, string), Field> _fields = [];

    public GamepadBindingsField(ILocalizer strings, GamepadConfiguration pad)
        : base(strings, "pad", "edit.gamepadBindings")
    {
        _pad = pad;
        Modifier = new ChoiceField(strings, "modifier", "edit.modifier", ["default", "alt", "altLower"],
            () => "default", _ => ShowSelection());
        ConnectionType = new ChoiceField(strings, "connectionChange.type", "edit.connectionType",
            ["direct", "directional"], () => pad.ConnectionChange is DirectionalConnectionChangeConfiguration ? "directional" : "direct",
            value => Write(() =>
            {
                pad.ConnectionChange = value == "directional"
                    ? new DirectionalConnectionChangeConfiguration { Directions = new Dictionary<int, IReadOnlyDictionary<ButtonDirection, int>>() }
                    : new DirectConnectionChangeConfiguration();
                foreach (var key in _fields.Keys.Where(key => key.Item1 < GamepadEditableControl.FaceUp).ToArray())
                {
                    _fields.Remove(key);
                }

                ShowSelection();
            }));
        Ready();
    }

    public ChoiceField Modifier { get; }

    public ChoiceField ConnectionType { get; }

    public SwitchField? DirectOverride { get; private set; }

    public bool CanEditSelection => DirectOverride?.Value ?? true;

    public ObservableCollection<Field> SelectionFields { get; } = [];

    public bool ShowsModifier => SelectedControl is >= GamepadEditableControl.FaceUp ||
        _pad.ConnectionChange is DirectConnectionChangeConfiguration;

    public string SelectionName => SelectedControl switch
    {
        GamepadEditableControl.FaceUp => "△",
        GamepadEditableControl.FaceDown => "×",
        GamepadEditableControl.FaceLeft => "□",
        GamepadEditableControl.FaceRight => "○",
        GamepadEditableControl.DPadUp => "D-pad ↑",
        GamepadEditableControl.DPadDown => "D-pad ↓",
        GamepadEditableControl.DPadLeft => "D-pad ←",
        GamepadEditableControl.DPadRight => "D-pad →",
        _ => Strings.Text("edit.clickGamepad"),
    };

    public string FaceLabels => string.Join("   ", new[] { "△", "×", "□", "○" }
        .Select((symbol, index) => $"{symbol}: {FaceMap(Modifier.Value)?.GetValueOrDefault((ButtonDirection)index) ?? Strings.Text("edit.unbound")}"));

    [ObservableProperty]
    public partial GamepadEditableControl? SelectedControl { get; set; }

    partial void OnSelectedControlChanged(GamepadEditableControl? value) => ShowSelection();

    protected override string? CheckText() => _fields.Values.FirstOrDefault(field => field.Error is not null)?.Error;

    public void RefreshFunctions()
    {
        foreach (var key in _fields.Keys.Where(key => key.Item1 >= GamepadEditableControl.FaceUp).ToArray())
        {
            _fields.Remove(key);
        }

        ShowSelection();
        Validate();
    }

    private void ShowSelection()
    {
        SelectionFields.Clear();
        RefreshSelectionMetadata();
        if (SelectedControl is not { } control)
        {
            return;
        }

        var set = control >= GamepadEditableControl.FaceUp || _pad.ConnectionChange is DirectConnectionChangeConfiguration
            ? Modifier.Value : "directional";
        if (!_fields.TryGetValue((control, set), out var field))
        {
            var direction = (ButtonDirection)((int)control % 4);
            field = control >= GamepadEditableControl.FaceUp ? Face(direction, set) : Direction(direction, set);
            field.Edited += (_, _) => Write(RefreshSelectionMetadata);
            _fields.Add((control, set), field);
        }

        SelectionFields.Add(field);
    }

    private void RefreshSelectionMetadata()
    {
        OnPropertyChanged(nameof(SelectionName));
        OnPropertyChanged(nameof(ShowsModifier));
        OnPropertyChanged(nameof(FaceLabels));
        DirectOverride = SelectedControl is < GamepadEditableControl.FaceUp &&
                         _pad.ConnectionChange is DirectConnectionChangeConfiguration && Modifier.Value != "default"
            ? Override(Modifier.Value) : null;
        OnPropertyChanged(nameof(DirectOverride));
        OnPropertyChanged(nameof(CanEditSelection));
    }

    private SwitchField Override(string set) =>
        new(Strings, $"connectionChange.{set}", "edit.overrideDirectionSet",
            () => _pad.ConnectionChange is DirectConnectionChangeConfiguration config &&
                  (set == "alt" ? config.Alt : config.AltLower) is not null,
            value => Write(() =>
            {
                var config = (DirectConnectionChangeConfiguration)_pad.ConnectionChange;
                var map = value ? new Dictionary<ButtonDirection, int>(DirectMap(set)) : null;
                _pad.ConnectionChange = set == "alt" ? config with { Alt = map } : config with { AltLower = map };
                foreach (var key in _fields.Keys.Where(key => key.Item1 < GamepadEditableControl.FaceUp && key.Item2 == set).ToArray())
                {
                    _fields.Remove(key);
                }

                ShowSelection();
            }));

    private ChoiceField Face(ButtonDirection direction, string set)
    {
        var current = FaceMap(set)?.GetValueOrDefault(direction) ?? string.Empty;
        return new ChoiceField(Strings, $"pad.{set}.{direction}", "edit.functionName",
            [string.Empty, .. (_pad.Functions?.Keys ?? []).Append(current).Where(name => name.Length > 0).Distinct(StringComparer.Ordinal)],
            () => current, value =>
            {
                var map = new Dictionary<ButtonDirection, string>(FaceMap(set) ?? new Dictionary<ButtonDirection, string>());
                if (value.Length == 0)
                {
                    map.Remove(direction);
                }
                else
                {
                    map[direction] = value;
                }

                var bindings = (_pad.Pad ?? new PadBindings()) with { };
                switch (set)
                {
                    case "alt": bindings.Alt = map; break;
                    case "altLower": bindings.AltLower = map; break;
                    default: bindings.Default = map; break;
                }

                _pad.Pad = bindings;
            }, emptyOptionLabel: "edit.unbound");
    }

    private IReadOnlyDictionary<ButtonDirection, string>? FaceMap(string set) => set switch
    {
        "alt" => _pad.Pad?.Alt,
        "altLower" => _pad.Pad?.AltLower,
        _ => _pad.Pad?.Default,
    };

    private Field Direction(ButtonDirection direction, string set)
    {
        if (_pad.ConnectionChange is DirectConnectionChangeConfiguration)
        {
            return new NumberField(Strings, $"connectionChange.{set}.{direction}", "edit.input", required: false,
                () => DirectMap(set).TryGetValue(direction, out var input) ? input : null, value =>
                {
                    var config = (DirectConnectionChangeConfiguration)_pad.ConnectionChange;
                    var map = new Dictionary<ButtonDirection, int>(DirectMap(set));
                    if (value is { } input)
                    {
                        map[direction] = input;
                    }
                    else
                    {
                        map.Remove(direction);
                    }

                    _pad.ConnectionChange = set switch
                    {
                        "alt" => config with { Alt = map },
                        "altLower" => config with { AltLower = map },
                        _ => config with { Default = map },
                    };
                });
        }

        return new MapField(Strings, $"connectionChange.directions.{direction}", "edit.directionalInputs",
            "edit.fromInput", "edit.toInput", () =>
                ((DirectionalConnectionChangeConfiguration)_pad.ConnectionChange).Directions
                .Where(pair => pair.Value.ContainsKey(direction)).ToDictionary(pair => pair.Key, pair => pair.Value[direction]),
            values =>
            {
                var config = (DirectionalConnectionChangeConfiguration)_pad.ConnectionChange;
                var directions = config.Directions.ToDictionary(pair => pair.Key,
                    pair => new Dictionary<ButtonDirection, int>(pair.Value));
                foreach (var map in directions.Values)
                {
                    map.Remove(direction);
                }

                foreach (var (source, target) in values)
                {
                    if (!directions.TryGetValue(source, out var map))
                    {
                        directions[source] = map = [];
                    }

                    map[direction] = target;
                }

                _pad.ConnectionChange = config with
                {
                    Directions = directions.Where(pair => pair.Value.Count > 0)
                        .ToDictionary(pair => pair.Key, pair => (IReadOnlyDictionary<ButtonDirection, int>)pair.Value),
                };
            });
    }

    private IReadOnlyDictionary<ButtonDirection, int> DirectMap(string set)
    {
        var config = (DirectConnectionChangeConfiguration)_pad.ConnectionChange;
        return (set switch
        {
            "alt" => config.Alt,
            "altLower" => config.AltLower,
            _ => config.Default,
        }) ?? new Dictionary<ButtonDirection, int>();
    }
}
