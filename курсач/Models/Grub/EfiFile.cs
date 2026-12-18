namespace OsBootManager.Models.Grub;

/// <summary>EFI-файл, найденный на EFI System Partition.</summary>
public sealed record EfiFile(string Path, string Vendor);
