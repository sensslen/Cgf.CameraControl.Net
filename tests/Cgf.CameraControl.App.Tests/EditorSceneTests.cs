using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Cgf.CameraControl.App.Configuration;
using Cgf.CameraControl.App.Editing;
using Cgf.CameraControl.App.Hosting;
using Cgf.CameraControl.App.Localization;
using Cgf.CameraControl.App.Scenes;
using Cgf.CameraControl.App.ViewModels;
using Cgf.CameraControl.App.Views;
using Cgf.CameraControl.Core.Scenes;

namespace Cgf.CameraControl.App.Tests;

public class EditorSceneTests
{
    public class SharedDraft
    {
        [Fact]
        public void RoutingUsesConfiguredDevicesAndAssigningTwiceCreatesOneRecall()
        {
            var draft = ConfigDraft.From(new Localizer(), ConfigLoader.Load("""
                {
                  "cams":[{"type":"viscaoverip","instance":7,"ip":"192.0.2.1"}],
                  "videoMixers":[{"type":"passthrough/default","instance":4}]
                }
                """, out _));
            var controller = draft.Add(EntryKind.Interface, "keyboard");
            var map = Assert.IsType<MapField>(controller.CameraMap);
            map.AddInput(7);
            var route = Assert.Single(draft.Routes);
            Assert.Same(Assert.Single(draft.Mixers), route.Mixer);
            Assert.Same(Assert.Single(draft.Cameras), Assert.Single(route.Inputs).Camera);

            var scene = new CameraScene("Wide", new Dictionary<int, ScenePosition> { [7] = new(null, null, 42, null) });
            draft.ApplyScene(new SceneWizardOutcome(scene, null, false));
            var functions = Assert.Single(controller.Fields.OfType<FunctionsField>());
            functions.AddRecall(scene);
            functions.AddRecall(scene);
            Assert.Single(functions.Rows);
            Assert.True(draft.CanSave);
            var saved = ConfigLoader.Load(ConfigWriter.Write(draft.ToConfig()), out var issues);
            Assert.Empty(issues);
            Assert.Single(SceneReferences.To(saved, "Wide"));
            Assert.Equal(42, Assert.Single(saved.Scenes).Cameras[7].Zoom);
        }

        [Fact]
        public void RenameUpdatesEditableRecallFieldsAndLeavesOriginalUntouched()
        {
            var original = ConfigLoader.Load("""
                {
                  "scenes": [{"name":"Wide","cameras":{"1":{"zoom":42}}}],
                  "interfaces": [{"type":"keyboard","instance":1,"videoMixer":1,"cameraMap":{},"keys":{},
                    "connectionChange":{"type":"direct","default":{}},
                    "functions":{"shot":{"type":"scene","name":"wide"}}}]
                }
                """, out _);
            var draft = ConfigDraft.From(new Localizer(), original);
            var renamed = Assert.Single(draft.Scenes) with { Name = "Stage" };
            draft.ApplyScene(new SceneWizardOutcome(renamed, "Wide", false));

            Assert.True(draft.IsDirty);
            Assert.Equal("Stage", Assert.Single(draft.ToConfig().Scenes).Name);
            Assert.Single(SceneReferences.To(draft.ToConfig(), "Stage"));
            Assert.Single(SceneReferences.To(original, "Wide"));
            Assert.Equal("Wide", Assert.Single(original.Scenes).Name);
            var functions = Assert.Single(Assert.Single(draft.Interfaces).Fields.OfType<FunctionsField>());
            Assert.Equal("Stage", Assert.Single(Assert.Single(functions.Rows).Fields.OfType<TextField>()).Value);
        }
    }

    [Collection("Avalonia UI")]
    public class InlineEditor
    {
        [Fact]
        public async Task ImportAndCloseWriteOneFileOnlyAfterSave()
        {
            var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EditorSceneTests).Assembly);
            await session.Dispatch(async () =>
            {
                await using var host = new AppHost();
                using var model = new MainViewModel(new Localizer(), host);
                var path = Path.GetTempFileName();
                try
                {
                    const string original = """{"videoMixers":[{"type":"passthrough/default","instance":4}]}""";
                    File.WriteAllText(path, original);
                    await model.BeginEditingAsync();
                    model.PickFile = () => Task.FromResult<string?>(path);
                    await model.ImportDraftCommand.ExecuteAsync(null);
                    var draft = Assert.IsType<ConfigDraft>(model.Draft);
                    Assert.Equal(4, Assert.Single(draft.Mixers).Instance);
                    Assert.Empty(host.Core.MixerFactory.Instances);
                    model.AddEntry(EntryKind.Interface, "keyboard");
                    var scene = new CameraScene("Wide", new Dictionary<int, ScenePosition> { [1] = new(null, null, 42, null) });
                    draft.ApplyScene(new SceneWizardOutcome(scene, null, false));
                    model.AskToSave = (_, _) => Task.FromResult(SaveChoice.Cancel);
                    Assert.False(await model.CanCloseAsync());
                    Assert.Equal(original, File.ReadAllText(path));
                    model.AskToSave = (valid, _) => Task.FromResult(valid ? SaveChoice.Save : SaveChoice.Cancel);
                    Assert.True(await model.CanCloseAsync());
                    var saved = ConfigLoader.LoadFile(path, out var issues);
                    Assert.Empty(issues);
                    Assert.Single(saved.Interfaces);
                    Assert.Equal("Wide", Assert.Single(saved.Scenes).Name);
                }
                finally
                {
                    File.Delete(path);
                }

                return true;
            }, TestContext.Current.CancellationToken);
        }

        [Fact]
        public async Task KeyboardControlsCaptureAKeyAndKeepItAcrossTabs()
        {
            var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EditorSceneTests).Assembly);
            await session.Dispatch(async () =>
            {
                await using var host = new AppHost();
                using var model = new MainViewModel(new Localizer(), host);
                var window = new MainWindow { DataContext = model };
                window.Show();
                try
                {
                    await model.BeginEditingAsync();
                    model.AddEntry(EntryKind.Mixer, "passthrough/default");
                    model.AddEntry(EntryKind.Interface, "keyboard");
                    Dispatcher.UIThread.RunJobs();
                    var tabs = Assert.Single(window.GetVisualDescendants().OfType<TabStrip>(), item => item.IsEffectivelyVisible);
                    tabs.SelectedIndex = 1;
                    Dispatcher.UIThread.RunJobs();
                    var record = Assert.Single(window.GetVisualDescendants().OfType<Button>(),
                        button => button.DataContext is TextField { Key: "keys.pan.left" } && button.Classes.Contains("pick"));
                    Assert.True(record.IsEffectivelyVisible);
                    record.Focus();
                    record.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                    Dispatcher.UIThread.RunJobs();
                    window.KeyPressQwerty(PhysicalKey.F5, RawInputModifiers.None);
                    Dispatcher.UIThread.RunJobs();
                    tabs.SelectedIndex = 2;
                    tabs.SelectedIndex = 1;
                    Dispatcher.UIThread.RunJobs();
                    var entry = Assert.IsAssignableFrom<EntryDraft>(model.SelectedInterfaceEntry);
                    Assert.Equal("F5", entry.Fields.OfType<TextField>().Single(input => input.Key == "keys.pan.left").Value);
                }
                finally
                {
                    window.Close();
                }

                return true;
            }, TestContext.Current.CancellationToken);
        }

        [Fact]
        public async Task ApplyAndCancelPreserveOtherEditsUntilTheConfigurationIsSaved()
        {
            var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EditorSceneTests).Assembly);
            await session.Dispatch(async () =>
            {
                await using var host = new AppHost();
                using var model = new MainViewModel(new Localizer(), host);
                var window = new MainWindow { DataContext = model, Width = 960, Height = 600 };
                window.Show();
                try
                {
                    await model.BeginEditingAsync();
                    var draft = Assert.IsType<ConfigDraft>(model.Draft);
                    var mixer = draft.Add(EntryKind.Mixer, "passthrough/default");
                    model.SelectedMixer = mixer;
                    var scene = new CameraScene("Wide", new Dictionary<int, ScenePosition> { [1] = new(null, null, 42, null) });
                    draft.ApplyScene(new SceneWizardOutcome(scene, null, false));
                    Dispatcher.UIThread.RunJobs();
                    var edit = window.GetVisualDescendants().OfType<Button>().Single(button => button.IsEffectivelyVisible && ReferenceEquals(button.CommandParameter, scene));
                    Assert.True(edit.IsEffectivelyEnabled);
                    var opening = model.EditSceneCommand.ExecuteAsync(edit.CommandParameter);
                    Dispatcher.UIThread.RunJobs();
                    var view = Assert.Single(window.GetVisualDescendants().OfType<SceneEditorView>());
                    Assert.True(view.IsEffectivelyVisible);
                    var wizard = Assert.IsType<SceneWizardViewModel>(view.DataContext);
                    wizard.Name = "Stage";
                    await wizard.SaveCommand.ExecuteAsync(null);
                    await opening;

                    var creating = model.NewSceneCommand.ExecuteAsync(null);
                    Dispatcher.UIThread.RunJobs();
                    window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
                    await creating;

                    Assert.Same(mixer, model.SelectedEntry);
                    Assert.Equal("Stage", Assert.Single(draft.Scenes).Name);
                    Assert.Empty(host.Configuration.Scenes);
                    Assert.True(model.CanToggleEditing);
                }
                finally
                {
                    window.Close();
                }

                return true;
            }, TestContext.Current.CancellationToken);
        }
    }
}
