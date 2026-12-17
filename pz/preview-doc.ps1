param(
    [string]$Path,
    [string]$OutDir
)

$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class WordShot
{
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
}
"@

if (-not (Test-Path $OutDir)) { New-Item -ItemType Directory -Path $OutDir | Out-Null }

$word = New-Object -ComObject Word.Application
$word.Visible = $true
$word.DisplayAlerts = 0

try {
    $doc = $word.Documents.Open($Path, $false, $true)
    $word.ActiveWindow.View.Type = 3
    $word.ActiveWindow.View.Zoom.Percentage = 85
    [WordShot]::ShowWindow([IntPtr]$word.ActiveWindow.Hwnd, 3) | Out-Null
    Start-Sleep -Seconds 2

    $hwnd = [IntPtr]$word.ActiveWindow.Hwnd

    foreach ($page in 1, 2, 3, 6, 10, 14, 18, 22, 26, 30, 33, 37, 40, 44, 51) {
        $word.Selection.GoTo(1, 1, $page) | Out-Null
        Start-Sleep -Milliseconds 700
        [WordShot]::SetForegroundWindow($hwnd) | Out-Null
        Start-Sleep -Milliseconds 300

        $rect = New-Object WordShot+RECT
        [WordShot]::GetWindowRect($hwnd, [ref]$rect) | Out-Null
        $w = $rect.Right - $rect.Left
        $h = $rect.Bottom - $rect.Top

        $bitmap = New-Object System.Drawing.Bitmap $w, $h
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        $hdc = $graphics.GetHdc()
        [WordShot]::PrintWindow($hwnd, $hdc, 2) | Out-Null
        $graphics.ReleaseHdc($hdc)
        $graphics.Dispose()

        $file = Join-Path $OutDir ("page-{0:000}.png" -f $page)
        $bitmap.Save($file, [System.Drawing.Imaging.ImageFormat]::Png)
        $bitmap.Dispose()
        "shot page $page"
    }

    $doc.Close($false)
}
finally {
    $word.Quit()
}
