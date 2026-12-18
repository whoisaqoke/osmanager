using System.IO;
using System.Windows;
using Microsoft.Win32;
using OsBootManager.Services.Abstractions;

namespace OsBootManager.Services.UI;

/// <summary>Стандартные диалоги открытия и сохранения файлов.</summary>
public sealed class FileDialogService : IFileDialogService
{
    private const string BcdFilter =
        "Резервные копии BCD (*.bcd)|*.bcd|Все файлы (*.*)|*.*";

    public string? PickBackupFileToImport(string initialDirectory)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Выберите резервную копию BCD",
            Filter = BcdFilter,
            CheckFileExists = true,
            Multiselect = false
        };

        if (!string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory))
        {
            dialog.InitialDirectory = initialDirectory;
        }

        return dialog.ShowDialog(GetOwner()) == true ? dialog.FileName : null;
    }

    public string? PickExportPath(string suggestedFileName, string initialDirectory)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Сохранить резервную копию BCD",
            Filter = BcdFilter,
            DefaultExt = ".bcd",
            AddExtension = true,
            OverwritePrompt = true
        };

        if (!string.IsNullOrWhiteSpace(suggestedFileName))
        {
            dialog.FileName = suggestedFileName;
        }

        if (!string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory))
        {
            dialog.InitialDirectory = initialDirectory;
        }

        return dialog.ShowDialog(GetOwner()) == true ? dialog.FileName : null;
    }

    public string? PickLogPath(string suggestedFileName, string initialDirectory)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Сохранить журнал",
            Filter = "Журнал (*.log)|*.log|Текстовый файл (*.txt)|*.txt|Все файлы (*.*)|*.*",
            DefaultExt = ".log",
            AddExtension = true,
            OverwritePrompt = true
        };

        if (!string.IsNullOrWhiteSpace(suggestedFileName))
        {
            dialog.FileName = suggestedFileName;
        }

        if (!string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory))
        {
            dialog.InitialDirectory = initialDirectory;
        }

        return dialog.ShowDialog(GetOwner()) == true ? dialog.FileName : null;
    }

    public string? PickIsoFile()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Выберите установочный ISO-образ Windows",
            Filter = "Образы дисков (*.iso)|*.iso|Все файлы (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };

        return dialog.ShowDialog(GetOwner()) == true ? dialog.FileName : null;
    }

    private static Window? GetOwner()
    {
        var owner = Application.Current?.MainWindow;
        return owner is { IsVisible: true } ? owner : null;
    }
}
