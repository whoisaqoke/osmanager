namespace OsBootManager.Models.Install;

/// <summary>
/// Одна редакция Windows внутри install.wim/install.esd.
/// <paramref name="SizeBytes"/> — размер образа редакции; 0, если DISM его не сообщил.
/// </summary>
public sealed record WimEdition(int Index, string Name, long SizeBytes);
