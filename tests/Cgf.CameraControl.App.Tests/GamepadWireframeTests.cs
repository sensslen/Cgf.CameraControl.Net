using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Cgf.CameraControl.App.Configuration;
using Cgf.CameraControl.App.Editing;
using Cgf.CameraControl.App.Localization;
using Cgf.CameraControl.App.Views;
using Cgf.CameraControl.Core.Configuration;
using Cgf.CameraControl.Input.Sdl.Hmi.Gamepad.Shared;
using Cgf.CameraControl.Input.Sdl.Hmi.Gamepad.Shared.ConnectionChange;

namespace Cgf.CameraControl.App.Tests;

public class GamepadWireframeTests
{
    [Theory]
    [InlineData(true, 1, 0, 9, 0)]
    [InlineData(true, -1, 0, -9, 0)]
    [InlineData(true, 0, -1, 0, 9)]
    [InlineData(true, 0, 1, 0, -9)]
    [InlineData(false, 1, 0, -9, 0)]
    [InlineData(false, -1, 0, 9, 0)]
    [InlineData(false, 0, 1, 0, -9)]
    [InlineData(false, 0, -1, 0, 9)]
    [InlineData(true, 0, 0, 0, 0)]
    [InlineData(false, 0, 0, 0, 0)]
    public void CameraCoordinatesDrawThePhysicalStickDirection(
        bool left, double x, double y, double screenX, double screenY)
    {
        Assert.Equal(new Point(screenX, screenY),
            GamepadWireframe.StickOffset(new StickPosition(x, y), left));
    }

    [Collection("Avalonia UI")]
    public class GamepadEditorTests
    {
        [Theory]
        [InlineData("alt")]
        [InlineData("altLower")]
        public async Task DirectModifierSetsDistinguishFallbackFromExplicitlyEmpty(string set)
        {
            var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GamepadEditorTests).Assembly);
            await session.Dispatch(() =>
            {
                var draft = EntryDraft.Interface(new Localizer(), new GamepadConfiguration
                {
                    Instance = 1,
                    VideoMixer = 1,
                    ConnectionChange = new DirectConnectionChangeConfiguration
                    {
                        Default = new Dictionary<ButtonDirection, int> { [ButtonDirection.Up] = 4 },
                        Alt = set == "alt" ? null : new Dictionary<ButtonDirection, int>(),
                        AltLower = set == "altLower" ? null : new Dictionary<ButtonDirection, int>(),
                    },
                });
                var editor = new EntryEditorView { DataContext = draft };
                var window = new Window { Width = 720, Height = 1100, Content = editor };
                window.Show();
                try
                {
                    Dispatcher.UIThread.RunJobs();
                    var binding = Assert.Single(draft.Fields.OfType<GamepadBindingsField>());
                    var view = Assert.Single(editor.GetVisualDescendants().OfType<GamepadBindingsView>());
                    view.BringIntoView();
                    Dispatcher.UIThread.RunJobs();
                    var pad = Assert.Single(view.GetVisualDescendants().OfType<GamepadWireframe>()).FindControl<Canvas>("Pad");
                    Assert.NotNull(pad);
                    Click(window, pad, new Point(95, 77));
                    binding.Modifier.Value = set;
                    Dispatcher.UIThread.RunJobs();
                    Assert.NotNull(binding.DirectOverride);
                    Assert.False(binding.DirectOverride.Value);
                    Assert.False(binding.CanEditSelection);
                    Assert.Equal("4", Assert.Single(binding.SelectionFields.OfType<NumberField>()).Value);
                    AssertDirectSelection(4, absent: true);
                    ToggleOverride(true);
                    Assert.True(binding.CanEditSelection);
                    AssertDirectSelection(null, absent: false);

                    var field = Assert.Single(binding.SelectionFields.OfType<NumberField>());
                    var box = Assert.Single(view.GetVisualDescendants().OfType<TextBox>(), box => box.DataContext == field);
                    Assert.True(box.IsEffectivelyEnabled);
                    box.Text = "7";
                    Dispatcher.UIThread.RunJobs();
                    AssertDirectSelection(7, absent: false);
                    box.Text = string.Empty;
                    Dispatcher.UIThread.RunJobs();
                    AssertDirectSelection(null, absent: false);
                    Assert.True(binding.DirectOverride.Value);

                    ToggleOverride(false);
                    Assert.False(binding.CanEditSelection);
                    AssertDirectSelection(4, absent: true);
                    binding.Modifier.Value = "default";
                    Assert.Null(binding.DirectOverride);
                    Assert.True(binding.CanEditSelection);

                    void ToggleOverride(bool value)
                    {
                        var checkbox = Assert.Single(view.GetVisualDescendants().OfType<CheckBox>(),
                            box => box.DataContext == binding.DirectOverride);
                        checkbox.IsChecked = value;
                        Dispatcher.UIThread.RunJobs();
                    }

                    void AssertDirectSelection(int? expected, bool absent)
                    {
                        var config = Assert.IsType<DirectConnectionChangeConfiguration>(Reload(draft).ConnectionChange);
                        var map = set == "alt" ? config.Alt : config.AltLower;
                        Assert.Equal(absent, map is null);
                        Assert.NotNull(set == "alt" ? config.AltLower : config.Alt);
                        var modifiers = new AltKeyConfiguration(set == "alt", set == "altLower");
                        Assert.Equal(expected, new DirectConnectionChange(config).Next(ButtonDirection.Up, 1, modifiers));
                    }
                }
                finally
                {
                    window.Close();
                }
            }, TestContext.Current.CancellationToken);
        }

        [Fact]
        public async Task EntryEditorClicksPersistModifierBindingsAndFollowFunctionChanges()
        {
            var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GamepadEditorTests).Assembly);
            await session.Dispatch(() =>
            {
                var original = new GamepadConfiguration
                {
                    Instance = 1,
                    VideoMixer = 1,
                    Functions = new Dictionary<string, SpecialFunctionConfiguration>
                    {
                        ["wide"] = new KeySpecialFunctionConfiguration { Index = 1 },
                        ["tight"] = new KeySpecialFunctionConfiguration { Index = 2 },
                    },
                };
                var draft = EntryDraft.Interface(new Localizer(), original);
                var editor = new EntryEditorView { DataContext = draft };
                var window = new Window { Width = 720, Height = 1100, Content = editor };
                window.Show();
                try
                {
                    Dispatcher.UIThread.RunJobs();
                    var binding = Assert.Single(draft.Fields.OfType<GamepadBindingsField>());
                    var functions = Assert.Single(draft.Fields.OfType<FunctionsField>());
                    var view = Assert.Single(editor.GetVisualDescendants().OfType<GamepadBindingsView>());
                    view.BringIntoView();
                    Dispatcher.UIThread.RunJobs();
                    var wireframe = Assert.Single(view.GetVisualDescendants().OfType<GamepadWireframe>());
                    var pad = wireframe.FindControl<Canvas>("Pad")!;
                    Click(window, pad, new Point(265, 76));
                    Assert.Equal(GamepadEditableControl.FaceUp, binding.SelectedControl);
                    var choice = Assert.Single(binding.SelectionFields.OfType<ChoiceField>());
                    var combo = Assert.Single(view.GetVisualDescendants().OfType<ComboBox>(), box => box.DataContext == choice);
                    combo.SelectedItem = choice.Items.Single(option => option.Value == "wide");
                    Dispatcher.UIThread.RunJobs();
                    Assert.Contains("△: wide", binding.FaceLabels, StringComparison.Ordinal);

                    foreach (var set in new[] { "alt", "altLower" })
                    {
                        binding.Modifier.Value = set;
                        Assert.Single(binding.SelectionFields.OfType<ChoiceField>()).Value = "tight";
                    }

                    binding.Modifier.Value = "default";
                    functions.Rows.Single(row => row.Name == "wide").Name = "wider";
                    Assert.Contains("△: wider", binding.FaceLabels, StringComparison.Ordinal);
                    choice = Assert.Single(binding.SelectionFields.OfType<ChoiceField>());
                    Assert.Equal("wider", choice.Value);
                    Assert.Contains("wider", choice.Options);
                    Assert.DoesNotContain("wide", choice.Options);
                    functions.Rows.Single(row => row.Name == "tight").Fields.OfType<NumberField>().Single().Value = "3";

                    var saved = Reload(draft);
                    Assert.Equal("wider", saved.Pad!.Default![ButtonDirection.Up]);
                    Assert.Equal("tight", saved.Pad.Alt![ButtonDirection.Up]);
                    Assert.Equal("tight", saved.Pad.AltLower![ButtonDirection.Up]);
                    Assert.Null(original.Pad);
                    functions.RemoveRowCommand.Execute(functions.Rows.Single(row => row.Name == "wider"));
                    choice = Assert.Single(binding.SelectionFields.OfType<ChoiceField>());
                    Assert.Equal(string.Empty, choice.Value);
                    Assert.DoesNotContain("wider", choice.Options);
                    Assert.DoesNotContain("wider", binding.FaceLabels, StringComparison.Ordinal);
                    Assert.False(Reload(draft).Pad!.Default!.ContainsKey(ButtonDirection.Up));
                }
                finally
                {
                    window.Close();
                }
            }, TestContext.Current.CancellationToken);
        }

        [Fact]
        public async Task ClickingDirectionsEditsDirectSetsAndDirectionalSteps()
        {
            var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GamepadEditorTests).Assembly);
            await session.Dispatch(() =>
            {
                var original = new GamepadConfiguration
                {
                    Instance = 1,
                    VideoMixer = 1,
                    ConnectionChange = new DirectConnectionChangeConfiguration
                    {
                        Default = new Dictionary<ButtonDirection, int> { [ButtonDirection.Right] = 9 },
                    },
                };
                var draft = EntryDraft.Interface(new Localizer(), original);
                var binding = Assert.Single(draft.Fields.OfType<GamepadBindingsField>());
                var editor = new EntryEditorView { DataContext = draft };
                var window = new Window { Width = 720, Height = 1100, Content = editor };
                window.Show();
                try
                {
                    Dispatcher.UIThread.RunJobs();
                    var view = Assert.Single(editor.GetVisualDescendants().OfType<GamepadBindingsView>());
                    view.BringIntoView();
                    Dispatcher.UIThread.RunJobs();
                    var pad = Assert.Single(view.GetVisualDescendants().OfType<GamepadWireframe>()).FindControl<Canvas>("Pad")!;
                    Click(window, pad, new Point(95, 77));
                    Assert.Equal(GamepadEditableControl.DPadUp, binding.SelectedControl);
                    var number = Assert.Single(binding.SelectionFields.OfType<NumberField>());
                    var box = Assert.Single(view.GetVisualDescendants().OfType<TextBox>(), box => box.DataContext == number);
                    box.Text = "4";
                    Dispatcher.UIThread.RunJobs();
                    binding.Modifier.Value = "alt";
                    Assert.Single(binding.SelectionFields.OfType<NumberField>()).Value = "5";
                    binding.Modifier.Value = "altLower";
                    Assert.Single(binding.SelectionFields.OfType<NumberField>()).Value = "6";
                    var direct = Assert.IsType<DirectConnectionChangeConfiguration>(Reload(draft).ConnectionChange);
                    Assert.Equal(4, direct.Default[ButtonDirection.Up]);
                    Assert.Equal(9, direct.Default[ButtonDirection.Right]);
                    Assert.Equal(5, direct.Alt![ButtonDirection.Up]);
                    Assert.Equal(6, direct.AltLower![ButtonDirection.Up]);
                    Assert.False(((DirectConnectionChangeConfiguration)original.ConnectionChange).Default.ContainsKey(ButtonDirection.Up));

                    binding.Modifier.Value = "default";
                    number = Assert.Single(binding.SelectionFields.OfType<NumberField>());
                    number.Value = "not a number";
                    Assert.NotNull(binding.Error);
                    binding.SelectedControl = GamepadEditableControl.DPadRight;
                    Assert.NotNull(binding.Error);
                    Assert.Contains("D-pad ↑", binding.Error, StringComparison.Ordinal);
                    binding.SelectedControl = GamepadEditableControl.DPadUp;
                    Assert.Equal("not a number", Assert.Single(binding.SelectionFields.OfType<NumberField>()).Value);
                    number.Value = string.Empty;
                    Assert.Null(binding.Error);
                    Assert.False(((DirectConnectionChangeConfiguration)Reload(draft).ConnectionChange).Default.ContainsKey(ButtonDirection.Up));

                    binding.ConnectionType.Value = "directional";
                    var map = Assert.Single(binding.SelectionFields.OfType<MapField>());
                    map.AddRowCommand.Execute(null);
                    map.Rows[0].Key = "2";
                    map.Rows[0].Value = "7";
                    binding.SelectedControl = GamepadEditableControl.DPadRight;
                    var right = Assert.Single(binding.SelectionFields.OfType<MapField>());
                    right.AddRowCommand.Execute(null);
                    right.Rows[0].Key = "2";
                    right.Rows[0].Value = "8";
                    var directional = Assert.IsType<DirectionalConnectionChangeConfiguration>(Reload(draft).ConnectionChange);
                    Assert.Equal(7, directional.Directions[2][ButtonDirection.Up]);
                    Assert.Equal(8, directional.Directions[2][ButtonDirection.Right]);
                    right.RemoveRowCommand.Execute(right.Rows[0]);
                    Assert.Equal(7, ((DirectionalConnectionChangeConfiguration)Reload(draft).ConnectionChange).Directions[2][ButtonDirection.Up]);
                }
                finally
                {
                    window.Close();
                }
            }, TestContext.Current.CancellationToken);
        }

        private static GamepadConfiguration Reload(EntryDraft<InterfaceConfiguration> draft)
        {
            var json = ConfigWriter.Write(new RootConfig([], [], [draft.ToEntry()]));
            var loaded = ConfigLoader.Load(json, out var issues);
            Assert.Empty(issues);
            return Assert.IsType<GamepadConfiguration>(Assert.Single(loaded.Interfaces));
        }

        [Fact]
        public async Task DrawingSelectsEditableControlsButNotFixedControls()
        {
            var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GamepadEditorTests).Assembly);
            await session.Dispatch(() =>
            {
                var view = new GamepadWireframe { IsEditing = true };
                var window = new Window { Width = 600, Height = 400, Content = view };
                window.Show();
                try
                {
                    Dispatcher.UIThread.RunJobs();
                    var pad = view.FindControl<Canvas>("Pad");
                    Assert.NotNull(pad);
                    var knobs = pad.Children.OfType<Avalonia.Controls.Shapes.Path>().Where(p => p.Classes.Contains("knob")).ToList();
                    Assert.Equal(2, knobs.Count);
                    Assert.Equal(138, Canvas.GetLeft(knobs[0]));
                    Assert.Equal(124, Canvas.GetTop(knobs[0]));
                    Assert.Equal(222, Canvas.GetLeft(knobs[1]));
                    Assert.Equal(124, Canvas.GetTop(knobs[1]));
                    var legend = view.FindControl<ScrollViewer>("LegendScroller");
                    Assert.NotNull(legend);
                    Assert.False(legend.IsVisible);

                    (Point Point, GamepadEditableControl Control)[] targets =
                    [
                        (new(95, 77), GamepadEditableControl.DPadUp),
                        (new(95, 107), GamepadEditableControl.DPadDown),
                        (new(80, 92), GamepadEditableControl.DPadLeft),
                        (new(110, 92), GamepadEditableControl.DPadRight),
                        (new(265, 76), GamepadEditableControl.FaceUp),
                        (new(265, 108), GamepadEditableControl.FaceDown),
                        (new(249, 92), GamepadEditableControl.FaceLeft),
                        (new(281, 92), GamepadEditableControl.FaceRight),
                    ];
                    foreach (var (point, control) in targets)
                    {
                        Click(window, pad, point);
                        Assert.Equal(control, view.SelectedControl);
                    }

                    Click(window, pad, new Point(138, 124));
                    Click(window, pad, new Point(222, 124));
                    Click(window, pad, new Point(180, 130));
                    Click(window, pad, new Point(65, 37));
                    Click(window, pad, new Point(295, 37));
                    Click(window, pad, new Point(65, 22));
                    Click(window, pad, new Point(295, 22));
                    Assert.Equal(GamepadEditableControl.FaceRight, view.SelectedControl);

                    view.SelectedControl = GamepadEditableControl.DPadUp;
                    var selected = Assert.Single(view.GetVisualDescendants().OfType<Button>(), b => b.Classes.Contains("selected"));
                    Assert.Equal("D-pad ↑", AutomationProperties.GetName(selected));

                    view.IsEditing = false;
                    Assert.True(legend.IsVisible);
                    Click(window, pad, new Point(265, 76));
                    Assert.Equal(GamepadEditableControl.DPadUp, view.SelectedControl);
                    Assert.DoesNotContain(view.GetVisualDescendants().OfType<Button>(), b => b.Classes.Contains("pad-editor") && b.IsVisible);
                }
                finally
                {
                    window.Close();
                }
            }, TestContext.Current.CancellationToken);
        }

        private static void Click(Window window, Canvas pad, Point point)
        {
            var position = Assert.IsType<Point>(pad.TranslatePoint(point, window));
            window.MouseDown(position, MouseButton.Left);
            window.MouseUp(position, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }
    }
}
