using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace OsBootManager.Infrastructure.Windows;

/// <summary>
/// Оформляет нативный заголовок окна под выбранную тему: тёмный/светлый режим
/// и (в Windows 11) цвет заголовка, рамки и текста в тон палитре приложения.
/// </summary>
public static class WindowThemeHelper
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaUseImmersiveDarkModeBefore20H1 = 19;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;

    // COLORREF = 0x00BBGGRR
    private const int DarkCaptionColor = 0x001A1817;   // #17181A
    private const int DarkBorderColor = 0x00322D2A;    // #2A2D32
    private const int DarkTextColor = 0x00F4F2F1;       // #F1F2F4

    private const int LightCaptionColor = 0x00F6F4F3;  // #F3F4F6
    private const int LightBorderColor = 0x00E4E0DC;   // #DCE0E4
    private const int LightTextColor = 0x00211D1A;     // #1A1D21

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(
        IntPtr hwnd,
        int attribute,
        ref int attributeValue,
        int attributeSize);

    /// <summary>Применяет тему, сохранённую в <see cref="ThemeService.ActiveTheme"/>.</summary>
    public static void Sync(Window window)
    {
        Apply(window, ThemeService.ActiveTheme == AppTheme.Dark);
    }

    public static void Apply(Window window, bool dark)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var enabled = dark ? 1 : 0;
        var result = DwmSetWindowAttribute(
            handle,
            DwmwaUseImmersiveDarkMode,
            ref enabled,
            sizeof(int));

        if (result != 0)
        {
            DwmSetWindowAttribute(
                handle,
                DwmwaUseImmersiveDarkModeBefore20H1,
                ref enabled,
                sizeof(int));
        }

        // Windows 11: окрашиваем заголовок и рамку в цвет фона приложения.
        // На Windows 10 атрибуты отсутствуют — вызовы безопасно игнорируются.
        var caption = dark ? DarkCaptionColor : LightCaptionColor;
        var border = dark ? DarkBorderColor : LightBorderColor;
        var captionText = dark ? DarkTextColor : LightTextColor;
        DwmSetWindowAttribute(handle, DwmwaCaptionColor, ref caption, sizeof(int));
        DwmSetWindowAttribute(handle, DwmwaBorderColor, ref border, sizeof(int));
        DwmSetWindowAttribute(handle, DwmwaTextColor, ref captionText, sizeof(int));
    }
}
