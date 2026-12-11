using Router.Core.Connection;
using Router.Core.Logins;
using Router.Windows;

namespace Router.App;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var instance = new Mutex(initiallyOwned: true, @"Local\Corporate VPN Router", out var first);
        if (!first)
        {
            return;
        }

        ApplicationConfiguration.Initialize();
        using var tray = new TrayApplication(Compose);
        Application.Run(tray);
    }

    /// <summary>The composition root: the only place that picks concrete Windows classes.</summary>
    private static ConnectionController Compose(SynchronizationContext ui) => new(
        new PythonEngineLauncher(EngineLayout.BesideApplication()),
        new OfficialClientNotPorted(),
        new JsonLoginBook(WindowsPaths.LoginBook),
        new WindowsConnectionSound(),
        ui);
}
