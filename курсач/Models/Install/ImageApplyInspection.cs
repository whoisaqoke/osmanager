namespace OsBootManager.Models.Install;

/// <summary>
/// Проверенный установочный образ для режима «применить образ»:
/// какой install.wim/esd найден, какие в нём редакции и сколько нужно места.
/// </summary>
public sealed record ImageApplyInspection(
    string IsoPath,
    string FileName,
    long IsoSizeBytes,
    string WimFileName,
    long WimSizeBytes,
    long RequiredFreeBytes,
    IReadOnlyList<WimEdition> Editions);
