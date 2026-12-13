using Cgf.CameraControl.App.Configuration;
using Cgf.CameraControl.App.Editing;
using Cgf.CameraControl.App.Localization;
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
                    row.Fields.OfType<IndexesField>().Single().Value = "1, 3, 5";
                    break;
                case "macroToggle":
                    Number(row, "indexOn").Value = "8";
                    Number(row, "indexOff").Value = "9";
                    Choice(row, "condition").Value = "aux_selection";
                    Number(row, "condition.aux").Value = "2";
                    Number(row, "condition.selection").Value = "3";
                    break;
                case "scene":
                    row.Fields.OfType<TextField>().Single().Value = "wide";
                    break;
            }

            Assert.True(draft.CanSave);
            var loaded = ConfigLoader.Load(ConfigWriter.Write(draft.ToConfig()), out var issues);
            Assert.Empty(issues);
            var result = Assert.IsAssignableFrom<ControlInterfaceConfiguration>(Assert.Single(loaded.Interfaces));
            Assert.Single(result.Functions!);
            Assert.Equal(type, Assert.Single(functions.Rows).Fields.OfType<ChoiceField>().First().Value);
            Assert.Equal(ConfigWriter.Write(draft.ToConfig()), ConfigWriter.Write(loaded));

            functions.RemoveRowCommand.Execute(row);
            Assert.Empty(Assert.IsAssignableFrom<ControlInterfaceConfiguration>(draft.ToConfig().Interfaces[0]).Functions!);
        }
    }

    [Fact]
    public void InvalidNamesParametersAndKeyboardBindingsBlockSaving()
    {
        var draft = Draft(new KeyboardConfiguration());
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
        Number(first, "index").Value = "bad";
        Assert.False(draft.CanSave);
        Number(first, "index").Value = "1";
        Choice(first, "type").Value = "macroLoop";
        first.Fields.OfType<IndexesField>().Single().Value = "1, nope";
        Assert.False(draft.CanSave);
        first.Fields.OfType<IndexesField>().Single().Value = "1, -1";
        Assert.False(draft.CanSave);
        first.Fields.OfType<IndexesField>().Single().Value = "1, 2";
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
        first.Fields.OfType<TextField>().Single().Value = "wide";
        Assert.True(draft.CanSave);

        var bindings = draft.Interfaces[0].Fields.OfType<KeyboardFunctionsField>().Single();
        bindings.AddRowCommand.Execute(null);
        var binding = Assert.Single(bindings.Rows);
        binding.Key = "not-a-key";
        binding.Name = first.Name;
        Assert.False(draft.CanSave);
        binding.Key = "F1";
        Assert.True(draft.CanSave);
        binding.Name = "missing";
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
        entry.Fields.OfType<KeyboardKeyField>().Single(field => field.Key == "keys.pan.left").Value = "Left";
        var inputs = entry.Fields.OfType<KeyboardInputsField>().Single();
        inputs.AddRowCommand.Execute(null);
        var input = Assert.Single(inputs.Rows);
        input.Key = "D1";
        input.Input = "2";
        var row = Assert.Single(Functions(draft).Rows);
        row.Name = "close";

        var current = Assert.IsType<KeyboardConfiguration>(draft.ToConfig().Interfaces[0]);
        Assert.Equal("Left", current.Keys.Pan!.Left);
        Assert.Equal(2, current.Keys.Input!["D1"]);
        Assert.Equal("close", current.Keys.Function!["F1"]);
        Assert.Equal("close", Assert.Single(entry.Fields.OfType<KeyboardFunctionsField>().Single().Rows).Name);
        foreach (var old in new[] { keyboard, Assert.IsType<KeyboardConfiguration>(before.Interfaces[0]) })
        {
            Assert.Equal("A", old.Keys.Pan!.Left);
            Assert.Equal("wide", old.Keys.Function!["F1"]);
            Assert.Null(old.Keys.Input);
        }

        Functions(draft).RemoveRowCommand.Execute(row);
        Assert.Empty(entry.Fields.OfType<KeyboardFunctionsField>().Single().Rows);
        Assert.Empty(Assert.IsType<KeyboardConfiguration>(draft.ToConfig().Interfaces[0]).Keys.Function!);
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
            Assert.Equal("B", keys.Keys.Function!["F1"]);
            Assert.Equal(swap ? "A" : "C", keys.Keys.Function["F2"]);
            var rows = draft.Interfaces[0].Fields.OfType<KeyboardFunctionsField>().Single().Rows;
            Assert.Equal("B", rows[0].Name);
            Assert.Equal(swap ? "A" : "C", rows[1].Name);
            Assert.Equal("A", Assert.IsType<KeyboardConfiguration>(snapshot.Interfaces[0]).Keys.Function!["F1"]);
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
    public void AllKeyboardActionsCanBeEditedAndInvalidKeysBlockSaving()
    {
        var draft = Draft(new KeyboardConfiguration());
        var entry = draft.Interfaces[0];
        foreach (var field in entry.Fields.OfType<KeyboardKeyField>())
        {
            field.Value = "F1";
        }

        var keyboard = Assert.IsType<KeyboardConfiguration>(draft.ToConfig().Interfaces[0]);
        Assert.Equal("F1", keyboard.Keys.Pan!.Left);
        Assert.Equal("F1", keyboard.Keys.Pan.Right);
        Assert.Equal("F1", keyboard.Keys.Tilt!.Up);
        Assert.Equal("F1", keyboard.Keys.Tilt.Down);
        Assert.Equal("F1", keyboard.Keys.Zoom!.In);
        Assert.Equal("F1", keyboard.Keys.Zoom.Out);
        Assert.Equal("F1", keyboard.Keys.Focus!.Near);
        Assert.Equal("F1", keyboard.Keys.Focus.Far);
        Assert.Equal(4, keyboard.Keys.ConnectionChange!.Count);
        Assert.All(keyboard.Keys.ConnectionChange.Values, key => Assert.Equal("F1", key));
        Assert.Equal("F1", keyboard.Keys.Cut);
        Assert.Equal("F1", keyboard.Keys.Auto);
        Assert.True(draft.CanSave);
        var select = entry.Fields.OfType<KeyboardKeyField>().Single(field => field.Key == "keys.connectionChange.Up");
        select.Value = "not-a-key";
        Assert.False(draft.CanSave);
        select.Value = string.Empty;
        Assert.True(draft.CanSave);
        Assert.DoesNotContain(ButtonDirection.Up,
            Assert.IsType<KeyboardConfiguration>(draft.ToConfig().Interfaces[0]).Keys.ConnectionChange!.Keys);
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
}
