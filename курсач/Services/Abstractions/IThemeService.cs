using OsBootManager.Infrastructure.Windows;

namespace OsBootManager.Services.Abstractions;

/// <summary>Переключение тёмной и светлой темы во время работы приложения.</summary>
public interface IThemeService
{
    /// <summary>Текущая тема оформления.</summary>
    AppTheme Current { get; }

    /// <summary>True, если включена светлая тема.</summary>
    bool IsLight { get; }

    /// <summary>Происходит после смены темы.</summary>
    event EventHandler? ThemeChanged;

    /// <summary>Переключает тему и сохраняет выбор пользователя.</summary>
    void Toggle();
}
