namespace Router.Windows;

/// <summary>Per-user data folder. Must match <c>WindowsSystem.data_dir</c> in Backend/oslayer/windows.py.</summary>
public static class WindowsPaths
{
    public static string DataDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Corporate VPN Router");

    public static string LoginBook => Path.Combine(DataDirectory, "logins.json");

    /// <summary>Read by the engine and ocproxy; see Backend/sites.py.</summary>
    public static string WorkSites => Path.Combine(DataDirectory, "work-sites.json");

    /// <summary>The user's own proxy setting while Router replaces it.</summary>
    public static string Log => Path.Combine(DataDirectory, "router.log");

    public static string ProxyRestore => Path.Combine(DataDirectory, "proxy-restore.txt");
}
