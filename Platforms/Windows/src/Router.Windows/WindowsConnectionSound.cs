using System.Runtime.InteropServices;
using Router.Core.Feedback;

namespace Router.Windows;

/// <summary>The system notification sound, the Windows counterpart of "Glass" on macOS.</summary>
public sealed partial class WindowsConnectionSound : IConnectionSound
{
    private const uint SystemAsterisk = 0x40;

    public void PlayConnected() => _ = MessageBeep(SystemAsterisk);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool MessageBeep(uint type);
}
