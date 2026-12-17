using OsBootManager.Infrastructure.Formatting;
using OsBootManager.Models.Install;

namespace OsBootManager.ViewModels.Options;

/// <summary>Редакция Windows в выпадающем списке режима «применить образ».</summary>
public sealed class WimEditionOption
{
    public WimEditionOption(WimEdition edition)
    {
        ArgumentNullException.ThrowIfNull(edition);

        Index = edition.Index;
        Name = edition.Name;
        SizeBytes = edition.SizeBytes;
    }

    public int Index { get; }

    public string Name { get; }

    public long SizeBytes { get; }

    public string DisplayText => SizeBytes > 0
        ? $"{Index}. {Name}  ·  {SizeFormatter.Format(SizeBytes)}"
        : $"{Index}. {Name}";
}
