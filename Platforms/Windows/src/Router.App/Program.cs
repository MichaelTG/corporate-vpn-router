using Router.Core.Connection;
using Router.Core.Logins;
using Router.Core.Settings;
using Router.Windows;

namespace Router.App;

internal static class Program
{
    private static readonly DiagnosticLog Log = new(WindowsPaths.Log);

    [STAThread]
    private static void Main(string[] arguments)
    {
        if (arguments is ["--restore-proxy"])
        {
            // Used by the uninstaller: creating the router puts the saved setting back.
            using var restore = new BrowserRouting(WindowsPaths.WorkSites, WindowsPaths.ProxyRestore);
            Autostart.Set(enabled: false);
            return;
        }

        using var instance = new Mutex(initiallyOwned: true, @"Local\Corporate VPN Router", out var first);
        if (!first)
        {
            // Opening Router again shows the running copy's window, as a reopen does on macOS.
            ShowRunningCopy();
            return;
        }

        // An error nobody caught is written to the log with its place in the code. On the
        // window's thread Router keeps running instead of vanishing from the tray.
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Log.Write("crash", e.Exception.ToString());
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write("crash", e.ExceptionObject.ToString() ?? "unknown");
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Write("crash", e.Exception.ToString());
            e.SetObserved();
        };
        ApplicationConfiguration.Initialize();
        // Connection events and «open Router again» come back to this thread through it.
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        var layout = EngineLayout.BesideApplication();
        var scripts = new EngineScripts(layout);
        var settings = new AppSettings(WindowsPaths.Settings);
        using var routing = new BrowserRouting(WindowsPaths.WorkSites, WindowsPaths.ProxyRestore, scripts, Log);
        using var reopen = new EventWaitHandle(false, EventResetMode.AutoReset, ReopenEvent);
        using var tray = new TrayApplication(
            ui => Compose(ui, layout, settings),
            new TrayServices(routing, WindowsPaths.WorkSites, Log, new CheckPointReport(layout), scripts, settings),
            showWindow: !arguments.Contains(Autostart.LoginArgument));
        var ui = SynchronizationContext.Current!;
        var waiter = ThreadPool.RegisterWaitForSingleObject(reopen, (_, _) => ui.Post(_ => tray.ShowWindow(), null), null, Timeout.Infinite, executeOnlyOnce: false);
        Log.Write("router", "started " + Application.ProductVersion);
        Application.Run(tray);
        waiter.Unregister(null);
    }

    private const string ReopenEvent = @"Local\Corporate VPN Router · open";

    private static void ShowRunningCopy()
    {
        try
        {
            using var reopen = EventWaitHandle.OpenExisting(ReopenEvent);
            reopen.Set();
        }
        catch (Exception error) when (error is WaitHandleCannotBeOpenedException or UnauthorizedAccessException)
        {
            // The running copy is still starting.
        }
    }

    /// <summary>The composition root: the only place that picks concrete Windows classes.</summary>
    private static ConnectionController Compose(SynchronizationContext ui, EngineLayout layout, AppSettings settings) => new(
        new ConnectionServices(
            new PythonEngineLauncher(layout, Log),
            new WindowsOfficialClient(),
            new JsonLoginBook(WindowsPaths.LoginBook),
            new CredentialManagerPasswords(),
            new WindowsConnectionSound(() => settings.ConnectedSound),
            new DefaultBrowser()),
        ui);
}
