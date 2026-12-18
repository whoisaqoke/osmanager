using OsBootManager.Models.System;

namespace OsBootManager.Services.Abstractions;

public interface ISystemInfoService
{
    Task<SystemOverview> GetOverviewAsync(CancellationToken cancellationToken = default);
}
