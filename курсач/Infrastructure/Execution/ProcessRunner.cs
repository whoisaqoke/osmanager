using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using OsBootManager.Services.Abstractions;

namespace OsBootManager.Infrastructure.Execution;

/// <summary>
/// Запускает внешние утилиты через ProcessStartInfo.ArgumentList.
/// Вывод bcdedit при перенаправлении приходит в OEM-кодировке (например, CP866),
/// поэтому stdout и stderr декодируются системной OEM-страницей, а не UTF-8.
/// </summary>
public sealed class ProcessRunner : IProcessRunner
{
    private static readonly Lazy<Encoding> OemEncoding = new(CreateOemEncoding, isThreadSafe: true);

    public async Task<ProcessResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(arguments);

        if (timeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), "Таймаут должен быть больше нуля.");
        }

        var startInfo = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = OemEncoding.Value,
            StandardErrorEncoding = OemEncoding.Value
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        var stopwatch = Stopwatch.StartNew();

        try
        {
            if (!process.Start())
            {
                throw new InvalidOperationException($"Не удалось запустить процесс {fileName}.");
            }
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            throw new InvalidOperationException(
                $"Не удалось запустить {fileName}: {ex.Message}", ex);
        }

        // Читаем оба потока параллельно, иначе процесс может заблокироваться на заполненном буфере.
        var standardOutputTask = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var standardErrorTask = process.StandardError.ReadToEndAsync(CancellationToken.None);

        var timedOut = false;

        using (var waitCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            waitCts.CancelAfter(timeout);

            try
            {
                await process.WaitForExitAsync(waitCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                timedOut = !cancellationToken.IsCancellationRequested;
                TryKill(process);

                // После kill нужно дождаться закрытия потоков, чтобы не потерять уже полученный вывод.
                await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            }
        }

        var standardOutput = await standardOutputTask.ConfigureAwait(false);
        var standardError = await standardErrorTask.ConfigureAwait(false);

        stopwatch.Stop();

        if (!timedOut)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }

        return new ProcessResult(
            process.ExitCode,
            standardOutput,
            standardError,
            timedOut,
            stopwatch.Elapsed);
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
            // Процесс уже завершился.
        }
        catch (Win32Exception)
        {
            // Нет прав или процесс уже завершился — результат всё равно вернём.
        }
    }

    private static Encoding CreateOemEncoding()
    {
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        }
        catch (Exception)
        {
            // Провайдер может быть уже зарегистрирован.
        }

        var codePage = GetSystemOemCodePage();
        try
        {
            return Encoding.GetEncoding(codePage);
        }
        catch (Exception)
        {
            return Encoding.UTF8;
        }
    }

    private static int GetSystemOemCodePage()
    {
        try
        {
            return GetOEMCP();
        }
        catch (Exception)
        {
            return CultureInfo.CurrentCulture.TextInfo.OEMCodePage;
        }
    }

    [DllImport("kernel32.dll")]
    private static extern int GetOEMCP();
}
