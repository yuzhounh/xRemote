using System.Text.Json;
using System.Text.Json.Nodes;

namespace XRemote.ControlHost;

internal sealed class HardwareProbe(Func<bool, DateTimeOffset, CancellationToken, JsonNode> collect)
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private JsonNode? hardware;
    private JsonNode? storage;
    private DateTimeOffset hardwareAt;
    private DateTimeOffset storageAt;

    public async Task<JsonNode> Read(bool storageOnly, bool refresh, CancellationToken token)
    {
        await gate.WaitAsync(token);
        var release = true;
        try
        {
            if (!refresh && Fresh(storageOnly)) return Clone(storageOnly);
            var deadline = DateTimeOffset.UtcNow.AddSeconds(18);
            var work = Task.Run(() => collect(storageOnly, deadline, token), token);
            var finished = await Task.WhenAny(work, Task.Delay(TimeSpan.FromSeconds(18), token)).ConfigureAwait(false);
            if (finished != work)
            {
                release = false;
                _ = work.ContinueWith(pending =>
                {
                    try { pending.GetAwaiter().GetResult(); } catch (Exception) { }
                    gate.Release();
                }, TaskScheduler.Default);
                token.ThrowIfCancellationRequested();
                throw new TimeoutException("Hardware information read timed out; please refresh later");
            }
            var value = await work.ConfigureAwait(false);
            var now = DateTimeOffset.UtcNow;
            if (storageOnly) { storage = value; storageAt = now; }
            else
            {
                hardware = value;
                hardwareAt = now;
                if (value["disks"] is JsonArray { Count: > 0 } || value["volumes"] is JsonArray { Count: > 0 })
                {
                    storage = value.DeepClone();
                    storageAt = now;
                }
            }
            Validate(value);
            return Clone(storageOnly);
        }
        finally { if (release) gate.Release(); }
    }

    private bool Fresh(bool storageOnly) => storageOnly
        ? storage != null && DateTimeOffset.UtcNow - storageAt < TimeSpan.FromSeconds(30)
        : hardware != null && DateTimeOffset.UtcNow - hardwareAt < TimeSpan.FromSeconds(30);

    private JsonNode Clone(bool storageOnly)
    {
        var value = (storageOnly ? storage : hardware) ?? throw new InvalidOperationException("Hardware information unavailable; please refresh later");
        Validate(value);
        return value.DeepClone();
    }

    private static void Validate(JsonNode value)
    {
        if (value["schema"]?.GetValue<int>() != 1 || value["machine"]?.GetValue<string>() != Environment.MachineName)
            throw new InvalidOperationException("Invalid hardware information response");
    }
}
