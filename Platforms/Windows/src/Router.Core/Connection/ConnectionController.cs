using System.Threading.Channels;
using Router.Core.Engine;
using Router.Core.Feedback;
using Router.Core.Logins;
using Router.Core.Official;
using Router.Core.Passwords;
using Router.Core.Protocol;

namespace Router.Core.Connection;

/// <summary>
/// Runs login attempts. Engine messages, user answers and the engine exit go
/// through one queue and are applied one at a time, so the state machine never
/// sees two inputs at once whatever thread they come from.
/// </summary>
public sealed class ConnectionController : IDisposable
{
    public const string UserStopReason = "Отключено пользователем.";

    private readonly IEngineLauncher launcher;
    private readonly IOfficialClient official;
    private readonly IConnectionSound sound;
    private readonly SynchronizationContext? events;
    private readonly ConnectionMachine machine;
    private readonly Lock gate = new();
    private Attempt? attempt;
    private ConnectionSnapshot? published;

    /// <param name="events">Where <see cref="Changed"/> is raised, usually the UI thread. Null raises it on the worker thread.</param>
    public ConnectionController(
        IEngineLauncher launcher,
        IOfficialClient official,
        ILoginBook logins,
        IPasswordStore passwords,
        IConnectionSound sound,
        SynchronizationContext? events = null)
    {
        ArgumentNullException.ThrowIfNull(launcher);
        ArgumentNullException.ThrowIfNull(official);
        ArgumentNullException.ThrowIfNull(sound);
        this.launcher = launcher;
        this.official = official;
        this.sound = sound;
        this.events = events;
        machine = new ConnectionMachine(logins, passwords);
    }

    public event EventHandler<ConnectionSnapshot>? Changed;

    public ConnectionSnapshot Snapshot
    {
        get
        {
            lock (gate)
            {
                return machine.Snapshot;
            }
        }
    }

    /// <summary>Starts one attempt. The task completes once the engine has exited.</summary>
    public Task ConnectAsync(EngineStartOptions? options = null)
    {
        Attempt? current = null;
        lock (gate)
        {
            if (attempt is not null)
            {
                return attempt.Completion;
            }

            try
            {
                current = new Attempt(launcher.Start(options ?? new EngineStartOptions()));
                machine.Begin();
                attempt = current;
            }
            catch (EngineStartException error)
            {
                machine.StartFailed(error.Code);
            }
        }

        Publish();
        if (current is null)
        {
            return Task.CompletedTask;
        }

        _ = RunAsync(current);
        _ = PumpAsync(current);
        return current.Completion;
    }

    /// <summary>Answers the question currently shown.</summary>
    public void Submit(string input, bool remember = false)
    {
        ArgumentNullException.ThrowIfNull(input);
        Current()?.Inbox.Writer.TryWrite(new UserAnswer(input, remember));
    }

    /// <summary>Forgets the saved password of the latest login. Returns the note to show.</summary>
    public string ForgetPassword()
    {
        lock (gate)
        {
            return machine.ForgetPassword();
        }
    }

    /// <summary>Stops the attempt and the engine.</summary>
    public void Disconnect(string reason = UserStopReason)
    {
        if (Current() is not { } current)
        {
            return;
        }

        current.Cancellation.Cancel();
        current.Inbox.Writer.TryWrite(new StopRequested(reason));
    }

    /// <summary>Stops the engine and waits a few seconds for it to exit.</summary>
    public void Dispose()
    {
        var current = Current();
        if (current is null)
        {
            return;
        }

        Disconnect();
        current.Completion.Wait(TimeSpan.FromSeconds(5));
    }

    private Attempt? Current()
    {
        lock (gate)
        {
            return attempt;
        }
    }

    private async Task RunAsync(Attempt current)
    {
        try
        {
            await ProcessAsync(current).ConfigureAwait(false);
        }
        finally
        {
            current.Finish();
        }
    }

    private async Task ProcessAsync(Attempt current)
    {
        await foreach (var command in current.Inbox.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            if (command is EngineGone gone)
            {
                lock (gate)
                {
                    machine.EngineExited(gone.ExitCode);
                    attempt = null;
                }

                current.Process.Dispose();
                Publish();
                return;
            }

            IReadOnlyList<ConnectionEffect> effects;
            lock (gate)
            {
                effects = command switch
                {
                    FromEngine message => machine.Apply(message.Message),
                    UserAnswer answer => machine.Submit(answer.Input, answer.Remember),
                    // An engine that already reported a failure may still be running: stop it anyway.
                    StopRequested stop => machine.Cancel(stop.Reason) is { Count: > 0 } stopping ? stopping : [StopEngine.Instance],
                    _ => [],
                };
            }

            Publish();
            await ExecuteAsync(current, effects).ConfigureAwait(false);
        }
    }

    private static async Task PumpAsync(Attempt current)
    {
        try
        {
            await foreach (var message in current.Engine.ReadAsync().ConfigureAwait(false))
            {
                current.Inbox.Writer.TryWrite(new FromEngine(message));
            }
        }
        catch (ProtocolException)
        {
            current.Process.Terminate();
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException)
        {
            current.Process.Terminate();
        }

        var exitCode = await current.Process.Exited.ConfigureAwait(false);
        current.Inbox.Writer.TryWrite(new EngineGone(exitCode));
        current.Inbox.Writer.TryComplete();
    }

    private async Task ExecuteAsync(Attempt current, IReadOnlyList<ConnectionEffect> effects)
    {
        foreach (var effect in effects)
        {
            switch (effect)
            {
                case SendReply reply:
                    await ReplyAsync(current, reply.Value).ConfigureAwait(false);
                    break;
                case CheckOfficialClient check:
                    await ReplyAsync(current, official.IsCompatible(check.CheckPort) ? Replies.Available : Replies.Unavailable).ConfigureAwait(false);
                    break;
                case CloseOfficialClient close:
                    await ReplyAsync(current, await CloseOfficialAsync(current, close.CheckPort).ConfigureAwait(false) ? Replies.Closed : Replies.Failed).ConfigureAwait(false);
                    break;
                case StopEngine:
                    current.Process.Terminate();
                    break;
                case PlayConnectedSound:
                    sound.PlayConnected();
                    break;
                default:
                    throw new InvalidOperationException(effect.ToString());
            }
        }
    }

    private async Task<bool> CloseOfficialAsync(Attempt current, bool checkPort)
    {
        try
        {
            return await official.CloseIfIdleAsync(checkPort, current.Cancellation.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private async Task ReplyAsync(Attempt current, string value)
    {
        try
        {
            await current.Engine.ReplyAsync(value, current.Cancellation.Token).ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException or OperationCanceledException or ProtocolException)
        {
            lock (gate)
            {
                machine.Cancel(StatusTexts.AttemptEnded);
            }

            current.Process.Terminate();
            Publish();
        }
    }

    private void Publish()
    {
        ConnectionSnapshot snapshot;
        lock (gate)
        {
            snapshot = machine.Snapshot;
            if (snapshot.Equals(published))
            {
                return;
            }

            published = snapshot;
        }

        var handler = Changed;
        if (handler is null)
        {
            return;
        }

        if (events is null)
        {
            handler(this, snapshot);
        }
        else
        {
            events.Post(_ => handler(this, snapshot), null);
        }
    }

    private sealed class Attempt(IEngineProcess process)
    {
        private readonly TaskCompletionSource finished = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IEngineProcess Process { get; } = process;

        public EngineChannel Engine { get; } = new(process);

        public Channel<Command> Inbox { get; } = Channel.CreateUnbounded<Command>(new UnboundedChannelOptions { SingleReader = true });

        /// <summary>Cancelled on stop. Not disposed: a late <see cref="Disconnect"/> may still cancel it.</summary>
        public CancellationTokenSource Cancellation { get; } = new();

        public Task Completion => finished.Task;

        public void Finish() => finished.TrySetResult();
    }

    private abstract record Command
    {
        public sealed override string ToString() => GetType().Name;
    }

    private sealed record FromEngine(EngineMessage Message) : Command;

    private sealed record UserAnswer(string Input, bool Remember) : Command;

    private sealed record StopRequested(string Reason) : Command;

    private sealed record EngineGone(int ExitCode) : Command;
}
