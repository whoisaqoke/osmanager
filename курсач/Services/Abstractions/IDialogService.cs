namespace OsBootManager.Services.Abstractions;

/// <summary>Подтверждения и уведомления, не зависящие от конкретного окна.</summary>
public interface IDialogService
{
    /// <summary>
    /// Показывает модальный диалог подтверждения.
    /// Возвращает true только при явном подтверждении пользователем.
    /// </summary>
    bool Confirm(string title, string message, string confirmText = "Подтвердить");
}
