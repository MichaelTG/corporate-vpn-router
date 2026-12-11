namespace Router.Windows;

/// <summary>Per-user data folder. Must match <c>WindowsSystem.data_dir</c> in Backend/oslayer/windows.py.</summary>
public static class WindowsPaths
{
    public static string DataDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Corporate VPN Router");

    public static string LoginBook => Path.Combine(DataDirectory, "logins.json");
}
