using System.Collections.ObjectModel;
using System.Globalization;
using Cgf.CameraControl.App.Localization;
using Cgf.CameraControl.App.ViewModels;
using Cgf.CameraControl.Input.Sdl.Hmi.Gamepad.Shared;
using Cgf.CameraControl.Input.Sdl.Hmi.Gamepad.Shared.ConnectionChange;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Cgf.CameraControl.App.Editing;

public sealed partial class FunctionsField : Field
{
    private readonly ControlInterfaceConfiguration _control;
    private readonly Action<IReadOnlyDictionary<string, string?>>? _keyboardRename;

    public FunctionsField(
        ILocalizer strings,
        ControlInterfaceConfiguration control,
        Action<IReadOnlyDictionary<string, string?>>? keyboardRename = null)
        : base(strings, "functions", "edit.functions")
    {
        _control = control;
        _keyboardRename = keyboardRename;
        foreach (var (name, function) in control.Functions ?? new Dictionary<string, SpecialFunctionConfiguration>())
        {
            Add(name, function);
        }

        Ready();
    }

    public ObservableCollection<FunctionRow> Rows { get; } = [];

    protected override string? CheckText()
    {
        if (Rows.Any(row => string.IsNullOrWhiteSpace(row.Name)))
        {
            return Strings.Text("edit.functionNameRequired");
        }

        if (Rows.Select(row => row.Name).Distinct(StringComparer.Ordinal).Count() != Rows.Count)
        {
            return Strings.Text("edit.functionNameDuplicate");
        }

        return Rows.SelectMany(row => row.Fields).FirstOrDefault(field => field.Error is not null)?.Error;
    }

    [RelayCommand]
    private void AddRow()
    {
        var index = 1;
        while (Rows.Any(row => row.Name == $"function{index}" || row.CommittedName == $"function{index}"))
        {
            index++;
        }

        Add($"function{index}", new KeySpecialFunctionConfiguration { Index = 1 });
        Save();
    }

    [RelayCommand]
    private void RemoveRow(FunctionRow row)
    {
        if (!Rows.Remove(row))
        {
            return;
        }

        row.Changed -= Changed;
        RenameBindings(new Dictionary<string, string?> { [row.CommittedName] = null });
        Save();
    }

    private void Add(string name, SpecialFunctionConfiguration function)
    {
        var row = new FunctionRow(Strings, name, Copy(function));
        row.Changed += Changed;
        Rows.Add(row);
    }

    private void Changed(object? sender, EventArgs e) => Save();

    private void Save()
    {
        Write(() =>
        {
            if (Rows.Any(row => string.IsNullOrWhiteSpace(row.Name)) ||
                Rows.Select(row => row.Name).Distinct(StringComparer.Ordinal).Count() != Rows.Count)
            {
                return;
            }

            var renames = Rows.Where(row => row.Name != row.CommittedName)
                .ToDictionary(row => row.CommittedName, row => (string?)row.Name, StringComparer.Ordinal);
            if (renames.Count != 0)
            {
                RenameBindings(renames);
            }

            foreach (var row in Rows)
            {
                row.CommittedName = row.Name;
            }

            _control.Functions = Rows.ToDictionary(row => row.Name, row => Copy(row.Function), StringComparer.Ordinal);
        });
    }

    private void RenameBindings(IReadOnlyDictionary<string, string?> renames)
    {
        if (_control is GamepadConfiguration { Pad: { } pad } gamepad)
        {
            gamepad.Pad = pad with
            {
                Default = Rename(pad.Default, renames),
                Alt = Rename(pad.Alt, renames),
                AltLower = Rename(pad.AltLower, renames),
            };
        }

        _keyboardRename?.Invoke(renames);
    }

    private static IReadOnlyDictionary<ButtonDirection, string>? Rename(
        IReadOnlyDictionary<ButtonDirection, string>? bindings, IReadOnlyDictionary<string, string?> renames) =>
        bindings?.Select(pair => (pair.Key, Name: renames.GetValueOrDefault(pair.Value, pair.Value)))
            .Where(pair => pair.Name is not null)
            .ToDictionary(pair => pair.Key, pair => pair.Name!);

    internal static SpecialFunctionConfiguration Copy(SpecialFunctionConfiguration function) => function switch
    {
        KeySpecialFunctionConfiguration key => key with { },
        ConnectionChangeSpecialFunctionConfiguration change => change with { },
        SceneSpecialFunctionConfiguration scene => scene with { },
        MacroLoopSpecialFunctionConfiguration loop => loop with { Indexes = [.. loop.Indexes] },
        MacroToggleSpecialFunctionConfiguration toggle => toggle with
        {
            Condition = toggle.Condition switch
            {
                KeyConditionConfiguration key => key with { },
                AuxSelectionConditionConfiguration aux => aux with { },
                _ => throw new ArgumentOutOfRangeException(nameof(function)),
            },
        },
        _ => throw new ArgumentOutOfRangeException(nameof(function)),
    };
}

public sealed partial class FunctionRow : ViewModelBase
{
    private readonly ILocalizer _strings;
    private bool _ready;

    public FunctionRow(ILocalizer strings, string name, SpecialFunctionConfiguration function)
    {
        _strings = strings;
        Name = CommittedName = name;
        Function = function;
        BuildFields();
        _ready = true;
    }

    public event EventHandler? Changed;

    public string CommittedName { get; set; }

    public SpecialFunctionConfiguration Function { get; private set; }

    public ObservableCollection<Field> Fields { get; } = [];

    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    partial void OnNameChanged(string value)
    {
        if (_ready)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void BuildFields()
    {
        Fields.Clear();
        var type = Function switch
        {
            KeySpecialFunctionConfiguration => "key",
            ConnectionChangeSpecialFunctionConfiguration => "connectionChange",
            MacroLoopSpecialFunctionConfiguration => "macroLoop",
            MacroToggleSpecialFunctionConfiguration => "macroToggle",
            SceneSpecialFunctionConfiguration => "scene",
            _ => throw new InvalidOperationException(),
        };
        Add(new ChoiceField(_strings, "type", "edit.type",
            ["key", "connectionChange", "macroLoop", "macroToggle", "scene"], () => type, value =>
            {
                Function = value switch
                {
                    "key" => new KeySpecialFunctionConfiguration { Index = 1 },
                    "connectionChange" => new ConnectionChangeSpecialFunctionConfiguration { Index = 1 },
                    "macroLoop" => new MacroLoopSpecialFunctionConfiguration { Indexes = [0] },
                    "macroToggle" => new MacroToggleSpecialFunctionConfiguration { Condition = new KeyConditionConfiguration() },
                    "scene" => new SceneSpecialFunctionConfiguration { Name = string.Empty },
                    _ => throw new ArgumentOutOfRangeException(nameof(value)),
                };
                BuildFields();
            }));

        switch (Function)
        {
            case KeySpecialFunctionConfiguration key:
                Number("index", "edit.functionIndex", () => key.Index, value => key.Index = value);
                break;
            case ConnectionChangeSpecialFunctionConfiguration change:
                Number("index", "edit.functionIndex", () => change.Index, value => change.Index = value);
                break;
            case SceneSpecialFunctionConfiguration scene:
                Add(new TextField(_strings, "name", "edit.sceneName", () => scene.Name, value => scene.Name = value ?? string.Empty));
                break;
            case MacroLoopSpecialFunctionConfiguration loop:
                Add(new IndexesField(_strings, loop));
                break;
            case MacroToggleSpecialFunctionConfiguration toggle:
                Number("indexOn", "edit.indexOn", () => toggle.IndexOn, value => toggle.IndexOn = value);
                Number("indexOff", "edit.indexOff", () => toggle.IndexOff, value => toggle.IndexOff = value);
                var condition = toggle.Condition is KeyConditionConfiguration ? "key" : "aux_selection";
                Add(new ChoiceField(_strings, "condition", "edit.condition", ["key", "aux_selection"], () => condition, value =>
                {
                    toggle.Condition = value == "key" ? new KeyConditionConfiguration() : new AuxSelectionConditionConfiguration();
                    BuildFields();
                }));
                if (toggle.Condition is KeyConditionConfiguration keyCondition)
                {
                    Number("condition.key", "edit.conditionKey", () => keyCondition.Key, value => keyCondition.Key = value);
                }
                else if (toggle.Condition is AuxSelectionConditionConfiguration aux)
                {
                    Number("condition.aux", "edit.conditionAux", () => aux.Aux, value => aux.Aux = value);
                    Number("condition.selection", "edit.conditionSelection", () => aux.Selection, value => aux.Selection = value);
                }

                break;
        }
    }

    private void Number(string key, string label, Func<int> read, Action<int> write) =>
        Add(new NumberField(_strings, key, label, true, () => read(), value => write(value ?? 0)));

    private void Add(Field field)
    {
        field.Edited += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
        Fields.Add(field);
    }
}

public sealed partial class IndexesField : Field
{
    private readonly MacroLoopSpecialFunctionConfiguration _loop;

    public IndexesField(ILocalizer strings, MacroLoopSpecialFunctionConfiguration loop)
        : base(strings, "indexes", "edit.indexes")
    {
        _loop = loop;
        Value = string.Join(", ", loop.Indexes);
        Ready();
    }

    [ObservableProperty]
    public partial string Value { get; set; } = string.Empty;

    private int[]? Numbers()
    {
        var parts = Value.Split(',');
        var values = new List<int>();
        foreach (var part in parts)
        {
            if (!int.TryParse(part.Trim(), NumberStyles.Integer, CultureInfo.CurrentUICulture, out var number))
            {
                return null;
            }

            values.Add(number);
        }

        return [.. values];
    }

    protected override string? CheckText() => Numbers() is null ? Strings.Text("edit.indexesRequired") : null;

    partial void OnValueChanged(string value) => Write(() =>
    {
        if (Numbers() is { } numbers)
        {
            _loop.Indexes = numbers;
        }
    });
}
