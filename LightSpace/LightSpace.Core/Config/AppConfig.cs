namespace LightSpace.Core.Config;

/// <summary>
/// Пользовательские настройки Light Space, сохраняемые между запусками.
/// </summary>
public sealed class AppConfig
{
    /// <summary>
    /// Версия формата настроек, которую понимает эта сборка приложения.
    /// </summary>
    public const int CurrentVersion = 6;

    /// <summary>
    /// Версия формата, в котором записан файл настроек.
    /// </summary>
    public int Version { get; set; } = CurrentVersion;

    /// <summary>
    /// Подсветка всех устройств включена.
    /// </summary>
    public bool LightingEnabled { get; set; } = true;

    /// <summary>
    /// Запускать приложение вместе с Windows.
    /// </summary>
    public bool StartWithWindows { get; set; }

    /// <summary>
    /// Устройства, которые уже находились хотя бы раз, в порядке их появления.
    /// </summary>
    public List<DeviceConfig> Devices { get; set; } = new();

    /// <summary>
    /// Яркость и содержимое каждого известного устройства: по одной записи на устройство.
    /// </summary>
    public List<DeviceLightingConfig> DeviceLighting { get; set; } = new();

    /// <summary>
    /// Подсветка мониторов: ленты вокруг мониторов, повороты мониторов и раскладки лент.
    /// </summary>
    public List<MonitorConfig> Monitors { get; set; } = new();

    /// <summary>
    /// Общая яркость всей подсветки, 0–100 %: умножается на яркость каждого устройства.
    /// </summary>
    public int MasterBrightness { get; set; } = 100;

    /// <summary>
    /// Сохранённые профили подсветки в порядке их создания.
    /// </summary>
    public List<ProfileConfig> Profiles { get; set; } = new();

    /// <summary>
    /// Синхронизация подсветки с матчем Dota 2.
    /// </summary>
    public DotaConfig Dota { get; set; } = new();

    /// <summary>
    /// Игры и программы, у которых своя подсветка. Если запущено несколько, играет пресет той, что раньше в списке.
    /// </summary>
    public List<ProgramConfig> Programs { get; set; } = new();

    /// <summary>
    /// Гасить свет, пока Windows заблокирована.
    /// </summary>
    public bool TurnOffWhenLocked { get; set; } = true;

    /// <summary>
    /// Что включать или выключать каждый день в заданное время.
    /// </summary>
    public List<ScheduleEntryConfig> Schedule { get; set; } = new();

    /// <summary>
    /// До какого момента расписание уже выполнено; null — его ещё не проверяли.
    /// </summary>
    public DateTime? ScheduleCheckedAt { get; set; }

    public HotkeysConfig Hotkeys { get; set; } = new();

    /// <summary>
    /// Сохраняет то, что сейчас играет на устройствах, новым пресетом: яркость и содержимое каждого устройства.
    /// </summary>
    public ProfileConfig SaveProfile(string name)
    {
        var profile = new ProfileConfig
        {
            Id = ProfileConfig.NewId(),
            Name = name,
            DeviceLighting = CurrentLighting()
        };

        Profiles.Add(profile);

        return profile;
    }

    /// <summary>
    /// Записывает в пресет то, что сейчас играет на устройствах deviceIds; остальные устройства из пресета уходят.
    /// </summary>
    public void UpdateProfile(ProfileConfig profile, IReadOnlyCollection<string> deviceIds)
    {
        profile.DeviceLighting = CurrentLighting().Where(l => deviceIds.Contains(l.DeviceId)).ToList();
    }

    // Копия яркости и содержимого каждого устройства: правки профиля не меняют то, что играет
    private List<DeviceLightingConfig> CurrentLighting()
    {
        return DeviceLighting.Select(l => l.Clone()).ToList();
    }

    /// <summary>
    /// Возвращает устройствам яркость и содержимое из пресета. Устройства, которых в пресете нет, играют своё;
    /// забытые с тех пор устройства пропускаются.
    /// </summary>
    public void ApplyProfile(ProfileConfig profile)
    {
        var devices = Devices.Select(d => d.Id).ToHashSet();

        foreach (var saved in profile.DeviceLighting.Where(l => devices.Contains(l.DeviceId)))
        {
            var lighting = EnsureDeviceLighting(saved.DeviceId);

            lighting.Brightness = saved.Brightness;
            lighting.Content = saved.Content.Clone();
        }
    }

    /// <summary>
    /// Приводит значения к допустимым: файл могли поправить руками.
    /// </summary>
    public void Normalize()
    {
        // Устройство без идентификатора не узнать при поиске, а повторы одного устройства путали бы его настройки
        Devices = (Devices ?? new List<DeviceConfig>())
            .Where(d => !string.IsNullOrWhiteSpace(d?.Id))
            .GroupBy(d => d.Id)
            .Select(g => g.First())
            .ToList();

        foreach (var device in Devices)
        {
            device.Name ??= "";
            device.Protocol ??= "";
            device.Address ??= "";
        }

        // Пустые разделы в файле дали бы null вместо содержимого и настроек эффектов
        NormalizeDeviceLighting();
        NormalizeMonitors();

        MasterBrightness = Math.Clamp(MasterBrightness, 0, 100);

        Profiles = (Profiles ?? new List<ProfileConfig>()).Where(p => p != null).ToList();

        foreach (var profile in Profiles)
            profile.Normalize();

        // В файлах до синхронизации с Dota 2 этого раздела нет — тогда он получает настройки по умолчанию
        Dota ??= new DotaConfig();
        Dota.Normalize();

        // Профиль, которого больше нет, не включить
        if (Dota.ProfileId != null && Profiles.All(p => p.Id != Dota.ProfileId))
            Dota.ProfileId = null;

        Programs = (Programs ?? new List<ProgramConfig>()).Where(p => !string.IsNullOrWhiteSpace(p?.ProcessName)).ToList();

        foreach (var program in Programs)
        {
            program.Title = string.IsNullOrWhiteSpace(program.Title) ? program.ProcessName : program.Title;

            if (Profiles.All(p => p.Id != program.ProfileId))
                program.ProfileId = null;
        }

        // Действие с удалённым пресетом пропадает целиком: без пресета оно выключало бы свет
        Schedule = (Schedule ?? new List<ScheduleEntryConfig>())
            .Where(e => e != null && ScheduleEntryConfig.TryParseTime(e.Time, out _))
            .Where(e => e.ProfileId == null || Profiles.Any(p => p.Id == e.ProfileId))
            .ToList();

        Hotkeys ??= new HotkeysConfig();
        Hotkeys.Normalize();
    }

    /// <summary>
    /// Яркость и содержимое устройства; у нового устройства они появляются при первом обращении.
    /// </summary>
    public DeviceLightingConfig EnsureDeviceLighting(string deviceId)
    {
        var lighting = DeviceLighting.FirstOrDefault(l => l.DeviceId == deviceId);

        if (lighting != null)
            return lighting;

        lighting = DeviceLightingConfig.For(deviceId, new ContentConfig(), 100);
        DeviceLighting.Add(lighting);

        return lighting;
    }

    /// <summary>
    /// Убирает подсветку забытого устройства.
    /// </summary>
    public void RemoveDeviceLighting(string deviceId)
    {
        DeviceLighting.RemoveAll(l => l.DeviceId == deviceId);
    }

    /// <summary>
    /// У монитора одна запись, а у ленты — один монитор; ссылки на забытые устройства убираются.
    /// </summary>
    private void NormalizeMonitors()
    {
        var devices = Devices.Select(d => d.Id).ToHashSet();
        var bound = new HashSet<string>();

        Monitors = (Monitors ?? new List<MonitorConfig>())
            .Where(m => m != null && !string.IsNullOrWhiteSpace(m.MonitorKey))
            .GroupBy(m => m.MonitorKey)
            .Select(g => g.First())
            .ToList();

        foreach (var monitor in Monitors)
        {
            monitor.Normalize();

            if (monitor.DeviceId != null && (!devices.Contains(monitor.DeviceId) || !bound.Add(monitor.DeviceId)))
                monitor.DeviceId = null;
        }
    }

    /// <summary>
    /// У каждого известного устройства ровно одна запись подсветки, записей забытых устройств нет.
    /// </summary>
    private void NormalizeDeviceLighting()
    {
        var devices = Devices.Select(d => d.Id).ToHashSet();
        var taken = new HashSet<string>();

        DeviceLighting = (DeviceLighting ?? new List<DeviceLightingConfig>())
            .Where(l => l?.DeviceId != null && devices.Contains(l.DeviceId) && taken.Add(l.DeviceId))
            .ToList();

        foreach (var lighting in DeviceLighting)
            lighting.Normalize();

        foreach (var device in Devices)
            EnsureDeviceLighting(device.Id);
    }
}
