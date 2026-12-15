using System.Reactive.Subjects;
using Cgf.CameraControl.App.Localization;
using Cgf.CameraControl.App.Scenes;
using Cgf.CameraControl.Core.CameraConnection;
using NSubstitute;

namespace Cgf.CameraControl.App.Tests;

public class SceneCameraConnectionTests
{
    public class Startup
    {
        [Fact]
        public async Task ReadsPositionOnlyAfterTheFirstCameraReply()
        {
            using var online = new BehaviorSubject<bool>(false);
            var (camera, control) = Camera(online);
            var model = new SceneCameraViewModel(new Localizer(), 1, camera);

            var probing = model.ProbeAsync(TestContext.Current.CancellationToken);
            Assert.True(model.IsChecking);
            await control.DidNotReceive().ReadPositionAsync(Arg.Any<CancellationToken>());
            online.OnNext(true);
            await probing;

            Assert.True(model.SupportsZoom);
            Assert.False(online.HasObservers);
        }

        [Fact]
        public async Task CancelDetachesWhileTheCameraIsOffline()
        {
            using var online = new BehaviorSubject<bool>(false);
            var (camera, control) = Camera(online);
            using var wizard = new SceneWizardViewModel(new Localizer(), false, [], new Dictionary<int, ICameraConnection> { [1] = camera });

            var probing = wizard.ProbeAsync();
            Assert.True(online.HasObservers);
            wizard.Cancel();
            await probing;

            Assert.False(online.HasObservers);
            await control.DidNotReceive().ReadPositionAsync(Arg.Any<CancellationToken>());
        }
    }

    private static (ICameraConnection Camera, ICameraPositionControl Control) Camera(IObservable<bool> online)
    {
        var camera = Substitute.For<ICameraConnection>();
        camera.WhenConnectedChanged.Returns(online);
        var control = Substitute.For<ICameraPositionControl>();
        control.ReadPositionAsync(Arg.Any<CancellationToken>()).Returns(new CameraPosition(null, 42, null));
        camera.PositionControl.Returns(control);
        return (camera, control);
    }
}
