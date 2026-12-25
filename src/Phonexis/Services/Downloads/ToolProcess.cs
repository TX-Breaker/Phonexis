using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace Phonexis.Services.Downloads;

/// <summary>
/// Runs ffmpeg / ffprobe to the end. Both output streams are read at the same time (a child blocked on a full
/// stderr pipe never exits) and the process is killed when the time is up or the user cancels.
/// </summary>
public static class ToolProcess
{
    /// <returns>Standard output when the tool ended with exit code 0 in time; otherwise null.</returns>
    public static string? Run(string exe, IEnumerable<string> args, TimeSpan timeout, CancellationToken ct = default)
    {
        try
        {
            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
            };
            foreach (var a in args) psi.ArgumentList.Add(a);

            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(timeout);
            using var process = Process.Start(psi)!;
            using var kill = limit.Token.Register(() => { try { process.Kill(entireProcessTree: true); } catch { /* already gone */ } });

            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            process.WaitForExitAsync(limit.Token).GetAwaiter().GetResult();
            Task.WaitAll(output, errors);
            return process.ExitCode == 0 ? output.Result : null;
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or InvalidOperationException or Win32Exception or AggregateException)
        {
            return null;
        }
    }
}
