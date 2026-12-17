namespace OsBootManager.Services.Abstractions;

public interface IAdminService
{
    /// <summary>
    /// True только при реально повышенном токене (UAC elevated),
    /// а не просто при членстве в группе Administrators.
    /// </summary>
    bool IsElevated { get; }
}
