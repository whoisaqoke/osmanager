using System.IO;
using System.Windows;
using OsBootManager.Services.Abstractions;

namespace OsBootManager.Infrastructure.Windows;

/// <summary>
/// Управляет палитрой темы: подменяет словарь ресурсов (DarkTheme.xaml или LightTheme.xaml)
/// в ресурсах приложения, обновляет заголовок окна и запоминает выбор пользователя.
/// Стили лежат отдельно в ThemeStyles.xaml и ссылаются на цвета через DynamicResource.
/// </summary>
public sealed class ThemeService : IThemeService
{
    private static readonly Uri DarkPaletteUri =
        new("pack://application:,,,/OsBootManager;component/Themes/DarkTheme.xaml");

    private static readonly Uri LightPaletteUri =
        new("pack://application:,,,/OsBootManager;component/Themes/LightTheme.xaml");

    private readonly string _settingsPath;

    public ThemeService(string? settingsPath = null)
    {
        _settingsPath = string.IsNullOrWhiteSpace(settingsPath)
            ? BuildDefaultSettingsPath()
            : settingsPath;

        var saved = ReadSavedTheme() ?? AppTheme.Dark;
        Apply(saved, persist: false);
    }

    /// <summary>Активная тема для окон, создаваемых вне ViewModel (главное окно, диалоги).</summary>
    public static AppTheme ActiveTheme { get; private set; } = AppTheme.Dark;

    public AppTheme Current => ActiveTheme;

    public bool IsLight => ActiveTheme == AppTheme.Light;

    public event EventHandler? ThemeChanged;

    public void Toggle()
    {
        Apply(IsLight ? AppTheme.Dark : AppTheme.Light, persist: true);
    }

    private void Apply(AppTheme theme, bool persist)
    {
        ActiveTheme = theme;
        SwapPalette(theme);

        if (persist)
        {
            TrySave(theme);
        }

        if (Application.Current?.MainWindow is Window window)
        {
            WindowThemeHelper.Apply(window, theme == AppTheme.Dark);
        }

        ThemeChanged?.Invoke(this, EventArgs.Empty);
    }

    private static void SwapPalette(AppTheme theme)
    {
        var resources = Application.Current?.Resources;

        if (resources is null)
        {
            return;
        }

        var target = theme == AppTheme.Light ? LightPaletteUri : DarkPaletteUri;
        var dictionaries = resources.MergedDictionaries;

        for (var index = 0; index < dictionaries.Count; index++)
        {
            var source = dictionaries[index].Source?.OriginalString ?? string.Empty;

            if (!source.EndsWith("DarkTheme.xaml", StringComparison.OrdinalIgnoreCase)
                && !source.EndsWith("LightTheme.xaml", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (source.EndsWith(
                    theme == AppTheme.Light ? "LightTheme.xaml" : "DarkTheme.xaml",
                    StringComparison.OrdinalIgnoreCase)
                && dictionaries[index].Source is not null
                && dictionaries[index].Source.OriginalString.StartsWith("pack://", StringComparison.OrdinalIgnoreCase))
            {
                // Уже нужная палитра.
                return;
            }

            dictionaries.RemoveAt(index);
            dictionaries.Insert(index, new ResourceDictionary { Source = target });
            return;
        }
    }

    private static string BuildDefaultSettingsPath()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        if (string.IsNullOrWhiteSpace(root))
        {
            root = AppContext.BaseDirectory;
        }

        return Path.Combine(root, "OsBootManager", "theme.txt");
    }

    private AppTheme? ReadSavedTheme()
    {
        try
        {
            if (!File.Exists(_settingsPath))
            {
                return null;
            }

            var value = File.ReadAllText(_settingsPath).Trim();

            return value.Equals("light", StringComparison.OrdinalIgnoreCase)
                ? AppTheme.Light
                : value.Equals("dark", StringComparison.OrdinalIgnoreCase)
                    ? AppTheme.Dark
                    : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void TrySave(AppTheme theme)
    {
        try
        {
            var directory = Path.GetDirectoryName(_settingsPath);

            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(_settingsPath, theme == AppTheme.Light ? "light" : "dark");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Не сохранить выбор темы не критично — приложение продолжает работу.
        }
    }
}
