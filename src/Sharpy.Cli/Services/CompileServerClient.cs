using System.IO.Pipes;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace Sharpy.Cli.Services;

/// <summary>
/// Thin client for the keep-alive <see cref="CompileServer"/> (D2, #1049). Opens the named pipe,
/// sends one request, reads one response. If no server is listening it fails fast so the caller can
/// fall back to an in-process compile — the server is a fast path, never a hard dependency.
/// </summary>
internal static class CompileServerClient
{
    // Short connect timeout: when no server is running we want the fallback to be near-instant, not
    // a multi-second stall. A running server accepts immediately.
    private const int ConnectTimeoutMs = 500;

    /// <summary>
    /// How long a <c>project</c> compile waits for a server that is serving somebody else. A whole
    /// project can keep it busy for many seconds, in which this process could have compiled.
    /// </summary>
    internal const int ProjectBusyTimeoutMs = 2000;

    /// <summary>
    /// Attempt the compile through a server on <paramref name="pipeName"/>. Returns the process exit
    /// code on success (having written the server's captured stdout/stderr to the console), or
    /// <c>null</c> if no usable server responded — signalling the caller to compile in-process. The
    /// fallback reason is written to <paramref name="stderr"/> so the choice is visible.
    /// <paramref name="usedAssemblyPaths"/> is the compile's runtime-dependency set, which the
    /// caller deploys beside the output (empty when no server answered).
    /// </summary>
    public static int? TryRun(
        string pipeName, CompileServerRequest request, TextWriter stdout, TextWriter stderr,
        out IReadOnlySet<string> usedAssemblyPaths, bool verbose = false, int busyTimeoutMs = Timeout.Infinite)
    {
        usedAssemblyPaths = new HashSet<string>();
        if (!TrySend(pipeName, request, out var response, out var failureReason, busyTimeoutMs) || response == null)
        {
            stderr.WriteLine($"sharpyc: no compile server on pipe '{pipeName}' ({failureReason}); compiling in-process.");
            return null;
        }

        if (response.Error != null)
        {
            stderr.WriteLine($"sharpyc: compile server error ({response.Error}); compiling in-process.");
            return null;
        }

        stdout.Write(response.Stdout);
        stderr.Write(response.Stderr);

        if (verbose)
            WriteVerboseSummary(stderr, pipeName, response);

        usedAssemblyPaths = new HashSet<string>(response.UsedAssemblyPaths, StringComparer.OrdinalIgnoreCase);
        return response.ExitCode;
    }

    /// <summary>The <c>--verbose</c> line of a server-route compile: the route and its timing (#2223).</summary>
    private static void WriteVerboseSummary(TextWriter stderr, string pipeName, CompileServerResponse response)
    {
        var warmth = response.Warm ? "warm" : "cold";
        stderr.WriteLine(
            $"sharpyc: compiled via server on pipe '{pipeName}' "
            + $"({warmth}, compile #{response.CompileOrdinal}, server-side {response.TotalMillis:F1} ms).");
    }

    /// <summary>
    /// CurrentUserOnly: what another user's server answers is not to be believed, and on Linux anybody
    /// can take the name in the shared temporary directory first.
    /// </summary>
    private static NamedPipeClientStream Open(string pipeName) =>
        new(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

    /// <summary>Whether a server, busy or not, has the pipe.</summary>
    public static bool IsListening(string pipeName)
    {
        try
        {
            using var client = Open(pipeName);
            client.Connect(timeout: 100);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    /// <summary>
    /// Low-level send/receive. Returns false (with a human-readable <paramref name="failureReason"/>)
    /// on any connection or protocol failure rather than throwing. A compile is sent only after the
    /// server answered a ping, within <paramref name="busyTimeoutMs"/>, with this process's
    /// <see cref="CompileServerProtocol.BuildId"/>: a client that gives up on a busy server has not
    /// left a compile behind that would write the same files as its own.
    /// </summary>
    public static bool TrySend(
        string pipeName,
        CompileServerRequest request,
        out CompileServerResponse? response,
        out string? failureReason,
        int busyTimeoutMs = Timeout.Infinite)
    {
        response = null;
        failureReason = null;

        try
        {
            using var client = Open(pipeName);
            client.Connect(ConnectTimeoutMs);

            // leaveOpen: true on both wrappers — the pipe is owned by `client`'s using. Without it,
            // the reader disposes first and closes the pipe, then the writer's flush-on-dispose hits
            // a closed pipe (ObjectDisposedException).
            using var writer = new StreamWriter(client, new UTF8Encoding(false), bufferSize: 4096, leaveOpen: true) { AutoFlush = true };
            using var reader = new StreamReader(client, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: false, bufferSize: 4096, leaveOpen: true);

            if (request.Command is CompileServerProtocol.CommandCompile or CompileServerProtocol.CommandProject)
            {
                writer.WriteLine(CompileServerProtocol.Serialize(
                    new CompileServerRequest { Command = CompileServerProtocol.CommandPing }));
                using var busy = new CancellationTokenSource(busyTimeoutMs);
                string? pong;
                try
                {
                    pong = reader.ReadLineAsync(busy.Token).AsTask().GetAwaiter().GetResult();
                }
                catch (OperationCanceledException)
                {
                    failureReason = "the server is busy";
                    return false;
                }

                if (pong == null)
                {
                    failureReason = "server closed the connection without responding";
                    return false;
                }

                if (CompileServerProtocol.Deserialize<CompileServerResponse>(pong)?.BuildId != CompileServerProtocol.BuildId)
                {
                    failureReason = "the server is another build of sharpyc";
                    return false;
                }

                request.Color ??= CliHelpers.UseColor;
            }

            writer.WriteLine(CompileServerProtocol.Serialize(request));

            var line = reader.ReadLine();
            if (line == null)
            {
                failureReason = "server closed the connection without responding";
                return false;
            }

            response = CompileServerProtocol.Deserialize<CompileServerResponse>(line);
            if (response == null)
            {
                failureReason = "server sent an unparseable response";
                return false;
            }

            return true;
        }
        catch (TimeoutException)
        {
            failureReason = "no server listening";
            return false;
        }
        catch (Exception ex) when (ex is ArgumentException or PlatformNotSupportedException)
        {
            // A malformed/over-long pipe name (e.g. on macOS the Unix-domain-socket path backing the
            // pipe is capped at 104 chars; on Unix one with a slash that is no full path) throws here — fall back rather than crash the client.
            failureReason = $"invalid pipe name: {ex.Message}";
            return false;
        }
        catch (JsonException ex)
        {
            failureReason = $"unparseable response: {ex.Message}";
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SocketException)
        {
            // SocketException: the system refuses the connection, as a sandbox does.
            failureReason = ex.Message;
            return false;
        }
    }
}
