using System.IO;
using OsBootManager.Infrastructure.Storage;
using OsBootManager.Models.Grub;
using OsBootManager.Services.Abstractions;

namespace OsBootManager.Services.Grub;

/// <summary>
/// Сканирует локальные тома в поисках EFI-загрузчиков GRUB.
/// Только чтение; тома без буквы диска открываются по пути \\?\Volume{guid}\.
/// </summary>
public sealed class EfiFileScanner : IEfiFileScanner
{
    public IReadOnlyList<EfiFile> ScanEfiFiles()
    {
        var result = new List<EfiFile>();

        foreach (var volume in VolumeEnumerator.GetVolumes())
        {
            var efiRoot = volume + "EFI";

            string[] vendorDirectories;
            try
            {
                if (!Directory.Exists(efiRoot))
                {
                    continue;
                }

                vendorDirectories = Directory.GetDirectories(efiRoot);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var vendorDirectory in vendorDirectories)
            {
                string[] files;
                try
                {
                    files = Directory.GetFiles(vendorDirectory, "*.efi");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    continue;
                }

                var vendor = Path.GetFileName(vendorDirectory);

                foreach (var file in files)
                {
                    var fileName = Path.GetFileName(file);
                    if (!IsGrubFileName(fileName))
                    {
                        continue;
                    }

                    result.Add(new EfiFile($"\\EFI\\{vendor}\\{fileName}", vendor));
                }
            }
        }

        return result;
    }

    public bool HasBiosGrub()
    {
        foreach (var volume in VolumeEnumerator.GetVolumes())
        {
            try
            {
                if (File.Exists(volume + "grldr"))
                {
                    return true;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }
        }

        return false;
    }

    /// <summary>grubx64.efi, grubaa64.efi, shimx64.efi, shimia32.efi и подобные.</summary>
    internal static bool IsGrubFileName(string fileName)
    {
        var lower = fileName.ToLowerInvariant();
        return lower.EndsWith(".efi", StringComparison.Ordinal)
            && (lower.StartsWith("grub", StringComparison.Ordinal)
                || lower.StartsWith("shim", StringComparison.Ordinal));
    }
}
