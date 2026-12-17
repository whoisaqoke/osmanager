# AGENTS.md

WPF MVVM desktop app for managing the real Windows BCD via `bcdedit.exe`. Not a git repository; no README, CI, test project, or lint/format config — do not invent those commands.

## Project facts

- Solution: `курсач.slnx` (XML solution, not `.sln`).
- Project: `курсач/курсач.csproj`, target `net10.0-windows`, WPF, x64, nullable + implicit usings.
- Root namespace and assembly name are `OsBootManager`, despite the Cyrillic project file/folder names.
- Requires .NET 10 SDK (verified with 10.0.401); older SDKs cannot build `net10.0-windows`.
- Quote paths in PowerShell because of Cyrillic characters.

## Commands

Run from the repo root:

```powershell
dotnet build "курсач.slnx"
dotnet run --project "курсач/курсач.csproj"
dotnet build "курсач.slnx" -c Release
```

There is no test suite yet; validate by building and launching the app. Dangerous BCD operations must be tested in a VM.

## Architecture

- `App.xaml.cs` is the manual composition root; no DI container.
- `Models/` — immutable records, сгруппированы по доменам: `Models/Bcd`, `Models/Install`, `Models/Grub`, `Models/System`.
- `Services/Abstractions/` — интерфейсы; реализации — `Services/Bcd`, `Services/Install`, `Services/Grub`, `Services/Platform`, `Services/UI`.
- `Infrastructure/` — `Execution` (ProcessRunner с OEM-декодированием вывода), `Storage` (IsoMounter, WindowsMedia, проверки томов), `Mvvm` (базовые классы и команды), `Formatting`, `Windows` (помощники окон).
- `ViewModels/` — `MainViewModel` и `PageViewModelBase` в корне, страницы в `ViewModels/Pages`, элементы списков в `ViewModels/Items`, пункты выбора в `ViewModels/Options`; `Views/` — `MainWindow`, `Views/Pages/*`.
- Крупные сервисы разделены на partial-файлы по обязанностям: `BcdService.cs`, `BcdService.WinPe.cs`, `BcdService.Backup.cs`; скрипты WinPE — в `Services/Install/WinPeScripts.cs`.
- No system logic in code-behind. XAML only; there is no WinForms designer.

## BCD gotchas (verified on this machine)

- `bcdedit` requires an elevated token even for `/enum`; without it exits with code 1 and an access-denied message.
- Redirected `bcdedit` output is OEM code page (CP866 here), not UTF-8. Decode stdout/stderr with the OEM code page.
- `bcdedit` output is localized (RU/EN). Do not parse only English labels; keep a label dictionary plus structural fallbacks.
- Never invoke through `cmd.exe` or concatenate user input. Use `ProcessStartInfo.ArgumentList` and a timeout.
- `bcdedit /import` replaces the store; it is destructive and needs explicit confirmation and a pre-import export.
