using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Cgf.CameraControl.App.Localization;
using Cgf.CameraControl.App.Views;

namespace Cgf.CameraControl.App.Tests;

[Collection("Avalonia UI")]
public class AboutWindowTests
{
    [Fact]
    public void TheVersionIsTheOneTheBinaryWasStampedWith()
    {
        Assert.NotEmpty(AppInfo.Version);
        Assert.DoesNotContain('+', AppInfo.Version);
    }

    [Fact]
    public async Task ShowsTheVersion()
    {
        await WithAbout(about =>
        {
            var shown = Assert.IsType<SelectableTextBlock>(about.FindControl<SelectableTextBlock>("VersionText"));

            Assert.EndsWith(AppInfo.Version, string.Concat(shown.Inlines!.OfType<Run>().Select(run => run.Text)));
        });
    }

    [Fact]
    public async Task LinksToTheReleasesPage()
    {
        await WithAbout(about =>
        {
            var link = Assert.IsType<Button>(about.FindControl<Button>("ReleasesLink"));

            Assert.Equal(AppInfo.ReleasesUrl, ToolTip.GetTip(link));
            Assert.Equal("https://github.com/sensslen/Cgf.CameraControl.Net/releases", AppInfo.ReleasesUrl);
        });
    }

    [Fact]
    public async Task OpensTheLicencesOverItself()
    {
        await WithAbout(about =>
        {
            var button = Assert.IsType<Button>(about.FindControl<Button>("LicensesButton"));

            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();

            Assert.IsType<LicensesWindow>(Assert.Single(about.OwnedWindows));
        });
    }

    private static async Task WithAbout(Action<AboutWindow> test)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(AboutWindowTests).Assembly);
        await session.Dispatch(() =>
        {
            var owner = new Window();
            owner.Show();
            var about = new AboutWindow { DataContext = new Localizer() };
            about.Show(owner);
            try
            {
                test(about);
            }
            finally
            {
                owner.Close();
            }
        }, TestContext.Current.CancellationToken);
    }
}
