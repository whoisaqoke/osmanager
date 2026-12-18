namespace OsBootManager.ViewModels.Options;

/// <summary>Способ установки Windows без загрузочного носителя.</summary>
public enum InstallMode
{
    /// <summary>Копия ISO на диск и запись BCD, которая грузит WinPE с setup.exe.</summary>
    Standard,

    /// <summary>DISM распаковывает образ на пустой раздел, bcdboot создаёт запись.</summary>
    Apply
}

/// <summary>Пункт выбора режима установки в интерфейсе.</summary>
public sealed record InstallModeOption(InstallMode Mode, string Title, string Description);
