using System.IO;
using System.Runtime.InteropServices;
using OsBootManager.Models.Bcd;

namespace OsBootManager.Infrastructure.Storage;

/// <summary>
/// Общие проверки установочного носителя Windows: разрядность образа и наличие
/// install.wim/install.esd. Используются и режимом WinPE из ramdisk, и режимом
/// применения образа.
/// </summary>
public static class WindowsMedia
{
    private static readonly string[] InstallImagePaths =
    {
        @"sources\install.wim",
        @"sources\install.esd"
    };

    /// <summary>
    /// Возвращает путь к install.wim или install.esd в корне смонтированного образа,
    /// либо null, если установочного образа там нет.
    /// </summary>
    public static string? FindInstallImage(string rootPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);

        foreach (var relative in InstallImagePaths)
        {
            var path = Path.Combine(rootPath, relative);

            if (File.Exists(path))
            {
                return path;
            }
        }

        return null;
    }

    /// <summary>
    /// Загрузчик winload принадлежит установленной Windows, поэтому его разрядность
    /// фиксирована. 64-битный загрузчик не запускает 32-битную среду WinPE:
    /// Windows Boot Manager показывает «Не удалось запустить Windows» с кодом
    /// 0xC0000359 (STATUS_INVALID_IMAGE_WIN_32). Проверяем это до копирования,
    /// чтобы не создавать заведомо нерабочую запись.
    /// </summary>
    public static void EnsureCompatibleArchitecture(string rootPath)
    {
        var mediaArchitecture = TryDetectMediaArchitecture(rootPath);

        if (mediaArchitecture is null)
        {
            // Разрядность определить не удалось — не блокируем подготовку.
            return;
        }

        var systemArchitecture = RuntimeInformation.OSArchitecture switch
        {
            Architecture.X86 => PeArchitecture.X86,
            Architecture.X64 => PeArchitecture.X64,
            Architecture.Arm64 => PeArchitecture.Arm64,
            _ => (PeArchitecture?)null
        };

        if (systemArchitecture is null || mediaArchitecture == systemArchitecture)
        {
            return;
        }

        throw new BcdOperationException(
            BcdErrorKind.InvalidRequest,
            mediaArchitecture == PeArchitecture.X86
                ? "Образ 32-битный (x86), а Windows — 64-битная. Загрузчик не может запустить " +
                  "32-битную среду WinPE: при выборе записи Windows Boot Manager выдаёт ошибку " +
                  "0xC0000359. Нужен 64-битный образ Windows."
                : $"Образ {DescribeArchitecture(mediaArchitecture.Value)}, а Windows — " +
                  $"{DescribeArchitecture(systemArchitecture.Value)}. Загрузчик не запустит среду WinPE " +
                  "другой разрядности. Нужен образ той же разрядности, что и установленная Windows.",
            rootPath);
    }

    private static string DescribeArchitecture(PeArchitecture architecture)
    {
        return architecture switch
        {
            PeArchitecture.X86 => "32-битный (x86)",
            PeArchitecture.X64 => "64-битный (x64)",
            _ => "для ARM64"
        };
    }

    /// <summary>
    /// Определяет разрядность установочного образа: сначала по sources\idwbinfo.txt
    /// (есть на носителях Windows 10/11), затем по PE-заголовку setup.exe.
    /// </summary>
    private static PeArchitecture? TryDetectMediaArchitecture(string rootPath)
    {
        var idwbinfoPath = Path.Combine(rootPath, @"sources\idwbinfo.txt");

        if (File.Exists(idwbinfoPath))
        {
            foreach (var line in File.ReadLines(idwbinfoPath))
            {
                var separator = line.IndexOf('=');

                if (separator <= 0
                    || !line[..separator].Trim().Equals("BuildArch", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var value = line[(separator + 1)..].Trim();

                var architecture = value.ToLowerInvariant() switch
                {
                    "amd64" or "x64" => PeArchitecture.X64,
                    "x86" or "i386" => PeArchitecture.X86,
                    "arm64" => PeArchitecture.Arm64,
                    _ => (PeArchitecture?)null
                };

                if (architecture is not null)
                {
                    return architecture;
                }
            }
        }

        foreach (var relative in new[] { @"sources\setup.exe", "setup.exe" })
        {
            var machine = TryReadPeMachine(Path.Combine(rootPath, relative));

            if (machine is not null)
            {
                return machine;
            }
        }

        return null;
    }

    private static PeArchitecture? TryReadPeMachine(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var reader = new BinaryReader(stream);

            if (stream.Length < 0x40)
            {
                return null;
            }

            stream.Position = 0x3C;
            var peOffset = reader.ReadInt32();

            if (peOffset <= 0 || peOffset + 6L > stream.Length)
            {
                return null;
            }

            stream.Position = peOffset;

            if (reader.ReadUInt32() != 0x00004550) // "PE\0\0"
            {
                return null;
            }

            return reader.ReadUInt16() switch
            {
                0x8664 => PeArchitecture.X64,
                0x014C => PeArchitecture.X86,
                0xAA64 => PeArchitecture.Arm64,
                _ => null
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private enum PeArchitecture
    {
        X86,
        X64,
        Arm64
    }
}
