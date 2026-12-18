using OsBootManager.Infrastructure.Formatting;

namespace OsBootManager.ViewModels.Options;

/// <summary>Локальный том, на который можно скопировать установочный образ.</summary>
public sealed class VolumeOption
{
    public VolumeOption(string driveLetter, string label, long freeBytes)
    {
        DriveLetter = driveLetter;
        Label = string.IsNullOrWhiteSpace(label) ? "Локальный диск" : label.Trim();
        FreeBytes = freeBytes;
    }

    /// <summary>Буква тома, например <c>C:</c>.</summary>
    public string DriveLetter { get; }

    public string Label { get; }

    public long FreeBytes { get; }

    public string DisplayText =>
        $"{DriveLetter}  {Label}  ·  свободно {SizeFormatter.Format(FreeBytes)}";
}
