using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Router.Windows;

/// <summary>The result of one engine script: its exit code and its stdout.</summary>
public sealed record ScriptResult(int Code, string Output)
{
    public static ScriptResult Failed { get; } = new(-1, string.Empty);

    public bool Succeeded => Code == 0;
}

/// <summary>
/// Runs scripts of the bundled engine with <c>python.exe -I -X utf8 -B</c>, no console window
/// and the minimal environment, as the macOS app runs Engine/*.py.
/// </summary>
public sealed class EngineScripts(EngineLayout layout)
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);
    private readonly EngineLayout layout = layout ?? throw new ArgumentNullException(nameof(layout));

    public EngineLayout Layout => layout;

    public string PathOf(string script) => Path.Combine(layout.EngineDirectory, script);

    public bool Has(string script) => File.Exists(layout.Python) && File.Exists(PathOf(script));

    /// <summary>Runs a script to the end. A missing runtime, a crash or the timeout give <see cref="ScriptResult.Failed"/>.</summary>
    public async Task<ScriptResult> RunAsync(string script, IReadOnlyList<string> arguments, string? input, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        if (!Has(script))
        {
            return ScriptResult.Failed;
        }

        using var process = new Process { StartInfo = Info(script, arguments, redirectInput: true) };
        try
        {
            process.Start();
        }
        catch (Win32Exception)
        {
            return ScriptResult.Failed;
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(limit.Token);
            _ = process.StandardError.ReadToEndAsync(limit.Token);
            if (input is not null)
            {
                await process.StandardInput.WriteAsync(input.AsMemory(), limit.Token).ConfigureAwait(false);
            }

            process.StandardInput.Close();
            await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
            return new ScriptResult(process.ExitCode, (await output.ConfigureAwait(false)).Trim());
        }
        catch (Exception error) when (error is OperationCanceledException or IOException or InvalidOperationException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (Exception gone) when (gone is InvalidOperationException or Win32Exception)
            {
                // Already gone.
            }

            return ScriptResult.Failed;
        }
    }

    /// <summary>Starts a long-running script whose output nobody reads. Null if it could not start.</summary>
    public Process? Start(string script, IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        if (!Has(script))
        {
            return null;
        }

        var info = Info(script, arguments, redirectInput: false);
        info.RedirectStandardOutput = false;
        info.RedirectStandardError = false;
        try
        {
            return Process.Start(info);
        }
        catch (Win32Exception)
        {
            return null;
        }
    }

    private ProcessStartInfo Info(string script, IReadOnlyList<string> arguments, bool redirectInput)
    {
        var info = new ProcessStartInfo(layout.Python)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = redirectInput,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Utf8,
            WorkingDirectory = layout.EngineDirectory,
        };
        if (redirectInput)
        {
            info.StandardInputEncoding = Utf8;
        }

        // -X utf8: pipes are UTF-8 on both sides. -I ignores PYTHONIOENCODING, so it cannot be used here.
        foreach (var argument in (string[])["-I", "-X", "utf8", "-B", PathOf(script), .. arguments])
        {
            info.ArgumentList.Add(argument);
        }

        PythonEngineLauncher.UseMinimalEnvironment(info);
        return info;
    }
}
