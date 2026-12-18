using OsBootManager.Models.Bcd;
using OsBootManager.Models.Grub;
using OsBootManager.Models.System;
using OsBootManager.Services.Abstractions;

namespace OsBootManager.Services.Grub;

/// <summary>
/// Ищет GRUB/Linux тремя способами: записи UEFI NVRAM, EFI-файлы на ESP и существующие записи BCD.
/// Ничего не изменяет — только читает.
/// </summary>
public sealed class GrubDetectionService : IGrubDetectionService
{
    private readonly IBcdService _bcdService;
    private readonly IAdminService _adminService;
    private readonly ISystemInfoService _systemInfoService;
    private readonly IEfiFileScanner _fileScanner;
    private readonly ILogService _logService;

    public GrubDetectionService(
        IBcdService bcdService,
        IAdminService adminService,
        ISystemInfoService systemInfoService,
        IEfiFileScanner fileScanner,
        ILogService logService)
    {
        _bcdService = bcdService ?? throw new ArgumentNullException(nameof(bcdService));
        _adminService = adminService ?? throw new ArgumentNullException(nameof(adminService));
        _systemInfoService = systemInfoService ?? throw new ArgumentNullException(nameof(systemInfoService));
        _fileScanner = fileScanner ?? throw new ArgumentNullException(nameof(fileScanner));
        _logService = logService ?? throw new ArgumentNullException(nameof(logService));
    }

    public async Task<GrubScanResult> ScanAsync(CancellationToken cancellationToken = default)
    {
        if (!_adminService.IsElevated)
        {
            return new GrubScanResult(
                Array.Empty<GrubLoader>(),
                IsUefi: false,
                Note: "Для поиска GRUB и чтения записей UEFI нужны права администратора.");
        }

        var overview = await _systemInfoService.GetOverviewAsync(cancellationToken)
            .ConfigureAwait(false);
        var isUefi = overview.Firmware == FirmwareKind.Uefi;

        var notes = new List<string>();

        var espFiles = isUefi
            ? _fileScanner.ScanEfiFiles()
            : Array.Empty<EfiFile>();

        var espPaths = espFiles
            .Select(file => NormalizePath(file.Path))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var bcdEntries = await ReadBcdEntriesAsync(notes, cancellationToken).ConfigureAwait(false);

        if (!isUefi)
        {
            return ScanBios(notes);
        }

        if (espFiles.Count == 0)
        {
            notes.Add(
                "EFI-раздел прочитать не удалось или на нём нет знакомых загрузчиков. " +
                "Записи UEFI показаны без подтверждения файлов.");
        }

        var groups = new Dictionary<string, LoaderGroup>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in espFiles)
        {
            GetGroup(groups, file.Path).Files.Add(file);
        }

        var firmware = await ReadFirmwareAsync(notes, cancellationToken).ConfigureAwait(false);

        foreach (var entry in firmware)
        {
            if (string.IsNullOrWhiteSpace(entry.Path) || !IsGrubPath(entry.Path))
            {
                continue;
            }

            GetGroup(groups, entry.Path).Firmware.Add(entry);
        }

        foreach (var entry in bcdEntries)
        {
            if (string.IsNullOrWhiteSpace(entry.Path) || !IsGrubPath(entry.Path))
            {
                continue;
            }

            if (groups.TryGetValue(VendorDirectory(entry.Path), out var group))
            {
                group.BcdEntries.Add(new BcdPath(entry.Path.Trim(), entry.Identifier));
            }
        }

        var loaders = groups.Values
            .Select(group => BuildLoader(group, espPaths))
            .OrderBy(loader => loader.IsStale ? 1 : 0)
            .ThenBy(loader => loader.PresentInBootMenu ? 1 : 0)
            .ThenBy(loader => loader.Description, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(loader => loader.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var staleCount = loaders.Count(loader => loader.IsStale);

        if (loaders.Count == 0)
        {
            notes.Add(
                "Загрузчики GRUB не найдены. Проверьте, что Linux установлен в режиме UEFI " +
                "и файлы \\EFI\\...\\grubx64.efi на месте.");
        }

        if (staleCount > 0)
        {
            notes.Add(
                $"Записей от прежних установок Linux: {staleCount}. " +
                "Их EFI-файлов на разделе нет — загрузчик недоступен.");
        }

        if (loaders.Any(loader =>
                VendorDirectory(loader.Path).EndsWith(
                    "\\EFI\\ubuntu",
                    StringComparison.OrdinalIgnoreCase)))
        {
            notes.Add(
                "Каталог \\EFI\\ubuntu используют Ubuntu, Linux Mint и другие производные, " +
                "поэтому имя в меню берётся из записи UEFI, а не из названия дистрибутива.");
        }

        foreach (var loader in loaders.Where(loader => loader.PresentInBootMenu))
        {
            _logService.Write(
                LogLevel.Info,
                "GRUB",
                $"Запись «{loader.Description}» уже в BCD: {loader.BcdIdentifier}, " +
                $"путь {loader.Path}, раздел {loader.Device ?? "—"}.");
        }

        _logService.Write(
            LogLevel.Info,
            "GRUB",
            $"Поиск GRUB: найдено {loaders.Count}, устаревших {staleCount}.");

        return new GrubScanResult(
            loaders,
            isUefi,
            notes.Count == 0 ? null : string.Join(" ", notes));
    }

    private GrubScanResult ScanBios(List<string> notes)
    {
        var loaders = new List<GrubLoader>();

        if (_fileScanner.HasBiosGrub())
        {
            loaders.Add(new GrubLoader(
                Description: "GRUB (BIOS)",
                Path: "\\grldr",
                Device: null,
                Kind: GrubLoaderKind.Bios,
                PresentInBootMenu: false,
                BcdIdentifier: null,
                FileExists: true));
        }

        notes.Add(
            "Система загружена в режиме BIOS. GRUB в BIOS-режиме часто находится в MBR " +
            "и не виден как файл, поэтому показан только справочно.");

        _logService.Write(
            LogLevel.Info,
            "GRUB",
            $"Поиск GRUB в режиме BIOS: найдено {loaders.Count}.");

        return new GrubScanResult(loaders, IsUefi: false, Note: string.Join(" ", notes));
    }

    private async Task<IReadOnlyList<BcdEntry>> ReadBcdEntriesAsync(
        List<string> notes,
        CancellationToken cancellationToken)
    {
        try
        {
            var store = await _bcdService.GetStoreAsync(cancellationToken).ConfigureAwait(false);
            return store.Entries;
        }
        catch (BcdOperationException ex)
        {
            _logService.Write(LogLevel.Warning, "GRUB", $"Не удалось прочитать BCD: {ex.Message}");
            notes.Add($"Хранилище BCD не прочитано: {ex.Message}");
            return Array.Empty<BcdEntry>();
        }
    }

    private async Task<IReadOnlyList<BcdEntry>> ReadFirmwareAsync(
        List<string> notes,
        CancellationToken cancellationToken)
    {
        try
        {
            return await _bcdService.GetFirmwareEntriesAsync(cancellationToken)
                .ConfigureAwait(false);
        }
        catch (BcdOperationException ex)
        {
            _logService.Write(LogLevel.Warning, "GRUB", $"Записи UEFI не прочитаны: {ex.Message}");
            notes.Add("Записи UEFI прочитать не удалось — показаны только файлы на ESP.");
            return Array.Empty<BcdEntry>();
        }
    }

    private static LoaderGroup GetGroup(Dictionary<string, LoaderGroup> groups, string path)
    {
        var key = VendorDirectory(path);

        if (!groups.TryGetValue(key, out var group))
        {
            group = new LoaderGroup(key);
            groups[key] = group;
        }

        return group;
    }

    /// <summary>
    /// Собирает одну запись на каталог: предпочитает путь из NVRAM, файл которого реально
    /// существует, иначе — файл с ESP (shim раньше grub), иначе — устаревшую запись NVRAM.
    /// </summary>
    private static GrubLoader BuildLoader(LoaderGroup group, IReadOnlySet<string> espPaths)
    {
        var firmwareWithFile = group.Firmware.FirstOrDefault(
            entry => entry.Path is not null && espPaths.Contains(NormalizePath(entry.Path)));

        var espFile = group.Files
            .OrderBy(file => FilePriority(file.Path))
            .FirstOrDefault();

        string path;
        string? device = null;
        string? description;
        var kind = GrubLoaderKind.UefiFile;

        if (firmwareWithFile is not null)
        {
            path = firmwareWithFile.Path!.Trim();
            device = firmwareWithFile.Device;
            description = firmwareWithFile.Description;
            kind = GrubLoaderKind.UefiFirmware;
        }
        else if (espFile is not null)
        {
            path = espFile.Path;
            description = group.Firmware
                .Select(entry => entry.Description)
                .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

            if (group.Firmware.Count > 0)
            {
                device = group.Firmware[0].Device;
                kind = GrubLoaderKind.UefiFirmware;
            }
        }
        else
        {
            var stale = group.Firmware[0];
            path = stale.Path!.Trim();
            device = stale.Device;
            description = stale.Description;
            kind = GrubLoaderKind.UefiFirmware;
        }

        var normalizedPath = NormalizePath(path);
        var fileExists = espPaths.Contains(normalizedPath);

        var matchingBcd = group.BcdEntries.FirstOrDefault(
            entry => PathsEqual(entry.Path, path));

        var brokenBcd = matchingBcd is null
            && group.BcdEntries.Any(entry => !espPaths.Contains(NormalizePath(entry.Path)));

        var name = string.IsNullOrWhiteSpace(description)
            ? VendorName(path)
            : description.Trim();

        return new GrubLoader(
            Description: name,
            Path: path,
            Device: device,
            Kind: kind,
            PresentInBootMenu: matchingBcd is not null,
            BcdIdentifier: matchingBcd?.Identifier,
            FileExists: fileExists,
            BcdEntryMissingFile: brokenBcd);
    }

    /// <summary>shim первым: он нужен при включённой проверке подписи Secure Boot.</summary>
    private static int FilePriority(string path)
    {
        var name = FileName(path);

        if (name.StartsWith("shim", StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        return name.StartsWith("grub", StringComparison.OrdinalIgnoreCase) ? 1 : 2;
    }

    private static bool IsGrubPath(string path)
    {
        var trimmed = path.Trim();
        return trimmed.EndsWith(".efi", StringComparison.OrdinalIgnoreCase)
            && EfiFileScanner.IsGrubFileName(FileName(trimmed));
    }

    private static string FileName(string path)
    {
        var separator = path.LastIndexOf('\\');
        return separator >= 0 ? path[(separator + 1)..] : path;
    }

    private static string VendorName(string path)
    {
        var directory = VendorDirectory(path);
        var separator = directory.LastIndexOf('\\');
        return separator >= 0 ? directory[(separator + 1)..] : directory;
    }

    private static string VendorDirectory(string path)
    {
        var normalized = NormalizePath(path);
        var separator = normalized.LastIndexOf('\\');
        return separator > 0 ? normalized[..separator] : normalized;
    }

    private static bool PathsEqual(string left, string right)
        => string.Equals(
            NormalizePath(left),
            NormalizePath(right),
            StringComparison.OrdinalIgnoreCase);

    private static string NormalizePath(string path)
        => path.Trim().Replace('/', '\\').TrimEnd('\\');

    private sealed class LoaderGroup(string directory)
    {
        public string Directory { get; } = directory;

        public List<EfiFile> Files { get; } = new();

        public List<BcdEntry> Firmware { get; } = new();

        public List<BcdPath> BcdEntries { get; } = new();
    }

    private sealed record BcdPath(string Path, string Identifier);
}
