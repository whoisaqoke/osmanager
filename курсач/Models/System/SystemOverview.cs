namespace OsBootManager.Models.System;

public enum FirmwareKind
{
    Unknown = 0,
    Bios = 1,
    Uefi = 2
}

/// <summary>
/// Снимок данных для главной панели. Поля BCD равны null, пока BCD не прочитан.
/// </summary>
public sealed record SystemOverview(
    string OperatingSystem,
    string DisplayVersion,
    string Build,
    string Architecture,
    bool IsElevated,
    FirmwareKind Firmware,
    int? BcdEntryCount = null,
    string? DefaultEntryDescription = null,
    int? TimeoutSeconds = null,
    string? BootManagerPath = null);
