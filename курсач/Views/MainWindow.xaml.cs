using System.Windows;
using OsBootManager.Infrastructure.Windows;

namespace OsBootManager.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowThemeHelper.Sync(this);
    }
}
