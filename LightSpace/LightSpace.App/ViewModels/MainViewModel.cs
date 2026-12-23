using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LightSpace.App.Services;
using LightSpace.Core.Config;
using LightSpace.Engine;
using LightSpace.Engine.Frames;
using LightSpace.Engine.Sources;

namespace LightSpace.App.ViewModels;

/// <summary>
/// Главное окно и меню трея: разделы, настройки, общие команды.
/// </summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly AppConfig _config;
    private readonly DeviceManager _deviceManager;
    private readonly FrameLoop _frameLoop;
    private readonly SourceHub _sources = new();

    // Окно открыто и не свёрнуто
    private bool _isWindowShown;

    // Компьютер спит: свет погашен, но общий выключатель подсветки в настройках не тронут
    private bool _isAsleep;

    [ObservableProperty]
    private AppPage _selectedPage = AppPage.Device;

    // Устройство, выбранное в левом меню; null — открыта не страница устройства
    [ObservableProperty]
    private string? _selectedDeviceId;

    // Устройство, чья страница открыта: список в меню пересобирается и на время сбрасывает выбор
    private string? _openedDeviceId;

    // Выбор в меню возвращается после пересборки списка: раздел поверх колонок при этом не закрывается
    private bool _isRestoringSelection;

    public MainViewModel(AppConfig config)
    {
        _config = config;
        Settings = new SettingsViewModel(config);

        DropUnavailableContent();

        _deviceManager = new DeviceManager(config);

        // Профиль показывает устройства по их названиям, поэтому читается после списка устройств
        foreach (var profile in config.Profiles)
            Profiles.Add(NewProfileOption(profile));

        _frameLoop = new FrameLoop(FrameSnapshot.Build(config, _deviceManager.Devices), _sources);
        Devices = new DevicesViewModel(_deviceManager, Settings.ScheduleSave);
        Lighting = new DeviceLightingViewModel(config, _deviceManager, _frameLoop, _sources, OnLightingEdited);
        Monitors = new MonitorsViewModel(config, _deviceManager, OnMonitorsChanged, ForgetStripAsync);
        Dota = new DotaViewModel(config.Dota, _sources.Dota, Profiles, OnContentChanged, OnDotaMatchChanged);

        Settings.PropertyChanged += OnSettingsChanged;
        _deviceManager.DevicesChanged += OnDevicesChanged;

        Lighting.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DeviceLightingViewModel.AreMarksShown))
                OnPropertyChanged(nameof(CanStartGroup));
        };

        // В средней колонке всегда открыто устройство: при запуске — первое из списка
        RefreshDeviceNav();
    }

    /// <summary>
    /// Сколько устройств подключено, подписью под названием приложения.
    /// </summary>
    public string DeviceCountText => DeviceNav.Count == 0
        ? "Устройств пока нет"
        : $"{DeviceWords.Count(Lighting.Devices.Count(d => d.IsConnected))} на связи";

    public bool HasDevices => DeviceNav.Count > 0;

    /// <summary>
    /// Можно начать групповой контроль: открыта подсветка и на связи хотя бы два устройства.
    /// </summary>
    public bool CanStartGroup => SelectedPage == AppPage.Device && !Lighting.AreMarksShown
        && Lighting.Devices.Count(d => d.IsConnected) > 1;

    /// <summary>
    /// Начинает групповой контроль: в списке отмечают устройства, на которых правки играют вместе.
    /// </summary>
    [RelayCommand]
    private void StartGroup()
    {
        // Группой управляют через открытое устройство, поэтому оно должно быть на связи
        if (Lighting.Device is not { IsConnected: true } && Lighting.Devices.FirstOrDefault(d => d.IsConnected) is { } connected)
            SelectedDeviceId = connected.Id;

        Lighting.IsGroupControl = true;
    }

    /// <summary>
    /// Заканчивает групповой контроль: правки снова играют только на открытом устройстве.
    /// </summary>
    [RelayCommand]
    private void FinishGroup()
    {
        Lighting.IsGroupControl = false;
    }

    /// <summary>
    /// Добавляет устройство в группу или убирает из неё. Последнее устройство остаётся в группе; если убрали открытое,
    /// открывается следующее отмеченное.
    /// </summary>
    public void ToggleInGroup(string deviceId)
    {
        if (Lighting.Devices.FirstOrDefault(d => d.Id == deviceId) is not { IsConnected: true } device)
            return;

        // Открытое устройство не в группе, например потеряло связь: группой теперь управляют через выбранное
        if (Lighting.Device is not { IsInGroup: true })
        {
            device.IsInGroup = true;
            SelectedDeviceId = device.Id;
            return;
        }

        if (device != Lighting.Device)
        {
            device.IsInGroup = !device.IsInGroup;
            return;
        }

        if (Lighting.Devices.FirstOrDefault(d => d != device && d.IsInGroup) is not { } next)
            return;

        device.IsInGroup = false;
        SelectedDeviceId = next.Id;
    }

    /// <summary>
    /// Поверх колонок открыт раздел: ленты и мониторы, Dota 2 или настройки.
    /// </summary>
    public bool IsOverlayOpen => SelectedPage != AppPage.Device;

    /// <summary>
    /// На странице видно устройство, открытое в списке слева: подсветка или его привязка к монитору.
    /// </summary>
    public bool IsDeviceShown => SelectedPage is AppPage.Device or AppPage.Monitors;

    /// <summary>
    /// Открывает раздел поверх колонок.
    /// </summary>
    [RelayCommand]
    private void OpenPage(AppPage page)
    {
        SelectedPage = page;
    }

    /// <summary>
    /// Закрывает раздел поверх колонок: снова видно открытое устройство.
    /// </summary>
    [RelayCommand]
    private void CloseOverlay()
    {
        SelectedPage = AppPage.Device;
    }

    /// <summary>
    /// Найденные устройства в левом меню, под разделами.
    /// </summary>
    public ObservableCollection<DeviceNavOption> DeviceNav { get; } = new();

    public SettingsViewModel Settings { get; }

    public DevicesViewModel Devices { get; }

    /// <summary>
    /// Открытое устройство с настройками его подключения, например ключом Tuya; null — устройств нет.
    /// </summary>
    public DeviceItemViewModel? OpenedDevice => Devices.Items.FirstOrDefault(i => i.Device.Id == _openedDeviceId);

    /// <summary>
    /// Живые цвета устройств и страница устройства, открытого в левом меню.
    /// </summary>
    public DeviceLightingViewModel Lighting { get; }

    public MonitorsViewModel Monitors { get; }

    /// <summary>
    /// Сообщает, видно ли окно: живые цвета и превью считаются, только пока на них можно посмотреть.
    /// </summary>
    public void SetWindowShown(bool isShown)
    {
        _isWindowShown = isShown;
        UpdateLive();
    }

    /// <summary>
    /// Компьютер уходит в сон или просыпается: на время сна свет на всех устройствах гаснет,
    /// после пробуждения возвращается, если подсветка включена в настройках.
    /// </summary>
    public void SetAsleep(bool isAsleep)
    {
        if (_isAsleep == isAsleep)
            return;

        _isAsleep = isAsleep;

        _deviceManager.SetLightingEnabled(IsLightOn);
        UpdateFrames();
    }

    /// <summary>
    /// Свет должен гореть: подсветка включена и компьютер не спит.
    /// </summary>
    private bool IsLightOn => Settings.LightingEnabled && !_isAsleep;

    /// <summary>
    /// Останавливает поток кадров, вывод на устройства и закрывает соединения с ними.
    /// </summary>
    public void Shutdown()
    {
        Settings.PropertyChanged -= OnSettingsChanged;
        _deviceManager.DevicesChanged -= OnDevicesChanged;
        Lighting.SetLive(false, false);

        // Выход посреди матча не должен оставить в настройках подсветку профиля матча вместо прежней
        RestoreLightingBeforeMatch();
        Dota.Dispose();

        // Сначала поток кадров: иначе он клал бы кадры в уже закрытые выводы устройств
        _frameLoop.Dispose();
        _sources.Dispose();
        _deviceManager.Dispose();
    }

    /// <summary>
    /// Вся подсветка погашена: выключена целиком или выключено по отдельности каждое устройство.
    /// </summary>
    public bool IsLightingOff => !Settings.LightingEnabled || AreAllDevicesOff;

    /// <summary>
    /// Устройства есть, и каждое выключено по отдельности.
    /// </summary>
    private bool AreAllDevicesOff => _deviceManager.Devices.Count > 0 && _deviceManager.Devices.All(d => !d.Settings.IsOn);

    /// <summary>
    /// Выключает всю подсветку или включает её обратно. Если каждое устройство выключено по отдельности,
    /// включение включает их все.
    /// </summary>
    [RelayCommand]
    private void ToggleLighting()
    {
        if (!IsLightingOff)
        {
            Settings.LightingEnabled = false;
            return;
        }

        if (AreAllDevicesOff)
        {
            foreach (var device in _deviceManager.Devices)
                _deviceManager.SetDeviceOn(device, true);

            Settings.ScheduleSave();
        }

        Settings.LightingEnabled = true;
    }

    /// <summary>
    /// Сохранённые профили подсветки.
    /// </summary>
    public ObservableCollection<ProfileOption> Profiles { get; } = new();

    public bool HasProfiles => Profiles.Count > 0;

    /// <summary>
    /// Общая яркость всей подсветки, 0–100 %.
    /// </summary>
    public double MasterBrightness
    {
        get => _config.MasterBrightness;
        set
        {
            var brightness = (int)Math.Round(Math.Clamp(value, 0, 100));

            if (brightness == _config.MasterBrightness)
                return;

            _config.MasterBrightness = brightness;
            OnPropertyChanged();
            OnContentChanged();
        }
    }

    /// <summary>
    /// Сохраняет то, что сейчас играет на устройствах, новым профилем.
    /// </summary>
    [RelayCommand]
    private void NewProfile()
    {
        // После удаления пресета название со следующим номером может быть уже занято
        var number = Profiles.Count + 1;

        while (Profiles.Any(p => p.Name == $"Пресет {number}"))
            number++;

        var profile = NewProfileOption(_config.SaveProfile($"Пресет {number}"));

        // Новому пресету сразу дают название
        profile.IsRenaming = true;

        Profiles.Add(profile);
        OnPropertyChanged(nameof(HasProfiles));
        SetActiveProfile(profile);

        Settings.ScheduleSave();
    }

    /// <summary>
    /// Возвращает устройствам яркость и содержимое из профиля.
    /// </summary>
    [RelayCommand]
    private void ApplyProfile(ProfileOption? profile)
    {
        if (profile == null)
            return;

        SaveLeftPreset(profile);

        _config.ApplyProfile(profile.Settings);
        DropUnavailableContent();

        // Открытая страница устройства показывает уже новое содержимое
        Lighting.Reload();

        // Строки устройств пересоздались — список слева показывает новые
        RefreshDeviceNav();

        OnContentChanged();
        SetActiveProfile(profile);
    }

    /// <summary>
    /// Переходят на пресет next: пресет, который играл или который настраивали, запоминает текущую подсветку своих устройств.
    /// </summary>
    private void SaveLeftPreset(ProfileOption next)
    {
        // Настраиваемый пресет сохраняется с отмеченными устройствами, как по «Сохранить»
        if (EditedPreset != null)
        {
            if (EditedPreset != next)
                SavePreset();

            return;
        }

        var playing = _lastPreset;

        if (playing == null || playing == next || !Profiles.Contains(playing))
            return;

        var deviceIds = playing.Settings.DeviceLighting.Select(l => l.DeviceId).ToList();

        _config.UpdateProfile(playing.Settings, deviceIds);
        playing.Reload();
        Settings.ScheduleSave();
    }

    /// <summary>
    /// Пресет, который сейчас настраивают; null — не настраивают.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditingPreset))]
    private ProfileOption? _editedPreset;

    public bool IsEditingPreset => EditedPreset != null;

    partial void OnEditedPresetChanged(ProfileOption? oldValue, ProfileOption? newValue)
    {
        if (oldValue != null)
            oldValue.IsEdited = false;

        if (newValue != null)
            newValue.IsEdited = true;
    }

    /// <summary>
    /// Начинает настройку пресета: его подсветка играет на устройствах, в списке отмечены устройства, которые были
    /// в нём в последний раз. Устройства настраивают как обычно, пока не нажмут «Сохранить».
    /// </summary>
    [RelayCommand]
    private void EditPreset(ProfileOption? preset)
    {
        if (preset == null)
            return;

        ApplyProfile(preset);

        EditedPreset = preset;
        Lighting.StartPresetEdit(preset.Settings.DeviceLighting.Select(l => l.DeviceId));
    }

    /// <summary>
    /// Сохраняет в настраиваемый пресет то, что сейчас играет на отмеченных устройствах.
    /// </summary>
    [RelayCommand]
    private void SavePreset()
    {
        if (EditedPreset is not { } preset)
            return;

        var deviceIds = Lighting.PresetDeviceIds.ToList();

        // У отмеченного устройства, которое ещё ни разу не настраивали, подсветка — по умолчанию
        foreach (var deviceId in deviceIds)
            _config.EnsureDeviceLighting(deviceId);

        _config.UpdateProfile(preset.Settings, deviceIds);
        preset.Reload();

        StopPresetEdit();
        SetActiveProfile(preset);
        Settings.ScheduleSave();
    }

    /// <summary>
    /// Заканчивает настройку пресета без сохранения: пресет остаётся прежним.
    /// </summary>
    [RelayCommand]
    private void CancelPresetEdit()
    {
        StopPresetEdit();
    }

    private void StopPresetEdit()
    {
        EditedPreset = null;
        Lighting.StopPresetEdit();
    }

    /// <summary>
    /// Отмечает профиль, который сейчас играет; null — играет то, что выбрали вручную.
    /// </summary>
    private void SetActiveProfile(ProfileOption? active)
    {
        foreach (var profile in Profiles)
            profile.IsActive = profile == active;

        // Ручная правка снимает отметку, но пресет остаётся последним выбранным: при переходе на другой он запомнит правку
        if (active != null)
            _lastPreset = active;
    }

    /// <summary>
    /// Пресет, который применили последним; null — ни один ещё не применяли или его удалили.
    /// </summary>
    private ProfileOption? _lastPreset;

    private ProfileOption NewProfileOption(ProfileConfig profile)
    {
        return new ProfileOption(profile, id => _deviceManager.Devices.FirstOrDefault(d => d.Id == id), OnProfileEdited);
    }

    /// <summary>
    /// Название пресета поправили: то, что играет, он больше не повторяет, пока его не применят снова.
    /// </summary>
    private void OnProfileEdited()
    {
        SetActiveProfile(null);
        Settings.ScheduleSave();
    }

    /// <summary>
    /// Эффект или яркость устройства поменяли вручную: играет уже не профиль.
    /// </summary>
    private void OnLightingEdited()
    {
        SetActiveProfile(null);
        OnContentChanged();
    }

    [RelayCommand]
    private async Task DeleteProfileAsync(ProfileOption? profile)
    {
        if (profile == null)
            return;

        var confirmed = await Dialogs.ConfirmAsync($"Удалить пресет «{profile.Name}»?",
            "Подсветка, которая играет сейчас, не изменится.", "Удалить", isDanger: true);

        if (!confirmed)
            return;

        _config.Profiles.Remove(profile.Settings);
        Dota.ProfileDeleted(profile.Settings.Id);
        Profiles.Remove(profile);

        if (EditedPreset == profile)
            StopPresetEdit();

        OnPropertyChanged(nameof(HasProfiles));
        Settings.ScheduleSave();
    }

    /// <summary>
    /// Экран выбирают только у ленты за монитором: устройство, которое его играет без монитора,
    /// переходит на обычный эффект, и экран не снимается впустую.
    /// </summary>
    private void DropUnavailableContent()
    {
        foreach (var lighting in _config.DeviceLighting)
        {
            var isOnMonitor = _config.Monitors.Any(m => m.DeviceId != null && m.DeviceId == lighting.DeviceId);

            if (lighting.Content.Kind == ContentKind.Screen && !isOnMonitor)
                lighting.Content.Kind = ContentKind.Effect;
        }
    }

    /// <summary>
    /// Поиск устройств: найденные появляются в списке слева.
    /// </summary>
    [RelayCommand]
    private async Task FindDevicesAsync()
    {
        await Devices.FindCommand.ExecuteAsync(null);
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Подсветку выключают из меню трея или из настроек — выводы устройств гасят свет и перестают отправлять кадры
        if (e.PropertyName == nameof(SettingsViewModel.LightingEnabled))
            _deviceManager.SetLightingEnabled(IsLightOn);

        // Выключенная подсветка — тоже часть снимка для потока кадров
        if (e.PropertyName == nameof(SettingsViewModel.LightingEnabled))
            UpdateFrames();

        if (e.PropertyName == nameof(SettingsViewModel.LightingEnabled))
            OnPropertyChanged(nameof(IsLightingOff));
    }

    private void OnDevicesChanged(object? sender, EventArgs e)
    {
        UpdateFrames();
        RefreshDeviceNav();

        // Список слева виден и на странице мониторов: найденную там ленту сразу можно привязать
        if (SelectedPage == AppPage.Monitors)
            Monitors.Refresh();

        // В пресетах видны только что найденные и подключённые устройства
        foreach (var profile in Profiles)
            profile.Reload();

        // Устройства включили или выключили по отдельности — меню трея предлагает включить всё
        OnPropertyChanged(nameof(IsLightingOff));
    }

    /// <summary>
    /// Пересобирает устройства в меню; открытое устройство остаётся открытым, вместо пропавшего открывается первое.
    /// Раздел поверх колонок при этом остаётся открытым.
    /// </summary>
    private void RefreshDeviceNav()
    {
        var opened = _openedDeviceId;

        DeviceNav.Clear();

        foreach (var device in Lighting.Devices)
            DeviceNav.Add(new DeviceNavOption(device));

        OnPropertyChanged(nameof(DeviceCountText));
        OnPropertyChanged(nameof(HasDevices));
        OnPropertyChanged(nameof(CanStartGroup));

        // Вместо пропавшего устройства открывается следующее из группы, а без группы — первое в списке
        var next = DeviceNav.Any(d => d.Id == opened) ? opened
            : (DeviceNav.FirstOrDefault(d => d.Device.IsInGroup) ?? DeviceNav.FirstOrDefault())?.Id;

        if (next == null)
        {
            // Устройств не осталось: найденное снова откроется как новое
            _openedDeviceId = null;
            Monitors.SelectedStripId = null;
            OnPropertyChanged(nameof(OpenedDevice));

            return;
        }

        _isRestoringSelection = true;

        try
        {
            // Меню при пересборке сбросило выбор — возвращаем его
            if (next == opened)
            {
                SelectedDeviceId = next;
                OnPropertyChanged(nameof(SelectedDeviceId));
            }
            else
            {
                OpenDevice(next);
            }
        }
        finally
        {
            _isRestoringSelection = false;
        }
    }

    /// <summary>
    /// Даёт устройству своё название; пустое или такое же, как у драйвера, возвращает название от драйвера.
    /// </summary>
    public void RenameDevice(string deviceId, string name)
    {
        var device = _deviceManager.Devices.FirstOrDefault(d => d.Id == deviceId);

        if (device == null)
            return;

        var customName = string.IsNullOrWhiteSpace(name) ? null : name.Trim();

        if (customName == (device.Device?.Name ?? device.Settings.Name))
            customName = null;

        if (customName == device.Settings.CustomName)
            return;

        device.Settings.CustomName = customName;
        OnDeviceLookChanged();
    }

    /// <summary>
    /// Выключает подсветку одного устройства или включает её обратно. Профиль это не меняет: что играет, остаётся прежним.
    /// </summary>
    public void SetDeviceOn(string deviceId, bool isOn)
    {
        var device = _deviceManager.Devices.FirstOrDefault(d => d.Id == deviceId);

        if (device == null || device.Settings.IsOn == isOn)
            return;

        // Меню, список устройств и открытая страница обновятся по смене состояния устройств
        _deviceManager.SetDeviceOn(device, isOn);
        Settings.ScheduleSave();
    }

    /// <summary>
    /// Название устройства сменилось: меню и открытая страница показывают новое, настройки сохраняются.
    /// </summary>
    private void OnDeviceLookChanged()
    {
        // Открытая страница устройства показывается заново — уже с новым названием
        Lighting.Reload();

        RefreshDeviceNav();
        Settings.ScheduleSave();
    }

    /// <summary>
    /// Открывает страницу устройства, как пункт устройства в левом меню.
    /// </summary>
    private void OpenDevice(string deviceId)
    {
        // Тот же Id подряд не вызвал бы смену выбора — сначала сбрасываем; null страницу не трогает
        SelectedDeviceId = null;
        SelectedDeviceId = deviceId;
    }

    partial void OnSelectedDeviceIdChanged(string? value)
    {
        // null приходит и от пересборки меню — страница устройства при этом остаётся открытой
        if (value == null)
            return;

        _openedDeviceId = value;
        Lighting.OpenDevice(value);
        Monitors.SelectedStripId = value;
        OnPropertyChanged(nameof(OpenedDevice));

        if (!_isRestoringSelection)
            ShowOpenedDevice();
    }

    /// <summary>
    /// По устройству щёлкнули в списке. На странице мониторов видна его привязка, поэтому страница остаётся;
    /// из остальных разделов открывается подсветка.
    /// </summary>
    public void ShowOpenedDevice()
    {
        if (SelectedPage != AppPage.Monitors)
            SelectedPage = AppPage.Device;
    }

    /// <summary>
    /// Эффект, настройки эффекта или яркость изменились: движку — новый снимок, в файл — с задержкой.
    /// </summary>
    private void OnContentChanged()
    {
        UpdateFrames();
        Settings.ScheduleSave();
    }

    /// <summary>
    /// Ленту повесили за монитор, сняли с него или поменяли её раскладку: лента без монитора перестаёт играть экран.
    /// </summary>
    private void OnMonitorsChanged()
    {
        DropUnavailableContent();
        Lighting.RefreshMonitor();
        OnContentChanged();
    }

    /// <summary>
    /// Отдаёт потоку кадров новый снимок текущих настроек и подключённых устройств.
    /// </summary>
    private void UpdateFrames()
    {
        var snapshot = FrameSnapshot.Build(_config, _deviceManager.Devices);

        _frameLoop.Update(snapshot with { IsLightingEnabled = IsLightOn });
    }

    /// <summary>
    /// Лента удалена со страницы мониторов: устройство забывается, как из списка устройств, и страница перечитывает ленты.
    /// </summary>
    private async Task ForgetStripAsync(string deviceId)
    {
        var item = Devices.Items.FirstOrDefault(i => i.Device.Id == deviceId);

        if (item == null)
            return;

        await Devices.ForgetCommand.ExecuteAsync(item);
        Monitors.Refresh();
    }

    partial void OnSelectedPageChanged(AppPage value)
    {
        // Мониторы и устройства могли подключить или отключить, пока страница была закрыта
        if (value == AppPage.Monitors)
            Monitors.Refresh();

        // Группу собирают на главном экране; в других разделах щелчок по устройству значит другое
        if (value != AppPage.Device && Lighting.IsGroupMarkShown)
            Lighting.IsGroupControl = false;

        // Раздел открывается поверх колонок: устройство в средней колонке остаётся открытым
        OnPropertyChanged(nameof(IsOverlayOpen));
        OnPropertyChanged(nameof(IsDeviceShown));
        OnPropertyChanged(nameof(CanStartGroup));

        UpdateLive();
    }

    /// <summary>
    /// Живые цвета устройств идут, пока окно видно; превью редакторов — пока открыта страница устройства.
    /// </summary>
    private void UpdateLive()
    {
        Lighting.SetLive(_isWindowShown, SelectedPage == AppPage.Device);
    }
}
