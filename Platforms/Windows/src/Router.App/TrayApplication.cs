using Router.Core.Connection;
using Router.Windows;

namespace Router.App;

/// <summary>The Windows services the tray uses besides the connection.</summary>
internal sealed record TrayServices(BrowserRouting Routing, string SitesPath, DiagnosticLog Log, CheckPointReport Report);

/// <summary>The tray icon and its menu. Shows the snapshot and forwards actions, nothing else.</summary>
internal sealed class TrayApplication : ApplicationContext
{
    private const int TooltipLimit = 127;

    private readonly LoginWindow window = new();
    private readonly NotifyIcon icon;
    private readonly ToolStripMenuItem connect;
    private readonly ToolStripMenuItem disconnect;
    private readonly ConnectionController controller;
    private readonly ToolStripMenuItem checkPoint;
    private readonly BrowserRouting routing;
    private readonly TrayServices services;
    private readonly TrayIcons icons = new();
    private WorkSitesWindow? sitesWindow;
    private string? tooltip;
    private Icon? shownIcon;
    private (ConnectionPhase, string, string?)? logged;

    public TrayApplication(Func<SynchronizationContext, ConnectionController> compose, TrayServices services)
    {
        ArgumentNullException.ThrowIfNull(compose);
        ArgumentNullException.ThrowIfNull(services);
        this.services = services;
        routing = services.Routing;
        checkPoint = new ToolStripMenuItem("Проверить Check Point…", null, async (_, _) => await CheckPointAsync().ConfigureAwait(true));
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
            checkPoint,
            new ToolStripMenuItem("Открыть журнал", null, (_, _) => OpenLog()),
            new ToolStripSeparator(),
            new ToolStripMenuItem("Выход", null, (_, _) => Quit()),
        ]);
        icon = new NotifyIcon { ContextMenuStrip = menu, Visible = true };
        icon.DoubleClick += (_, _) => window.ShowAndActivate();

        controller = compose(SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext());
        controller.Changed += (_, snapshot) => Render(snapshot);
        controller.Changed += (_, snapshot) => FollowRouting(snapshot);
        controller.Changed += (_, snapshot) => Log(snapshot);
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
            icons.Dispose();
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
            sitesWindow = new WorkSitesWindow(services.SitesPath);
            sitesWindow.Saved += (_, _) => FollowRouting(controller.Snapshot, reload: true);
        }

        sitesWindow.ShowAndActivate();
    }

    private void FollowRouting(ConnectionSnapshot snapshot, bool reload = false)
    {
        try
        {
            if (reload)
            {
                routing.Reload();
            }

            routing.Follow(snapshot);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Net.Sockets.SocketException or System.Security.SecurityException)
        {
            icon.ShowBalloonTip(5000, "Corporate VPN Router", "Не удалось настроить браузеры на рабочие сайты: " + error.Message, ToolTipIcon.Warning);
        }
    }

    private async Task CheckPointAsync()
    {
        checkPoint.Enabled = false;
        icon.ShowBalloonTip(5000, "Corporate VPN Router", "Проверяем клиент Check Point. Это займёт до минуты.", ToolTipIcon.Info);
        try
        {
            var report = await services.Report.CreateAsync(CancellationToken.None).ConfigureAwait(true);
            if (report is null)
            {
                icon.ShowBalloonTip(5000, "Corporate VPN Router", "Проверку выполнить не удалось. Подробности в журнале.", ToolTipIcon.Warning);
                services.Log.Write("checkpoint", "report failed");
                return;
            }

            services.Log.Write("checkpoint", "report saved");
            ShowInExplorer(report);
        }
        finally
        {
            checkPoint.Enabled = true;
        }
    }

    private void OpenLog()
    {
        if (!File.Exists(services.Log.Path))
        {
            services.Log.Write("router", "log opened");
        }

        ShowInExplorer(services.Log.Path);
    }

    private static void ShowInExplorer(string path) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe") { ArgumentList = { "/select," + path }, UseShellExecute = false })?.Dispose();

    /// <summary>States and failure codes only: a snapshot never holds what the user typed.</summary>
    private void Log(ConnectionSnapshot snapshot)
    {
        var entry = (snapshot.Phase, snapshot.Title, snapshot.FailureCode);
        if (entry == logged)
        {
            return;
        }

        logged = entry;
        services.Log.Write("state", $"{snapshot.Phase} {snapshot.FailureCode}".TrimEnd() + " · " + snapshot.Note);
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

        var state = icons.For(snapshot.Phase);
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
