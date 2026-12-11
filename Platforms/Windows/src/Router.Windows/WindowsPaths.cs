namespace Router.Windows;

/// <summary>Per-user data folder. Must match <c>WindowsSystem.data_dir</c> in Backend/oslayer/windows.py.</summary>
public static class WindowsPaths
{
    public static string DataDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Corporate VPN Router");

    public static string LoginBook => Path.Combine(DataDirectory, "logins.json");

    /// <summary>Read by the engine, ocproxy and the HTTP router; see Backend/sites.py.</summary>
    public static string WorkSites => Path.Combine(DataDirectory, "work-sites.json");

    /// <summary>The «Доступы» draft, PendingWork as on macOS.</summary>
    public static string WorkSitesDraft => Path.Combine(DataDirectory, "work-sites-draft.json");

    /// <summary>Written by Engine\rules_windows.py before each save.</summary>
    public static string PreviousWorkSites => Path.Combine(DataDirectory, "previous-work-sites.json");

    /// <summary>Hosts for «Проверить HTTPS», as on macOS.</summary>
    public static string CertificateEndpoints => Path.Combine(DataDirectory, "certificate-endpoints.json");

    public static string Settings => Path.Combine(DataDirectory, "settings.json");

    public static string Log => Path.Combine(DataDirectory, "router.log");

    /// <summary>The user's own proxy setting while Router replaces it.</summary>
    public static string ProxyRestore => Path.Combine(DataDirectory, "proxy-restore.txt");

    /// <summary>The state of the last session for diagnostics, ssl-status.json on macOS.</summary>
    public static string Status => Path.Combine(DataDirectory, "ssl-status.json");
}
