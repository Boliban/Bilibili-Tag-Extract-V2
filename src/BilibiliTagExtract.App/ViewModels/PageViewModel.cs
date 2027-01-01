using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BilibiliTagExtract.App.ViewModels;

public abstract partial class PageViewModel : ViewModelBase
{
    private CancellationTokenSource? _operationCancellation;

    public abstract string Eyebrow { get; }

    public abstract string Title { get; }

    public abstract string Description { get; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string? StatusMessage { get; set; }

    public bool HasStatus => !string.IsNullOrWhiteSpace(StatusMessage);

    public virtual Task RefreshAsync() => Task.CompletedTask;

    partial void OnStatusMessageChanged(string? value) => OnPropertyChanged(nameof(HasStatus));

    [RelayCommand]
    private void Cancel()
    {
        _operationCancellation?.Cancel();
    }

    /// <summary>
    /// Runs a background operation on a single page, keeps the UI informed, and prevents overlapping
    /// commands from the same page. The action receives a progress reporter that posts to the UI context.
    /// </summary>
    protected async Task RunBusyAsync(Func<CancellationToken, IProgress<string>, Task> action, string? successMessage = null)
    {
        if (IsBusy)
        {
            return;
        }

        using var cancellation = new CancellationTokenSource();
        _operationCancellation = cancellation;
        IsBusy = true;
        StatusMessage = "准备中…";
        var progress = new Progress<string>(message =>
        {
            if (!cancellation.IsCancellationRequested)
            {
                StatusMessage = message;
            }
        });

        try
        {
            await action(cancellation.Token, progress);
            if (successMessage is not null)
            {
                StatusMessage = successMessage;
            }
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "已取消。";
        }
        catch (Exception exception)
        {
            StatusMessage = "错误：" + exception.Message;
        }
        finally
        {
            _operationCancellation = null;
            IsBusy = false;
        }
    }
}
