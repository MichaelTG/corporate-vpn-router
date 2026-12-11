using Router.Core.Connection;
using Router.Windows;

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
    private readonly BrowserRouting routing;
    private readonly string sitesPath;
    private WorkSitesWindow? sitesWindow;
    private string? tooltip;
    private Icon? shownIcon;

    public TrayApplication(Func<SynchronizationContext, ConnectionController> compose, BrowserRouting routing, string sitesPath)
    {
        ArgumentNullException.ThrowIfNull(compose);
        ArgumentNullException.ThrowIfNull(routing);
        this.routing = routing;
        this.sitesPath = sitesPath;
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
            new ToolStripMenuItem("Рабочие сайты…", null, (_, _) => ShowSites()),
            new ToolStripMenuItem("Забыть сохранённый пароль", null, (_, _) => ForgetPassword()),
            new ToolStripSeparator(),
            new ToolStripMenuItem("Выход", null, (_, _) => Quit()),
        ]);
        icon = new NotifyIcon { ContextMenuStrip = menu, Visible = true };
        icon.DoubleClick += (_, _) => window.ShowAndActivate();

        controller = compose(SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext());
        controller.Changed += (_, snapshot) => Render(snapshot);
        controller.Changed += (_, snapshot) => FollowRouting(snapshot);
        window.ConnectRequested += (_, _) => Connect();
        window.DisconnectRequested += (_, _) => controller.Disconnect();
        window.SubmitRequested += (_, answer) => controller.Submit(answer.Text, answer.Remember);
        Render(controller.Snapshot);
        window.ShowAndActivate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            controller.Dispose();
            routing.Stop();
            sitesWindow?.Dispose();
            icon.Visible = false;
            icon.ContextMenuStrip?.Dispose();
            icon.Dispose();
            window.Dispose();
        }

        base.Dispose(disposing);
    }

    private void Connect() => _ = controller.ConnectAsync();

    private void ShowSites()
    {
        if (sitesWindow is null || sitesWindow.IsDisposed)
        {
            sitesWindow = new WorkSitesWindow(sitesPath);
        }

        sitesWindow.ShowAndActivate();
    }

    private void FollowRouting(ConnectionSnapshot snapshot)
    {
        try
        {
            routing.Follow(snapshot);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Net.Sockets.SocketException or System.Security.SecurityException)
        {
            icon.ShowBalloonTip(5000, "Corporate VPN Router", "Не удалось настроить браузеры на рабочие сайты: " + error.Message, ToolTipIcon.Warning);
        }
    }

    private void ForgetPassword() =>
        icon.ShowBalloonTip(5000, "Corporate VPN Router", controller.ForgetPassword(), ToolTipIcon.Info);

    private void Quit()
    {
        controller.Dispose();
        routing.Stop();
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
