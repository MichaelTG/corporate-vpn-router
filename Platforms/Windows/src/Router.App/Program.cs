using Router.Core.Connection;
using Router.Core.Logins;
using Router.Windows;

namespace Router.App;

internal static class Program
{
    [STAThread]
    private static void Main(string[] arguments)
    {
        if (arguments is ["--restore-proxy"])
        {
            // Used by the uninstaller: creating the router puts the saved setting back.
            using var restore = new BrowserRouting(WindowsPaths.WorkSites, WindowsPaths.ProxyRestore);
            return;
        }

        using var instance = new Mutex(initiallyOwned: true, @"Local\Corporate VPN Router", out var first);
        if (!first)
        {
            return;
        }

        ApplicationConfiguration.Initialize();
        using var routing = new BrowserRouting(WindowsPaths.WorkSites, WindowsPaths.ProxyRestore);
        var layout = EngineLayout.BesideApplication();
        using var tray = new TrayApplication(
            ui => Compose(ui, layout),
            new TrayServices(routing, WindowsPaths.WorkSites, Log, new CheckPointReport(layout)));
        Log.Write("router", "started " + Application.ProductVersion);
        Application.Run(tray);
    }

    private static readonly DiagnosticLog Log = new(WindowsPaths.Log);

    /// <summary>The composition root: the only place that picks concrete Windows classes.</summary>
    private static ConnectionController Compose(SynchronizationContext ui, EngineLayout layout) => new(
        new PythonEngineLauncher(layout, Log),
        new WindowsOfficialClient(),
        new JsonLoginBook(WindowsPaths.LoginBook),
        new CredentialManagerPasswords(),
        new WindowsConnectionSound(),
        ui);
}
