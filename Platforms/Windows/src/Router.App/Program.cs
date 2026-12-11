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
        using var tray = new TrayApplication(Compose, routing, WindowsPaths.WorkSites);
        Application.Run(tray);
    }

    /// <summary>The composition root: the only place that picks concrete Windows classes.</summary>
    private static ConnectionController Compose(SynchronizationContext ui) => new(
        new PythonEngineLauncher(EngineLayout.BesideApplication()),
        new WindowsOfficialClient(),
        new JsonLoginBook(WindowsPaths.LoginBook),
        new CredentialManagerPasswords(),
        new WindowsConnectionSound(),
        ui);
}
