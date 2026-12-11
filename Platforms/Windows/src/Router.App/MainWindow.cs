using Router.Core.Connection;
using Router.Core.Engine;
using Router.Core.Protocol;
using Router.Core.Settings;
using Router.Core.Sites;
using Router.Windows;

namespace Router.App;

/// <summary>
/// The main window, as on macOS: state, note, the Check Point sync screen, the way of
/// signing in, the login, the gateway's question and the actions. It also starts
/// attempts, so the tray menu and the window behave the same.
/// </summary>
internal sealed class MainWindow : Form
{
    private const int ContentWidth = 470;
    private const string Project = "https://github.com/GeoKhv/corporate-vpn-router";
    private static readonly Color Green = Color.FromArgb(46, 160, 67);

    private readonly ConnectionController controller;
    private readonly AppSettings settings;
    private readonly CheckPointSync sync;
    private readonly string sitesPath;
    private readonly StateDot dot = new();
    private readonly Label title = new() { AutoSize = true, MaximumSize = new Size(ContentWidth - 30, 0), Font = new Font("Segoe UI", 15f, FontStyle.Bold), Margin = new Padding(6, 0, 0, 0) };
    private readonly Label note = Wrapped();
    private readonly FlowLayoutPanel syncActions = Row();
    private readonly Button syncOpen = Large("Открыть Check Point");
    private readonly Button syncContinue = Large("Продолжить");
    private readonly RadioButton codeMethod = new() { AutoSize = true, Text = "Код + пароль" };
    private readonly RadioButton browserMethod = new() { AutoSize = true, Text = "Ключ доступа в браузере" };
    private readonly FlowLayoutPanel methodRow = Row();
    private readonly Label account = new() { AutoSize = true, Margin = new Padding(0, 7, 6, 0) };
    private readonly Button edit = Small("Изменить");
    private readonly Button forget = Small("Забыть пароль");
    private readonly FlowLayoutPanel accountRow = Row();
    private readonly TextBox loginDraft = new() { Width = 300, PlaceholderText = "Рабочий логин", Font = new Font("Segoe UI", 11f) };
    private readonly FlowLayoutPanel loginForm = Row();
    private readonly Label promptTitle = Wrapped(FontStyle.Bold);
    private readonly Label promptDetail = Wrapped();
    private readonly TextBox input = new() { Width = 300, Font = new Font("Segoe UI", 11f), Margin = new Padding(0, 8, 0, 0) };
    private readonly CheckBox remember = new() { AutoSize = true, Text = "Сохранить пароль в диспетчере учётных данных Windows", Margin = new Padding(0, 8, 0, 0) };
    private readonly Button submit = Large("Продолжить");
    private readonly FlowLayoutPanel promptBox = new() { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
    private readonly Button useCode = Small("Войти с кодом и паролем");
    private readonly Button primary = Large("Подключить");
    private readonly FlowLayoutPanel mainActions = Row();
    private readonly System.Windows.Forms.Timer syncTimer = new() { Interval = 3000 };
    private ConnectionSnapshot snapshot;
    private PromptRequest? shownPrompt;
    private bool editingLogin;
    private string? localNote;
    private string? syncState;
    private string? syncNotice;
    private string? syncFailure;
    private DateTime syncRetryAt = DateTime.MinValue;
    private bool syncChecking;
    private bool syncPaused;
    private bool syncBinding;
    private int syncEpoch;

    public MainWindow(ConnectionController controller, AppSettings settings, CheckPointSync sync, string sitesPath)
    {
        this.controller = controller;
        this.settings = settings;
        this.sync = sync;
        this.sitesPath = sitesPath;
        snapshot = controller.Snapshot;

        Text = "Corporate VPN Router";
        Icon = TrayIcons.Application();
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Font = new Font("Segoe UI", 10f);

        var state = Row();
        state.Controls.AddRange([dot, title]);

        syncContinue.BackColor = Green;
        syncContinue.ForeColor = Color.White;
        syncOpen.Click += (_, _) => OpenCheckPoint();
        syncContinue.Click += (_, _) => SyncProceed();
        var syncCancel = Large("Отменить");
        syncCancel.Click += (_, _) => CancelSync();
        syncActions.Controls.AddRange([syncOpen, syncContinue, syncCancel]);

        (settings.LastSuccessfulMethod == Router.Core.Logins.LoginScope.BrowserMethod ? browserMethod : codeMethod).Checked = true;
        codeMethod.CheckedChanged += (_, _) => ChangeMethod();
        methodRow.Controls.AddRange([codeMethod, browserMethod]);

        edit.Click += (_, _) => ChangeLogin();
        forget.Click += (_, _) => ForgetPassword();
        accountRow.Controls.AddRange([account, edit, forget]);

        loginForm.Controls.AddRange([new Label { Text = "Логин", AutoSize = true, Margin = new Padding(0, 7, 12, 0) }, loginDraft]);
        loginDraft.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                Toggle();
            }
        };

        submit.Click += (_, _) => Answer();
        var cancelPrompt = Large("Отменить вход");
        cancelPrompt.Click += (_, _) => controller.Disconnect("Вход отменён.");
        var promptActions = Row();
        promptActions.Controls.AddRange([submit, cancelPrompt]);
        promptBox.Controls.AddRange([promptTitle, promptDetail, input, remember, promptActions]);
        input.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                Answer();
            }
        };

        useCode.Click += (_, _) => FallbackToCode();
        primary.Click += (_, _) => Toggle();
        var access = Large("Доступы…");
        access.Click += (_, _) => AccessRequested?.Invoke(this, EventArgs.Empty);
        var diagnose = Large("Диагностика…");
        diagnose.Click += (_, _) => DiagnosticsRequested?.Invoke(this, EventArgs.Empty);
        mainActions.Controls.AddRange([primary, access, diagnose]);

        var layout = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Padding = new Padding(22, 18, 22, 8) };
        // A fixed width: text wraps to it, and no question can make the window chase its own size.
        layout.MinimumSize = layout.MaximumSize = new Size(ContentWidth + layout.Padding.Horizontal, 0);
        layout.Controls.AddRange([state, note, syncActions, methodRow, accountRow, loginForm, promptBox, useCode, mainActions, Footer()]);
        Controls.Add(layout);

        syncTimer.Tick += (_, _) =>
        {
            syncTimer.Stop();
            CheckCheckPoint();
        };
        VisibleChanged += (_, _) =>
        {
            if (Visible)
            {
                syncPaused = false;
                CheckCheckPoint();
            }
        };
        Render(snapshot);
    }

    public event EventHandler? AccessRequested;

    public event EventHandler? DiagnosticsRequested;

    private bool BrowserMode => browserMethod.Checked;

    private bool AttemptRunning => snapshot.Phase is ConnectionPhase.Connecting or ConnectionPhase.AwaitingInput or ConnectionPhase.Connected or ConnectionPhase.Stopping;

    public void ShowAndActivate()
    {
        Show();
        if (WindowState == FormWindowState.Minimized)
        {
            WindowState = FormWindowState.Normal;
        }

        Activate();
    }

    /// <summary>«Подключить» from the window or the menu.</summary>
    public void Connect()
    {
        if (AttemptRunning)
        {
            return;
        }

        if (!syncBinding)
        {
            PauseSync();
        }

        WorkProfile profile;
        try
        {
            profile = WorkProfile.Load(sitesPath);
        }
        catch (Exception error) when (error is FormatException or IOException or UnauthorizedAccessException)
        {
            profile = new WorkProfile();
        }

        if (profile.Sites.Count == 0)
        {
            Say("Откройте «Доступы…» и добавьте адреса.");
            ShowAndActivate();
            return;
        }

        string? login = null;
        if (!BrowserMode && !syncBinding && (controller.Account(browserLogin: false) is null || editingLogin))
        {
            login = loginDraft.Text.Trim();
            if (login.Length == 0)
            {
                Say("Введите рабочий логин.");
                ShowAndActivate();
                loginDraft.Focus();
                return;
            }
        }

        localNote = null;
        _ = controller.ConnectAsync(new EngineStartOptions(BrowserMode), login, holdOfficialSwitch: syncBinding);
    }

    /// <summary>The primary button: connect, cancel the login or close the tunnel.</summary>
    public void Toggle()
    {
        if (snapshot.Phase == ConnectionPhase.Stopping)
        {
            return;
        }

        if (!AttemptRunning)
        {
            Connect();
        }
        else
        {
            controller.Disconnect(snapshot.Phase == ConnectionPhase.Connected ? "Сеанс завершён." : "Вход отменён.");
        }
    }

    public void Render(ConnectionSnapshot current)
    {
        ArgumentNullException.ThrowIfNull(current);
        var previous = snapshot;
        snapshot = current;
        if (current.Phase == ConnectionPhase.Connected && previous.Phase != ConnectionPhase.Connected)
        {
            settings.LastSuccessfulMethod = BrowserMode ? Router.Core.Logins.LoginScope.BrowserMethod : Router.Core.Logins.LoginScope.CodeMethod;
            editingLogin = false;
            loginDraft.Clear();
        }

        if (current.Phase is ConnectionPhase.Connecting && previous.Phase is ConnectionPhase.Idle or ConnectionPhase.Failed)
        {
            localNote = null;
        }

        if (syncBinding && !AttemptRunning && previous.Phase != current.Phase)
        {
            BindingFailed();
        }

        Refresh2();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            if (!syncBinding)
            {
                PauseSync();
            }

            return;
        }

        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            syncTimer.Dispose();
        }

        base.Dispose(disposing);
    }

    private static Label Wrapped(FontStyle style = FontStyle.Regular) => new()
    {
        AutoSize = true,
        MaximumSize = new Size(ContentWidth, 0),
        Font = new Font("Segoe UI", 10f, style),
        Margin = new Padding(0, 8, 0, 0),
    };

    private static FlowLayoutPanel Row() => new() { FlowDirection = FlowDirection.LeftToRight, AutoSize = true, WrapContents = false, Margin = new Padding(0, 8, 0, 0) };

    private static Button Large(string text) => new() { Text = text, AutoSize = true, MinimumSize = new Size(110, 32), Margin = new Padding(0, 0, 8, 0) };

    private static Button Small(string text) => new() { Text = text, AutoSize = true, MinimumSize = new Size(0, 28), Margin = new Padding(0, 0, 6, 0) };

    private static Control Footer()
    {
        var motto = new Label { Text = "Trust me, I'm an engineer.", AutoSize = true, Font = new Font("Segoe UI", 8f), ForeColor = SystemColors.GrayText };
        var author = new Label { Text = "Made by @geokhv ·", AutoSize = true, Font = motto.Font, ForeColor = SystemColors.GrayText, Margin = new Padding(0) };
        var github = new LinkLabel { Text = "GitHub", AutoSize = true, Font = motto.Font, Margin = new Padding(0) };
        github.LinkClicked += (_, _) => Browser.Open(Project);
        var version = new Label { Text = "· v" + Application.ProductVersion.Split('+')[0], AutoSize = true, Font = motto.Font, ForeColor = SystemColors.GrayText, Margin = new Padding(0) };
        var byline = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        byline.Controls.AddRange([author, github, version]);
        var footer = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0, 14, 0, 0) };
        footer.Controls.AddRange([motto, byline]);
        return footer;
    }

    private void Say(string text)
    {
        localNote = text;
        Refresh2();
    }

    private void ChangeMethod()
    {
        editingLogin = false;
        loginDraft.Clear();
        localNote = null;
        Refresh2();
    }

    private void ChangeLogin()
    {
        if (BrowserMode)
        {
            Say("При следующем входе выберите другой ключ или аккаунт на странице провайдера.");
            return;
        }

        editingLogin = true;
        loginDraft.Text = controller.Account(browserLogin: false)?.Username ?? string.Empty;
        Say("Измените логин. Новый логин сохранится после успешного входа.");
        if (!AttemptRunning)
        {
            loginDraft.Focus();
            loginDraft.SelectAll();
        }
    }

    private void ForgetPassword()
    {
        if (AttemptRunning || BrowserMode)
        {
            return;
        }

        Say(controller.ForgetPassword());
    }

    private void FallbackToCode()
    {
        if (AttemptRunning)
        {
            return;
        }

        codeMethod.Checked = true;
        Connect();
    }

    private void Answer()
    {
        if (shownPrompt is null)
        {
            return;
        }

        var text = input.Text;
        var save = remember.Visible && remember.Checked;
        input.Clear();
        remember.Checked = false;
        controller.Submit(text, save);
    }

    // ---- Check Point sync, as CheckpointSync.swift ----

    private void CheckCheckPoint()
    {
        if (!Visible || syncPaused || syncChecking || AttemptRunning || syncBinding)
        {
            return;
        }

        var epoch = ++syncEpoch;
        syncChecking = true;
        _ = PollAsync(epoch);
    }

    private async Task PollAsync(int epoch)
    {
        var status = await sync.CheckAsync().ConfigureAwait(true);
        if (epoch != syncEpoch || syncPaused || !syncChecking)
        {
            return;
        }

        syncChecking = false;
        if (!Visible)
        {
            return;
        }

        ApplySync(status);
    }

    private void ApplySync(SyncStatus status)
    {
        if (syncPaused || AttemptRunning || syncBinding)
        {
            return;
        }

        syncEpoch++;
        if (status.State is not ("ready" or "sign_in" or "connected" or "missing" or "attention"))
        {
            syncState = null;
            syncNotice = "Не удалось запустить проверку Check Point. Откройте «Диагностика» или повторите вход кнопкой «Подключить».";
            Refresh2();
            return;
        }

        syncNotice = StatusTexts.CheckPointNotice(status.State, status.Code);
        // After a failed attempt the next one waits a little instead of looping.
        if (status.State == "connected" && DateTime.Now >= syncRetryAt)
        {
            StartBinding();
            return;
        }

        syncState = status.State is "sign_in" or "connected" ? "sign_in" : null;
        if (syncState is null)
        {
            syncFailure = null;
            syncRetryAt = DateTime.MinValue;
        }

        Refresh2();
        if (syncState == "sign_in")
        {
            syncTimer.Start();
        }
    }

    private void StartBinding()
    {
        if (syncPaused || AttemptRunning || syncBinding)
        {
            return;
        }

        syncEpoch++;
        syncState = "binding";
        syncBinding = true;
        Connect();
        if (!AttemptRunning)
        {
            BindingFailed();
        }
        else
        {
            Refresh2();
        }
    }

    private void BindingFailed()
    {
        if (syncPaused || syncState != "binding")
        {
            return;
        }

        syncBinding = false;
        syncState = "sign_in";
        syncFailure = (localNote ?? snapshot.Note).Trim();
        syncRetryAt = DateTime.Now.AddSeconds(15);
        Refresh2();
        syncTimer.Start();
    }

    private void PauseSync()
    {
        syncEpoch++;
        syncChecking = false;
        syncTimer.Stop();
        syncPaused = true;
        syncBinding = false;
        syncState = null;
        syncFailure = null;
        syncRetryAt = DateTime.MinValue;
        syncNotice = null;
    }

    private void CancelSync()
    {
        var active = syncBinding && AttemptRunning;
        PauseSync();
        if (active)
        {
            controller.Disconnect("Синхронизация отменена.");
        }
        else
        {
            Say("Синхронизация отменена. Чтобы войти, нажмите «Подключить».");
        }
    }

    private void SyncProceed()
    {
        if (shownPrompt?.Kind != RequestKind.SwitchOfficial)
        {
            return;
        }

        PauseSync();
        controller.Submit(string.Empty);
    }

    private async void OpenCheckPoint()
    {
        // The signature check runs PowerShell; never on the window's thread.
        syncOpen.Enabled = false;
        var opened = await Task.Run(CheckPointSync.OpenCheckPoint).ConfigureAwait(true);
        syncOpen.Enabled = true;
        if (!opened)
        {
            Say("Не удалось открыть Check Point. Откройте его из меню «Пуск».");
        }
    }

    private string SyncMessage()
    {
        const string Intro = "Router ещё не знает шлюз вашего сайта. Откройте Check Point и войдите в него как обычно. Router запомнит шлюз, это нужно сделать один раз.";
        return syncState switch
        {
            "sign_in" => Intro + "\nЖдём входа в Check Point…" + (syncFailure is { Length: > 0 } failure ? "\nНе удалось запомнить шлюз: " + failure + " Router попробует ещё раз сам." : string.Empty),
            "binding" => "Check Point подключён. Router собирает данные шлюза…" + (snapshot.Note.Trim() is { Length: > 0 } step ? "\n" + step : string.Empty),
            _ => string.Empty,
        };
    }

    // ---- Drawing ----

    private void Refresh2()
    {
        var prompt = snapshot.Prompt;
        var holding = prompt?.Kind == RequestKind.SwitchOfficial;
        var syncing = syncState is "sign_in" or "binding" || holding;
        var fresh = !Equals(prompt, shownPrompt);
        shownPrompt = prompt;

        dot.Phase = snapshot.Phase;
        title.Text = syncing ? StatusTexts.SyncTitle : snapshot.Title;
        note.Text = holding ? StatusTexts.SyncDone
            : syncing ? SyncMessage()
            : localNote ?? (!AttemptRunning && syncNotice is not null ? syncNotice : snapshot.Note);
        note.Visible = note.Text.Length > 0;

        var idle = !AttemptRunning;
        var who = controller.Account(BrowserMode);
        var enterLogin = !BrowserMode && idle && (who is null || editingLogin);
        account.Text = "Пользователь · " + (who?.Username ?? (BrowserMode ? "выбирается в браузере" : "ожидает проверки шлюза"));
        edit.Visible = who is not null && !enterLogin;
        edit.Enabled = idle || snapshot.Phase == ConnectionPhase.Connected;
        forget.Visible = !BrowserMode && who is not null && !enterLogin && idle;
        codeMethod.Enabled = browserMethod.Enabled = idle;
        methodRow.Visible = !syncing;
        accountRow.Visible = !syncing && !enterLogin;
        loginForm.Visible = !syncing && enterLogin;

        promptBox.Visible = prompt is not null && !holding;
        promptTitle.Text = prompt?.Title ?? string.Empty;
        promptDetail.Visible = !string.IsNullOrEmpty(prompt?.Detail);
        promptDetail.Text = prompt?.Detail ?? string.Empty;
        input.Visible = prompt is { Input: not InputMode.None };
        input.UseSystemPasswordChar = prompt?.Input == InputMode.Secret;
        input.PlaceholderText = prompt?.Placeholder ?? string.Empty;
        remember.Visible = prompt is { CanRemember: true };
        submit.Text = prompt?.SubmitLabel ?? "Продолжить";
        if (fresh)
        {
            input.Clear();
            remember.Checked = false;
        }

        syncActions.Visible = syncing;
        syncOpen.Visible = syncState == "sign_in" && !holding;
        syncContinue.Visible = holding;
        useCode.Visible = !syncing && BrowserMode && idle;
        mainActions.Visible = !syncing;
        primary.Enabled = snapshot.Phase != ConnectionPhase.Stopping;
        primary.Text = snapshot.Phase switch
        {
            ConnectionPhase.Connected => "Отключить рабочий туннель",
            ConnectionPhase.Connecting or ConnectionPhase.AwaitingInput => "Отменить вход",
            ConnectionPhase.Stopping => "Отключение…",
            _ => "Подключить",
        };
        var green = primary.Text == "Подключить" && primary.Enabled;
        primary.BackColor = green ? Green : SystemColors.Control;
        primary.ForeColor = green ? Color.White : SystemColors.ControlText;
        primary.UseVisualStyleBackColor = !green;

        // The gateway asks seconds after «Подключить»; the window may be hidden by then.
        if (prompt is not null && fresh)
        {
            ShowAndActivate();
            (holding ? syncContinue : input.Visible ? input : (Control)submit).Focus();
        }
    }

    /// <summary>The coloured state dot left of the title.</summary>
    private sealed class StateDot : Control
    {
        private ConnectionPhase phase;

        public StateDot()
        {
            Size = new Size(18, 18);
            Margin = new Padding(0, 9, 0, 0);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public ConnectionPhase Phase
        {
            get => phase;
            set
            {
                if (phase != value)
                {
                    phase = value;
                    Invalidate();
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ArgumentNullException.ThrowIfNull(e);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var fill = new SolidBrush(TrayIcons.ColorOf(phase));
            e.Graphics.FillEllipse(fill, 1, 1, Width - 3, Height - 3);
        }
    }
}
