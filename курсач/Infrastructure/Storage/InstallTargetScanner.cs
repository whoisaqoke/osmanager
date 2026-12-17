using System.IO;

namespace OsBootManager.Infrastructure.Storage;

/// <summary>
/// Проверка раздела-цели для режима «применить образ»: пустой ли он
/// и нет ли на нём уже установленной Windows.
/// </summary>
public static class InstallTargetScanner
{
    /// <summary>
    /// Служебные элементы, которые Windows создаёт на любом NTFS-разделе.
    /// Их наличие не делает раздел «занятым».
    /// </summary>
    private static readonly HashSet<string> AllowedRootEntries = new(StringComparer.OrdinalIgnoreCase)
    {
        "System Volume Information",
        "$RECYCLE.BIN",
        "pagefile.sys",
        "swapfile.sys",
        "hiberfil.sys",
        "DumpStack.log.tmp"
    };

    /// <summary>Есть ли на разделе установленная Windows.</summary>
    public static bool ContainsWindows(string rootPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);

        return File.Exists(Path.Combine(rootPath, @"Windows\System32\config\SYSTEM"))
               || File.Exists(Path.Combine(rootPath, @"Windows\System32\ntoskrnl.exe"));
    }

    /// <summary>
    /// Возвращает до четырёх посторонних элементов в корне раздела.
    /// Пустой список означает, что раздел пригоден для распаковки образа.
    /// </summary>
    public static IReadOnlyList<string> FindUnexpectedRootEntries(string rootPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);

        try
        {
            return Directory.EnumerateFileSystemEntries(rootPath)
                .Select(Path.GetFileName)
                .Where(name => !string.IsNullOrEmpty(name) && !AllowedRootEntries.Contains(name!))
                .Take(4)
                .Select(name => $"«{name}»")
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Не удалось прочитать корень: проверку пропускаем,
            // окончательное решение всё равно принимает DISM.
            return Array.Empty<string>();
        }
    }
}
