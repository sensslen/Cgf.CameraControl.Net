using System.Collections.ObjectModel;
using System.Globalization;
using Cgf.CameraControl.App.Localization;
using Cgf.CameraControl.App.ViewModels;
using Cgf.CameraControl.Core.Configuration;
using Cgf.CameraControl.Core.Scenes;
using Cgf.CameraControl.Input.Sdl.Hmi.Gamepad.Shared;
using Cgf.CameraControl.Input.Sdl.Hmi.Gamepad.Shared.ConnectionChange;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Cgf.CameraControl.App.Editing;

public sealed partial class FunctionsField : Field
{
    private readonly ControlInterfaceConfiguration _control;
    private readonly Action<IReadOnlyDictionary<string, string?>>? _onRename;
    private readonly Action? _onChanged;

    public FunctionsField(
        ILocalizer strings,
        ControlInterfaceConfiguration control,
        Action<IReadOnlyDictionary<string, string?>>? onRename = null,
        Action? onChanged = null)
        : base(strings, "functions", "edit.functions")
    {
        _control = control;
        _onRename = onRename;
        _onChanged = onChanged;
        foreach (var (name, function) in control.Functions ?? new Dictionary<string, SpecialFunctionConfiguration>())
        {
            Add(name, function);
        }

        Ready();
    }

    public ObservableCollection<FunctionRow> Rows { get; } = [];

    protected override string? CheckText() =>
        NameError() ?? Rows.SelectMany(row => row.Fields).FirstOrDefault(field => field.Error is not null)?.Error;

    internal override bool AcceptsRefusal(ValueProblem problem) => FindNestedField(problem.Path) is not null;

    internal override void ApplyRefusals(IReadOnlyList<ValueProblem> problems)
    {
        foreach (var field in Rows.SelectMany(row => row.Fields))
        {
            field.Refuse(null);
        }

        foreach (var problem in problems)
        {
            if (FindNestedField(problem.Path) is { } field)
            {
                field.Refuse(problem.Message);
            }
        }

        Validate();
    }

    public void AddRecall(CameraScene scene)
    {
        if (Rows.Any(row => row.Function is SceneSpecialFunctionConfiguration recall && CameraScene.SameName(recall.Name, scene.Name)))
        {
            return;
        }

        var name = scene.Name;
        for (var suffix = 2; Rows.Any(row => row.Name == name || row.CommittedName == name); suffix++)
        {
            name = $"{scene.Name} {suffix}";
        }

        Add(name, new SceneSpecialFunctionConfiguration { Name = scene.Name });
        Save();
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
        _onRename?.Invoke(new Dictionary<string, string?> { [row.CommittedName] = null });
        Save();
    }

    private string? NameError()
    {
        if (Rows.Any(row => string.IsNullOrWhiteSpace(row.Name)))
        {
            return Strings.Text("edit.functionNameRequired");
        }

        if (Rows.Select(row => row.Name).Distinct(StringComparer.Ordinal).Count() != Rows.Count)
        {
            return Strings.Text("edit.functionNameDuplicate");
        }

        return null;
    }

    private Field? FindNestedField(string path)
    {
        foreach (var row in Rows)
        {
            var prefix = $"functions.{row.CommittedName}.";
            if (!path.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }

            var relative = path[prefix.Length..];
            return row.Fields.FirstOrDefault(field => field.Key == relative);
        }

        return null;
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
            if (NameError() is not null)
            {
                return;
            }

            var renames = Rows.Where(row => row.Name != row.CommittedName)
                .ToDictionary(row => row.CommittedName, row => (string?)row.Name, StringComparer.Ordinal);
            if (renames.Count != 0)
            {
                _onRename?.Invoke(renames);
            }

            foreach (var row in Rows)
            {
                row.CommittedName = row.Name;
            }

            _control.Functions = Rows.ToDictionary(row => row.Name, row => Copy(row.Function), StringComparer.Ordinal);
            _onChanged?.Invoke();
        });
    }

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
    private static readonly (string Name, Func<SpecialFunctionConfiguration, bool> Match, Func<SpecialFunctionConfiguration> Create)[] FunctionTypes =
    [
        ("key", f => f is KeySpecialFunctionConfiguration, () => new KeySpecialFunctionConfiguration { Index = 1 }),
        ("connectionChange", f => f is ConnectionChangeSpecialFunctionConfiguration, () => new ConnectionChangeSpecialFunctionConfiguration { Index = 1 }),
        ("macroLoop", f => f is MacroLoopSpecialFunctionConfiguration, () => new MacroLoopSpecialFunctionConfiguration { Indexes = [0] }),
        ("macroToggle", f => f is MacroToggleSpecialFunctionConfiguration, () => new MacroToggleSpecialFunctionConfiguration { Condition = new KeyConditionConfiguration() }),
        ("scene", f => f is SceneSpecialFunctionConfiguration, () => new SceneSpecialFunctionConfiguration { Name = string.Empty }),
    ];

    private static readonly (string Name, Func<MacroToggleConditionConfiguration, bool> Match, Func<MacroToggleConditionConfiguration> Create)[] ConditionTypes =
    [
        ("key", c => c is KeyConditionConfiguration, () => new KeyConditionConfiguration()),
        ("aux_selection", c => c is AuxSelectionConditionConfiguration, () => new AuxSelectionConditionConfiguration()),
    ];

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
        var currentType = FunctionTypes.First(entry => entry.Match(Function)).Name;
        Add(new ChoiceField(_strings, "type", "edit.type",
            [.. FunctionTypes.Select(entry => entry.Name)], () => currentType, value =>
            {
                Function = FunctionTypes.First(entry => entry.Name == value).Create();
                BuildFields();
            }, optionLabelPrefix: "edit.functionType"));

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
                Add(new TextField(_strings, "indexes", "edit.indexes",
                    () => string.Join(", ", loop.Indexes),
                    value =>
                    {
                        if (ParseIndexes(value ?? string.Empty) is { } numbers)
                        {
                            loop.Indexes = numbers;
                        }
                    },
                    validate: value => ParseIndexes(value) is null ? _strings.Text("edit.indexesRequired") : null));
                break;
            case MacroToggleSpecialFunctionConfiguration toggle:
                Number("indexOn", "edit.indexOn", () => toggle.IndexOn, value => toggle.IndexOn = value);
                Number("indexOff", "edit.indexOff", () => toggle.IndexOff, value => toggle.IndexOff = value);
                var condition = ConditionTypes.First(entry => entry.Match(toggle.Condition)).Name;
                Add(new ChoiceField(_strings, "condition", "edit.condition",
                    [.. ConditionTypes.Select(entry => entry.Name)], () => condition, value =>
                    {
                        toggle.Condition = ConditionTypes.First(entry => entry.Name == value).Create();
                        BuildFields();
                    }, optionLabelPrefix: "edit.conditionType"));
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

    private static int[]? ParseIndexes(string value)
    {
        var values = new List<int>();
        foreach (var part in value.Split(','))
        {
            if (!int.TryParse(part.Trim(), NumberStyles.Integer, CultureInfo.CurrentUICulture, out var number))
            {
                return null;
            }

            values.Add(number);
        }

        return [.. values];
    }

    private void Number(string key, string label, Func<int> read, Action<int> write) =>
        Add(new NumberField(_strings, key, label, true, () => read(), value => write(value ?? 0)));

    private void Add(Field field)
    {
        field.Edited += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
        Fields.Add(field);
    }
}
