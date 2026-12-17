using System.Security.Principal;
using OsBootManager.Services.Abstractions;

namespace OsBootManager.Services.Platform;

public sealed class AdminService : IAdminService
{
    public AdminService()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);

        // При включённом UAC этот вызов вернёт false для неэлевированного процесса,
        // потому что SID администратора находится в deny-only состоянии.
        IsElevated = principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    public bool IsElevated { get; }
}
