using Cgf.CameraControl.App.Configuration;
using Cgf.CameraControl.App.Editing;
using Cgf.CameraControl.App.Localization;
using Cgf.CameraControl.App.Views;
using Cgf.CameraControl.Core.Configuration;
using Cgf.CameraControl.Core.VideoMixer.Passthrough;
using Cgf.CameraControl.Input.Sdl.Hmi.Gamepad.Shared;
using Cgf.CameraControl.Input.Sdl.Hmi.Gamepad.Shared.ConnectionChange;

namespace Cgf.CameraControl.App.Tests;

public class FunctionEditorTests
{
    [Theory]
    [InlineData("key")]
    [InlineData("connectionChange")]
    [InlineData("macroLoop")]
    [InlineData("macroToggle")]
    [InlineData("scene")]
    public void FunctionsCanBeAddedEditedAndRoundTrippedOnBothInterfaces(string type)
    {
        foreach (var control in new ControlInterfaceConfiguration[] { new GamepadConfiguration(), new KeyboardConfiguration() })
        {
            var draft = Draft(control);
            var functions = Functions(draft);
            functions.AddRowCommand.Execute(null);
            var row = Assert.Single(functions.Rows);
            row.Name = "action";
            Choice(row, "type").Value = type;
            switch (type)
            {
                case "key":
                case "connectionChange":
                    Number(row, "index").Value = "7";
                    break;
                case "macroLoop":
                    Text(row, "indexes").Value = "1, 3, 5";
                    break;
                case "macroToggle":
                    Number(row, "indexOn").Value = "8";
                    Number(row, "indexOff").Value = "9";
                    Choice(row, "condition").Value = "aux_selection";
                    Number(row, "condition.aux").Value = "2";
                    Number(row, "condition.selection").Value = "3";
                    break;
                case "scene":
                    Text(row, "name").Value = "wide";
                    break;
            }

            Assert.True(draft.CanSave);
            var loaded = ConfigLoader.Load(ConfigWriter.Write(draft.ToConfig()), out var issues);
            Assert.Empty(issues);
            var result = Assert.IsAssignableFrom<ControlInterfaceConfiguration>(Assert.Single(loaded.Interfaces));
            Assert.NotNull(result.Functions);
            var function = Assert.Single(result.Functions).Value;
            switch (type)
            {
                case "key":
                    Assert.Equal(7, Assert.IsType<KeySpecialFunctionConfiguration>(function).Index);
                    break;
                case "connectionChange":
                    Assert.Equal(7, Assert.IsType<ConnectionChangeSpecialFunctionConfiguration>(function).Index);
                    break;
                case "macroLoop":
                    Assert.Equal([1, 3, 5], Assert.IsType<MacroLoopSpecialFunctionConfiguration>(function).Indexes);
                    break;
                case "macroToggle":
                    var toggle = Assert.IsType<MacroToggleSpecialFunctionConfiguration>(function);
                    Assert.Equal(8, toggle.IndexOn);
                    Assert.Equal(9, toggle.IndexOff);
                    var aux = Assert.IsType<AuxSelectionConditionConfiguration>(toggle.Condition);
                    Assert.Equal(2, aux.Aux);
                    Assert.Equal(3, aux.Selection);
                    break;
                case "scene":
                    Assert.Equal("wide", Assert.IsType<SceneSpecialFunctionConfiguration>(function).Name);
                    break;
            }

            Assert.Equal(ConfigWriter.Write(draft.ToConfig()), ConfigWriter.Write(loaded));

            functions.RemoveRowCommand.Execute(row);
            var afterRemove = Assert.IsAssignableFrom<ControlInterfaceConfiguration>(draft.ToConfig().Interfaces[0]);
            Assert.NotNull(afterRemove.Functions);
            Assert.Empty(afterRemove.Functions);
        }
    }

    [Fact]
    public void InvalidNamesParametersAndKeyboardBindingsBlockSaving()
    {
        var draft = Draft(new KeyboardConfiguration());
        var entry = draft.Interfaces[0];
        var functions = Functions(draft);
        functions.AddRowCommand.Execute(null);
        functions.AddRowCommand.Execute(null);
        var first = functions.Rows[0];
        var second = functions.Rows[1];
        second.Name = first.Name;
        Assert.False(draft.CanSave);
        second.Name = "other";
        Number(first, "index").Value = "0";
        Assert.False(draft.CanSave);
        Assert.NotNull(Number(first, "index").Error);
        Assert.Empty(entry.Refusals);
        Number(first, "index").Value = "bad";
        Assert.False(draft.CanSave);
        Number(first, "index").Value = "1";
        Choice(first, "type").Value = "macroLoop";
        Text(first, "indexes").Value = "1, nope";
        Assert.False(draft.CanSave);
        Text(first, "indexes").Value = "1, -1";
        Assert.False(draft.CanSave);
        Text(first, "indexes").Value = "1, 2";
        Assert.True(draft.CanSave);
        Choice(first, "type").Value = "macroToggle";
        Number(first, "indexOn").Value = "-1";
        Assert.False(draft.CanSave);
        Number(first, "indexOn").Value = "0";
        Choice(first, "condition").Value = "aux_selection";
        Number(first, "condition.selection").Value = "-1";
        Assert.False(draft.CanSave);
        Number(first, "condition.selection").Value = "0";
        Choice(first, "type").Value = "scene";
        Assert.False(draft.CanSave);
        Assert.NotNull(Text(first, "name").Error);
        Assert.Empty(entry.Refusals);
        Text(first, "name").Value = "wide";
        Assert.True(draft.CanSave);

        var bindings = entry.Fields.OfType<KeyboardFunctionsField>().Single();
        bindings.AddRowCommand.Execute(null);
        var binding = Assert.Single(bindings.Rows);
        binding.Key = "not-a-key";
        binding.Value = first.Name;
        Assert.False(draft.CanSave);
        binding.Key = "1";
        Assert.False(draft.CanSave);
        binding.Key = "None";
        Assert.False(draft.CanSave);
        binding.Key = "F1";
        Assert.True(draft.CanSave);
        binding.Value = "missing";
        Assert.False(draft.CanSave);
    }

    [Fact]
    public void RenamingAndRemovingUpdatesPadBindingsWithoutMutatingSnapshots()
    {
        var source = new GamepadConfiguration
        {
            Functions = new Dictionary<string, SpecialFunctionConfiguration>
            {
                ["wide"] = new MacroToggleSpecialFunctionConfiguration
                {
                    IndexOn = 1,
                    IndexOff = 2,
                    Condition = new KeyConditionConfiguration { Key = 3 },
                },
            },
            Pad = new PadBindings
            {
                Default = new Dictionary<ButtonDirection, string> { [ButtonDirection.Up] = "wide" },
                Alt = new Dictionary<ButtonDirection, string> { [ButtonDirection.Down] = "wide" },
                AltLower = new Dictionary<ButtonDirection, string> { [ButtonDirection.Left] = "wide" },
            },
        };
        var draft = Draft(source);
        var snapshot = draft.ToConfig();
        var row = Assert.Single(Functions(draft).Rows);
        Number(row, "condition.key").Value = "4";
        row.Name = "new";
        var current = Assert.IsType<GamepadConfiguration>(draft.ToConfig().Interfaces[0]);
        Assert.Equal("new", current.Pad!.Default![ButtonDirection.Up]);
        Assert.Equal("new", current.Pad.Alt![ButtonDirection.Down]);
        Assert.Equal("new", current.Pad.AltLower![ButtonDirection.Left]);
        Assert.Equal(4, Assert.IsType<KeyConditionConfiguration>(
            Assert.IsType<MacroToggleSpecialFunctionConfiguration>(current.Functions!["new"]).Condition).Key);
        foreach (var old in new[] { source, Assert.IsType<GamepadConfiguration>(snapshot.Interfaces[0]) })
        {
            Assert.Equal("wide", old.Pad!.Default![ButtonDirection.Up]);
            Assert.Equal(3, Assert.IsType<KeyConditionConfiguration>(
                Assert.IsType<MacroToggleSpecialFunctionConfiguration>(old.Functions!["wide"]).Condition).Key);
        }

        Functions(draft).RemoveRowCommand.Execute(row);
        var pad = Assert.IsType<GamepadConfiguration>(draft.ToConfig().Interfaces[0]).Pad!;
        Assert.Empty(pad.Default!);
        Assert.Empty(pad.Alt!);
        Assert.Empty(pad.AltLower!);
        Assert.True(draft.CanSave);
    }

    [Fact]
    public void KeyboardBindingsFollowFunctionChangesAndKeyboardEditsAreIsolated()
    {
        var keyboard = new KeyboardConfiguration
        {
            Keys = new KeyBindings
            {
                Pan = new PanKeys { Left = "A" },
                Function = new Dictionary<string, string> { ["F1"] = "wide" },
            },
            Functions = new Dictionary<string, SpecialFunctionConfiguration>
            {
                ["wide"] = new KeySpecialFunctionConfiguration { Index = 1 },
            },
        };
        var draft = Draft(keyboard);
        var before = draft.ToConfig();
        var entry = draft.Interfaces[0];
        entry.Fields.OfType<TextField>().Single(field => field.Key == "keys.pan.left").Value = "Left";
        var inputs = entry.Fields.OfType<KeyboardInputsField>().Single();
        inputs.AddRowCommand.Execute(null);
        var input = Assert.Single(inputs.Rows);
        input.Key = "D1";
        input.Value = "2";
        var row = Assert.Single(Functions(draft).Rows);
        row.Name = "close";

        var current = Assert.IsType<KeyboardConfiguration>(draft.ToConfig().Interfaces[0]);
        Assert.NotNull(current.Keys.Pan);
        Assert.NotNull(current.Keys.Input);
        Assert.NotNull(current.Keys.Function);
        Assert.Equal("Left", current.Keys.Pan.Left);
        Assert.Equal(2, current.Keys.Input["D1"]);
        Assert.Equal("close", current.Keys.Function["F1"]);
        Assert.Equal("close", Assert.Single(entry.Fields.OfType<KeyboardFunctionsField>().Single().Rows).Value);
        foreach (var old in new[] { keyboard, Assert.IsType<KeyboardConfiguration>(before.Interfaces[0]) })
        {
            Assert.NotNull(old.Keys.Pan);
            Assert.NotNull(old.Keys.Function);
            Assert.Equal("A", old.Keys.Pan.Left);
            Assert.Equal("wide", old.Keys.Function["F1"]);
            Assert.Null(old.Keys.Input);
        }

        Functions(draft).RemoveRowCommand.Execute(row);
        Assert.Empty(entry.Fields.OfType<KeyboardFunctionsField>().Single().Rows);
        var afterRemove = Assert.IsType<KeyboardConfiguration>(draft.ToConfig().Interfaces[0]);
        Assert.NotNull(afterRemove.Keys.Function);
        Assert.Empty(afterRemove.Keys.Function);
        Assert.True(draft.CanSave);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void PendingRenamesPreserveEachBinding(bool keyboard, bool swap)
    {
        ControlInterfaceConfiguration control = keyboard
            ? new KeyboardConfiguration
            {
                Keys = new KeyBindings
                {
                    Function = new Dictionary<string, string> { ["F1"] = "A", ["F2"] = "B" },
                },
            }
            : new GamepadConfiguration
            {
                Pad = new PadBindings
                {
                    Default = new Dictionary<ButtonDirection, string> { [ButtonDirection.Up] = "A", [ButtonDirection.Down] = "B" },
                    Alt = new Dictionary<ButtonDirection, string> { [ButtonDirection.Up] = "A", [ButtonDirection.Down] = "B" },
                    AltLower = new Dictionary<ButtonDirection, string> { [ButtonDirection.Up] = "A", [ButtonDirection.Down] = "B" },
                },
            };
        control.Functions = new Dictionary<string, SpecialFunctionConfiguration>
        {
            ["A"] = new KeySpecialFunctionConfiguration { Index = 1 },
            ["B"] = new KeySpecialFunctionConfiguration { Index = 2 },
        };
        var draft = Draft(control);
        var snapshot = draft.ToConfig();
        var functions = Functions(draft);

        functions.Rows[0].Name = "B";
        Assert.False(draft.CanSave);
        functions.Rows[1].Name = swap ? "A" : "C";

        Assert.True(draft.CanSave);
        var result = Assert.IsAssignableFrom<ControlInterfaceConfiguration>(draft.ToConfig().Interfaces[0]);
        Assert.Equal(1, Assert.IsType<KeySpecialFunctionConfiguration>(result.Functions!["B"]).Index);
        Assert.Equal(2, Assert.IsType<KeySpecialFunctionConfiguration>(result.Functions[swap ? "A" : "C"]).Index);
        if (result is KeyboardConfiguration keys)
        {
            Assert.NotNull(keys.Keys.Function);
            Assert.Equal("B", keys.Keys.Function["F1"]);
            Assert.Equal(swap ? "A" : "C", keys.Keys.Function["F2"]);
            var rows = draft.Interfaces[0].Fields.OfType<KeyboardFunctionsField>().Single().Rows;
            Assert.Equal("B", rows[0].Value);
            Assert.Equal(swap ? "A" : "C", rows[1].Value);
            var snapshotFunctions = Assert.IsType<KeyboardConfiguration>(snapshot.Interfaces[0]).Keys.Function;
            Assert.NotNull(snapshotFunctions);
            Assert.Equal("A", snapshotFunctions["F1"]);
        }
        else
        {
            var pad = Assert.IsType<GamepadConfiguration>(result).Pad!;
            foreach (var bindings in new[] { pad.Default!, pad.Alt!, pad.AltLower! })
            {
                Assert.Equal("B", bindings[ButtonDirection.Up]);
                Assert.Equal(swap ? "A" : "C", bindings[ButtonDirection.Down]);
            }

            Assert.Equal("A", Assert.IsType<GamepadConfiguration>(snapshot.Interfaces[0]).Pad!.Default![ButtonDirection.Up]);
        }

        var reloaded = ConfigLoader.Load(ConfigWriter.Write(draft.ToConfig()), out var issues);
        Assert.Empty(issues);
        Assert.Equal(ConfigWriter.Write(draft.ToConfig()), ConfigWriter.Write(reloaded));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RemovingAConflictingFunctionKeepsPendingRenameBindings(bool keyboard)
    {
        ControlInterfaceConfiguration control = keyboard
            ? new KeyboardConfiguration
            {
                Keys = new KeyBindings { Function = new Dictionary<string, string> { ["F1"] = "A", ["F2"] = "B" } },
            }
            : new GamepadConfiguration
            {
                Pad = new PadBindings
                {
                    Default = new Dictionary<ButtonDirection, string> { [ButtonDirection.Up] = "A", [ButtonDirection.Down] = "B" },
                },
            };
        control.Functions = new Dictionary<string, SpecialFunctionConfiguration>
        {
            ["A"] = new KeySpecialFunctionConfiguration { Index = 1 },
            ["B"] = new KeySpecialFunctionConfiguration { Index = 2 },
        };
        var draft = Draft(control);
        var functions = Functions(draft);
        functions.Rows[0].Name = "B";
        functions.RemoveRowCommand.Execute(functions.Rows[1]);

        Assert.True(draft.CanSave);
        if (keyboard)
        {
            var bindings = Assert.IsType<KeyboardConfiguration>(draft.ToConfig().Interfaces[0]).Keys.Function!;
            Assert.Equal("B", bindings["F1"]);
            Assert.DoesNotContain("F2", bindings.Keys);
        }
        else
        {
            var bindings = Assert.IsType<GamepadConfiguration>(draft.ToConfig().Interfaces[0]).Pad!.Default!;
            Assert.Equal("B", bindings[ButtonDirection.Up]);
            Assert.DoesNotContain(ButtonDirection.Down, bindings.Keys);
        }
    }

    [Fact]
    public void NewFunctionAvoidsNamesPendingRename()
    {
        var control = new KeyboardConfiguration
        {
            Functions = new Dictionary<string, SpecialFunctionConfiguration>
            {
                ["function1"] = new KeySpecialFunctionConfiguration { Index = 1 },
                ["other"] = new KeySpecialFunctionConfiguration { Index = 2 },
            },
        };
        var draft = Draft(control);
        var functions = Functions(draft);
        functions.Rows[0].Name = "other";
        functions.AddRowCommand.Execute(null);
        Assert.Equal("function2", functions.Rows[2].Name);
        functions.Rows[1].Name = "renamed";

        Assert.True(draft.CanSave);
        Assert.Equal(3, Assert.IsType<KeyboardConfiguration>(draft.ToConfig().Interfaces[0]).Functions!.Count);
    }

    [Fact]
    public void AllKeyboardActionsCanBeEditedAndInvalidOrDuplicateKeysBlockSaving()
    {
        var draft = Draft(new KeyboardConfiguration());
        var entry = draft.Interfaces[0];
        var keyFields = entry.Fields.OfType<TextField>().Where(field => field.Key.StartsWith("keys.", StringComparison.Ordinal)).ToList();
        var keys = new[] { "A", "D", "W", "S", "E", "Q", "R", "F", "Up", "Down", "Left", "Right", "Space", "Return" };
        Assert.Equal(keys.Length, keyFields.Count);
        for (var i = 0; i < keys.Length; i++)
        {
            keyFields[i].Value = keys[i];
        }

        var keyboard = Assert.IsType<KeyboardConfiguration>(draft.ToConfig().Interfaces[0]);
        Assert.NotNull(keyboard.Keys.Pan);
        Assert.NotNull(keyboard.Keys.Tilt);
        Assert.NotNull(keyboard.Keys.Zoom);
        Assert.NotNull(keyboard.Keys.Focus);
        Assert.NotNull(keyboard.Keys.ConnectionChange);
        Assert.Equal("A", keyboard.Keys.Pan.Left);
        Assert.Equal("D", keyboard.Keys.Pan.Right);
        Assert.Equal("W", keyboard.Keys.Tilt.Up);
        Assert.Equal("S", keyboard.Keys.Tilt.Down);
        Assert.Equal("E", keyboard.Keys.Zoom.In);
        Assert.Equal("Q", keyboard.Keys.Zoom.Out);
        Assert.Equal("R", keyboard.Keys.Focus.Near);
        Assert.Equal("F", keyboard.Keys.Focus.Far);
        Assert.Equal("Up", keyboard.Keys.ConnectionChange[ButtonDirection.Up]);
        Assert.Equal("Down", keyboard.Keys.ConnectionChange[ButtonDirection.Down]);
        Assert.Equal("Left", keyboard.Keys.ConnectionChange[ButtonDirection.Left]);
        Assert.Equal("Right", keyboard.Keys.ConnectionChange[ButtonDirection.Right]);
        Assert.Equal("Space", keyboard.Keys.Cut);
        Assert.Equal("Return", keyboard.Keys.Auto);
        Assert.True(draft.CanSave);

        var selectUp = keyFields.Single(field => field.Key == "keys.connectionChange.Up");
        var selectDown = keyFields.Single(field => field.Key == "keys.connectionChange.Down");
        selectUp.Value = "Enter";
        selectDown.Value = "Return";
        Assert.False(draft.CanSave);
        Assert.NotNull(selectUp.Error);
        Assert.NotNull(selectDown.Error);

        selectDown.Value = "Down";
        Assert.True(draft.CanSave);

        selectUp.Value = "1";
        Assert.False(draft.CanSave);
        selectUp.Value = string.Empty;
        Assert.True(draft.CanSave);
        var updated = Assert.IsType<KeyboardConfiguration>(draft.ToConfig().Interfaces[0]);
        Assert.NotNull(updated.Keys.ConnectionChange);
        Assert.DoesNotContain(ButtonDirection.Up, updated.Keys.ConnectionChange.Keys);

        var inputs = entry.Fields.OfType<KeyboardInputsField>().Single();
        inputs.AddRowCommand.Execute(null);
        inputs.AddRowCommand.Execute(null);
        inputs.Rows[0].Key = "D1";
        inputs.Rows[0].Value = "1";
        inputs.Rows[1].Key = "d1";
        inputs.Rows[1].Value = "2";
        Assert.False(draft.CanSave);
        inputs.Rows[1].Key = "D2";
        inputs.Rows[1].Value = "-1";
        Assert.False(draft.CanSave);
        inputs.Rows[1].Value = "2";
        Assert.True(draft.CanSave);
    }

    [Fact]
    public void DirectionalValidationRejectsNullSourceMapsAndEditorPreservesEmptyMaps()
    {
        var invalid = new GamepadConfiguration
        {
            Instance = 1,
            VideoMixer = 1,
            ConnectionChange = new DirectionalConnectionChangeConfiguration
            {
                Directions = new Dictionary<int, IReadOnlyDictionary<ButtonDirection, int>>
                {
                    [1] = new Dictionary<ButtonDirection, int> { [ButtonDirection.Right] = 2 },
                    [2] = null!,
                },
            },
        };
        Assert.Contains(invalid.Validate(), problem => problem.Path == "connectionChange.directions.2");

        var valid = new GamepadConfiguration
        {
            Instance = 1,
            VideoMixer = 1,
            ConnectionChange = new DirectionalConnectionChangeConfiguration
            {
                Directions = new Dictionary<int, IReadOnlyDictionary<ButtonDirection, int>>
                {
                    [5] = new Dictionary<ButtonDirection, int>(),
                    [2] = new Dictionary<ButtonDirection, int> { [ButtonDirection.Right] = 3 },
                },
            },
        };
        var draft = EntryDraft.Interface(new Localizer(), valid);
        var bindings = Assert.Single(draft.Fields.OfType<GamepadBindingsField>());
        bindings.SelectedControl = GamepadEditableControl.DPadUp;
        var map = Assert.Single(bindings.SelectionFields.OfType<MapField>());
        map.AddRowCommand.Execute(null);
        map.Rows[0].Key = "2";
        map.Rows[0].Value = "4";

        var saved = Assert.IsType<DirectionalConnectionChangeConfiguration>(
            Assert.IsType<GamepadConfiguration>(draft.ToEntry()).ConnectionChange);
        Assert.True(saved.Directions.ContainsKey(5));
        Assert.Empty(saved.Directions[5]);
        Assert.Equal(4, saved.Directions[2][ButtonDirection.Up]);
    }

    [Fact]
    public void FacePickerUsesOrdinalMatchingAndShowsInheritedBindings()
    {
        var pad = new GamepadConfiguration
        {
            Instance = 1,
            VideoMixer = 1,
            Functions = new Dictionary<string, SpecialFunctionConfiguration>
            {
                ["Wide"] = new KeySpecialFunctionConfiguration { Index = 1 },
                ["wide"] = new KeySpecialFunctionConfiguration { Index = 2 },
            },
            Pad = new PadBindings
            {
                Default = new Dictionary<ButtonDirection, string> { [ButtonDirection.Up] = "wide" },
            },
        };
        var draft = EntryDraft.Interface(new Localizer(), pad);
        var bindings = Assert.Single(draft.Fields.OfType<GamepadBindingsField>());
        bindings.SelectedControl = GamepadEditableControl.FaceUp;
        var choice = Assert.Single(bindings.SelectionFields.OfType<ChoiceField>());
        Assert.Equal("wide", choice.SelectedOption?.Value);

        bindings.Modifier.Value = "alt";
        Assert.Contains("△: wide (default)", bindings.FaceLabels, StringComparison.Ordinal);
        var altChoice = Assert.Single(bindings.SelectionFields.OfType<ChoiceField>());
        Assert.Equal("edit.inherited", altChoice.Items[0].CaptionKey);
    }

    [Fact]
    public void RenamingFunctionToleratesNullKeyboardFunctionBinding()
    {
        var control = new KeyboardConfiguration
        {
            Functions = new Dictionary<string, SpecialFunctionConfiguration>
            {
                ["wide"] = new KeySpecialFunctionConfiguration { Index = 1 },
            },
            Keys = new KeyBindings
            {
                Function = new Dictionary<string, string>
                {
                    ["F1"] = null!,
                    ["F2"] = "wide",
                },
            },
        };
        var draft = Draft(control);
        var functions = Functions(draft);
        var bindings = draft.Interfaces[0].Fields.OfType<KeyboardFunctionsField>().Single();

        functions.Rows[0].Name = "tight";

        Assert.Equal(2, bindings.Rows.Count);
        Assert.Null(bindings.Rows[0].Value);
        Assert.Equal("tight", bindings.Rows[1].Value);
        Assert.NotNull(bindings.Error);
    }

    private static ConfigDraft Draft(ControlInterfaceConfiguration control)
    {
        control.Instance = 1;
        control.VideoMixer = 1;
        return ConfigDraft.From(new Localizer(), new RootConfig([], [new PassthroughConfiguration { Instance = 1 }], [control]));
    }

    private static FunctionsField Functions(ConfigDraft draft) => draft.Interfaces[0].Fields.OfType<FunctionsField>().Single();

    private static ChoiceField Choice(FunctionRow row, string key) => row.Fields.OfType<ChoiceField>().Single(field => field.Key == key);

    private static NumberField Number(FunctionRow row, string key) => row.Fields.OfType<NumberField>().Single(field => field.Key == key);

    private static TextField Text(FunctionRow row, string key) => row.Fields.OfType<TextField>().Single(field => field.Key == key);
}
