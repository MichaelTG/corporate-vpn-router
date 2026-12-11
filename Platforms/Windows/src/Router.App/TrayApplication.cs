using Router.Core.Connection;

namespace Router.App;

/// <summary>The tray icon and its menu. Shows the snapshot and forwards actions, nothing else.</summary>
internal sealed class TrayApplication : ApplicationContext
{
    private const int TooltipLimit = 127;

    private readonly LoginWindow window = new();
    private readonly NotifyIcon icon;
    private readonly ToolStripMenuItem connect;
    private readonly ToolStripMenuItem disconnect;
    private readonly ConnectionController controller;
    private string? tooltip;
    private Icon? shownIcon;

    public TrayApplication(Func<SynchronizationContext, ConnectionController> compose)
    {
        ArgumentNullException.ThrowIfNull(compose);
        connect = new ToolStripMenuItem("Подключить", null, (_, _) => Connect());
        disconnect = new ToolStripMenuItem("Отключить", null, (_, _) => controller!.Disconnect());
        var menu = new ContextMenuStrip();
        menu.Items.AddRange(
        [
            new ToolStripMenuItem("Открыть Router", null, (_, _) => window.ShowAndActivate()),
            new ToolStripSeparator(),
            connect,
            disconnect,
            new ToolStripSeparator(),
            new ToolStripMenuItem("Выход", null, (_, _) => Quit()),
        ]);
        icon = new NotifyIcon { ContextMenuStrip = menu, Visible = true };
        icon.DoubleClick += (_, _) => window.ShowAndActivate();

        controller = compose(SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext());
        controller.Changed += (_, snapshot) => Render(snapshot);
        window.ConnectRequested += (_, _) => Connect();
        window.DisconnectRequested += (_, _) => controller.Disconnect();
        window.SubmitRequested += (_, answer) => controller.Submit(answer);
        Render(controller.Snapshot);
        window.ShowAndActivate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            controller.Dispose();
            icon.Visible = false;
            icon.ContextMenuStrip?.Dispose();
            icon.Dispose();
            window.Dispose();
        }

        base.Dispose(disposing);
    }

    private void Connect() => _ = controller.ConnectAsync();

    private void Quit()
    {
        controller.Dispose();
        icon.Visible = false;
        ExitThread();
    }

    private void Render(ConnectionSnapshot snapshot)
    {
        connect.Enabled = snapshot.CanConnect;
        disconnect.Enabled = snapshot.CanDisconnect;

        var state = snapshot.Phase == ConnectionPhase.Connected ? SystemIcons.Shield : SystemIcons.Application;
        if (!ReferenceEquals(state, shownIcon))
        {
            icon.Icon = shownIcon = state;
        }

        // Windows re-shows a tooltip whenever its text is assigned, so assign it only on change.
        var text = $"Corporate VPN Router · {snapshot.Title}";
        text = text.Length > TooltipLimit ? text[..TooltipLimit] : text;
        if (text != tooltip)
        {
            icon.Text = tooltip = text;
        }

        window.Render(snapshot);
    }
}
