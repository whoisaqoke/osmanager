# osmanager
A simple application for managing system boot, as well as installing new systems (currently only Windows). / простое приложение для управления закгрузкой системы а также уствновки новых систем (прока что только для windows)

Требования для сборки проекта
-----------------------------
- Windows 10/11 x64.
- .NET 10 SDK (проверено на 10.0.401). Более старые SDK не соберут net10.0-windows.
- Visual Studio 2022/2026 с workload ".NET desktop development" — по желанию,
  достаточно и командной строки.

Сборка и запуск (из папки проекта)
----------------------------------
  dotnet build "курсач.slnx"
  dotnet run --project "курсач/курсач.csproj"
  dotnet build "курсач.slnx" -c Release

Структура исходников
--------------------
  курсач\App.xaml.cs            — корень композиции (без DI-контейнера)
  курсач\Models\                — доменные модели (Bcd, Install, Grub, System)
  курсач\Services\              — интерфейсы и реализации (Bcd, Install, Grub, Platform, UI)
  курсач\Infrastructure\        — ProcessRunner, хранилище, MVVM-база, форматирование
  курсач\ViewModels\, Views\    — MVVM-слой и XAML-страницы
  курсач\Themes\                — тёмная и светлая темы
