using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Cgf.CameraControl.App.Editing;
using Cgf.CameraControl.App.ViewModels;

namespace Cgf.CameraControl.App.Views;

/// The form for one configuration entry. The fields it draws come from the entry's type, and each one
/// writes straight into the JSON that entry will be saved as.
public partial class EntryEditorView : UserControl
{
    public EntryEditorView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            Sections.IsVisible = GroupFields && DataContext is EntryDraft { Kind: EntryKind.Interface, HasFields: true };
            Sections.SelectedIndex = DataContext is EntryDraft entry && entry.Fields.FirstOrDefault(input => input.Error is not null) is { } invalid
                ? Section(invalid)
                : 0;
            ShowSection();
        };
    }

    public bool GroupFields { get; set; }

    public void ShowFunctions() => Sections.SelectedIndex = 2;

    private void SectionChanged(object? sender, SelectionChangedEventArgs args)
    {
        if (FormFields is not null)
        {
            ShowSection();
        }
    }

    private void ShowSection()
    {
        FormScroll.ScrollToHome();
        var fields = (DataContext as EntryDraft)?.Fields;
        var keyboard = Sections.IsVisible && Sections.SelectedIndex == 1 && fields?.Any(input => input is KeyboardInputsField) == true;
        KeyboardKeys.ItemsSource = keyboard ? fields?.OfType<TextField>() : null;
        FormFields.ItemsSource = Sections.IsVisible
            ? fields?.Where(input => Section(input) == Sections.SelectedIndex && !(keyboard && input is TextField))
            : fields;
    }

    private static int Section(Field field) => field switch
    {
        FunctionsField or KeyboardFunctionsField => 2,
        GamepadBindingsField or KeyboardInputsField => 1,
        _ when field.Key.StartsWith("keys.", StringComparison.Ordinal) => 1,
        _ => 0,
    };

    private void PreparePicker(object? sender, RoutedEventArgs args)
    {
        if (sender is not Button button)
        {
            return;
        }

        button.IsVisible = button.DataContext switch
        {
            NumberField { Key: "videoMixer" } or TextField { Label: "edit.sceneName" } => true,
            KeyRow => button.FindAncestorOfType<ItemsControl>()?.DataContext is KeyboardFunctionsField,
            MapRow => button.FindAncestorOfType<ItemsControl>()?.DataContext is MapField { Key: "cameraMap" },
            _ => false,
        };
    }

    private void RecordKey(object? sender, RoutedEventArgs args)
    {
        if (sender is not Button button || DataContext is not EntryDraft entry || TopLevel.GetTopLevel(this) is not { } window)
        {
            return;
        }

        var prompt = new Flyout { Content = new TextBlock { Text = entry.Strings.Text("edit.pressKey") } };
        void Capture(object? source, KeyEventArgs e)
        {
            if (e.Key != Key.Escape && KeyboardKeyValidation.ValidKey(e.Key.ToString()))
            {
                if (button.DataContext is TextField key)
                {
                    key.Value = e.Key.ToString();
                }
                else if (button.DataContext is KeyRow row)
                {
                    row.Key = e.Key.ToString();
                }
            }

            e.Handled = true;
            prompt.Hide();
        }

        window.AddHandler(KeyDownEvent, Capture, RoutingStrategies.Tunnel);
        prompt.Closed += (_, _) => window.RemoveHandler(KeyDownEvent, Capture);
        prompt.ShowAt(button);
    }

    private void PickValue(object? sender, RoutedEventArgs args)
    {
        if (sender is not Button button || DataContext is not EntryDraft entry
            || TopLevel.GetTopLevel(this)?.DataContext is not MainViewModel { Draft: { } draft })
        {
            return;
        }

        var menu = new MenuFlyout();
        void Add(string name, Action choose)
        {
            var item = new MenuItem { Header = name };
            item.Click += (_, _) => choose();
            menu.Items.Add(item);
        }

        switch (button.DataContext)
        {
            case TextField { Label: "edit.sceneName" } scene:
                foreach (var choice in draft.Scenes)
                {
                    Add(choice.Name, () => scene.Value = choice.Name);
                }

                break;
            case KeyRow binding:
                foreach (var name in entry.DefinedFunctionNames())
                {
                    Add(name, () => binding.Value = name);
                }

                break;
            case MapRow row:
                foreach (var camera in draft.Cameras.Where(camera => camera.Instance is not null))
                {
                    Add($"{camera.DisplayName}   {camera.Address}", () => row.Value = camera.Instance.GetValueOrDefault().ToString(CultureInfo.CurrentUICulture));
                }

                break;
            case NumberField mixer:
                foreach (var choice in draft.Mixers.Where(choice => choice.Instance is not null))
                {
                    Add($"{choice.DisplayName}   {choice.Address}", () => mixer.Value = choice.Instance.GetValueOrDefault().ToString(CultureInfo.CurrentUICulture));
                }

                break;
        }

        if (menu.Items.Count == 0)
        {
            menu.Items.Add(new MenuItem { Header = entry.Strings.Text("edit.nothingSelected"), IsEnabled = false });
        }

        menu.ShowAt(button);
    }
}
