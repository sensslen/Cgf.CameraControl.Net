using Cgf.CameraControl.App.Configuration;
using Cgf.CameraControl.App.Localization;
using Cgf.CameraControl.Core.Configuration;
using Cgf.CameraControl.Core.Scenes;

namespace Cgf.CameraControl.App;

// Five things in this application fail under trimming without failing the build. AtemSharp finds
// its command types through Assembly.GetTypes(), which trimming can empty, leaving a build that
// connects to a switcher and decodes nothing. The SignalR camera serializes its state through a
// resolver chain that has nothing behind the generated resolver, so a camera can connect and then
// fail every update. Localization would silently serve English if its strings stopped being
// reachable. The configuration's section polymorphism is added to the generated contract at run
// time, so a record the trimmer cut off would only show as entries that no longer load. The version
// the About window shows is read from an assembly attribute, which an About window with no number
// in it would be the only sign of losing. The release workflow runs this against every published
// binary so that none of the five reaches a tag.
public static class AotProbes
{
    public static int Run()
    {
        var atem = Atem.AotProbe.Touch().GetAwaiter().GetResult();
        Console.WriteLine(atem.Report);
        Console.WriteLine(Input.Sdl.AotProbe.Touch());

        var signalr = Cameras.SignalrPtzLanc.AotProbe.Touch();
        Console.WriteLine(signalr.Report);

        var localization = ProbeLocalization();
        Console.WriteLine(localization.Report);

        var configuration = ProbeConfiguration();
        Console.WriteLine(configuration.Report);

        var version = ProbeVersion();
        Console.WriteLine(version.Report);

        return atem.RegistryAlive && signalr.Alive && localization.Alive && configuration.Alive && version.Alive ? 0 : 1;
    }

    /// One entry of every registered type and a scene, read, written and read again, and one value
    /// its rules refuse.
    private static (bool Alive, string Report) ProbeConfiguration()
    {
        const string Desk =
            """
            {
              "cams": [
                { "type": "viscaoverip", "instance": 1, "ip": "10.0.0.1", "tallyMode": "avonic" },
                { "type": "Websocket.PtzLanc", "instance": 2, "ip": "10.0.0.2" },
                { "type": "Signalr.PtzLanc", "instance": 3, "connectionUrl": "http://10.0.0.3:5000", "connectionPort": "COM6" }
              ],
              "videoMixers": [
                { "type": "blackmagicdesign/atem", "instance": 1, "ip": "10.0.0.4", "mixEffectBlock": 0 },
                { "type": "passthrough/default", "instance": 2, "tallyMode": "program" }
              ],
              "interfaces": [
                { "type": "gamepad", "instance": 1, "videoMixer": 1, "cameraMap": { "1": 1 },
                  "connectionChange": { "type": "direct", "default": { "up": 1 } },
                  "functions": { "wide": { "type": "key", "index": 1 }, "sermon": { "type": "scene", "name": "sermon" } }, "pad": { "default": { "up": "wide" } } },
                { "type": "logitech/F310", "instance": 2, "videoMixer": 1, "cameraMap": {},
                  "connectionChange": { "type": "directional", "directions": { "1": { "right": 2 } } } },
                { "type": "logitech/F710", "instance": 3, "videoMixer": 1, "cameraMap": {},
                  "connectionChange": { "type": "direct", "default": {} } },
                { "type": "logitech/Rumblepad2", "instance": 4, "videoMixer": 1, "cameraMap": {},
                  "connectionChange": { "type": "direct", "default": {} } },
                { "type": "keyboard", "instance": 5, "videoMixer": 1, "cameraMap": {}, "keys": { "cut": "Enter" },
                  "connectionChange": { "type": "direct", "default": {} } }
              ],
              "scenes": [
                { "name": "sermon", "cameras": { "1": { "pan": -1, "tilt": 2, "zoom": 3, "focus": 4 } } }
              ]
            }
            """;

        try
        {
            var read = ConfigLoader.Load(Desk, out var issues);
            var again = ConfigLoader.Load(ConfigWriter.Write(read), out var reissues);
            var types = again.Cams.Concat<EntryConfiguration>(again.VideoMixers).Concat(again.Interfaces)
                .Select(entry => entry.Type)
                .ToList();
            var problems = issues.Concat(reissues).ToList();
            ConfigLoader.Load("""{ "cams": [ { "type": "viscaoverip", "instance": 1, "ip": "10.0.0.1", "port": 70000 } ] }""", out var refused);
            if (!refused.Any(issue => issue.Contains("viscaoverip[1].port", StringComparison.Ordinal)))
            {
                problems.Add("a port of 70000 was not refused");
            }

            var scene = again.Scenes.SingleOrDefault()?.Cameras.GetValueOrDefault(1);
            return problems.Count == 0 && types.Count == 10 && scene == new ScenePosition(-1, 2, 3, 4)
                ? (true, $"configuration {types.Count} types and a scene -> OK: all read, written and validated")
                : (false, $"configuration -> FAIL: {string.Join("; ", problems)}");
        }
        catch (Exception ex)
        {
            return (false, $"configuration -> FAIL: {ex.Message}");
        }
    }

    private static (bool Alive, string Report) ProbeLocalization()
    {
        var missing = new List<string>();
        var strings = new Localizer();
        var title = strings["app.title"];
        var english = Latest(title);

        foreach (var language in Localizer.Languages)
        {
            strings.Use(language);
            var translated = Latest(title);

            // A language whose file did not survive falls back, so English is the tell for
            // everything except English itself.
            if (translated == "app.title" || (language.Culture != Localizer.SourceLanguage && translated == english))
            {
                missing.Add(language.Culture);
            }
        }

        return missing.Count == 0
            ? (true, $"localization {Localizer.Languages.Count} languages -> OK: all resolve")
            : (false, $"localization -> FAIL: not embedded or not reachable: {string.Join(", ", missing)}");
    }

    private static (bool Alive, string Report) ProbeVersion() =>
        AppInfo.Version.Length > 0
            ? (true, $"version {AppInfo.Version} -> OK: stamped on the binary")
            : (false, "version -> FAIL: the binary carries no version for the About window to show");

    private static string Latest(IObservable<string> source)
    {
        var latest = string.Empty;
        using (source.Subscribe(value => latest = value))
        {
            return latest;
        }
    }
}
