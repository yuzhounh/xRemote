using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace _1RM.Service;

internal sealed record MacTransferFile(string LocalPath, string RemoteName);
internal sealed record MacTransferPlan(string RemoteDirectory, IReadOnlyList<MacTransferFile> Files);
internal sealed record MacTransferProgress(int Current, int Total, string FileName);

/// <summary>User-initiated transfers through the existing, host-key-pinned OpenSSH Mac connection.</summary>
internal static class MacTransferService
{
    internal const string Alias = "MacBook-Pro";
    private static readonly Encoding Utf8 = new UTF8Encoding(false);

    internal static bool MatchesMacProfile(string address, string displayName) =>
        string.Equals(address, Alias, StringComparison.OrdinalIgnoreCase)
        || string.Equals(displayName, Alias, StringComparison.OrdinalIgnoreCase)
        || string.Equals(displayName, "MacBook Pro", StringComparison.OrdinalIgnoreCase);

    internal static ProcessStartInfo StartInfo(bool sftp)
    {
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "OpenSSH", sftp ? "sftp.exe" : "ssh.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = Utf8, StandardOutputEncoding = Utf8, StandardErrorEncoding = Utf8
        };
        foreach (var argument in sftp ? new[] { "-b", "-" } : new[] { "-T" }) info.ArgumentList.Add(argument);
        foreach (var option in new[] { "BatchMode=yes", "StrictHostKeyChecking=yes", "ForwardAgent=no", "ConnectTimeout=10" })
        { info.ArgumentList.Add("-o"); info.ArgumentList.Add(option); }
        info.ArgumentList.Add(Alias);
        if (!sftp) info.ArgumentList.Add("/usr/bin/env LC_ALL=en_US.UTF-8 /usr/bin/pbcopy");
        return info;
    }

    internal static Task<string> SendClipboardAsync(string text, CancellationToken token) =>
        RunAsync(StartInfo(false), text, token);

    internal static MacTransferPlan PlanFiles(IEnumerable<string> paths)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = new List<MacTransferFile>();
        foreach (var value in paths)
        {
            var local = Path.GetFullPath(value);
            if (!File.Exists(local)) throw new FileNotFoundException("The selected file is no longer available.", local);
            var name = Path.GetFileName(local);
            var remote = name;
            for (int index = 2; !used.Add(remote); index++)
                remote = Path.GetFileNameWithoutExtension(name) + " (" + index + ")" + Path.GetExtension(name);
            files.Add(new(local, remote));
        }
        if (files.Count == 0) throw new ArgumentException("No files selected.", nameof(paths));
        return new("Downloads/xRemote_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_" + Guid.NewGuid().ToString("N")[..8], files);
    }

    internal static string QuotePath(string path)
    {
        if (path.IndexOfAny(new[] { '\0', '\r', '\n' }) >= 0) throw new ArgumentException("Invalid SFTP path.");
        return "\"" + path.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    }

    internal static string Batch(MacTransferPlan plan)
    {
        // mkdir must succeed: never fall back to an existing directory or overwrite an earlier batch.
        var batch = new StringBuilder("mkdir ").Append(QuotePath(plan.RemoteDirectory)).Append('\n');
        foreach (var file in plan.Files)
            batch.Append("put ").Append(QuotePath(file.LocalPath.Replace('\\', '/'))).Append(' ')
                .Append(QuotePath(plan.RemoteDirectory + "/" + file.RemoteName)).Append('\n');
        return batch.Append("bye\n").ToString();
    }

    internal static async Task SendFilesAsync(MacTransferPlan plan, IProgress<MacTransferProgress> progress, CancellationToken token)
    {
        int current = 0;
        progress.Report(new(1, plan.Files.Count, plan.Files[0].RemoteName));
        await RunAsync(StartInfo(true), Batch(plan), token, line =>
        {
            // Batch echo marks the next command only after the preceding upload returned.
            if (line.StartsWith("sftp> put ", StringComparison.Ordinal) && current < plan.Files.Count)
            {
                current++;
                progress.Report(new(current, plan.Files.Count, plan.Files[current - 1].RemoteName));
            }
        }).ConfigureAwait(false);
    }

    private static async Task<string> ReadOutputAsync(StreamReader reader, Action<string>? lineReceived)
    {
        var output = new StringBuilder();
        var line = new StringBuilder();
        var buffer = new char[2048];
        int count;
        while ((count = await reader.ReadAsync(buffer.AsMemory()).ConfigureAwait(false)) > 0)
        {
            if (output.Length < 65536) output.Append(buffer, 0, Math.Min(count, 65536 - output.Length));
            if (lineReceived == null) continue;
            for (int i = 0; i < count; i++)
                if (buffer[i] == '\n') { lineReceived(line.ToString().TrimEnd('\r')); line.Clear(); }
                else line.Append(buffer[i]);
        }
        if (lineReceived != null && line.Length > 0) lineReceived(line.ToString());
        return output.ToString();
    }

    // Also used by the isolated process test; no shell, command interpolation, clipboard read or global process kill.
    internal static async Task<string> RunAsync(ProcessStartInfo info, string input, CancellationToken token, Action<string>? lineReceived = null)
    {
        token.ThrowIfCancellationRequested();
        using var process = new Process { StartInfo = info };
        process.Start();
        using var registration = token.Register(() => StopOwned(process));
        var output = ReadOutputAsync(process.StandardOutput, lineReceived);
        var error = ReadOutputAsync(process.StandardError, null);
        try
        {
            IOException? writeError = null;
            try { await process.StandardInput.WriteAsync(input.AsMemory(), token).ConfigureAwait(false); }
            catch (IOException exception) { writeError = exception; }
            finally
            {
                try { process.StandardInput.Close(); }
                catch (IOException exception) { writeError ??= exception; }
            }
            await process.WaitForExitAsync(token).ConfigureAwait(false);
            var streams = await Task.WhenAll(output, error).WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (process.ExitCode != 0) throw new IOException(string.IsNullOrWhiteSpace(streams[1]) ? "OpenSSH exited with code " + process.ExitCode : streams[1].Trim());
            if (writeError != null) throw writeError;
            return streams[0];
        }
        catch
        {
            StopOwned(process);
            try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false); }
            catch (TimeoutException) { }
            try { await Task.WhenAll(output, error).WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false); }
            catch (Exception exception) when (exception is TimeoutException or IOException or ObjectDisposedException) { }
            throw;
        }
    }

    private static void StopOwned(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception) { }
    }
}
