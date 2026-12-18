using System.Windows;
using System.Windows.Controls;
using OsBootManager.ViewModels.Pages;

namespace OsBootManager.Views.Pages;

public partial class InstallView : UserControl
{
    public InstallView()
    {
        InitializeComponent();
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop)
            ? DragDropEffects.Copy
            : DragDropEffects.None;

        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (DataContext is InstallViewModel viewModel
            && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files)
        {
            viewModel.AcceptIsoFile(files[0]);
        }

        e.Handled = true;
    }
}
