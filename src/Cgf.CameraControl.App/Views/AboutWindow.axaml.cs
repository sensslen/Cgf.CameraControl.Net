using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Cgf.CameraControl.App.Views;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
    }

    // The licences open over this window rather than over the main one, which this dialog is
    // blocking: a dialog owned by a blocked window can never be reached.
    private async void OnLicenses(object? sender, RoutedEventArgs e) =>
        await new LicensesWindow { DataContext = DataContext }.ShowDialog(this).ConfigureAwait(true);

    // A refused launch has nowhere to be reported from here, and the address is in the tooltip.
    private void OnReleases(object? sender, RoutedEventArgs e) =>
        _ = Launcher.LaunchUriAsync(new Uri(AppInfo.ReleasesUrl));
}
