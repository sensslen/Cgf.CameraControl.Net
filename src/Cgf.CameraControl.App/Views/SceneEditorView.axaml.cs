using Avalonia.Controls;
using Cgf.CameraControl.App.Scenes;

namespace Cgf.CameraControl.App.Views;

public partial class SceneEditorView : UserControl
{
    private double _zoom;
    private double _focus;

    public SceneEditorView()
    {
        InitializeComponent();
        MovePad.Moved += (pan, tilt) =>
        {
            if (Camera is { } camera)
            {
                camera.Move(pan, tilt);
                camera.IncludeMoved();
            }
        };
        ZoomSlider.Moved += (zoom, _) => MoveLens(_zoom = zoom, _focus);
        FocusSlider.Moved += (focus, _) => MoveLens(_zoom, _focus = focus);
        GoToStored.Click += (_, _) => Camera?.GoToStored();
    }

    private SceneCameraViewModel? Camera => (DataContext as SceneWizardViewModel)?.SelectedCamera;

    private void MoveLens(double zoom, double focus)
    {
        if (Camera is { } camera)
        {
            camera.Lens(zoom, focus);
            camera.IncludeMoved();
        }
    }
}
