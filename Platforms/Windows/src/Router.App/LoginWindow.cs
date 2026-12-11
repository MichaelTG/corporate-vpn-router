using Router.Core.Connection;

namespace Router.App;

/// <summary>Status, the current gateway question and the action buttons.</summary>
internal sealed class LoginWindow : Form
{
    private const int ContentWidth = 440;

    private readonly Label title = new() { AutoSize = true, Font = new Font("Segoe UI", 14f, FontStyle.Bold) };
    private readonly Label note = Wrapped();
    private readonly Label promptTitle = Wrapped(FontStyle.Bold);
    private readonly Label promptDetail = Wrapped();
    private readonly TextBox input = new() { Width = ContentWidth };
    private readonly CheckBox remember = new() { AutoSize = true, Text = "Запомнить пароль", Margin = new Padding(0, 8, 0, 0) };
    private readonly Button primary = new() { AutoSize = true, MinimumSize = new Size(120, 32) };
    private readonly Button secondary = new() { AutoSize = true, MinimumSize = new Size(120, 32) };
    private PromptRequest? shownPrompt;
    private bool canConnect;

    public LoginWindow()
    {
        Text = "Corporate VPN Router";
        Icon = TrayIcons.Application();
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Font = new Font("Segoe UI", 10f);

        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 12, 0, 0) };
        buttons.Controls.AddRange([primary, secondary]);

        var layout = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Padding = new Padding(20), Dock = DockStyle.Fill };
        layout.Controls.AddRange([title, note, promptTitle, promptDetail, input, remember, buttons]);
        Controls.Add(layout);

        AcceptButton = primary;
        primary.Click += (_, _) => OnPrimary();
        secondary.Click += (_, _) => DisconnectRequested?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? ConnectRequested;

    public event EventHandler? DisconnectRequested;

    public event EventHandler<Answer>? SubmitRequested;

    public void ShowAndActivate()
    {
        Show();
        if (WindowState == FormWindowState.Minimized)
        {
            WindowState = FormWindowState.Normal;
        }

        Activate();
    }

    public void Render(ConnectionSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        title.Text = snapshot.Title;
        note.Text = snapshot.Note;
        canConnect = snapshot.CanConnect;

        var prompt = snapshot.Prompt;
        var fresh = !Equals(prompt, shownPrompt);
        shownPrompt = prompt;

        promptTitle.Visible = prompt is not null;
        promptTitle.Text = prompt?.Title ?? string.Empty;
        promptDetail.Visible = !string.IsNullOrEmpty(prompt?.Detail);
        promptDetail.Text = prompt?.Detail ?? string.Empty;
        input.Visible = prompt is { Input: not InputMode.None };
        input.UseSystemPasswordChar = prompt?.Input == InputMode.Secret;
        input.PlaceholderText = prompt?.Placeholder ?? string.Empty;
        remember.Visible = prompt is { CanRemember: true };
        if (fresh)
        {
            input.Clear();
            remember.Checked = false;
        }

        primary.Text = prompt?.SubmitLabel ?? "Подключить";
        primary.Visible = prompt is not null || snapshot.CanConnect;
        secondary.Text = prompt is null ? "Отключить" : "Отмена";
        secondary.Visible = snapshot.CanDisconnect;

        // The gateway asks seconds after «Подключить»; the window may be hidden by then.
        if (prompt is not null && fresh)
        {
            ShowAndActivate();
            (input.Visible ? (Control)input : primary).Focus();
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

    private static Label Wrapped(FontStyle style = FontStyle.Regular) => new()
    {
        AutoSize = true,
        MaximumSize = new Size(ContentWidth, 0),
        Font = new Font("Segoe UI", 10f, style),
        Margin = new Padding(0, 8, 0, 0),
    };

    private void OnPrimary()
    {
        if (shownPrompt is not null)
        {
            var answer = new Answer(input.Text, remember.Visible && remember.Checked);
            input.Clear();
            remember.Checked = false;
            SubmitRequested?.Invoke(this, answer);
        }
        else if (canConnect)
        {
            ConnectRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>What the user typed. ToString never shows it.</summary>
    internal sealed record Answer(string Text, bool Remember)
    {
        public override string ToString() => nameof(Answer);
    }
}
