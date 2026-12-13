using System.Reactive.Linq;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Cgf.CameraControl.App.Editing;
using Cgf.CameraControl.App.Localization;
using Cgf.CameraControl.App.ViewModels;
using Cgf.CameraControl.App.Views;
using Cgf.CameraControl.Core.Configuration;
using Cgf.CameraControl.Core.Logger;
using Cgf.CameraControl.Core.VideoMixer;
using Cgf.CameraControl.Input.Sdl.Hmi.Gamepad.Shared;
using Cgf.CameraControl.Input.Sdl.Hmi.Gamepad.Shared.ConnectionChange;
using NSubstitute;

namespace Cgf.CameraControl.App.Tests;

[Collection("Avalonia UI")]
public class FunctionEditorViewTests
{
    [Fact]
    public async Task FunctionParametersAndKeyboardBindingsAppearInEditor()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(FunctionEditorViewTests).Assembly);
        await session.Dispatch(() =>
        {
            var entry = new NewEntry(new Localizer(), EntryKind.Interface, 1) { SelectedType = "keyboard" }.Entry;
            var functions = entry.Fields.OfType<FunctionsField>().Single();
            functions.AddRowCommand.Execute(null);
            var function = Assert.Single(functions.Rows);
            var bindings = entry.Fields.OfType<KeyboardFunctionsField>().Single();
            bindings.AddRowCommand.Execute(null);
            var editor = new EntryEditorView { DataContext = entry };
            var window = new Window { Width = 700, Height = 3000, Content = editor };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                Assert.Contains(editor.GetVisualDescendants().OfType<ComboBox>(),
                    control => control.DataContext == function.Fields.OfType<ChoiceField>().Single());
                Assert.Contains(editor.GetVisualDescendants().OfType<TextBox>(),
                    control => control.DataContext == function.Fields.OfType<NumberField>().Single());
                Assert.Equal(2, editor.GetVisualDescendants().OfType<TextBox>()
                    .Count(control => control.DataContext == bindings.Rows[0]));
            }
            finally
            {
                window.Close();
            }
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task FunctionNameBoxShrinksWithoutOverlappingRemoveButtonAtNarrowWidth()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(FunctionEditorViewTests).Assembly);
        await session.Dispatch(() =>
        {
            var entry = new NewEntry(new Localizer(), EntryKind.Interface, 1) { SelectedType = "keyboard" }.Entry;
            var functions = entry.Fields.OfType<FunctionsField>().Single();
            functions.AddRowCommand.Execute(null);
            var function = Assert.Single(functions.Rows);
            var editor = new EntryEditorView { DataContext = entry };
            var window = new Window { Width = 488, Height = 3000, Content = editor };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                var nameBox = editor.GetVisualDescendants().OfType<TextBox>()
                    .Single(control => control.DataContext == function);
                var removeButton = editor.GetVisualDescendants().OfType<Button>()
                    .Single(control => control.DataContext == function && control.Classes.Contains("remove"));
                var nameRight = nameBox.Bounds.Right;
                var removeLeft = removeButton.Bounds.Left;
                Assert.True(nameRight <= removeLeft, $"Expected name box right ({nameRight}) <= remove button left ({removeLeft}).");
            }
            finally
            {
                window.Close();
            }
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task SecondaryFunctionKeyRunsWithSharedInputAndKeepsHeldState()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(FunctionEditorViewTests).Assembly);
        await session.Dispatch(async () =>
        {
            var config = new KeyboardConfiguration
            {
                Instance = 1,
                VideoMixer = 1,
                ConnectionChange = new DirectConnectionChangeConfiguration(),
                Functions = new Dictionary<string, SpecialFunctionConfiguration>
                {
                    ["wide"] = new KeySpecialFunctionConfiguration { Index = 1 },
                },
                Keys = new KeyBindings
                {
                    Input = new Dictionary<string, int> { ["F2"] = 2 },
                    Function = new Dictionary<string, string> { ["F1"] = "wide", ["F2"] = "wide" },
                },
            };
            await using var device = new ControlSurfaceDevice(1);
            var mixer = Substitute.For<IVideoMixer>();
            mixer.WhenPreviewChanged.Returns(Observable.Never<PreviewChange>());
            mixer.WhenProgramChanged.Returns(Observable.Never<int>());
            mixer.WhenConnectedChanged.Returns(Observable.Return(true));
            await using var hmi = new Gamepad(config, device, mixer, _ => null, Substitute.For<ILogger>());
            using var view = new InterfaceViewModel(new Localizer(), 1, hmi, new ControlSurfaceViewModel(device), [], []);
            var keyboard = new InterfaceKeyboard { Target = view };
            var wideButton = Assert.Single(view.Functions);
            var inputButton = Assert.Single(view.PreviewInputs);
            var selectedInputs = new List<int>();
            var ranFunctions = new List<string>();
            using var inputSub = device.InputRequested.Subscribe(selectedInputs.Add);
            using var functionSub = device.FunctionRequested.Subscribe(ranFunctions.Add);

            Assert.True(keyboard.Down(Key.F2));
            Assert.True(inputButton.IsHeld);
            Assert.True(wideButton.IsHeld);
            Assert.Equal([2], selectedInputs);
            Assert.Equal(["wide"], ranFunctions);

            Assert.True(keyboard.Down(Key.F1));
            Assert.True(wideButton.IsHeld);
            Assert.Equal(["wide", "wide"], ranFunctions);

            Assert.True(keyboard.Up(Key.F2));
            Assert.False(inputButton.IsHeld);
            Assert.True(wideButton.IsHeld);

            Assert.True(keyboard.Up(Key.F1));
            Assert.False(wideButton.IsHeld);
            return 0;
        }, TestContext.Current.CancellationToken);
    }
}
