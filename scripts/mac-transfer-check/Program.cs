using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using _1RM.Service;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
        if (args.FirstOrDefault() == "--echo-input") { Console.Write(await Console.In.ReadToEndAsync()); return 0; }
        if (args.FirstOrDefault() == "--echo-args") { Console.Write(JsonSerializer.Serialize(args.Skip(1))); return 0; }
        if (args.FirstOrDefault() == "--wait") { Console.WriteLine(Environment.ProcessId); await Task.Delay(Timeout.Infinite); return 0; }
        if (args.FirstOrDefault() == "--fail") { Console.Error.Write("simulated authentication failure"); return 17; }
        if (args.FirstOrDefault() == "--send-fixtures")
        {
            var transfer = MacTransferService.PlanFiles(args.Skip(1));
            await MacTransferService.SendFilesAsync(transfer, new Progress<MacTransferProgress>(p =>
                Console.WriteLine("Sending " + p.Current + "/" + p.Total + ": " + p.FileName)), default);
            Console.WriteLine("Completed: " + transfer.RemoteDirectory);
            return 0;
        }

        var sample = "Chinese🙂 'single' \"double\" `backtick` $() &\r\nsecond line\n";
        Need(await MacTransferService.RunAsync(Self("--echo-input"), sample, default) == sample, "UTF-8 input was changed");
        var argument = "D:\\Test data\\O'Brien & costs$(1)\\report A.txt";
        var info = Self("--echo-args"); info.ArgumentList.Add(argument);
        var actual = JsonSerializer.Deserialize<string[]>(await MacTransferService.RunAsync(info, "", default));
        Need(actual!.Single() == argument, "Argument boundaries changed");
        Console.WriteLine("PASS real child process preserves Unicode stdin and argument boundaries");

        var scratch = Path.GetFullPath("tmp/mac-transfer-check/data");
        Directory.CreateDirectory(Path.Combine(scratch, "profile O'Brien [x] $")); Directory.CreateDirectory(Path.Combine(scratch, "b"));
        var a = Path.Combine(scratch, "profile O'Brien [x] $", "report O'Brien [x] $.txt"); var b = Path.Combine(scratch, "b", Path.GetFileName(a));
        File.WriteAllText(a, "fixture"); File.WriteAllText(b, "fixture");
        var plan = MacTransferService.PlanFiles(new[] { a, b });
        Need(plan.Files.Select(f => f.RemoteName).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 2, "Duplicate targets");
        Need(plan.RemoteDirectory != MacTransferService.PlanFiles(new[] { a }).RemoteDirectory, "Reused batch directory");
        foreach (var bad in new[] { "x\nbye", "x\rbye", "x\0" })
        {
            try { MacTransferService.QuotePath(bad); throw new Exception("Accepted batch command injection"); }
            catch (ArgumentException) { }
        }
        try { await MacTransferService.RunAsync(Self("--fail"), new string('x', 50000), default); throw new Exception("Nonzero exit accepted"); }
        catch (IOException error) { Need(error.Message.Contains("authentication failure"), "Lost failure diagnostic"); }
        Console.WriteLine("PASS distinct destinations, unsafe-path rejection and failed-process outcome");

        using var survivor = Process.Start(Self("--wait"))!;
        survivor.StandardInput.Close(); await survivor.StandardOutput.ReadLineAsync();
        try
        {
            using var cancellation = new CancellationTokenSource();
            var started = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            var operation = MacTransferService.RunAsync(Self("--wait"), "", cancellation.Token, line =>
            { if (int.TryParse(line, out var pid)) started.TrySetResult(pid); });
            var ownedPid = await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            cancellation.Cancel();
            try { await operation.WaitAsync(TimeSpan.FromSeconds(5)); throw new Exception("Cancellation reported success"); }
            catch (OperationCanceledException) { }
            Need(!survivor.HasExited, "Cancellation killed an unrelated same-name process");
            try { using var owned = Process.GetProcessById(ownedPid); Need(owned.HasExited, "Owned process still active"); }
            catch (ArgumentException) { }
        }
        finally { if (!survivor.HasExited) survivor.Kill(entireProcessTree: true); await survivor.WaitForExitAsync(); }
        Console.WriteLine("PASS cancellation stops only the owned process");

        // Existing Mac connection, read-only. No clipboard contents or files are sent.
        var result = await MacTransferService.RunAsync(MacTransferService.StartInfo(true),
            "pwd\ncd Downloads\npwd\nlcd " + MacTransferService.QuotePath(Path.GetDirectoryName(a)!.Replace('\\', '/')) + "\nlpwd\nbye\n", default);
        Need(result.Contains("Downloads"), "Mac download directory unavailable");
        Console.WriteLine("PASS existing OpenSSH authentication, Mac Downloads and quoted Unicode local directory");
        return 0;
    }
    private static ProcessStartInfo Self(string mode)
    {
        var info = MacTransferService.StartInfo(false);
        info.FileName = Environment.ProcessPath!; info.ArgumentList.Clear();
        if (Path.GetFileNameWithoutExtension(info.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase)) info.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
        info.ArgumentList.Add(mode); return info;
    }
    private static void Need(bool ok, string message) { if (!ok) throw new Exception(message); }
}
