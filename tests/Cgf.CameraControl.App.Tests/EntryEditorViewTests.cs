using System.Reactive.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Cgf.CameraControl.App.Configuration;
using Cgf.CameraControl.App.Editing;
using Cgf.CameraControl.App.Hosting;
using Cgf.CameraControl.App.Localization;
using Cgf.CameraControl.App.Views;
using Cgf.CameraControl.Atem.VideoMixer.Blackmagicdesign;
using Cgf.CameraControl.Core.Configuration;
using Cgf.CameraControl.Core.VideoMixer;
using Cgf.CameraControl.Input.Sdl.Hmi.Gamepad.Shared;

[assembly: AvaloniaTestApplication(typeof(Cgf.CameraControl.App.Tests.EntryEditorViewTests))]

namespace Cgf.CameraControl.App.Tests;

[CollectionDefinition("Avalonia UI", DisableParallelization = true)]
public class AvaloniaUiCollection;

public class EntryEditorViewTests
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());

    [Collection("Avalonia UI")]
    public class CameraSpeed
    {
        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public async Task VisibleSliderPartsAlignWithTextboxCenter(bool dark, bool rtl)
        {
            var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EntryEditorViewTests).Assembly);
            await session.Dispatch(() =>
            {
                var editor = new EntryEditorView
                {
                    DataContext = new NewEntry(new Localizer(), EntryKind.Camera, 1) { SelectedType = "viscaoverip" }.Entry,
                };
                var window = new Window
                {
                    Width = 560,
                    Height = 500,
                    Content = editor,
                    FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
                    RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light,
                };
                window.Show();
                try
                {
                    Dispatcher.UIThread.RunJobs();
                    var slider = Assert.Single(editor.GetVisualDescendants().OfType<Slider>());
                    slider.Value = 50;
                    Dispatcher.UIThread.RunJobs();
                    var thumb = Assert.Single(slider.GetVisualDescendants().OfType<Thumb>());
                    var box = Assert.Single(editor.GetVisualDescendants().OfType<TextBox>(),
                        control => control.DataContext is PercentField);
                    var tracks = slider.GetVisualDescendants().OfType<Border>()
                        .Where(control => control.Name == "TrackBackground").ToArray();
                    Assert.Equal(2, tracks.Length);
                    var controls = tracks.Append<Control>(thumb);
                    var center = Assert.IsType<Point>(
                        box.TranslatePoint(new Point(box.Bounds.Width / 2, box.Bounds.Height / 2), window));
                    foreach (var control in controls)
                    {
                        var actual = Assert.IsType<Point>(
                            control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window));
                        Assert.InRange(Math.Abs(actual.Y - center.Y), 0, 0.5);
                    }
                }
                finally
                {
                    window.Close();
                }
            }, TestContext.Current.CancellationToken);
        }

        [Theory]
        [InlineData(false, "viscaoverip")]
        [InlineData(true, "viscaoverip")]
        [InlineData(false, "Websocket.PtzLanc")]
        [InlineData(true, "Websocket.PtzLanc")]
        [InlineData(false, "Signalr.PtzLanc")]
        [InlineData(true, "Signalr.PtzLanc")]
        public async Task CompactInputsKeepSliderTypingAndValidation(bool dark, string type)
        {
            var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EntryEditorViewTests).Assembly);
            await session.Dispatch(() =>
            {
                var strings = new Localizer();
                var entry = new NewEntry(strings, EntryKind.Camera, 1) { SelectedType = type }.Entry;
                var field = Assert.Single(entry.Fields.OfType<PercentField>());
                var editor = new EntryEditorView { DataContext = entry };
                var window = new Window
                {
                    Width = 560,
                    Height = 500,
                    Content = editor,
                    RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light,
                };
                window.Show();
                try
                {
                    Dispatcher.UIThread.RunJobs();
                    var box = Assert.Single(editor.GetVisualDescendants().OfType<TextBox>(),
                        control => control.DataContext == field);
                    var slider = Assert.Single(editor.GetVisualDescendants().OfType<Slider>());
                    Assert.InRange(box.Bounds.Height, 32, 36);
                    Assert.InRange(slider.Bounds.Height, 32, 36);
                    Assert.InRange(Math.Abs(box.Bounds.Height - slider.Bounds.Height), 0, 1);
                    Assert.Equal(strings.Text(field.Label), AutomationProperties.GetName(box));

                    slider.Value = 50;
                    Dispatcher.UIThread.RunJobs();
                    Assert.Equal("50", box.Text);
                    box.Focus();
                    box.SelectAll();
                    window.KeyTextInput("25");
                    Dispatcher.UIThread.RunJobs();
                    Assert.Equal(25, slider.Value);
                    Assert.Contains($"\"{field.Key}\": 25", ConfigWriter.Write(new RootConfig([Assert.IsType<EntryDraft<CameraConfiguration>>(entry).ToEntry()], [], [])), StringComparison.Ordinal);

                    box.SelectAll();
                    window.KeyTextInput("101");
                    Dispatcher.UIThread.RunJobs();
                    var error = Assert.Single(editor.GetVisualDescendants().OfType<TextBlock>(),
                        control => control.DataContext == field && control.Classes.Contains("wrong"));
                    Assert.NotNull(field.Error);
                    Assert.True(error.IsVisible);
                    Assert.Equal(field.Error, error.Text);
                    Assert.IsAssignableFrom<IBrush>(error.Foreground);
                    box.SelectAll();
                    window.KeyPress(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null);
                    window.KeyRelease(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null);
                    Dispatcher.UIThread.RunJobs();
                    Assert.Equal(string.Empty, field.Value);
                    Assert.NotNull(field.Error);
                }
                finally
                {
                    window.Close();
                }
            }, TestContext.Current.CancellationToken);
        }
    }

    [Collection("Avalonia UI")]
    public class MixerChoices
    {
        [Fact]
        public async Task AlignedChoicesKeepFriendlyNamesAndValidation()
        {
            var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EntryEditorViewTests).Assembly);
            await session.Dispatch(() =>
            {
                var strings = new Localizer();
                var entry = new NewEntry(strings, EntryKind.Mixer, 1) { SelectedType = "blackmagicdesign/atem" }.Entry;
                var field = Assert.Single(entry.Fields.OfType<ChoiceField>());
                var editor = new EntryEditorView { DataContext = entry };
                var window = new Window { Width = 560, Height = 500, Content = editor };
                window.Show();
                try
                {
                    Dispatcher.UIThread.RunJobs();
                    var choice = Assert.Single(editor.GetVisualDescendants().OfType<ComboBox>());
                    var address = Assert.Single(editor.GetVisualDescendants().OfType<TextBox>(),
                        control => control.DataContext is TextField);
                    var choicePosition = Assert.IsType<Point>(choice.TranslatePoint(default, window));
                    var addressPosition = Assert.IsType<Point>(address.TranslatePoint(default, window));
                    Assert.InRange(Math.Abs(choicePosition.X - addressPosition.X), 0, 0.5);
                    Assert.Equal(280, choice.Bounds.Width);
                    Assert.Equal(strings.Text(field.Label), AutomationProperties.GetName(choice));

                    field.Value = "invalid";
                    Dispatcher.UIThread.RunJobs();
                    var error = Assert.Single(editor.GetVisualDescendants().OfType<TextBlock>(),
                        control => control.DataContext == field && control.Classes.Contains("wrong"));
                    Assert.Null(choice.SelectedItem);
                    Assert.NotNull(field.Error);
                    Assert.True(error.IsEffectivelyVisible);
                    Assert.Equal(field.Error, error.Text);
                    Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(error));
                    var errorPosition = Assert.IsType<Point>(error.TranslatePoint(default, window));
                    Assert.InRange(Math.Abs(errorPosition.X - choicePosition.X), 0, 0.5);
                    Assert.True(errorPosition.Y >= choicePosition.Y + choice.Bounds.Height);

                    choice.SelectedItem = field.Items[1];
                    Dispatcher.UIThread.RunJobs();
                    Assert.Equal("program", field.Value);
                    Assert.Equal(MixerTallyMode.Program, Assert.IsType<AtemConfiguration>(entry.ToEntry()).TallyMode);
                    Assert.Null(field.Error);
                    Assert.False(error.IsVisible);
                    var caption = field.Items[1].Caption.FirstAsync().Wait();
                    Assert.Contains(choice.GetVisualDescendants().OfType<TextBlock>(),
                        control => control.Text == caption);
                }
                finally
                {
                    window.Close();
                }
            }, TestContext.Current.CancellationToken);
        }
    }

    [Collection("Avalonia UI")]
    public class AddingAnEntry
    {
        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public async Task MinimumDialogSizeKeepsInputsAndFooterReachable(bool rtl, bool dark)
        {
            var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EntryEditorViewTests).Assembly);
            await session.Dispatch(() =>
            {
                var strings = new Localizer();
                var window = new AddEntryWindow
                {
                    DataContext = new NewEntry(strings, EntryKind.Camera, 1),
                    Width = 540,
                    Height = 400,
                    FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
                    RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light,
                };
                try
                {
                    Assert.Equal(540, window.MinWidth);
                    Assert.Equal(400, window.MinHeight);
                    window.Show();
                    Dispatcher.UIThread.RunJobs();
                    var typeSelector = Assert.Single(window.GetVisualDescendants().OfType<ComboBox>(),
                        control => !control.GetVisualAncestors().OfType<EntryEditorView>().Any());
                    Assert.True(typeSelector.IsEffectivelyVisible);
                    Assert.Equal(strings.Text("edit.type"), AutomationProperties.GetName(typeSelector));
                    AssertWithinWindow(typeSelector, window);
                    var editor = Assert.Single(window.GetVisualDescendants().OfType<EntryEditorView>());
                    foreach (var input in editor.GetVisualDescendants().OfType<TextBox>()
                                 .Where(control => control.IsEffectivelyVisible))
                    {
                        var parent = Assert.IsAssignableFrom<Control>(input.Parent);
                        Assert.InRange(input.Bounds.Left, 0, parent.Bounds.Width);
                        Assert.InRange(input.Bounds.Right, 0, parent.Bounds.Width);
                        Assert.InRange(input.Bounds.Height, 32, 36);
                    }

                    var scroll = Assert.Single(editor.GetVisualDescendants().OfType<ScrollViewer>(),
                        control => control.Content is ItemsControl);
                    scroll.ScrollToEnd();
                    Dispatcher.UIThread.RunJobs();
                    var tally = Assert.Single(editor.GetVisualDescendants().OfType<ComboBox>());
                    var position = Assert.IsType<Point>(tally.TranslatePoint(default, scroll));
                    Assert.InRange(position.Y, 0, scroll.Bounds.Height - tally.Bounds.Height);
                    var accept = window.FindControl<Button>("Accept");
                    Assert.NotNull(accept);
                    Assert.False(accept.IsEnabled);
                    var address = Assert.Single(editor.GetVisualDescendants().OfType<TextBox>(),
                        control => control.DataContext is TextField);
                    address.Text = "10.0.0.11";
                    Dispatcher.UIThread.RunJobs();
                    Assert.True(accept.IsEnabled);
                    AssertWithinWindow(accept, window);
                    var cancel = window.FindControl<Button>("Reject");
                    Assert.NotNull(cancel);
                    AssertWithinWindow(cancel, window);
                }
                finally
                {
                    window.Close();
                }
            }, TestContext.Current.CancellationToken);
        }
    }

    private static void AssertWithinWindow(Control control, Window window)
    {
        var topLeft = Assert.IsType<Point>(control.TranslatePoint(default, window));
        var bottomRight = Assert.IsType<Point>(
            control.TranslatePoint(new Point(control.Bounds.Width, control.Bounds.Height), window));
        Assert.InRange(topLeft.X, 0, window.Bounds.Width);
        Assert.InRange(topLeft.Y, 0, window.Bounds.Height);
        Assert.InRange(bottomRight.X, 0, window.Bounds.Width);
        Assert.InRange(bottomRight.Y, 0, window.Bounds.Height);
    }

    [Collection("Avalonia UI")]
    public class SuggestionsAndMaps
    {
        [Fact]
        public async Task OnlyCameraMappingsOfferTheCameraPicker()
        {
            var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EntryEditorViewTests).Assembly);
            await session.Dispatch(() =>
            {
                var entry = new NewEntry(new Localizer(), EntryKind.Interface, 1).Entry;
                var cameras = Assert.IsType<MapField>(entry.CameraMap);
                cameras.AddInput(10);
                cameras.AddInput(20);
                var bindings = Assert.Single(entry.Fields.OfType<GamepadBindingsField>());
                bindings.ConnectionType.Value = "directional";
                bindings.SelectedControl = GamepadEditableControl.DPadUp;
                var directions = Assert.IsType<MapField>(Assert.Single(bindings.SelectionFields));
                directions.AddRowCommand.Execute(null);
                var target = Assert.Single(directions.Rows);
                var editor = new EntryEditorView { DataContext = entry };
                var window = new Window { Width = 700, Height = 1800, Content = editor };
                window.Show();
                try
                {
                    Dispatcher.UIThread.RunJobs();
                    var pickers = editor.GetVisualDescendants().OfType<Button>()
                        .Where(button => button.Classes.Contains("pick") && button.IsEffectivelyVisible)
                        .Select(button => button.DataContext).OfType<MapRow>();
                    Assert.Equal(cameras.Rows, pickers);

                    var input = Assert.Single(editor.GetVisualDescendants().OfType<TextBox>(),
                        box => box.DataContext == target && Grid.GetColumn(box) == 2);
                    input.Text = "2";
                    Assert.Equal("2", target.Value);
                }
                finally
                {
                    window.Close();
                }
            }, TestContext.Current.CancellationToken);
        }

        [Fact]
        public async Task PickerAcceptsUnlistedSerialAndMapButtonsStillEditRows()
        {
            var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EntryEditorViewTests).Assembly);
            await session.Dispatch(() =>
            {
                var strings = new Localizer();
                var entry = new NewEntry(strings, EntryKind.Interface, 1, ["known-pad"]).Entry;
                entry.Problem = "Camera 99 is not configured.";
                var serial = Assert.Single(entry.Fields.OfType<TextField>());
                var map = Assert.Single(entry.Fields.OfType<MapField>());
                var editor = new EntryEditorView { DataContext = entry };
                var window = new Window { Width = 560, Height = 800, Content = editor };
                window.Show();
                try
                {
                    Dispatcher.UIThread.RunJobs();
                    var summary = Assert.Single(editor.GetVisualDescendants().OfType<TextBlock>(),
                        control => control.Text == entry.Problem);
                    Assert.True(summary.IsVisible);
                    Assert.DoesNotContain(summary.GetVisualAncestors(), control => control is ScrollViewer);
                    var picker = Assert.Single(editor.GetVisualDescendants().OfType<AutoCompleteBox>());
                    Assert.True(picker.IsVisible);
                    Assert.InRange(picker.Bounds.Width, 220, 360);
                    picker.Text = "offline-pad";
                    Dispatcher.UIThread.RunJobs();
                    Assert.Equal("offline-pad", serial.Value);
                    Assert.Equal("offline-pad", Assert.IsType<GamepadConfiguration>(entry.ToEntry()).SerialNumber);

                    var add = Assert.Single(editor.GetVisualDescendants().OfType<Button>(),
                        button => button.Command == map.AddRowCommand);
                    Assert.NotNull(add.Command);
                    add.Command.Execute(add.CommandParameter);
                    Dispatcher.UIThread.RunJobs();
                    Assert.Single(map.Rows);
                    var remove = Assert.Single(editor.GetVisualDescendants().OfType<Button>(),
                        button => button.Command == map.RemoveRowCommand);
                    Assert.Equal(strings.Text("edit.delete"), AutomationProperties.GetName(remove));
                    Assert.NotNull(remove.Command);
                    remove.Command.Execute(remove.CommandParameter);
                    Dispatcher.UIThread.RunJobs();
                    Assert.Empty(map.Rows);

                    map.AddRowCommand.Execute(null);
                    map.AddRowCommand.Execute(null);
                    var first = map.Rows[0];
                    var second = map.Rows[1];
                    first.Key = first.Value = second.Key = second.Value = string.Empty;
                    Dispatcher.UIThread.RunJobs();
                    var keys = editor.GetVisualDescendants().OfType<TextBox>()
                        .Where(control => control.DataContext is MapRow && Grid.GetColumn(control) == 0).ToArray();
                    var values = editor.GetVisualDescendants().OfType<TextBox>()
                        .Where(control => control.DataContext is MapRow && Grid.GetColumn(control) == 2).ToArray();
                    Assert.Equal(2, keys.Length);
                    Assert.Equal(2, values.Length);
                    Assert.Equal($"{strings.Text(map.LeftLabel)} 1", AutomationProperties.GetName(keys[0]));
                    Assert.Equal($"{strings.Text(map.LeftLabel)} 2", AutomationProperties.GetName(keys[1]));
                    Assert.Equal($"{strings.Text(map.RightLabel)} 1", AutomationProperties.GetName(values[0]));
                    Assert.Equal($"{strings.Text(map.RightLabel)} 2", AutomationProperties.GetName(values[1]));
                    var originalName = AutomationProperties.GetName(keys[0]);
                    strings.Use(Localizer.Languages.First(language => language.Culture == "de"));
                    Dispatcher.UIThread.RunJobs();
                    Assert.NotEqual(originalName, AutomationProperties.GetName(keys[0]));
                    Assert.Equal($"{strings.Text(map.LeftLabel)} 1", AutomationProperties.GetName(keys[0]));
                    Assert.Equal($"{strings.Text(map.LeftLabel)} 2", AutomationProperties.GetName(keys[1]));
                    Assert.Equal($"{strings.Text(map.RightLabel)} 1", AutomationProperties.GetName(values[0]));
                    Assert.Equal($"{strings.Text(map.RightLabel)} 2", AutomationProperties.GetName(values[1]));
                    map.RemoveRowCommand.Execute(first);
                    Dispatcher.UIThread.RunJobs();
                    Assert.Equal(1, second.Position);
                    Assert.Equal($"{strings.Text(map.LeftLabel)} 1", AutomationProperties.GetName(keys[1]));
                    Assert.Equal($"{strings.Text(map.RightLabel)} 1", AutomationProperties.GetName(values[1]));
                    map.AddRowCommand.Execute(null);
                    Assert.Equal(2, map.Rows[1].Position);
                }
                finally
                {
                    window.Close();
                }
            }, TestContext.Current.CancellationToken);
        }
    }

    [Collection("Avalonia UI")]
    public class BackdropFallback
    {
        [Fact]
        public async Task AnOpaqueWindowFollowsThemeChangesWithoutACompositor()
        {
            var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EntryEditorViewTests).Assembly);
            await session.Dispatch(() =>
            {
                var window = new MainWindow { RequestedThemeVariant = ThemeVariant.Light };
                window.Show();
                try
                {
                    Dispatcher.UIThread.RunJobs();
                    Assert.Equal(WindowTransparencyLevel.None, window.ActualTransparencyLevel);
                    var light = Assert.IsAssignableFrom<ISolidColorBrush>(window.Background);
                    window.RequestedThemeVariant = ThemeVariant.Dark;
                    Dispatcher.UIThread.RunJobs();
                    var dark = Assert.IsAssignableFrom<ISolidColorBrush>(window.Background);
                    Assert.NotEqual(light.Color, dark.Color);
                    Assert.Equal(255, dark.Color.A);
                    Assert.Equal(0, window.MinWidth);
                }
                finally
                {
                    window.Close();
                }
            }, TestContext.Current.CancellationToken);
        }
    }
}
