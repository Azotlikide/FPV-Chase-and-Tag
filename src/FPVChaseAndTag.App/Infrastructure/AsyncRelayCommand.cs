using System.ComponentModel;
using System.Windows.Input;

namespace FPVChaseAndTag.App.Infrastructure;

public interface IAsyncRelayCommand : ICommand, INotifyPropertyChanged
{
    Task? ExecutionTask { get; }
    bool IsRunning { get; }
    bool CanBeCanceled { get; }
    bool IsCancellationRequested { get; }
    Exception? LastException { get; }

    event EventHandler<AsyncCommandFailedEventArgs>? ExecutionFailed;

    Task ExecuteAsync(object? parameter = null);
    void Cancel();
    void NotifyCanExecuteChanged();
}

public sealed class AsyncCommandFailedEventArgs(Exception exception) : EventArgs
{
    public Exception Exception { get; } = exception ?? throw new ArgumentNullException(nameof(exception));
}

public sealed class AsyncRelayCommand : IAsyncRelayCommand
{
    private readonly Func<CancellationToken, Task> _execute;
    private readonly Func<bool>? _canExecute;
    private readonly Action<Exception>? _onError;
    private CancellationTokenSource? _executionCancellation;
    private Task? _executionTask;
    private Exception? _lastException;
    private int _isRunning;

    public AsyncRelayCommand(
        Func<Task> execute,
        Func<bool>? canExecute = null,
        Action<Exception>? onError = null)
    {
        ArgumentNullException.ThrowIfNull(execute);
        _execute = _ => execute();
        _canExecute = canExecute;
        _onError = onError;
    }

    public AsyncRelayCommand(
        Func<CancellationToken, Task> execute,
        Func<bool>? canExecute = null,
        Action<Exception>? onError = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
        _onError = onError;
    }

    public event EventHandler? CanExecuteChanged;
    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler<AsyncCommandFailedEventArgs>? ExecutionFailed;

    public Task? ExecutionTask
    {
        get => _executionTask;
        private set
        {
            if (ReferenceEquals(_executionTask, value))
            {
                return;
            }
            _executionTask = value;
            OnPropertyChanged(nameof(ExecutionTask));
        }
    }

    public bool IsRunning => Volatile.Read(ref _isRunning) != 0;

    public bool CanBeCanceled => IsRunning && _executionCancellation is { IsCancellationRequested: false };

    public bool IsCancellationRequested => _executionCancellation?.IsCancellationRequested == true;

    public Exception? LastException
    {
        get => _lastException;
        private set
        {
            if (ReferenceEquals(_lastException, value))
            {
                return;
            }
            _lastException = value;
            OnPropertyChanged(nameof(LastException));
        }
    }

    public bool CanExecute(object? parameter) => !IsRunning && (_canExecute?.Invoke() ?? true);

    public void Execute(object? parameter) => _ = ObserveExecutionAsync(parameter);

    public Task ExecuteAsync(object? parameter = null)
    {
        if (!CanExecute(parameter) || Interlocked.CompareExchange(ref _isRunning, 1, 0) != 0)
        {
            return ExecutionTask ?? Task.CompletedTask;
        }

        var cancellation = new CancellationTokenSource();
        _executionCancellation = cancellation;
        LastException = null;
        RaiseExecutionStateChanged();
        var task = ExecuteCoreAsync(cancellation);
        ExecutionTask = task;
        return task;
    }

    public void Cancel()
    {
        var cancellation = _executionCancellation;
        if (cancellation is null || cancellation.IsCancellationRequested)
        {
            return;
        }

        try
        {
            cancellation.Cancel();
        }
        catch (ObjectDisposedException)
        {
            return;
        }
        OnPropertyChanged(nameof(IsCancellationRequested));
        OnPropertyChanged(nameof(CanBeCanceled));
    }

    public void NotifyCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);

    public void RaiseCanExecuteChanged() => NotifyCanExecuteChanged();

    private async Task ObserveExecutionAsync(object? parameter)
    {
        try
        {
            await ExecuteAsync(parameter).ConfigureAwait(true);
        }
        catch
        {
            // ICommand has no Task result. ExecuteAsync exposes the exception to
            // awaiting callers, while LastException and ExecutionFailed expose it
            // to the UI without crashing the dispatcher.
        }
    }

    private async Task ExecuteCoreAsync(CancellationTokenSource cancellation)
    {
        try
        {
            await _execute(cancellation.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // User-requested cancellation is a terminal state, not a command error.
        }
        catch (Exception exception)
        {
            LastException = exception;
            _ = AppExceptionBoundary.Report(exception, AppExceptionOrigin.AsyncCommand);
            _onError?.Invoke(exception);
            ExecutionFailed?.Invoke(this, new AsyncCommandFailedEventArgs(exception));
            throw;
        }
        finally
        {
            if (ReferenceEquals(_executionCancellation, cancellation))
            {
                _executionCancellation = null;
            }
            cancellation.Dispose();
            Interlocked.Exchange(ref _isRunning, 0);
            RaiseExecutionStateChanged();
        }
    }

    private void RaiseExecutionStateChanged()
    {
        OnPropertyChanged(nameof(IsRunning));
        OnPropertyChanged(nameof(CanBeCanceled));
        OnPropertyChanged(nameof(IsCancellationRequested));
        NotifyCanExecuteChanged();
    }

    private void OnPropertyChanged(string propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
