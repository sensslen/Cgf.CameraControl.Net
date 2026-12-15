using System.Reactive.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Cgf.CameraControl.App.Localization;
using Cgf.CameraControl.App.Scenes;
using Cgf.CameraControl.App.Views;
using Cgf.CameraControl.Core.CameraConnection;
using NSubstitute;

namespace Cgf.CameraControl.App.Tests;

[Collection("Avalonia UI")]
public class SceneEditorViewTests
{
    [Fact]
    public async Task MovingTheLensIncludesOnlyZoomAndAppliesWithoutLeavingTheForm()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SceneEditorViewTests).Assembly);
        await session.Dispatch(async () =>
        {
            var camera = Substitute.For<ICameraConnection>();
            camera.ConnectionString.Returns("visca://10.0.0.1:52381");
            camera.WhenConnectedChanged.Returns(Observable.Return(true));
            var position = Substitute.For<ICameraPositionControl>();
            camera.PositionControl.Returns(position);
            position.ReadPositionAsync(Arg.Any<CancellationToken>()).Returns(new CameraPosition(new PanTiltPosition(5, 6), 700, 80));
            using var model = new SceneWizardViewModel(new Localizer(), false, [], new Dictionary<int, ICameraConnection> { [1] = camera })
            {
                Name = "Stage",
            };
            await model.ProbeAsync();
            var view = new SceneEditorView { DataContext = model };
            var window = new Window { Width = 610, Height = 410, Content = view };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                var zoom = view.GetVisualDescendants().OfType<StickPad>().Single(pad => pad.Name == "ZoomSlider");
                Assert.True(zoom.IsEffectivelyVisible);
                Assert.True(zoom.Focus());
                window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
                window.KeyRelease(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
                Dispatcher.UIThread.RunJobs();
                camera.Received().Zoom(1);
                camera.Received().Zoom(0);
                var selected = Assert.Single(model.Cameras);
                Assert.True(selected.Include);
                Assert.True(selected.StoreZoom);
                Assert.False(selected.StorePanTilt);
                Assert.False(selected.StoreFocus);

                var apply = view.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "ApplyScene");
                Assert.True(apply.IsEffectivelyEnabled);
                var center = apply.TranslatePoint(new Point(apply.Bounds.Width / 2, apply.Bounds.Height / 2), window);
                Assert.NotNull(center);
                window.MouseDown(center.Value, MouseButton.Left);
                window.MouseUp(center.Value, MouseButton.Left);
                Dispatcher.UIThread.RunJobs();
                Assert.True(model.IsFinished);
                var result = await model.Completion;
                Assert.NotNull(result);
                Assert.NotNull(result.Saved);
                Assert.Equal(new CameraPosition(null, 700, null), result.Saved.Cameras[1].Position);
            }
            finally
            {
                window.Close();
            }

            return true;
        }, TestContext.Current.CancellationToken);
    }
}
