using System.Collections.ObjectModel;
using System.Globalization;
using Cgf.CameraControl.App.Localization;
using Cgf.CameraControl.App.Views;
using Cgf.CameraControl.Input.Sdl.Hmi.Gamepad.Shared;
using Cgf.CameraControl.Input.Sdl.Hmi.Gamepad.Shared.ConnectionChange;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Cgf.CameraControl.App.Editing;

public sealed partial class GamepadBindingsField : Field
{
    private readonly GamepadConfiguration _pad;
    private readonly Dictionary<(GamepadEditableControl Control, string Set), Field> _fields = [];
    private readonly Dictionary<string, SwitchField> _overrides = [];

    public GamepadBindingsField(ILocalizer strings, GamepadConfiguration pad)
        : base(strings, "pad", "edit.gamepadBindings")
    {
        _pad = pad;
        Modifier = new ChoiceField(strings, "modifier", "edit.modifier", ["default", "alt", "altLower"],
            () => "default", _ => ShowSelection(), optionLabelPrefix: "edit.modifier");
        ConnectionType = new ChoiceField(strings, "connectionChange.type", "edit.connectionType",
            ["direct", "directional"], () => pad.ConnectionChange is DirectionalConnectionChangeConfiguration ? "directional" : "direct",
            value => Write(() =>
            {
                pad.ConnectionChange = value == "directional"
                    ? new DirectionalConnectionChangeConfiguration { Directions = new Dictionary<int, IReadOnlyDictionary<ButtonDirection, int>>() }
                    : new DirectConnectionChangeConfiguration();
                Forget(key => key.Control < GamepadEditableControl.FaceUp);
                _overrides.Clear();
                ShowSelection();
            }), optionLabelPrefix: "edit.connectionType");
        Ready();
    }

    public ChoiceField Modifier { get; }

    public ChoiceField ConnectionType { get; }

    public SwitchField? DirectOverride { get; private set; }

    public bool CanEditSelection => DirectOverride?.Value ?? true;

    public ObservableCollection<Field> SelectionFields { get; } = [];

    public string SelectionName => SelectedControl is { } control
        ? ControlName(control)
        : Strings.Text("edit.clickGamepad");

    public string FaceLabels => string.Join("   ", GamepadWireframe.FaceSymbols
        .Select((symbol, index) => $"{symbol}: {FaceLabel((ButtonDirection)index, Modifier.Value)}"));

    [ObservableProperty]
    public partial GamepadEditableControl? SelectedControl { get; set; }

    partial void OnSelectedControlChanged(GamepadEditableControl? value) => ShowSelection();

    protected override string? CheckText()
    {
        foreach (var (key, field) in _fields)
        {
            if (field.Error is { } error)
            {
                return key.Control == SelectedControl ? error : $"{ControlName(key.Control)}: {error}";
            }
        }

        return null;
    }

    public void Rename(IReadOnlyDictionary<string, string?> renames)
    {
        if (_pad.Pad is { } pad)
        {
            _pad.Pad = pad with
            {
                Default = RenameMap(pad.Default, renames),
                Alt = RenameMap(pad.Alt, renames),
                AltLower = RenameMap(pad.AltLower, renames),
            };
        }

        RefreshFunctions();
    }

    public void RefreshFunctions()
    {
        Forget(key => key.Control >= GamepadEditableControl.FaceUp);
        ShowSelection();
        Validate();
    }

    private string ControlName(GamepadEditableControl control) => control >= GamepadEditableControl.FaceUp
        ? GamepadWireframe.FaceSymbols[(int)control - 4]
        : $"{Strings.Text("edit.dpad")} {GamepadWireframe.DPadArrows[(int)control]}";

    private string FaceLabel(ButtonDirection direction, string set)
    {
        if (FaceMap(set)?.GetValueOrDefault(direction) is { } explicitName)
        {
            return explicitName;
        }

        if (set != "default" && FaceMap("default")?.GetValueOrDefault(direction) is { } fallback)
        {
            return string.Format(CultureInfo.CurrentUICulture, Strings.Text("edit.inheritedFrom"), fallback);
        }

        return Strings.Text("edit.unbound");
    }

    private void Forget(Func<(GamepadEditableControl Control, string Set), bool> predicate)
    {
        foreach (var key in _fields.Keys.Where(predicate).ToArray())
        {
            _fields.Remove(key);
        }
    }

    private void ShowSelection()
    {
        SelectionFields.Clear();
        RefreshSelectionMetadata();
        Validate();
        if (SelectedControl is not { } control)
        {
            return;
        }

        var set = control >= GamepadEditableControl.FaceUp || _pad.ConnectionChange is DirectConnectionChangeConfiguration
            ? Modifier.Value : "directional";
        if (control < GamepadEditableControl.FaceUp && !CanEditSelection)
        {
            SelectionFields.Add(Direction((ButtonDirection)((int)control % 4), set));
            return;
        }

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
        OnPropertyChanged(nameof(FaceLabels));
        DirectOverride = SelectedControl is < GamepadEditableControl.FaceUp &&
                         _pad.ConnectionChange is DirectConnectionChangeConfiguration && Modifier.Value != "default"
            ? GetOverride(Modifier.Value) : null;
        OnPropertyChanged(nameof(DirectOverride));
        OnPropertyChanged(nameof(CanEditSelection));
    }

    private SwitchField GetOverride(string set)
    {
        if (!_overrides.TryGetValue(set, out var toggle))
        {
            toggle = new SwitchField(Strings, $"connectionChange.{set}", "edit.overrideDirectionSet",
                () => _pad.ConnectionChange is DirectConnectionChangeConfiguration config && DirectRawMap(config, set) is not null,
                value => Write(() =>
                {
                    var config = (DirectConnectionChangeConfiguration)_pad.ConnectionChange;
                    var map = value ? new Dictionary<ButtonDirection, int>(DirectRawMap(config, set) ?? new Dictionary<ButtonDirection, int>()) : null;
                    _pad.ConnectionChange = WithDirectMap(config, set, map);
                    Forget(key => key.Control < GamepadEditableControl.FaceUp && key.Set == set);
                    ShowSelection();
                }));
            _overrides.Add(set, toggle);
        }

        return toggle;
    }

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

                _pad.Pad = WithFaceMap(_pad.Pad ?? new PadBindings(), set, map);
            },
            emptyOptionLabel: set == "default" ? "edit.unbound" : "edit.inherited",
            comparison: StringComparison.Ordinal);
    }

    private Field Direction(ButtonDirection direction, string set)
    {
        if (_pad.ConnectionChange is DirectConnectionChangeConfiguration)
        {
            return new NumberField(Strings, $"connectionChange.{set}.{direction}", "edit.input", required: false,
                () => EffectiveDirectMap(set).TryGetValue(direction, out var input) ? input : null, value =>
                {
                    var config = (DirectConnectionChangeConfiguration)_pad.ConnectionChange;
                    var map = new Dictionary<ButtonDirection, int>(DirectRawMap(config, set) ?? new Dictionary<ButtonDirection, int>());
                    if (value is { } input)
                    {
                        map[direction] = input;
                    }
                    else
                    {
                        map.Remove(direction);
                    }

                    _pad.ConnectionChange = WithDirectMap(config, set, map);
                });
        }

        return new MapField(Strings, $"connectionChange.directions.{direction}", "edit.directionalInputs",
            "edit.fromInput", "edit.toInput", () =>
                (((DirectionalConnectionChangeConfiguration)_pad.ConnectionChange).Directions ?? new Dictionary<int, IReadOnlyDictionary<ButtonDirection, int>>())
                .Where(pair => pair.Value is not null && pair.Value.ContainsKey(direction))
                .ToDictionary(pair => pair.Key, pair => pair.Value[direction]),
            values =>
            {
                var config = (DirectionalConnectionChangeConfiguration)_pad.ConnectionChange;
                var existing = config.Directions ?? new Dictionary<int, IReadOnlyDictionary<ButtonDirection, int>>();
                var keptEmpty = existing.Where(pair => pair.Value is { Count: 0 }).Select(pair => pair.Key).ToHashSet();
                var directions = existing
                    .Where(pair => pair.Value is not null)
                    .ToDictionary(pair => pair.Key, pair => new Dictionary<ButtonDirection, int>(pair.Value));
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
                    Directions = directions
                        .Where(pair => pair.Value.Count > 0 || keptEmpty.Contains(pair.Key))
                        .ToDictionary(pair => pair.Key, pair => (IReadOnlyDictionary<ButtonDirection, int>)pair.Value),
                };
            });
    }

    private IReadOnlyDictionary<ButtonDirection, string>? FaceMap(string set) => set switch
    {
        "alt" => _pad.Pad?.Alt,
        "altLower" => _pad.Pad?.AltLower,
        _ => _pad.Pad?.Default,
    };

    private static PadBindings WithFaceMap(PadBindings bindings, string set, IReadOnlyDictionary<ButtonDirection, string> map) => set switch
    {
        "alt" => bindings with { Alt = map },
        "altLower" => bindings with { AltLower = map },
        _ => bindings with { Default = map },
    };

    private static IReadOnlyDictionary<ButtonDirection, int>? DirectRawMap(DirectConnectionChangeConfiguration config, string set) => set switch
    {
        "alt" => config.Alt,
        "altLower" => config.AltLower,
        _ => config.Default,
    };

    private IReadOnlyDictionary<ButtonDirection, int> EffectiveDirectMap(string set)
    {
        var config = (DirectConnectionChangeConfiguration)_pad.ConnectionChange;
        return DirectRawMap(config, set) ?? config.Default ?? new Dictionary<ButtonDirection, int>();
    }

    private static DirectConnectionChangeConfiguration WithDirectMap(
        DirectConnectionChangeConfiguration config, string set, IReadOnlyDictionary<ButtonDirection, int>? map) => set switch
        {
            "alt" => config with { Alt = map },
            "altLower" => config with { AltLower = map },
            _ => config with { Default = map ?? new Dictionary<ButtonDirection, int>() },
        };

    private static IReadOnlyDictionary<ButtonDirection, string>? RenameMap(
        IReadOnlyDictionary<ButtonDirection, string>? bindings, IReadOnlyDictionary<string, string?> renames) =>
        bindings?.Select(pair => (pair.Key, Name: renames.GetValueOrDefault(pair.Value, pair.Value)))
            .Where(pair => pair.Name is not null)
            .ToDictionary(pair => pair.Key, pair => pair.Name!);
}
