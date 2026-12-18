using System.Windows;
using OsBootManager.Infrastructure.Windows;

namespace OsBootManager.Views;

public partial class ConfirmDialog : Window
{
    public ConfirmDialog(string title, string message, string confirmText)
    {
        InitializeComponent();

        Title = title;
        TitleText.Text = title;
        MessageText.Text = message;
        ConfirmButton.Content = confirmText;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowThemeHelper.Sync(this);
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        // Диалог открывается только через ShowDialog, поэтому DialogResult
        // одновременно закрывает окно и возвращает результат вызывающему коду.
        DialogResult = true;
    }
}
