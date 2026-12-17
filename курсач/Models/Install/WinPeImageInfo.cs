namespace OsBootManager.Models.Install;

/// <summary>
/// Проверенный установочный образ Windows, пригодный для загрузки WinPE
/// напрямую из BCD (ramdisk) без загрузочного носителя.
/// </summary>
public sealed record WinPeImageInfo(
    string IsoPath,
    string FileName,
    long IsoSizeBytes,
    long RequiredFreeBytes,
    int FileCount);
