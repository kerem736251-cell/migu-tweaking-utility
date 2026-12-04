using System.Windows;
using System.Windows.Threading;
using Migu.App.Ui;
using Migu.Core;

namespace Migu.App;

public static class Program
{
    const string MutexName = "MiguTweakingUtility.SingleInstance";
    const string ShowEventName = "MiguTweakingUtility.Show";

    [STAThread]
    public static void Main(string[] args)
    {
        using var mutex = new Mutex(true, MutexName, out var first);
        if (!first && args.Contains("--relaunch"))
        {
            // Restarted (e.g. as administrator) by the previous instance: wait for it to exit and take over.
            try { first = mutex.WaitOne(TimeSpan.FromSeconds(20)); }
            catch (AbandonedMutexException) { first = true; }
        }
        if (!first)
        {
            // Bring the running instance to the front instead of starting a second one.
            try { using var ev = EventWaitHandle.OpenExisting(ShowEventName); ev.Set(); } catch { }
            return;
        }
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);

        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        Theme.Apply(app);
        app.DispatcherUnhandledException += (_, e) =>
        {
            Log.Write(LogLevel.Error, "error", "Unexpected error", details: e.Exception.ToString());
            Overlay.Toast(ToastKind.Error, L.T("toast.operationFailed"), e.Exception.Message);
            e.Handled = true;
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Write(LogLevel.Error, "error", "Unexpected background error", details: e.Exception.ToString());
            e.SetObserved();
        };

        var minimized = args.Contains("--minimized") && SettingsStore.Current.StartMinimized;
        var window = new MainWindow();
        if (minimized) window.WindowState = WindowState.Minimized;

        var listener = new Thread(() =>
        {
            while (true)
            {
                show.WaitOne();
                window.Dispatcher.BeginInvoke(() =>
                {
                    if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
                    window.Activate();
                });
            }
        }) { IsBackground = true };
        listener.Start();

        app.Run(window);
    }
}
