using System.Globalization;
using System.Text.Json.Nodes;
using Router.Core.Connection;
using Router.Core.Diagnostics;
using Router.Core.Sites;
using Router.Windows;

namespace Router.App;

/// <summary>
/// «Проверки текущего сеанса», as the macOS diagnostics window: one row per check,
/// «Проверить HTTPS» through the tunnel, and on Windows the Check Point report and the log.
/// </summary>
internal sealed class DiagnosticsWindow : Form
{
    private readonly ConnectionController controller;
    private readonly TrayServices services;
    private readonly Dictionary<string, (Panel Dot, Label Text, Label Time)> rows = [];
    private readonly Button probe = new() { Text = "Проверить HTTPS", AutoSize = true, MinimumSize = new Size(140, 32) };
    private readonly Button report = new() { Text = "Проверить Check Point…", AutoSize = true, MinimumSize = new Size(170, 32) };
    private readonly Label status = new() { AutoSize = true, MaximumSize = new Size(560, 0), ForeColor = SystemColors.GrayText, Margin = new Padding(0, 10, 0, 0) };
    private int probing;

    public DiagnosticsWindow(ConnectionController controller, TrayServices services)
    {
        this.controller = controller;
        this.services = services;
        Text = "Диагностика · Corporate VPN Router";
        Icon = TrayIcons.Application();
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        // The window keeps one size; what does not fit scrolls. A window that sized itself to
        // its wrapped text could keep re-measuring itself and stop answering.
        AutoScroll = true;
        AutoScaleMode = AutoScaleMode.None;
        Font = new Font("Segoe UI", 10f);

        var heading = new Label { Text = "Проверки текущего сеанса", AutoSize = true, Font = new Font("Segoe UI", 13f, FontStyle.Bold), Margin = new Padding(0, 0, 0, 10) };
        var table = new TableLayoutPanel { ColumnCount = 4, AutoSize = true, Margin = new Padding(0) };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 24));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 300));
        // Times appear after the window is sized: the column is as wide as the longest one
        // in the user's format («23:59:59» or «11:59:59 PM»).
        var longestTime = new DateTime(2000, 1, 1, 23, 59, 59).ToString("T", CultureInfo.CurrentCulture);
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, TextRenderer.MeasureText(longestTime, Font).Width + 12));
        foreach (var name in SessionChecks.Names)
        {
            var dot = new Panel { Size = new Size(12, 12), Margin = new Padding(4, 7, 4, 4) };
            dot.Paint += (_, e) =>
            {
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using var fill = new SolidBrush((Color)(dot.Tag ?? TrayIcons.ColorOf(CheckHealth.Idle)));
                e.Graphics.FillEllipse(fill, 0, 0, 11, 11);
            };
            var text = new Label { AutoSize = true, MaximumSize = new Size(300, 0), Margin = new Padding(0, 4, 8, 4) };
            var time = new Label { AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(0, 4, 0, 4) };
            table.Controls.AddRange([dot, new Label { Text = name, AutoSize = true, Margin = new Padding(0, 4, 8, 4) }, text, time]);
            rows[name] = (dot, text, time);
        }

        probe.Click += async (_, _) => await ProbeAsync().ConfigureAwait(true);
        report.Click += async (_, _) => await ReportAsync().ConfigureAwait(true);
        var log = new Button { Text = "Сохранить журналы", AutoSize = true, MinimumSize = new Size(140, 32) };
        log.Click += (_, _) => OpenLog();
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 14, 0, 0) };
        actions.Controls.AddRange([probe, report, log]);
        var version = new Label { Text = "Версия " + Application.ProductVersion.Split('+')[0], AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(0, 12, 0, 0) };

        var layout = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Padding = new Padding(20) };
        layout.Controls.AddRange([heading, table, actions, status, version]);
        Controls.Add(layout);
        FixSize(layout, 120);
        // Messages appear after the window is sized: they wrap inside it instead of running past its edge.
        status.MaximumSize = new Size(ClientSize.Width - layout.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth, 0);

        controller.ChecksChanged += (_, findings) => Render(findings);
        controller.Changed += (_, snapshot) => RenderButtons(snapshot);
        Render(controller.Checks);
        RenderButtons(controller.Snapshot);
    }

    /// <summary>Sizes the window once, for its contents plus room for rows that appear later.</summary>
    private void FixSize(Control layout, int room)
    {
        var wanted = layout.GetPreferredSize(Size.Empty);
        var screen = Screen.PrimaryScreen?.WorkingArea.Size ?? new Size(1280, 800);
        ClientSize = new Size(
            Math.Min(wanted.Width + SystemInformation.VerticalScrollBarWidth, screen.Width - 40),
            Math.Min(wanted.Height + room, screen.Height - 60));
    }

    public void ShowAndActivate()
    {
        Show();
        if (WindowState == FormWindowState.Minimized)
        {
            WindowState = FormWindowState.Normal;
        }

        Activate();
    }

    /// <summary>Writes the state of the session, as ssl-status.json on macOS: no logins or answers.</summary>
    public static void WriteStatus(string path, ConnectionSnapshot snapshot, IReadOnlyList<CheckFinding> findings, IReadOnlyDictionary<string, int> counters)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(findings);
        ArgumentNullException.ThrowIfNull(counters);
        var checks = new JsonObject();
        foreach (var finding in findings)
        {
            checks[finding.Name] = new JsonObject
            {
                ["health"] = finding.Health.ToString().ToLowerInvariant(),
                ["text"] = finding.Text,
                ["current"] = finding.Current,
                ["checked"] = finding.Checked == DateTime.MinValue ? null : finding.Checked.ToString("O", CultureInfo.InvariantCulture),
            };
        }

        var root = new JsonObject
        {
            ["state"] = snapshot.Phase.ToString().ToLowerInvariant(),
            ["message"] = snapshot.Note,
            ["code"] = snapshot.FailureCode,
            ["checks"] = checks,
            ["counters"] = new JsonObject(counters.Select(pair => KeyValuePair.Create(pair.Key, (JsonNode?)pair.Value))),
        };
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, root.ToJsonString());
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Diagnostics only.
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        base.OnFormClosing(e);
    }

    private void Render(IReadOnlyList<CheckFinding> findings)
    {
        foreach (var finding in findings)
        {
            if (!rows.TryGetValue(finding.Name, out var row))
            {
                continue;
            }

            var historical = !finding.Current && finding.Checked != DateTime.MinValue && finding.Health != CheckHealth.Error;
            row.Dot.Tag = TrayIcons.ColorOf(historical ? CheckHealth.Idle : finding.Health);
            row.Dot.Invalidate();
            row.Text.Text = (historical ? "ранее: " : string.Empty) + finding.Text;
            row.Time.Text = finding.Checked == DateTime.MinValue ? string.Empty : finding.Checked.ToString("T", CultureInfo.CurrentCulture);
        }

        RenderButtons(controller.Snapshot);
    }

    private void RenderButtons(ConnectionSnapshot snapshot)
    {
        var https = controller.Checks.FirstOrDefault(finding => finding.Name == SessionChecks.Https);
        probe.Enabled = snapshot.Phase == ConnectionPhase.Connected && probing == 0 && !(https is { Current: true, Health: CheckHealth.Waiting });
    }

    /// <summary>The first work host from certificate-endpoints.json, then from the profile, with port 443 allowed.</summary>
    private string? ProbeHost()
    {
        WorkProfile profile;
        try
        {
            profile = WorkProfile.Load(services.SitesPath);
        }
        catch (Exception error) when (error is FormatException or IOException or UnauthorizedAccessException)
        {
            return null;
        }

        var configured = new List<string>();
        try
        {
            if (JsonNode.Parse(File.ReadAllBytes(WindowsPaths.CertificateEndpoints))?["hosts"] is JsonArray hosts)
            {
                configured.AddRange(hosts.Select(host => host?.GetValue<string>() ?? string.Empty));
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException)
        {
            // Optional file.
        }

        return configured.Concat(profile.Sites.Select(site => site.Domain))
            .FirstOrDefault(host => WorkProfile.IsHostname(host) && profile.Matching(host) is { } rule && profile.PortsOf(rule).Covers(TcpPorts.Of([443])));
    }

    private async Task ProbeAsync()
    {
        if (controller.Snapshot.Phase != ConnectionPhase.Connected)
        {
            return;
        }

        if (ProbeHost() is not { } host)
        {
            controller.MarkHttps(CheckHealth.Idle, "в профиле нет адреса для проверки");
            return;
        }

        probing++;
        controller.MarkHttps(CheckHealth.Waiting, host + " — проверяется");
        try
        {
            var result = await HttpsProbe.RunAsync(host).ConfigureAwait(true);
            if (controller.Snapshot.Phase == ConnectionPhase.Connected)
            {
                controller.MarkHttps(result.Reachable ? CheckHealth.Ready : CheckHealth.Error, host + " — " + result.Reason);
                services.Log.Write("https", (result.Reachable ? "ok " : "failed ") + result.ExitCode.ToString(CultureInfo.InvariantCulture));
            }
        }
        finally
        {
            probing--;
            RenderButtons(controller.Snapshot);
        }
    }

    private async Task ReportAsync()
    {
        report.Enabled = false;
        status.Text = "Проверяем клиент Check Point. Это займёт до минуты.";
        try
        {
            var file = await services.Report.CreateAsync(CancellationToken.None).ConfigureAwait(true);
            if (file is null)
            {
                status.Text = "Проверку выполнить не удалось. Подробности в журнале.";
                services.Log.Write("checkpoint", "report failed");
                return;
            }

            services.Log.Write("checkpoint", "report saved");
            status.Text = "Отчёт сохранён на рабочем столе: " + Path.GetFileName(file) + ". В нём нет имён сайтов, адресов и логинов.";
            Explorer.Select(file);
        }
        finally
        {
            report.Enabled = true;
        }
    }

    private void OpenLog()
    {
        try
        {
            var file = LogBundle.Create(services.Log.Path);
            status.Text = "Журналы сохранены в «Загрузки»: " + Path.GetFileName(file);
            Explorer.Select(file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            status.Text = "Журналы сохранить не удалось: " + error.Message;
        }
    }
}

/// <summary>
/// router.log (the window), engine.log (network, gateway, checks) and the last session state in
/// one archive in Downloads: what to send when a connection fails. Neither log holds typed logins,
/// codes or passwords.
/// </summary>
internal static class LogBundle
{
    public static string Create(string log)
    {
        var data = Path.GetDirectoryName(log)!;
        var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        Directory.CreateDirectory(downloads);
        // One archive, replaced on each save: Downloads does not fill up with copies.
        var target = Path.Combine(downloads, "Router-журналы.zip");
        File.Delete(target);
        using var zip = System.IO.Compression.ZipFile.Open(target, System.IO.Compression.ZipArchiveMode.Create);
        void Add(string file, string name)
        {
            if (!File.Exists(file))
            {
                return;
            }

            using var source = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var entry = zip.CreateEntry(name).Open();
            source.CopyTo(entry);
        }

        Add(log + ".1", "router.previous.log");
        Add(log, "router.log");
        Add(Path.Combine(data, "engine.previous.log"), "engine.previous.log");
        Add(Path.Combine(data, "engine.log"), "engine.log");
        Add(Path.Combine(data, "ssl-status.json"), "ssl-status.json");
        return target;
    }
}

/// <summary>Shows a file selected in Explorer.</summary>
internal static class Explorer
{
    public static void Select(string path) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe") { ArgumentList = { "/select," + path }, UseShellExecute = false })?.Dispose();
}
