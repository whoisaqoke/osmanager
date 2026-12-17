namespace OsBootManager.Models.Bcd;

public enum BcdEntryKind
{
    Other = 0,
    BootManager = 1,
    BootLoader = 2,
    ResumeLoader = 3
}

/// <summary>
/// Одна запись BCD, полученная из bcdedit /enum.
/// Значения хранятся как есть, без имитации и без догадок.
/// </summary>
public sealed record BcdEntry(
    string Identifier,
    string Description,
    BcdEntryKind Kind,
    string? Device,
    string? Path,
    string? Locale,
    string? Inherit,
    bool IsCurrent,
    bool IsDefault,
    IReadOnlyDictionary<string, string> Values);
