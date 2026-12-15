using System.Collections.ObjectModel;
using System.Globalization;
using Cgf.CameraControl.App.Configuration;
using Cgf.CameraControl.App.Editing;
using Cgf.CameraControl.App.Hosting;
using Cgf.CameraControl.App.Localization;
using Cgf.CameraControl.App.Scenes;
using Cgf.CameraControl.Core.CameraConnection;
using Cgf.CameraControl.Core.Configuration;
using Cgf.CameraControl.Core.Hmi;
using Cgf.CameraControl.Core.Scenes;
using Cgf.CameraControl.Input.Sdl.Hmi.Gamepad.Shared;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Cgf.CameraControl.App.ViewModels;

public sealed partial class MainViewModel : ViewModelBase, IDisposable
{
    private readonly AppHost _host;
    private IReadOnlyList<CameraConfiguration>? _framingCameras;
    private string? _draftPath;

    public MainViewModel(ILocalizer strings, AppHost host)
    {
        Strings = strings;
        _host = host;
        Log = new LogViewModel(strings, host.Logger);
        Languages = [.. Localizer.Languages.Select(language => new LanguageViewModel(strings, language))];
        ConfigPath = strings.Text("config.none");
        strings.LanguageChanged += OnLanguageChanged;
    }

    /// Supplied by the window, because a file dialog needs one and a view model must not hold it.
    public Func<Task<string?>>? PickFile { get; set; }

    /// Supplied by the window for the same reason: a modal dialog needs an owner.
    public Func<Task>? ShowLicenses { get; set; }

    /// Supplied by the window for the same reason.
    public Func<Task>? ShowAbout { get; set; }

    /// The Help menu and the macOS application menu carry the same label. It names the application,
    /// and where the name goes in the sentence depends on the language, so it is one string with the
    /// name left for this to fill in.
    public string AboutLabel => string.Format(
        CultureInfo.CurrentUICulture,
        Strings.Text("about.label"),
        Strings.Text("app.title"));

    /// Where the configuration is written when it has never had a path.
    public Func<Task<string?>>? PickSaveFile { get; set; }

    /// Asked on the way out of edit mode. Save is offered only when nothing blocks it, which is what
    /// keeps a configuration naming something it does not define from reaching the disk.
    public Func<bool, IReadOnlyList<string>, Task<SaveChoice>>? AskToSave { get; set; }

    public Func<string, IReadOnlyList<string>, Task<bool>>? AskToDeleteScene { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSceneWizardOpen), nameof(CanUseFileMenu), nameof(CanUseSceneMenu),
        nameof(CanEditScenes), nameof(CanToggleEditing))]
    public partial SceneWizardViewModel? SceneWizard { get; set; }

    public bool IsSceneWizardOpen => SceneWizard is not null;

    /// Asked before an entry is deleted, carrying whatever still names it.
    public Func<EntryDraft, IReadOnlyList<string>, Task<bool>>? AskToDelete { get; set; }

    public ILocalizer Strings { get; }

    public IReadOnlyList<LanguageViewModel> Languages { get; }

    public LogViewModel Log { get; }

    public ObservableCollection<MixerViewModel> Mixers { get; } = [];

    public ObservableCollection<CameraViewModel> Cameras { get; } = [];

    public ObservableCollection<InterfaceViewModel> Interfaces { get; } = [];

    /// The one the main area draws and the keyboard drives. One interface at a time, because a
    /// keystroke that moves three desks at once is not something an operator can take back.
    [ObservableProperty]
    public partial InterfaceViewModel? SelectedInterface { get; set; }


    /// The pane is collapsed by default, so its lamp is all an operator sees of what is inside it.
    /// Green means every one of them is up: anything less is worth opening the pane for, and one
    /// camera down among nine is exactly the case a lamp that averaged them would hide.
    public bool AllMixersConnected => Mixers.Count > 0 && Mixers.All(mixer => mixer.IsConnected);

    public bool AllCamerasConnected => Cameras.Count > 0 && Cameras.All(camera => camera.IsConnected);

    /// The mixer and camera drawers open and shut together: they sit side by side, and one open
    /// next to one shut only leaves a hole.
    [ObservableProperty]
    public partial bool AreDevicesExpanded { get; set; }

    [ObservableProperty]
    public partial string ConfigPath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    /// The configuration being edited, or nothing while the desk is running. Everything about edit
    /// mode hangs off this: the window reads it to know which half of itself to draw.
    [ObservableProperty]
    public partial ConfigDraft? Draft { get; set; }

    public bool IsEditing => Draft is not null;

    /// The file menu replaces the file being edited, so it is out of reach until the mode is left.
    public bool CanUseFileMenu => !IsBusy && !IsEditing && !IsSceneWizardOpen;

    public bool CanToggleEditing => !IsBusy && !IsSceneWizardOpen;

    public bool CanUseSceneMenu => CanToggleEditing && (IsEditing || _host.ConfigPath is not null);

    public bool CanEditScenes => CanUseSceneMenu && (Draft?.Scenes.Count ?? _host.Configuration.Scenes.Count) != 0;

    /// One selection across three lists, because one editor fills the area they all point at.
    [ObservableProperty]
    public partial EntryDraft? SelectedEntry { get; set; }

    [ObservableProperty]
    public partial EntryDraft? SelectedCamera { get; set; }

    [ObservableProperty]
    public partial EntryDraft? SelectedMixer { get; set; }

    [ObservableProperty]
    public partial EntryDraft? SelectedInterfaceEntry { get; set; }

    /// Entered by the application itself when it starts with no configuration to run, because a
    /// window with nothing in it but a menu is not an answer to having nothing configured.
    public async Task BeginEditingAsync()
    {
        if (IsEditing || IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var configuration = _host.Configuration;
            Clear();
            await _host.UnloadAsync(CancellationToken.None).ConfigureAwait(true);
            _draftPath = _host.ConfigPath;
            Draft = ConfigDraft.From(Strings, configuration, ConnectedPads());
            OnPropertyChanged(nameof(IsEditing));
            NotifyMenus();
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task LoadAsync(string path)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            Clear();
            await _host.LoadAsync(path, CancellationToken.None).ConfigureAwait(true);

            // The host keeps the file it last loaded when this one fails, and that is the one Reload
            // and Save act on, so that is the one shown.
            ConfigPath = _host.ConfigPath ?? Strings.Text("config.none");
            Rebuild();
            NotifyMenus();
        }
        finally
        {
            IsBusy = false;
        }
    }

    partial void OnIsBusyChanged(bool value) => NotifyMenus();

    private void NotifyMenus()
    {
        OnPropertyChanged(nameof(CanUseFileMenu));
        OnPropertyChanged(nameof(CanUseSceneMenu));
        OnPropertyChanged(nameof(CanEditScenes));
        OnPropertyChanged(nameof(CanToggleEditing));
    }

    [RelayCommand]
    private Task NewSceneAsync() => OpenSceneAsync(null);

    [RelayCommand]
    private async Task EditSceneAsync(CameraScene? scene)
    {
        if (scene is null)
        {
            await BeginEditingAsync().ConfigureAwait(true);
            Overview();
            return;
        }

        await OpenSceneAsync(scene).ConfigureAwait(true);
    }

    private async Task OpenSceneAsync(CameraScene? scene)
    {
        if (!CanUseSceneMenu)
        {
            return;
        }

        await BeginEditingAsync().ConfigureAwait(true);
        if (Draft is not { } draft)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var cameras = RootConfig.Empty with
            {
                Cams = [.. draft.Cameras.Where(camera => camera.Problem is null).Select(camera => camera.ToEntry())],
            };
            if (_framingCameras is null || !_framingCameras.SequenceEqual(cameras.Cams))
            {
                await _host.UnloadAsync(CancellationToken.None).ConfigureAwait(true);
                var issues = await _host.Core.BootstrapAsync(cameras, CancellationToken.None).ConfigureAwait(true);
                _framingCameras = issues.Count == 0 ? cameras.Cams : null;
                foreach (var issue in issues)
                {
                    _host.Logger.Error("Scenes", issue.ToString());
                }
            }

            using var wizard = new SceneWizardViewModel(Strings, scene is not null, draft.Scenes, _host.Core.CameraFactory.Instances)
            {
                SelectedScene = scene,
                ConfirmDelete = name => AskToDeleteScene?.Invoke(name, SceneReferences.To(draft.ToConfig(), name))
                    ?? Task.FromResult(false),
            };
            SceneWizard = wizard;
            _ = wizard.ProbeAsync();
            if (await wizard.Completion.ConfigureAwait(true) is { } outcome)
            {
                draft.ApplyScene(outcome);
            }
        }
        finally
        {
            SceneWizard = null;
            IsBusy = false;
        }
    }

    [RelayCommand]
    private Task SaveChangesAsync() =>
        CanToggleEditing && Draft is { CanSave: true, IsDirty: true } draft ? SaveAsync(draft) : Task.CompletedTask;

    partial void OnSelectedCameraChanged(EntryDraft? value) => Choose(value, EntryKind.Camera);

    partial void OnSelectedMixerChanged(EntryDraft? value) => Choose(value, EntryKind.Mixer);

    partial void OnSelectedInterfaceEntryChanged(EntryDraft? value) => Choose(value, EntryKind.Interface);

    /// A list clears the other two when it takes the selection. Clearing is idempotent, so the
    /// notifications this sets off stop after one pass.
    private void Choose(EntryDraft? value, EntryKind kind)
    {
        if (value is null)
        {
            if (SelectedCamera is null && SelectedMixer is null && SelectedInterfaceEntry is null)
            {
                SelectedEntry = null;
            }

            return;
        }

        if (kind != EntryKind.Camera)
        {
            SelectedCamera = null;
        }

        if (kind != EntryKind.Mixer)
        {
            SelectedMixer = null;
        }

        if (kind != EntryKind.Interface)
        {
            SelectedInterfaceEntry = null;
        }

        SelectedEntry = value;
    }

    [RelayCommand]
    private async Task ToggleEditAsync()
    {
        if (Draft is null)
        {
            await BeginEditingAsync().ConfigureAwait(true);
            return;
        }

        await LeaveEditingAsync().ConfigureAwait(true);
    }

    private async Task LeaveEditingAsync()
    {
        if (Draft is not { } draft)
        {
            return;
        }

        if (draft.IsDirty && AskToSave is { } ask)
        {
            var choice = await ask(draft.CanSave, draft.Issues).ConfigureAwait(true);
            if (choice == SaveChoice.Cancel)
            {
                return;
            }

            if (choice == SaveChoice.Save)
            {
                await SaveAsync(draft).ConfigureAwait(true);
                return;
            }
        }

        await FinishEditingAsync(_draftPath).ConfigureAwait(true);
    }

    /// Whether the window may close. Closing in edit mode is leaving it, so unsaved edits are offered
    /// for saving the same way, and a save that does not land keeps the window open.
    public async Task<bool> CanCloseAsync()
    {
        if (IsBusy)
        {
            return false;
        }

        if (Draft is not { IsDirty: true } draft)
        {
            return true;
        }

        if (AskToSave is not { } ask)
        {
            return false;
        }

        return await ask(draft.CanSave, draft.Issues).ConfigureAwait(true) switch
        {
            SaveChoice.Cancel => false,
            SaveChoice.Save => await WriteAsync(draft).ConfigureAwait(true) is not null,
            _ => true,
        };
    }

    /// The file is loaded after it is written rather than the draft being adopted, so what the desk
    /// runs is what is on the disk, and a file that cannot be read back says so at once.
    private async Task SaveAsync(ConfigDraft draft)
    {
        if (await WriteAsync(draft).ConfigureAwait(true) is { } path)
        {
            await FinishEditingAsync(path).ConfigureAwait(true);
        }
    }

    [ObservableProperty]
    public partial bool SaveFailed { get; private set; }

    private async Task<string?> WriteAsync(ConfigDraft draft)
    {
        SaveFailed = false;
        var path = _draftPath;
        if (path is null)
        {
            if (PickSaveFile is not { } pick || await pick().ConfigureAwait(true) is not { } chosen)
            {
                return null;
            }

            path = chosen;
        }

        SaveFailed = !_host.Save(draft.ToConfig(), path);
        return SaveFailed ? null : path;
    }

    private async Task FinishEditingAsync(string? path)
    {
        SaveFailed = false;
        ImportIssue = null;
        _draftPath = null;
        Draft = null;
        SelectedCamera = null;
        SelectedMixer = null;
        SelectedInterfaceEntry = null;
        SelectedEntry = null;
        OnPropertyChanged(nameof(IsEditing));
        NotifyMenus();

        _framingCameras = null;
        IsBusy = true;
        try
        {
            await _host.UnloadAsync(CancellationToken.None).ConfigureAwait(true);
        }
        finally
        {
            IsBusy = false;
        }

        if (path is not null)
        {
            await LoadAsync(path).ConfigureAwait(true);
        }
    }

    [RelayCommand]
    private void Overview()
    {
        SelectedCamera = null;
        SelectedMixer = null;
        SelectedInterfaceEntry = null;
    }

    public void AddEntry(EntryKind kind, string type)
    {
        if (Draft is { } draft && CanToggleEditing)
        {
            Select(draft.Add(kind, type));
        }
    }

    [RelayCommand]
    private async Task DeleteEntryAsync(EntryDraft entry)
    {
        if (Draft is not { } draft || AskToDelete is not { } ask)
        {
            return;
        }

        if (await ask(entry, draft.ReferencesTo(entry)).ConfigureAwait(true))
        {
            draft.Remove(entry);
        }
    }

    /// Only pads that report a serial: one that does not cannot be named in a configuration, so
    /// offering it would be offering something the file cannot hold.
    private IReadOnlyList<string> ConnectedPads() =>
        [.. _host.Gamepads.Present.Select(pad => pad.Info.Serial).OfType<string>()
            .Concat(_host.HidGamepads.SerialNumbers).Distinct(StringComparer.Ordinal)];

    [RelayCommand]
    private void Select(EntryDraft entry)
    {
        switch (entry.Kind)
        {
            case EntryKind.Camera:
                SelectedCamera = entry;
                break;
            case EntryKind.Mixer:
                SelectedMixer = entry;
                break;
            default:
                SelectedInterfaceEntry = entry;
                break;
        }
    }

    public void Dispose()
    {
        Strings.LanguageChanged -= OnLanguageChanged;
        Log.Dispose();
        Clear();
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(AboutLabel));

        if (_host.ConfigPath is null && _draftPath is null)
        {
            ConfigPath = Strings.Text("config.none");
        }

        foreach (var language in Languages)
        {
            language.IsActive = Strings.Active == language.Language;
        }
    }

    [ObservableProperty]
    public partial string? ImportIssue { get; private set; }

    [RelayCommand]
    private async Task ImportDraftAsync()
    {
        if (!CanToggleEditing || Draft is not { IsDirty: false } || PickFile is not { } pick
            || await pick().ConfigureAwait(true) is not { } path)
        {
            return;
        }

        try
        {
            var config = ConfigLoader.LoadFile(path, out var issues);
            Overview();
            Draft = ConfigDraft.From(Strings, config, ConnectedPads());
            ConfigPath = _draftPath = path;
            ImportIssue = issues.FirstOrDefault();
            NotifyMenus();
        }
        catch (Exception ex) when (ex is ConfigFormatException or IOException or UnauthorizedAccessException)
        {
            ImportIssue = ex.Message;
        }
    }

    [RelayCommand]
    private async Task ImportAsync()
    {
        if (PickFile is { } pick && await pick().ConfigureAwait(true) is { } path)
        {
            await LoadAsync(path).ConfigureAwait(true);
        }
    }

    [RelayCommand]
    private async Task ShowLicensesAsync()
    {
        if (ShowLicenses is { } show)
        {
            await show().ConfigureAwait(true);
        }
    }

    [RelayCommand]
    private async Task ShowAboutAsync()
    {
        if (ShowAbout is { } show)
        {
            await show().ConfigureAwait(true);
        }
    }

    [RelayCommand]
    private async Task ReloadAsync()
    {
        if (_host.ConfigPath is { } path)
        {
            await LoadAsync(path).ConfigureAwait(true);
        }
    }

    private void Rebuild()
    {
        Clear();

        foreach (var (instance, mixer) in _host.Core.MixerFactory.Instances.OrderBy(entry => entry.Key))
        {
            var view = new MixerViewModel(Strings, instance, mixer);
            view.PropertyChanged += OnChildChanged;
            Mixers.Add(view);
        }

        foreach (var camera in _host.Cameras)
        {
            var view = new CameraViewModel(Strings, camera);
            view.PropertyChanged += OnChildChanged;
            Cameras.Add(view);
        }

        var mixerViews = _host.Core.MixerFactory.Instances
            .OrderBy(entry => entry.Key)
            .Zip(Mixers, (entry, view) => (Mixer: entry.Value, View: view))
            .ToDictionary(pair => pair.Mixer, pair => pair.View);
        var cameraViews = _host.Cameras
            .Zip(Cameras, (camera, view) => (Camera: (ICameraConnection)camera, View: view))
            .ToDictionary(pair => pair.Camera, pair => pair.View);

        foreach (var (instance, hmi) in _host.Core.HmiFactory.Instances.OrderBy(entry => entry.Key))
        {
            var device = _host.Surfaces.FirstOrDefault(surface => surface.Instance == instance);
            Interfaces.Add(new InterfaceViewModel(
                Strings,
                instance,
                hmi,
                device is null ? null : new ControlSurfaceViewModel(device),
                Owned(hmi, mixerViews, gamepad => [gamepad.Mixer]),
                Owned(hmi, cameraViews, gamepad => gamepad.Cameras)));
        }

        SelectedInterface = Interfaces.FirstOrDefault();
        OnChildChanged(this, new System.ComponentModel.PropertyChangedEventArgs(null));
    }

    private void OnChildChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(AllMixersConnected));
        OnPropertyChanged(nameof(AllCamerasConnected));
    }

    /// The interface knows what it resolved, which is not the same as what its configuration asked
    /// for: a camera that failed to load is not one this interface drives.
    private static IReadOnlyList<TView> Owned<TModel, TView>(
        IHmi hmi,
        Dictionary<TModel, TView> views,
        Func<Gamepad, IEnumerable<TModel>> owned)
        where TModel : notnull =>
        hmi is Gamepad gamepad
            ? [.. owned(gamepad).Select(model => views.GetValueOrDefault(model)).OfType<TView>()]
            : [];

    private void Clear()
    {
        // The editor and a reload both take the interfaces down; a selection left on one of them
        // would keep routing keys to a surface that no longer exists.
        SelectedInterface = null;

        foreach (var mixer in Mixers)
        {
            mixer.PropertyChanged -= OnChildChanged;
            mixer.Dispose();
        }

        foreach (var camera in Cameras)
        {
            camera.PropertyChanged -= OnChildChanged;
            camera.Dispose();
        }

        foreach (var hmi in Interfaces)
        {
            hmi.Dispose();
        }

        Mixers.Clear();
        Cameras.Clear();
        Interfaces.Clear();
    }
}
