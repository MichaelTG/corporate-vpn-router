using Router.Core.Sites;

namespace Router.App;

/// <summary>Edits work-sites.json: the names that go through the tunnel and their TCP ports.</summary>
internal sealed class WorkSitesWindow : Form
{
    private const int ContentWidth = 460;

    private readonly string path;
    private readonly TextBox sites = new() { Multiline = true, ScrollBars = ScrollBars.Vertical, Width = ContentWidth, Height = 220, AcceptsReturn = true };
    private readonly TextBox ports = new() { Width = ContentWidth };
    private readonly Label status = new() { AutoSize = true, MaximumSize = new Size(ContentWidth, 0), Margin = new Padding(0, 8, 0, 0) };
    private readonly Button save = new() { Text = "Сохранить", AutoSize = true, MinimumSize = new Size(120, 32) };
    private WorkSites current = WorkSites.Empty;

    public WorkSitesWindow(string path)
    {
        this.path = path;
        Text = "Рабочие сайты";
        Icon = TrayIcons.Application();
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Font = new Font("Segoe UI", 10f);

        var help = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(ContentWidth, 0),
            Text = "По одному имени в строке. «corp.example» — сайт и всё под ним, «=host.corp.example» — только этот узел. "
                + "Только эти сайты открываются через туннель, остальное идёт напрямую.",
        };
        var portsLabel = new Label { AutoSize = true, Text = "TCP-порты через запятую", Margin = new Padding(0, 12, 0, 0) };
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 12, 0, 0) };
        buttons.Controls.Add(save);
        var layout = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Padding = new Padding(20), Dock = DockStyle.Fill };
        layout.Controls.AddRange([help, sites, portsLabel, ports, status, buttons]);
        Controls.Add(layout);
        save.Click += (_, _) => Save();
    }

    /// <summary>The list was saved; an open tunnel can use it at once.</summary>
    public event EventHandler? Saved;

    public void ShowAndActivate()
    {
        Reload();
        Show();
        Activate();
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

    private void Reload()
    {
        try
        {
            current = WorkSites.Load(path);
            status.Text = current.Editable ? string.Empty : "Этот список создан с правилами, которые подтверждает только Router для macOS. Здесь он только для просмотра.";
        }
        catch (Exception error) when (error is FormatException or IOException or UnauthorizedAccessException)
        {
            current = WorkSites.Empty;
            status.Text = "Файл списка повреждён. Сохранение заменит его.";
        }

        sites.Text = current.SitesText();
        ports.Text = current.PortsText();
        sites.ReadOnly = ports.ReadOnly = !current.Editable;
        save.Enabled = current.Editable;
    }

    private void Save()
    {
        try
        {
            var next = current.With(sites.Text.Replace("\r", string.Empty, StringComparison.Ordinal), ports.Text);
            next.Save(path);
            current = next;
            status.Text = "Сохранено.";
            Saved?.Invoke(this, EventArgs.Empty);
        }
        catch (FormatException error)
        {
            status.Text = error.Message;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            status.Text = "Не удалось сохранить: " + error.Message;
        }
    }
}
