using Microsoft.Extensions.Logging;

namespace BBG.Mobile.Services;

/// <summary>
/// Test builds only (-p:ShowErrorDetails=true): when something fails inside the app, show the error in a native
/// dialog the tester can screenshot. A phone gives no other way to see why the page stopped, because the
/// Blazor web view reports a crash only as its red "Something went wrong" bar. Off in builds for riders.
/// </summary>
internal static class ErrorReport
{
    private static int _shown;

    public static bool Enabled => MauiProgram.BuildSetting("ShowErrorDetails") == "true";

    public static void Hook()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Show("Unhandled", e.ExceptionObject as Exception, null);
        TaskScheduler.UnobservedTaskException += (_, e) => Show("Unobserved task", e.Exception, null);
    }

    public static void Show(string where, Exception? exception, string? message)
    {
        // One dialog per run: the first error is the one that matters.
        if (Interlocked.Exchange(ref _shown, 1) == 1) return;

        var text = $"{where}\n{message}\n{exception}".Trim();
        if (text.Length > 3000) text = text[..3000] + "…";

        MainThread.BeginInvokeOnMainThread(async () =>
        {
            try
            {
                if (Application.Current?.Windows.FirstOrDefault()?.Page is { } page)
                    await page.DisplayAlertAsync("Error details (test build)", text, "OK");
            }
            catch (Exception)
            {
                // Nothing left to report to.
            }
        });
    }

    /// <summary>Catches what the Blazor web view logs as an error (a failing component, renderer or JS call).</summary>
    internal sealed class Provider : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new Logger(categoryName);
        public void Dispose() { }
    }

    private sealed class Logger(string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel)) Show(category, exception, formatter(state, exception));
        }
    }
}
