using System.Runtime.InteropServices;
using OsBootManager.Models.System;
using OsBootManager.Services.Abstractions;
using Microsoft.Win32;

namespace OsBootManager.Services.Platform;

public sealed class SystemInfoService : ISystemInfoService
{
    private readonly IAdminService _adminService;

    public SystemInfoService(IAdminService adminService)
    {
        _adminService = adminService ?? throw new ArgumentNullException(nameof(adminService));
    }

    public Task<SystemOverview> GetOverviewAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var version = Environment.OSVersion.Version;
        var (productName, displayVersion, ubr) = ReadVersionInfo();

        var build = version.Build.ToString();
        if (ubr is > 0)
        {
            build += $".{ubr}";
        }

        var overview = new SystemOverview(
            OperatingSystem: NormalizeProductName(productName, version.Build),
            DisplayVersion: string.IsNullOrWhiteSpace(displayVersion) ? "—" : displayVersion,
            Build: build,
            Architecture: RuntimeInformation.OSArchitecture switch
            {
                Architecture.X64 => "x64",
                Architecture.X86 => "x86",
                Architecture.Arm64 => "ARM64",
                _ => RuntimeInformation.OSArchitecture.ToString()
            },
            IsElevated: _adminService.IsElevated,
            Firmware: GetFirmwareKind());

        return Task.FromResult(overview);
    }

    private static (string? ProductName, string? DisplayVersion, int? Ubr) ReadVersionInfo()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows NT\CurrentVersion");

            if (key is null)
            {
                return (null, null, null);
            }

            var productName = key.GetValue("ProductName") as string;
            var displayVersion = key.GetValue("DisplayVersion") as string;
            var ubr = key.GetValue("UBR") is { } value
                ? Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture)
                : (int?)null;

            return (productName, displayVersion, ubr);
        }
        catch (Exception)
        {
            // Сведения о версии не критичны для работы с BCD.
            return (null, null, null);
        }
    }

    private static string NormalizeProductName(string? productName, int build)
    {
        if (string.IsNullOrWhiteSpace(productName))
        {
            return build >= 22000 ? "Windows 11" : "Windows 10";
        }

        // В реестре на Windows 11 ProductName часто всё ещё содержит "Windows 10".
        return build >= 22000
            ? productName.Replace("Windows 10", "Windows 11", StringComparison.OrdinalIgnoreCase)
            : productName;
    }

    private static FirmwareKind GetFirmwareKind()
    {
        try
        {
            if (!GetFirmwareType(out var firmwareType))
            {
                return FirmwareKind.Unknown;
            }

            return firmwareType switch
            {
                1 => FirmwareKind.Bios,
                2 => FirmwareKind.Uefi,
                _ => FirmwareKind.Unknown
            };
        }
        catch (Exception)
        {
            return FirmwareKind.Unknown;
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFirmwareType(out uint firmwareType);
}
