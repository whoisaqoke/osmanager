using OsBootManager.Models.Grub;

namespace OsBootManager.ViewModels.Items;

/// <summary>Строка таблицы «Другие системы»: загрузчик GRUB и обслуживаемая им система.</summary>
public sealed class GrubLoaderItemViewModel
{
    public GrubLoaderItemViewModel(GrubLoader loader)
    {
        Loader = loader ?? throw new ArgumentNullException(nameof(loader));
    }

    public GrubLoader Loader { get; }

    public string Description => Loader.Description;

    public string Path => Loader.Path;

    public string DeviceText => Loader.Device ?? "—";

    public string KindText => Loader.Kind switch
    {
        GrubLoaderKind.UefiFirmware => "UEFI (NVRAM)",
        GrubLoaderKind.UefiFile => "EFI-файл",
        GrubLoaderKind.Bios => "BIOS",
        _ => "—"
    };

    public bool PresentInBootMenu => Loader.PresentInBootMenu;

    public bool IsStale => Loader.IsStale;

    public string StatusText
    {
        get
        {
            if (Loader.IsStale)
            {
                return "Файл не найден";
            }

            if (Loader.PresentInBootMenu)
            {
                return "Есть запись в BCD";
            }

            return Loader.Kind == GrubLoaderKind.Bios ? "Только справочно" : "Обнаружен";
        }
    }

    public string StatusHint
    {
        get
        {
            if (Loader.PresentInBootMenu)
            {
                var identifier = Loader.BcdIdentifier ?? "—";

                return Loader.BcdEntryMissingFile
                    ? $"В BCD уже есть запись {identifier}, но её EFI-файл не найден. " +
                      "Возможно, она осталась от прежней установки Linux. Приложение её не изменяет."
                    : $"В BCD уже есть запись {identifier} с этим путём. " +
                      "Приложение только показывает её и не изменяет.";
            }

            if (Loader.IsStale)
            {
                return "Запись осталась от прежней установки Linux: EFI-файла по этому пути нет.";
            }

            if (Loader.Kind == GrubLoaderKind.Bios)
            {
                return "GRUB в режиме BIOS обычно находится в MBR и показан здесь только справочно.";
            }

            return "Загрузчик GRUB найден. Системы выбираются в меню GRUB при загрузке.";
        }
    }
}
