using System.IO;
using System.Net.Http;
using System.Security;
using System.Windows;
using System.Windows.Threading;
using FPVChaseAndTag.App.Services;

namespace FPVChaseAndTag.App.Infrastructure;

internal enum AppExceptionOrigin
{
    Dispatcher = 0,
    UnobservedTask,
    AsyncEvent,
    AsyncCommand,
    Timer,
    AppDomain,
}

internal sealed record AppExceptionReport(
    string Code,
    AppExceptionOrigin Origin,
    bool Fatal);

internal static class AppExceptionBoundary
{
    private static int s_initialized;
    private static int s_notificationActive;

    public static void Initialize(Application application)
    {
        ArgumentNullException.ThrowIfNull(application);
        if (Interlocked.Exchange(ref s_initialized, 1) != 0)
        {
            return;
        }

        application.DispatcherUnhandledException += DispatcherUnhandledException;
        TaskScheduler.UnobservedTaskException += UnobservedTaskException;
        AppDomain.CurrentDomain.UnhandledException += CurrentDomainUnhandledException;
    }

    public static async Task<bool> RunAsync(
        Func<Task> operation,
        AppExceptionOrigin origin = AppExceptionOrigin.AsyncEvent,
        Action<AppExceptionReport>? reportSink = null)
    {
        ArgumentNullException.ThrowIfNull(operation);
        try
        {
            await operation().ConfigureAwait(true);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception exception)
        {
            _ = Report(exception, origin, fatal: false, reportSink);
            return false;
        }
    }

    public static AppExceptionReport Report(
        Exception exception,
        AppExceptionOrigin origin,
        bool fatal = false,
        Action<AppExceptionReport>? reportSink = null)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var report = CreateReport(exception, origin, fatal);
        if (reportSink is not null)
        {
            reportSink(report);
            return report;
        }

        try
        {
            Present(report);
        }
        catch (Exception)
        {
            // Exception reporting must never become a second failure source.
        }
        return report;
    }

    internal static AppExceptionReport CreateReport(
        Exception exception,
        AppExceptionOrigin origin,
        bool fatal = false)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var candidate = exception is AggregateException aggregate
            ? aggregate.Flatten().InnerExceptions.FirstOrDefault() ?? exception
            : exception;
        var code = candidate switch
        {
            OperationCanceledException => "operation-cancelled",
            UnauthorizedAccessException or SecurityException => "access-denied",
            IOException => "local-io-failed",
            HttpRequestException => "service-unavailable",
            OutOfMemoryException => "resource-limit-reached",
            InvalidOperationException => "invalid-operation",
            ArgumentException => "invalid-input",
            _ => "unexpected-error",
        };
        return new(code, origin, fatal);
    }

    private static void DispatcherUnhandledException(
        object sender,
        DispatcherUnhandledExceptionEventArgs eventArgs)
    {
        var fatal = IsFatal(eventArgs.Exception);
        _ = Report(eventArgs.Exception, AppExceptionOrigin.Dispatcher, fatal);
        eventArgs.Handled = !fatal;
    }

    private static void UnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs eventArgs)
    {
        _ = Report(eventArgs.Exception, AppExceptionOrigin.UnobservedTask);
        eventArgs.SetObserved();
    }

    private static void CurrentDomainUnhandledException(object sender, UnhandledExceptionEventArgs eventArgs)
    {
        var exception = eventArgs.ExceptionObject as Exception
            ?? new InvalidOperationException("Unhandled non-exception failure.");
        _ = Report(exception, AppExceptionOrigin.AppDomain, fatal: eventArgs.IsTerminating);
    }

    private static bool IsFatal(Exception exception)
    {
        var candidate = exception is AggregateException aggregate
            ? aggregate.Flatten().InnerExceptions.FirstOrDefault() ?? exception
            : exception;
        return candidate is OutOfMemoryException or AccessViolationException;
    }

    private static void Present(AppExceptionReport report)
    {
        var application = Application.Current;
        if (application is not App || application.Dispatcher is not { HasShutdownStarted: false } dispatcher)
        {
            return;
        }

        void Show()
        {
            if (Interlocked.CompareExchange(ref s_notificationActive, 1, 0) != 0)
            {
                return;
            }
            try
            {
                var message = "The operation could not be completed safely. Technical code: {0}";
                var title = "FPV Chase & Tag encountered an error";
                try
                {
                    message = LocalizationService.Get("UnexpectedErrorMessage");
                    title = LocalizationService.Get("UnexpectedErrorTitle");
                }
                catch (Exception)
                {
                    // Keep the path-free built-in fallback.
                }
                message = message.Replace("{0}", report.Code, StringComparison.Ordinal);
                if (application.MainWindow is { } owner)
                {
                    _ = MessageBox.Show(
                        owner,
                        message,
                        title,
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                }
                else
                {
                    _ = MessageBox.Show(
                        message,
                        title,
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                }
            }
            catch (Exception)
            {
                // There is deliberately no fallback log containing exception data.
            }
            finally
            {
                Volatile.Write(ref s_notificationActive, 0);
            }
        }

        if (dispatcher.CheckAccess())
        {
            Show();
        }
        else
        {
            _ = dispatcher.BeginInvoke(DispatcherPriority.Send, (Action)Show);
        }
    }
}
