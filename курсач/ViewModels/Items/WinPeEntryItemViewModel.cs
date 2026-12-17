using OsBootManager.Models.Bcd;

namespace OsBootManager.ViewModels.Items;

/// <summary>Запись BCD, которая грузит установщик Windows (WinPE) из образа в памяти.</summary>
public sealed class WinPeEntryItemViewModel
{
    public WinPeEntryItemViewModel(BcdEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        Identifier = entry.Identifier;
        Description = entry.Description;
        Device = entry.Device ?? "—";
    }

    public string Identifier { get; }

    public string Description { get; }

    public string Device { get; }
}
