namespace OsBootManager.Models.Install;

/// <summary>
/// Параметры записи BCD, которая загружает winload с WIM-образа в памяти (ramdisk).
/// Пути задаются относительно корня тома, например <c>\OSBootManager\Setup\sources\boot.wim</c>.
/// </summary>
public sealed record WinPeEntryRequest(
    string Description,
    string DriveLetter,
    string WimPath,
    string SdiPath,
    bool Uefi);
