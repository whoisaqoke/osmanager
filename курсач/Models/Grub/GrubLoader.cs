namespace OsBootManager.Models.Grub;

/// <summary>Откуда получены сведения о загрузчике GRUB.</summary>
public enum GrubLoaderKind
{
    /// <summary>Запись в NVRAM UEFI (bcdedit /enum firmware).</summary>
    UefiFirmware = 0,

    /// <summary>EFI-файл на ESP, найденный сканированием.</summary>
    UefiFile = 1,

    /// <summary>Признаки BIOS-загрузчика (\grldr).</summary>
    Bios = 2
}

/// <summary>
/// Найденный загрузчик GRUB/Linux и система, которую он обслуживает.
/// Только факты: путь, источник и наличие записи в BCD.
/// Одна запись описывает один каталог \EFI\&lt;вендор&gt;, а не каждый файл в нём.
/// </summary>
public sealed record GrubLoader(
    string Description,
    string Path,
    string? Device,
    GrubLoaderKind Kind,
    bool PresentInBootMenu,
    string? BcdIdentifier,
    bool FileExists,
    bool BcdEntryMissingFile = false)
{
    /// <summary>
    /// Устаревшая запись: она есть в NVRAM, но файла на ESP уже нет
    /// (осталась от прежней установки Linux).
    /// </summary>
    public bool IsStale => Kind is GrubLoaderKind.UefiFirmware or GrubLoaderKind.UefiFile && !FileExists;
}

/// <summary>Результат поиска GRUB: найденные загрузчики и пояснение для пользователя.</summary>
public sealed record GrubScanResult(
    IReadOnlyList<GrubLoader> Loaders,
    bool IsUefi,
    string? Note)
{
    /// <summary>Сколько записей осталось от прежних установок Linux.</summary>
    public int StaleCount => Loaders.Count(loader => loader.IsStale);
}
