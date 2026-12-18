using OsBootManager.Models.System;

namespace OsBootManager.ViewModels.Options;

/// <summary>Вариант фильтра журнала по уровню записи.</summary>
public sealed record LogLevelFilterOption(LogLevel? Level, string Title)
{
    public override string ToString() => Title;
}
