using System.Runtime.InteropServices;
using System.Text;

namespace OsBootManager.Infrastructure.Storage;

/// <summary>
/// Перечисление локальных томов через FindFirstVolume/FindNextVolume.
/// Нужно, чтобы добраться до EFI System Partition, у которой обычно нет буквы диска.
/// </summary>
public static class VolumeEnumerator
{
    private const int MaxVolumeNameLength = 260;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr FindFirstVolume(StringBuilder volumeName, int bufferLength);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool FindNextVolume(
        IntPtr findHandle,
        StringBuilder volumeName,
        int bufferLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool FindVolumeClose(IntPtr findHandle);

    /// <summary>
    /// Возвращает пути вида <c>\\?\Volume{guid}\</c> (с завершающим обратным слэшем).
    /// </summary>
    public static IReadOnlyList<string> GetVolumes()
    {
        var volumes = new List<string>();
        var buffer = new StringBuilder(MaxVolumeNameLength);

        var handle = FindFirstVolume(buffer, buffer.Capacity);
        if (handle == IntPtr.Zero || handle == new IntPtr(-1))
        {
            return volumes;
        }

        try
        {
            do
            {
                var volume = buffer.ToString();
                if (volume.Length > 0)
                {
                    volumes.Add(volume);
                }
            }
            while (FindNextVolume(handle, buffer, buffer.Capacity));
        }
        finally
        {
            FindVolumeClose(handle);
        }

        return volumes;
    }
}
