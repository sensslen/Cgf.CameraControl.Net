using System.Reflection;

namespace Cgf.CameraControl.App;

public static class AppInfo
{
    public const string ReleasesUrl = "https://github.com/sensslen/Cgf.CameraControl.Net/releases";

    /// What the release workflow stamped on the binary, such as `0.7.0` or `0.8.0-rc.1`. The build
    /// appends the commit after a plus sign, which tells a user nothing and would only make the
    /// number harder to quote.
    public static string Version { get; } = Read();

    private static string Read()
    {
        var stamped = typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion ?? string.Empty;

        var commit = stamped.IndexOf('+', StringComparison.Ordinal);
        return commit < 0 ? stamped : stamped[..commit];
    }
}
