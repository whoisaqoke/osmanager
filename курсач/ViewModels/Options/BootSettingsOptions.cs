using OsBootManager.Models.Bcd;

namespace OsBootManager.ViewModels.Options;

/// <summary>Загрузочная запись, доступная для назначения по умолчанию.</summary>
public sealed class BootEntryOption
{
    public BootEntryOption(BcdEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        Identifier = entry.Identifier;
        Description = string.IsNullOrWhiteSpace(entry.Description)
            ? entry.Identifier
            : entry.Description;
        IsCurrent = entry.IsCurrent;
        IsDefault = entry.IsDefault;
    }

    public string Identifier { get; }

    public string Description { get; }

    public bool IsCurrent { get; }

    public bool IsDefault { get; }

    public string Title => IsCurrent ? $"{Description} (текущая)" : Description;

    public override string ToString() => Title;
}

/// <summary>Вариант значения displaybootmenu.</summary>
public sealed record BootMenuVisibilityOption(bool Value, string Title, string Description)
{
    public override string ToString() => Title;
}

/// <summary>Вариант значения bootmenupolicy.</summary>
public sealed record BootMenuPolicyOption(BootMenuPolicy Value, string Title, string Description)
{
    public override string ToString() => Title;
}
