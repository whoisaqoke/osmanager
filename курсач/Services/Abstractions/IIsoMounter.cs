namespace OsBootManager.Services.Abstractions;

/// <summary>Смонтированный ISO-образ, доступный только для чтения.</summary>
public interface IMountedIso : IDisposable
{
    /// <summary>Корень тома с содержимым образа, например <c>E:\</c>.</summary>
    string RootPath { get; }
}

/// <summary>Подключение ISO-образов через виртуальный дисковый API Windows.</summary>
public interface IIsoMounter
{
    /// <summary>
    /// Подключает образ только для чтения. Буква диска определяется системой,
    /// поэтому вызывающий код должен работать через <see cref="IMountedIso.RootPath"/>.
    /// </summary>
    IMountedIso Mount(string isoPath);
}
