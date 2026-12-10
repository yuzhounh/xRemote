using System.Security.Cryptography;
using XRemote.Control;

namespace XRemote.ControlHost;

public interface ISessionBackend
{
    IReadOnlyList<RemoteSession> Read();
    int ConsoleId { get; }
    void Disconnect(int id);
}
public interface IDisplayPower { void Request(bool blank); }

public sealed class SessionCoordinator(ISessionBackend backend, IDisplayPower display, string privacyMode)
{
    private readonly object gate = new();
    private readonly Dictionary<string, (int Id, string Identity, DateTimeOffset Expires, long Sequence)> tickets = new();
    private long ticketSequence;
    private HashSet<string>? previousRemote;
    private DateTimeOffset blankPendingUntil;
    private bool blankRequested;
    public string DisplayStatus { get; private set; } = DisplayStatuses.Locked;
    public Action<string>? Audit { get; set; }

    public ControlStatus Status(bool includeTickets = true)
    {
        lock (gate)
        {
            var now = DateTimeOffset.UtcNow;
            foreach (var key in tickets.Where(t => t.Value.Expires <= now).Select(t => t.Key).ToArray()) tickets.Remove(key);
            var views = backend.Read().Select(s =>
            {
                string? ticket = null;
                if (includeTickets && s.IsRemoteActive)
                {
                    ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
                    tickets[ticket] = (s.Id, s.Identity, now.AddSeconds(45), ++ticketSequence);
                }
                return new SessionView(s, ticket);
            }).ToArray();
            // Drop the oldest issued tickets. Never discard the whole pool, or a just-issued ticket dies with it.
            while (tickets.Count > 512)
            {
                var oldest = tickets.OrderBy(item => item.Value.Sequence).First().Key;
                tickets.Remove(oldest);
            }
            return new(Environment.MachineName, now, backend.ConsoleId, privacyMode, DisplayStatus, views);
        }
    }

    public DisconnectResult Disconnect(DisconnectRequest request)
    {
        lock (gate)
        {
            if (!tickets.Remove(request.Ticket ?? "", out var issued) || issued.Expires < DateTimeOffset.UtcNow
                || issued.Id != request.SessionId) throw new InvalidOperationException("The operation expired; please refresh the session list");
            var current = backend.Read().SingleOrDefault(s => s.Id == request.SessionId);
            if (current == null || !current.IsRemoteActive || current.Identity != issued.Identity)
                throw new InvalidOperationException("The session changed; refresh and select again");
            backend.Disconnect(current.Id); // Disconnect only; never log off or terminate processes.
            Audit?.Invoke($"disconnect session={current.Id}");
            // Read back before claiming success; a reconnect is a new identity and a new user action.
            if (backend.Read().Any(s => s.Id == current.Id && s.IsRemoteActive && s.Identity == current.Identity))
                throw new InvalidOperationException("Session disconnection not yet confirmed; please refresh the state");
            if (!backend.Read().Any(s => s.IsRemoteActive))
            {
                Wake();
            }
            return new(true, "Connection closed; Windows session and programs are preserved");
        }
    }

    // Called only by SCM's trusted session-unlock/logon notification, never by an HTTP client.
    public void LocalAuthenticated(int sessionId)
    {
        lock (gate)
        {
            var sessions = backend.Read();
            var local = sessions.SingleOrDefault(s => s.Id == sessionId);
            if (sessionId != backend.ConsoleId || local is not { Protocol: 0, State: 0, Locked: false }
                || string.IsNullOrWhiteSpace(local.User)) return;
            blankPendingUntil = default;
            // Server sessions belonging to other accounts must not be disconnected.
            foreach (var remote in sessions.Where(s => s.IsRemoteActive &&
                         string.Equals(s.User, local.User, StringComparison.OrdinalIgnoreCase)))
            {
                var live = backend.Read().SingleOrDefault(s => s.Id == remote.Id);
                if (live?.Identity != remote.Identity || !live.IsRemoteActive) continue;
                backend.Disconnect(live.Id);
                Audit?.Invoke($"local-reclaim console={sessionId} remote={live.Id}");
            }
            Wake();
        }
    }

    public void Observe()
    {
        lock (gate)
        {
            var sessions = backend.Read();
            var active = sessions.Where(s => s.IsRemoteActive).Select(s => s.Identity).ToHashSet();
            // Never blank the screen just because the service was installed/restarted.
            bool newConnection = previousRemote != null && active.Except(previousRemote).Any();
            if (newConnection) blankPendingUntil = DateTimeOffset.UtcNow.AddSeconds(10);
            previousRemote = active;
            if (active.Count == 0)
            {
                blankPendingUntil = default;
                if (blankRequested || DisplayStatus != DisplayStatuses.Locked) Wake();
                return;
            }
            var console = sessions.SingleOrDefault(s => s.Id == backend.ConsoleId);
            // Unknown SessionFlags are common on the Winlogon session left after RDP takes the desktop.
            // Only a positively unlocked console skips the display-off request.
            bool consoleLocked = console is { } && console.Locked != false;
            if (privacyMode == "black" && blankPendingUntil > DateTimeOffset.UtcNow && consoleLocked)
            {
                blankPendingUntil = default;
                try { display.Request(true); }
                catch
                {
                    blankRequested = false;
                    DisplayStatus = DisplayStatuses.BlankUnavailable;
                    return;
                }
                blankRequested = true;
                // A power request is not proof that every physical monitor has gone black.
                DisplayStatus = DisplayStatuses.Blanked;
            }
        }
    }
    public void Wake()
    {
        lock (gate)
        {
            var shouldWake = blankRequested;
            blankRequested = false;
            DisplayStatus = DisplayStatuses.Locked;
            if (!shouldWake) return;
            try { display.Request(false); }
            catch (Exception)
            {
                Audit?.Invoke("wake-failed");
            }
        }
    }
}
