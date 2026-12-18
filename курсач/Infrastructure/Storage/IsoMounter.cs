using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using OsBootManager.Models.Bcd;
using OsBootManager.Services.Abstractions;
using Microsoft.Win32.SafeHandles;

namespace OsBootManager.Infrastructure.Storage;

/// <summary>
/// Подключает ISO-образы через виртуальный дисковый API Windows (virtdisk.dll).
/// Никакие внешние утилиты не запускаются, образ монтируется только для чтения.
/// </summary>
public sealed class IsoMounter : IIsoMounter
{
    private const uint VirtualStorageDeviceIso = 1;
    private const uint OpenVirtualDiskVersion1 = 1;
    private const uint VirtualDiskAccessAttachRo = 0x00010000;
    private const uint AttachVirtualDiskFlagReadOnly = 0x00000001;

    private static readonly TimeSpan MountTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan MountRemovalTimeout = TimeSpan.FromSeconds(10);

    public IMountedIso Mount(string isoPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(isoPath);

        if (!File.Exists(isoPath))
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                $"Файл образа не найден: {isoPath}");
        }

        var storageType = new VirtualStorageType
        {
            DeviceId = VirtualStorageDeviceIso,
            VendorId = Guid.Empty
        };

        var parameters = new OpenVirtualDiskParameters
        {
            Version = OpenVirtualDiskVersion1,
            RWDepth = 1
        };

        var openResult = OpenVirtualDisk(
            ref storageType,
            isoPath,
            VirtualDiskAccessAttachRo,
            0,
            ref parameters,
            out var handle);

        if (openResult != 0)
        {
            throw new BcdOperationException(
                BcdErrorKind.FailedToStart,
                $"Не удалось открыть образ «{Path.GetFileName(isoPath)}»: " +
                $"{new Win32Exception((int)openResult).Message}",
                isoPath);
        }

        var attached = false;
        var existingDrives = SnapshotDrives();

        try
        {
            var attachResult = AttachVirtualDisk(
                handle,
                IntPtr.Zero,
                AttachVirtualDiskFlagReadOnly,
                0,
                IntPtr.Zero,
                IntPtr.Zero);

            if (attachResult != 0)
            {
                throw new BcdOperationException(
                    BcdErrorKind.FailedToStart,
                    $"Не удалось смонтировать образ «{Path.GetFileName(isoPath)}»: " +
                    $"{new Win32Exception((int)attachResult).Message}. " +
                    "Возможно, образ занят другой программой.",
                    isoPath);
            }

            attached = true;

            var root = WaitForRootPath(existingDrives);

            if (root is null)
            {
                throw new BcdOperationException(
                    BcdErrorKind.FailedToStart,
                    $"Образ «{Path.GetFileName(isoPath)}» смонтирован, но том не появился за " +
                    $"{MountTimeout.TotalSeconds:0} с.",
                    isoPath);
            }

            return new MountedIso(handle, root);
        }
        catch
        {
            if (attached)
            {
                DetachVirtualDisk(handle, 0, 0);
            }

            handle.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Ищет букву, назначенную виртуальному приводу: Windows подключает ISO
    /// как обычный CD-ROM, поэтому нужен диск, которого не было до монтирования.
    /// GetVirtualDiskPhysicalPath здесь не используется — без прав администратора
    /// он возвращает ошибку доступа.
    /// </summary>
    private static string? WaitForRootPath(IReadOnlyDictionary<string, string> existingDrives)
    {
        var deadline = DateTime.UtcNow + MountTimeout;

        while (DateTime.UtcNow < deadline)
        {
            if (FindNewCdRomLetter(existingDrives) is { } letter)
            {
                var root = letter + "\\";

                try
                {
                    if (new DriveInfo(root).IsReady)
                    {
                        return root;
                    }
                }
                catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
                {
                    // Том ещё инициализируется.
                }
            }

            Thread.Sleep(250);
        }

        return null;
    }

    private static string? FindNewCdRomLetter(IReadOnlyDictionary<string, string> existingDrives)
    {
        var mask = GetLogicalDrives();
        var buffer = new StringBuilder(260);

        for (var index = 0; index < 26; index++)
        {
            if ((mask & (1u << index)) == 0)
            {
                continue;
            }

            var letter = (char)('A' + index) + ":";
            buffer.Clear();

            if (QueryDosDevice(letter, buffer, (uint)buffer.Capacity) == 0)
            {
                continue;
            }

            var device = buffer.ToString();

            if (!device.StartsWith(@"\Device\CdRom", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (existingDrives.TryGetValue(letter, out var previous)
                && previous.Equals(device, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            return letter;
        }

        return null;
    }

    private static Dictionary<string, string> SnapshotDrives()
    {
        var drives = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var mask = GetLogicalDrives();
        var buffer = new StringBuilder(260);

        for (var index = 0; index < 26; index++)
        {
            if ((mask & (1u << index)) == 0)
            {
                continue;
            }

            var letter = (char)('A' + index) + ":";
            buffer.Clear();

            drives[letter] = QueryDosDevice(letter, buffer, (uint)buffer.Capacity) == 0
                ? string.Empty
                : buffer.ToString();
        }

        return drives;
    }

    private sealed class MountedIso : IMountedIso
    {
        private readonly SafeFileHandle _handle;
        private readonly string _letter;
        private bool _disposed;

        public MountedIso(SafeFileHandle handle, string rootPath)
        {
            _handle = handle;
            _letter = rootPath[..2];
            RootPath = rootPath;
        }

        public string RootPath { get; }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            try
            {
                DetachVirtualDisk(_handle, 0, 0);
            }
            catch (Exception)
            {
                // Отключение не должно скрывать исходную ошибку.
            }

            WaitForDriveRemoval(_letter);
            _handle.Dispose();
        }

        /// <summary>
        /// Отключение виртуального привода асинхронное: Windows ещё несколько секунд
        /// держит букву диска. Повторное монтирование в этот момент получило бы тот же
        /// самый диск, и его нельзя было бы отличить от предыдущего.
        /// </summary>
        private static void WaitForDriveRemoval(string letter)
        {
            var deadline = DateTime.UtcNow + MountRemovalTimeout;
            var index = letter[0] - 'A';

            while (DateTime.UtcNow < deadline)
            {
                if ((GetLogicalDrives() & (1u << index)) == 0)
                {
                    return;
                }

                Thread.Sleep(150);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct VirtualStorageType
    {
        public uint DeviceId;
        public Guid VendorId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct OpenVirtualDiskParameters
    {
        public uint Version;
        public uint RWDepth;
    }

    [DllImport("virtdisk.dll", CharSet = CharSet.Unicode)]
    private static extern int OpenVirtualDisk(
        ref VirtualStorageType virtualStorageType,
        string path,
        uint virtualDiskAccessMask,
        uint flags,
        ref OpenVirtualDiskParameters parameters,
        out SafeFileHandle handle);

    [DllImport("virtdisk.dll")]
    private static extern int AttachVirtualDisk(
        SafeFileHandle virtualDiskHandle,
        IntPtr securityDescriptor,
        uint flags,
        uint providerSpecificFlags,
        IntPtr parameters,
        IntPtr overlapped);

    [DllImport("virtdisk.dll")]
    private static extern int DetachVirtualDisk(
        SafeFileHandle virtualDiskHandle,
        uint flags,
        uint providerSpecificFlags);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint QueryDosDevice(
        string deviceName,
        StringBuilder targetPath,
        uint max);

    [DllImport("kernel32.dll")]
    private static extern uint GetLogicalDrives();
}
