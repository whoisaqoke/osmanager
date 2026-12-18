using OsBootManager.Infrastructure.Mvvm;

namespace OsBootManager.ViewModels;

public abstract class PageViewModelBase : ObservableObject
{
    private bool _isBusy;
    private string? _errorMessage;

    public abstract string Title { get; }

    public abstract string Description { get; }

    /// <summary>Глиф Segoe MDL2 Assets для боковой навигации.</summary>
    public abstract string Icon { get; }

    public bool IsBusy
    {
        get => _isBusy;
        protected set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnIsBusyChanged();
            }
        }
    }

    public string? ErrorMessage
    {
        get => _errorMessage;
        protected set
        {
            if (SetProperty(ref _errorMessage, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    public virtual Task LoadAsync(CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    protected void ClearError() => ErrorMessage = null;

    internal void SetError(string message) => ErrorMessage = message;

    /// <summary>Вызывается после изменения IsBusy, чтобы обновить состояние команд.</summary>
    protected virtual void OnIsBusyChanged()
    {
    }
}
