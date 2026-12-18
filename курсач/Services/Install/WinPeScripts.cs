namespace OsBootManager.Services.Install;

/// <summary>
/// Скрипты, которые вшиваются в boot.wim для автозапуска установщика Windows.
/// Только ASCII: WinPE использует OEM-кодовую страницу, и кириллица в cmd-файле
/// превращается в мусор, поэтому все подписи здесь латиницей.
/// </summary>
internal static class WinPeScripts
{
    /// <summary>
    /// winpeshl.ini заменяет стандартный запуск WinPE: сначала инициализируется wpeinit,
    /// затем открывается командная строка с поиском установщика на локальных дисках.
    /// </summary>
    public const string WinPeshIni =
        "[LaunchApps]\n" +
        "%SYSTEMROOT%\\system32\\wpeinit.exe\n" +
        "%SYSTEMROOT%\\system32\\cmd.exe, /k %SYSTEMROOT%\\system32\\osbm-setup.cmd\n";

    /// <summary>
    /// Ищет каталог с установщиком на локальных дисках WinPE: буквы там отличаются
    /// от букв запущенной Windows, поэтому путь определяется по маркерному файлу.
    /// </summary>
    public const string SetupScript =
        "@echo off\r\n" +
        "title OS Boot Manager - Windows Setup without media\r\n" +
        "echo OS Boot Manager: looking for the Windows installation files...\r\n" +
        "for %%D in (C D E F G H I J K L M N O P Q R S T U V W Y Z) do (\r\n" +
        "    if exist \"%%D:\\OSBootManager\\Setup\\setup.exe\" (\r\n" +
        "        echo Found installation files on %%D:\r\n" +
        "        start \"\" \"%%D:\\OSBootManager\\Setup\\setup.exe\"\r\n" +
        "        goto :eof\r\n" +
        "    )\r\n" +
        ")\r\n" +
        "echo.\r\n" +
        "echo OS Boot Manager: installation files were not found.\r\n" +
        "echo Start setup.exe manually from the disk that holds the image copy.\r\n";
}
