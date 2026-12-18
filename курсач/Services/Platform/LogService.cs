using System.Globalization;
using System.IO;
using OsBootManager.Models.System;
using OsBootManager.Services.Abstractions;

namespace OsBootManager.Services.Platform;

/// <summary>
/// Потокобезопасный журнал приложения.
/// Записи хранятся в памяти и дописываются в файл текущего дня,
/// поэтому история сохраняется между запусками.
/// Ошибки файловой системы не прерывают основные операции.
/// </summary>
public sealed class LogService : ILogService
{
    private const int MaxEntries = 1000;
    private const int MaxLoadedEntries = 400;

    private readonly object _gate = new();
    private readonly List<LogRecord> _entries = new();

    public LogService(string? logDirectory = null)
    {
        LogDirectory = string.IsNullOrWhiteSpace(logDirectory)
            ? BuildDefaultDirectory()
            : logDirectory;

        LoadRecentEntries();
    }

    public string LogDirectory { get; }

    public event EventHandler<LogRecord>? EntryAdded;

    public IReadOnlyList<LogRecord> Entries
    {
        get
        {
            lock (_gate)
            {
                return _entries.ToArray();
            }
        }
    }

    public void Write(LogLevel level, string category, string message)
    {
        var record = new LogRecord(
            DateTimeOffset.Now,
            level,
            category ?? string.Empty,
            message ?? string.Empty);

        lock (_gate)
        {
            _entries.Add(record);

            if (_entries.Count > MaxEntries)
            {
                _entries.RemoveRange(0, _entries.Count - MaxEntries);
            }

            AppendToFile(record);
        }

        EntryAdded?.Invoke(this, record);
    }

    public void Clear()
    {
        lock (_gate)
        {
            _entries.Clear();

            try
            {
                if (File.Exists(CurrentFilePath))
                {
                    File.Delete(CurrentFilePath);
                }
            }
            catch (Exception)
            {
                // Удаление файла журнала — не критичная операция.
            }
        }
    }

    private string CurrentFilePath
        => Path.Combine(LogDirectory, $"osbm-{DateTime.Now:yyyy-MM-dd}.log");

    private static string BuildDefaultDirectory()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        if (string.IsNullOrWhiteSpace(root))
        {
            root = AppContext.BaseDirectory;
        }

        return Path.Combine(root, "OsBootManager", "Logs");
    }

    private void AppendToFile(LogRecord record)
    {
        try
        {
            Directory.CreateDirectory(LogDirectory);

            var line = string.Join(
                '|',
                record.Timestamp.ToString("o", CultureInfo.InvariantCulture),
                record.Level.ToString().ToUpperInvariant(),
                Sanitize(record.Category),
                Sanitize(record.Message));

            File.AppendAllText(
                CurrentFilePath,
                line + Environment.NewLine,
                new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
        catch (Exception)
        {
            // Журнал не должен ломать основные операции с BCD.
        }
    }

    private void LoadRecentEntries()
    {
        try
        {
            if (!File.Exists(CurrentFilePath))
            {
                return;
            }

            var lines = File.ReadAllLines(CurrentFilePath);
            var start = Math.Max(0, lines.Length - MaxLoadedEntries);

            for (var index = start; index < lines.Length; index++)
            {
                if (TryParse(lines[index], out var record))
                {
                    _entries.Add(record!);
                }
            }

            if (_entries.Count > MaxEntries)
            {
                _entries.RemoveRange(0, _entries.Count - MaxEntries);
            }
        }
        catch (Exception)
        {
            // Повреждённый или недоступный файл журнала не мешает запуску.
        }
    }

    private static bool TryParse(string line, out LogRecord? record)
    {
        record = null;

        if (string.IsNullOrWhiteSpace(line))
        {
            return false;
        }

        var parts = line.Split('|', 4);

        if (parts.Length != 4
            || !DateTimeOffset.TryParse(
                parts[0],
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var timestamp)
            || !Enum.TryParse<LogLevel>(parts[1], ignoreCase: true, out var level))
        {
            return false;
        }

        record = new LogRecord(timestamp, level, parts[2], parts[3]);
        return true;
    }

    private static string Sanitize(string value)
        => value
            .Replace('|', '¦')
            .Replace("\r", " ")
            .Replace("\n", " ");
}
