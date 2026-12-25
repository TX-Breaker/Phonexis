using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Phonexis.Services;

/// <summary>
/// One Phonexis per user and data folder. A second launch (double-click on a .phonexis list, "Open with")
/// hands its file to the running window through a named pipe and exits, so two windows never write the
/// same session. A different PHONEXIS_DATA_DIR is a different instance.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    /// <summary>Sent when the second launch has no file: just bring the window forward.</summary>
    public const string ActivateMessage = "<activate>";

    private readonly Mutex _mutex;
    private readonly string _pipeName;
    private readonly CancellationTokenSource _cts = new();

    public bool IsFirst { get; }

    public SingleInstance(string dataRoot)
    {
        var id = InstanceId(dataRoot);
        _pipeName = PipeName(dataRoot);
        _mutex = new Mutex(initiallyOwned: true, @"Local\Phonexis.V3." + id, out var createdNew);
        IsFirst = createdNew;
    }

    /// <summary>
    /// Pipe names are shared by the whole machine while the mutex is per Windows session, so the session number is
    /// part of the name: the same user signed in twice has two instances, each with its own pipe.
    /// </summary>
    public static string PipeName(string dataRoot) =>
        $"Phonexis.V3.{InstanceId(dataRoot)}.{System.Diagnostics.Process.GetCurrentProcess().SessionId}";

    /// <summary>Times the pipe could not be opened; the wait between tries keeps this from becoming a busy loop.</summary>
    public int FailedListens { get; private set; }

    /// <summary>Stable per user and data folder; short so it fits pipe and mutex names.</summary>
    public static string InstanceId(string dataRoot)
    {
        var key = Environment.UserName + "|" + Path.GetFullPath(dataRoot).TrimEnd('\\', '/').ToUpperInvariant();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..16];
    }

    /// <summary>Second launch: pass the file (or an activation) to the running instance.</summary>
    /// <returns>False when the running instance did not answer; the caller then starts normally.</returns>
    public bool SendToFirst(string? filePath, int timeoutMs = 2500)
    {
        try
        {
            // Windows only lets the process the user just launched take the foreground: lend it to the first instance.
            AllowSetForegroundWindow(AnyProcess);
            using var client = new NamedPipeClientStream(".", _pipeName, PipeDirection.Out);
            client.Connect(timeoutMs);
            using var writer = new StreamWriter(client, new UTF8Encoding(false)) { AutoFlush = true };
            writer.WriteLine(filePath ?? ActivateMessage);
            return true;
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>First instance: hand every message to <paramref name="onMessage"/> (called on a background thread).</summary>
    public void Listen(Action<string> onMessage)
    {
        var token = _cts.Token;
        Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    using var server = new NamedPipeServerStream(_pipeName, PipeDirection.In, 1,
                        PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    await server.WaitForConnectionAsync(token);
                    using var reader = new StreamReader(server, Encoding.UTF8);
                    var line = await reader.ReadLineAsync(token);
                    if (!string.IsNullOrWhiteSpace(line)) onMessage(line.Trim());
                }
                catch (OperationCanceledException) { return; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // A client that hung up early, or a name somebody else holds: try again, never in a tight loop.
                    FailedListens++;
                    try { await Task.Delay(TimeSpan.FromSeconds(Math.Min(30, 0.5 * FailedListens)), token); }
                    catch (OperationCanceledException) { return; }
                }
            }
        }, token);
    }

    private const int AnyProcess = -1;

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    public void Dispose()
    {
        _cts.Cancel();
        if (IsFirst)
        {
            try { _mutex.ReleaseMutex(); } catch (ApplicationException) { }
        }
        _mutex.Dispose();
    }
}
