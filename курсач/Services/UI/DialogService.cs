using System.Windows;
using OsBootManager.Services.Abstractions;
using OsBootManager.Views;

namespace OsBootManager.Services.UI;

public sealed class DialogService : IDialogService
{
    public bool Confirm(string title, string message, string confirmText = "Подтвердить")
    {
        var dialog = new ConfirmDialog(title, message, confirmText);
        var owner = Application.Current?.MainWindow;

        if (owner is not null && owner.IsVisible)
        {
            dialog.Owner = owner;
        }

        return dialog.ShowDialog() == true;
    }
}
