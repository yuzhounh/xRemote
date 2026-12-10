using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using XRemote.Control;

namespace _1RM.Service;

public static class DeviceControlClient
{
    private static readonly object Gate = new();
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("xRemote.device-control.v1");
    private static readonly ConcurrentDictionary<string, HttpClient> Clients = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, (bool Monitoring, DateTimeOffset Until)> MonitoringCache = new(StringComparer.OrdinalIgnoreCase);
    private static Dictionary<string, ControlPairing> Stored = new(StringComparer.OrdinalIgnoreCase);
    private static bool HasStoreCache;
    private static DateTime CachedStamp;
    private static long CachedLength = -1;
    private static string StorePath => Path.Combine(AppPathHelper.Instance.LocalityDirPath, ".device-control.dpapi");
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static bool RequiresManualReconnect(string address)
    {
        try { return Find(address) != null; }
        catch { return true; } // A broken local pairing store must not revive a deliberately ended session.
    }
    public static ControlPairing? Find(string address)
    {
        lock (Gate)
        {
            LoadLocked();
            return Stored.GetValueOrDefault(address);
        }
    }
    public static void Import(string address, string path)
    {
        if (new FileInfo(path).Length > 16384) throw new InvalidOperationException(UiText.Get("Shell.PairingLarge"));
        var pairing = JsonSerializer.Deserialize<ControlPairing>(File.ReadAllText(path), Json)
            ?? throw new InvalidOperationException(UiText.Get("Shell.PairingInvalid"));
        if (pairing.Schema != 1 || pairing.Address != address || pairing.Port is < 1024 or > 65535
            || !IsHex(pairing.Token) || !IsHex(pairing.CertificateSha256))
            throw new InvalidOperationException(UiText.Get("Shell.PairingMismatch"));
        lock (Gate)
        {
            LoadLocked();
            Stored[address] = pairing;
            Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
            var encrypted = ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(Stored, Json), Entropy, DataProtectionScope.CurrentUser);
            var temp = StorePath + ".new"; File.WriteAllBytes(temp, encrypted); File.Move(temp, StorePath, true);
            var info = new FileInfo(StorePath);
            HasStoreCache = true; CachedStamp = info.LastWriteTimeUtc; CachedLength = info.Length;
            DropClients(address);
        }
    }
    private static void LoadLocked()
    {
        if (!File.Exists(StorePath))
        {
            if (HasStoreCache && Stored.Count > 0) foreach (var address in Stored.Keys) DropClients(address);
            Stored = new(StringComparer.OrdinalIgnoreCase);
            HasStoreCache = true; CachedStamp = default; CachedLength = -1;
            return;
        }
        var info = new FileInfo(StorePath);
        if (HasStoreCache && info.Length == CachedLength && info.LastWriteTimeUtc == CachedStamp) return;
        var bytes = ProtectedData.Unprotect(File.ReadAllBytes(StorePath), Entropy, DataProtectionScope.CurrentUser);
        try
        {
            var rows = JsonSerializer.Deserialize<Dictionary<string, ControlPairing>>(bytes, Json);
            Stored = rows == null ? new(StringComparer.OrdinalIgnoreCase) : new(rows, StringComparer.OrdinalIgnoreCase);
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
        HasStoreCache = true; CachedStamp = info.LastWriteTimeUtc; CachedLength = info.Length;
    }
    private static void DropClients(string address)
    {
        var prefix = address + "\n";
        foreach (var key in Clients.Keys)
            if (key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && Clients.TryRemove(key, out var client)) client.Dispose();
        MonitoringCache.TryRemove(address, out _);
    }
    private static bool IsHex(string value) => value != null && value.Length == 64 && System.Linq.Enumerable.All(value, Uri.IsHexDigit);
    private static HttpClient Open(string address)
    {
        var pairing = Find(address) ?? throw new InvalidOperationException(UiText.Get("Shell.Unpaired"));
        var key = pairing.Address + "\n" + pairing.Port + "\n" + pairing.Token + "\n" + pairing.CertificateSha256;
        return Clients.GetOrAdd(key, _ => Create(pairing));
    }
    private static HttpClient Create(ControlPairing pairing)
    {
        var expected = Convert.FromHexString(pairing.CertificateSha256);
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            ConnectTimeout = TimeSpan.FromSeconds(3),
            PooledConnectionLifetime = TimeSpan.FromMinutes(10)
        };
        // Management trusts the exact SHA-256 certificate pin + Bearer token; expiry is surfaced in UI instead of breaking all devices at once.
        handler.SslOptions.RemoteCertificateValidationCallback = (_, cert, _, _) =>
            cert != null && CryptographicOperations.FixedTimeEquals(SHA256.HashData(cert.GetRawCertData()), expected);
        var client = new HttpClient(handler) { BaseAddress = new UriBuilder("https", pairing.Address, pairing.Port).Uri, Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.Authorization = new("Bearer", pairing.Token);
        return client;
    }
    public static string? CertificateWarning(DateTimeOffset? notAfter, DateTimeOffset? now = null)
    {
        if (notAfter is not DateTimeOffset expires) return null;
        var current = now ?? DateTimeOffset.UtcNow;
        if (expires <= current) return UiText.Get("Remote.CertificateExpired", expires.ToLocalTime().DateTime);
        if (expires < current.AddDays(30)) return UiText.Get("Remote.CertificateExpiring", expires.ToLocalTime().DateTime);
        return null;
    }
    private static async Task<HttpResponseMessage> Send(HttpClient client, string path, HttpMethod method, HttpContent? body, TimeSpan limit, CancellationToken token)
    {
        using var request = new HttpRequestMessage(method, path) { Content = body };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(limit);
        try { return await client.SendAsync(request, timeout.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new TimeoutException("Management service timed out"); }
    }
    private static InvalidOperationException Failure(HttpStatusCode status) => new(UiText.Get(status switch
    {
        HttpStatusCode.Unauthorized => "Remote.Unauthorized",
        HttpStatusCode.Conflict => "Remote.SessionChanged",
        (HttpStatusCode)423 => "Remote.ReadOnly",
        HttpStatusCode.ServiceUnavailable => "Remote.ServiceUnavailable",
        HttpStatusCode.NotFound => "Remote.NotFound",
        _ => "Remote.DisconnectFailed"
    }));
    public static async Task<ControlStatus> Status(string address, bool includeTickets = true, CancellationToken token = default)
    {
        var client = Open(address);
        using var response = await Send(client, "v1/status?tickets=" + (includeTickets ? "true" : "false"), HttpMethod.Get, null, TimeSpan.FromSeconds(4), token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) throw Failure(response.StatusCode);
        return await response.Content.ReadFromJsonAsync<ControlStatus>(Json, token).ConfigureAwait(false)
            ?? throw new InvalidOperationException(UiText.Get("Shell.NoSessionStatus"));
    }
    public static async Task<DeviceHardwareInfo> Hardware(string address, bool storageOnly, bool refresh, CancellationToken token)
    {
        var client = Open(address);
        var path = storageOnly ? "v1/storage" : "v1/hardware";
        using var response = await Send(client, path + "?refresh=" + (refresh ? "true" : "false"), HttpMethod.Get, null, TimeSpan.FromSeconds(24), token).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new DeviceInformationException("Device.ServiceUpdateNeeded");
        if (!response.IsSuccessStatusCode) throw Failure(response.StatusCode);
        var info = await response.Content.ReadFromJsonAsync<DeviceHardwareInfo>(Json, token).ConfigureAwait(false);
        if (info?.Schema != 1 || string.IsNullOrWhiteSpace(info.Machine))
            throw new DeviceInformationException("Device.ReadFailed");
        return info;
    }
    public static async Task<RemoteAccessStatus?> RemoteAccess(string address, CancellationToken token)
    {
        if (Find(address) == null)
            return new RemoteAccessStatus(1, DateTimeOffset.UtcNow, Array.Empty<RemoteSoftwareState>(), false);
        if (MonitoringCache.TryGetValue(address, out var cached) && cached.Until > DateTimeOffset.UtcNow && !cached.Monitoring)
            return new RemoteAccessStatus(1, DateTimeOffset.UtcNow, Array.Empty<RemoteSoftwareState>(), false);
        try
        {
            var client = Open(address);
            using var response = await Send(client, "v1/remote-access", HttpMethod.Get, null, TimeSpan.FromMilliseconds(1500), token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                MonitoringCache[address] = (false, DateTimeOffset.UtcNow.AddMinutes(10));
                return new RemoteAccessStatus(1, DateTimeOffset.UtcNow, Array.Empty<RemoteSoftwareState>(), false);
            }
            if (!response.IsSuccessStatusCode) return null;
            var status = await response.Content.ReadFromJsonAsync<RemoteAccessStatus>(Json, token).ConfigureAwait(false);
            if (status != null) MonitoringCache[address] = (status.Monitoring, DateTimeOffset.UtcNow.AddMinutes(10));
            return status;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception) { return null; }
    }
    public static async Task Disconnect(string address, SessionView selected)
    {
        var client = Open(address);
        var body = JsonContent.Create(new DisconnectRequest(selected.Session.Id, selected.Ticket!), options: Json);
        using var response = await Send(client, "v1/disconnect", HttpMethod.Post, body, TimeSpan.FromSeconds(4), CancellationToken.None).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) throw Failure(response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<DisconnectResult>(Json);
        if (result?.Disconnected != true) throw new InvalidOperationException(UiText.Get("Shell.DisconnectUnconfirmed"));
    }
}
