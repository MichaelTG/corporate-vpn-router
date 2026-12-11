using Router.Core.Logins;
using Router.Core.Protocol;

namespace Router.Core.Connection;

/// <summary>
/// State of one login attempt. Synchronous and free of I/O except the login book,
/// so every rule is testable on any OS. Each input returns the work to do next.
/// Not thread-safe: <see cref="ConnectionController"/> serializes calls.
/// </summary>
public sealed class ConnectionMachine
{
    private readonly ILoginBook logins;
    private bool running;
    private EngineRequest? pending;
    private LoginScope? scope;
    private string? pendingLogin;

    public ConnectionMachine(ILoginBook logins)
    {
        ArgumentNullException.ThrowIfNull(logins);
        this.logins = logins;
        Snapshot = new(ConnectionPhase.Idle, StatusTexts.Disconnected, string.Empty, CanConnect: true);
    }

    public ConnectionSnapshot Snapshot { get; private set; }

    private bool Live => Snapshot.Phase is ConnectionPhase.Connecting or ConnectionPhase.AwaitingInput or ConnectionPhase.Connected;

    /// <summary>The engine has been started for a new attempt.</summary>
    public void Begin()
    {
        if (running)
        {
            throw new InvalidOperationException("ATTEMPT_ALREADY_RUNNING");
        }

        running = true;
        pending = null;
        scope = null;
        pendingLogin = null;
        Set(ConnectionPhase.Connecting, StatusTexts.Connecting, StatusTexts.StartNote);
    }

    /// <summary>The engine could not be started.</summary>
    public void StartFailed(string code)
    {
        running = false;
        Set(ConnectionPhase.Failed, StatusTexts.StartError, StatusTexts.StartFailed, failureCode: code);
    }

    public IReadOnlyList<ConnectionEffect> Apply(EngineMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (!Live)
        {
            return [];
        }

        return message switch
        {
            EngineRequest request => OnRequest(request),
            StageMessage stage => OnStage(stage),
            _ => [],
        };
    }

    /// <summary>The user answered the shown question.</summary>
    public IReadOnlyList<ConnectionEffect> Submit(string input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (pending is null || !Live)
        {
            return [];
        }

        string value;
        switch (pending.Kind)
        {
            case RequestKind.Username:
                value = input.Trim();
                if (value.Length == 0)
                {
                    return [];
                }

                pendingLogin = value;
                break;
            case RequestKind.Trust:
                value = Replies.Accept;
                break;
            default:
                value = input;
                break;
        }

        pending = null;
        Set(ConnectionPhase.Connecting, Snapshot.Title, StatusTexts.AnswerSent);
        return [new SendReply(value)];
    }

    /// <summary>The user or the controller stops the attempt.</summary>
    public IReadOnlyList<ConnectionEffect> Cancel(string reason)
    {
        ArgumentNullException.ThrowIfNull(reason);
        if (!Live)
        {
            return [];
        }

        pending = null;
        pendingLogin = null;
        Set(ConnectionPhase.Stopping, StatusTexts.Stopping, reason);
        return [StopEngine.Instance];
    }

    public void EngineExited(int exitCode)
    {
        running = false;
        pending = null;
        pendingLogin = null;
        switch (Snapshot.Phase)
        {
            case ConnectionPhase.Stopping:
                Set(ConnectionPhase.Idle, StatusTexts.Disconnected, Snapshot.Note);
                break;
            case ConnectionPhase.Failed or ConnectionPhase.Idle:
                Set(Snapshot.Phase, Snapshot.Title, Snapshot.Note, failureCode: Snapshot.FailureCode);
                break;
            default:
                Set(ConnectionPhase.Failed, StatusTexts.Error, StatusTexts.UnexpectedExit(exitCode), failureCode: "ENGINE_EXIT");
                break;
        }
    }

    private IReadOnlyList<ConnectionEffect> OnRequest(EngineRequest request)
    {
        switch (request.Kind)
        {
            case RequestKind.CheckOfficialGui:
                return [new CheckOfficialClient(request.Flag("check_port") ?? true)];
            case RequestKind.CloseOfficialGui:
                return [new CloseOfficialClient(request.Flag("check_port") ?? true)];
            case RequestKind.SwitchOfficial:
                Set(ConnectionPhase.Connecting, StatusTexts.SwitchingTitle, StatusTexts.SwitchingNote);
                return [new SendReply(Replies.Accept)];
            case RequestKind.Browser:
                return Cancel(StatusTexts.BrowserUnsupported);
            case RequestKind.Unknown:
                return Cancel(StatusTexts.UnknownRequest);
            case RequestKind.Username:
                return OnUsername(request);
            default:
                return Ask(request);
        }
    }

    private IReadOnlyList<ConnectionEffect> OnUsername(EngineRequest request)
    {
        if (request.Text("site") is not { } site || request.Text("pin") is not { } pin || request.Text("realm") is not { } realm)
        {
            return Cancel(StatusTexts.MissingProfile);
        }

        scope = new LoginScope(site, pin, realm);
        if (logins.Find(scope) is { } saved)
        {
            pendingLogin = saved;
            return [new SendReply(saved)];
        }

        return Ask(request);
    }

    private IReadOnlyList<ConnectionEffect> Ask(EngineRequest request)
    {
        pending = request;
        Set(ConnectionPhase.AwaitingInput, StatusTexts.AwaitingLogin, Snapshot.Note, Prompts.For(request));
        return [];
    }

    private IReadOnlyList<ConnectionEffect> OnStage(StageMessage message)
    {
        var note = StatusTexts.StageNotes.GetValueOrDefault(message.Stage);
        switch (message.Stage)
        {
            case "gateway_verified":
                Set(ConnectionPhase.Connecting, StatusTexts.AwaitingLogin, note!);
                return [];
            case "authenticated":
                Set(ConnectionPhase.Connecting, StatusTexts.OpeningTunnel, RememberLogin() ?? note!);
                return [];
            case "connected":
                Set(ConnectionPhase.Connected, StatusTexts.Connected, StatusTexts.ConnectedNote);
                return [PlayConnectedSound.Instance];
            case "failed":
                var code = message.Text("code") ?? "UNKNOWN";
                pending = null;
                Set(ConnectionPhase.Failed, StatusTexts.Error, StatusTexts.Failure(code, message.Integer("server_code")), failureCode: code);
                return [];
            case "transport_lost" or "server_disconnect" or "dataplane_closed":
                if (Snapshot.Phase == ConnectionPhase.Connected)
                {
                    Set(ConnectionPhase.Failed, StatusTexts.Error, StatusTexts.TunnelClosed, failureCode: "TRANSPORT_LOST");
                }

                return [];
            default:
                if (note is not null)
                {
                    Set(Snapshot.Phase, Snapshot.Title, note, Snapshot.Prompt);
                }

                return [];
        }
    }

    /// <summary>Saves the login the gateway has just accepted. Returns a note if that failed.</summary>
    private string? RememberLogin()
    {
        if (scope is null || pendingLogin is null)
        {
            return null;
        }

        try
        {
            logins.Remember(scope, pendingLogin);
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return StatusTexts.LoginNotSaved;
        }
        finally
        {
            pendingLogin = null;
        }
    }

    private void Set(ConnectionPhase phase, string title, string note, PromptRequest? prompt = null, string? failureCode = null) =>
        Snapshot = new(phase, title, note, !running && phase is ConnectionPhase.Idle or ConnectionPhase.Failed, prompt, failureCode);
}
