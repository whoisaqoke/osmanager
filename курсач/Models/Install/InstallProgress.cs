namespace OsBootManager.Models.Install;

/// <summary>Этап и процент выполнения подготовки установщика Windows без носителя.</summary>
public sealed record InstallProgress(string Stage, int Percent);
