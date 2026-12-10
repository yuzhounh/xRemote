using System;
using System.Collections.Generic;

namespace XRemote.Control;

public sealed record RemoteSession(int Id, string User, string Client, int Protocol, int State,
    bool? Locked, long LogonTime, long ConnectTime, bool IdentityComplete = true)
{
    // An unfinished logon has no stable identity, so it can be shown but not disconnected.
    public bool IsRemoteActive => IdentityComplete && Protocol == 2 && State is 0 or 1 or 3;
    public string Identity => $"{Id}|{User}|{Client}|{Protocol}|{LogonTime}|{ConnectTime}";
}

public static class DisplayStatuses
{
    public const string Locked = "locked";
    public const string Blanked = "blanked";
    public const string BlankUnavailable = "blank_unavailable";
}

public sealed record SessionView(RemoteSession Session, string? Ticket);
public sealed record ControlStatus(string Machine, DateTimeOffset ObservedAt, int ConsoleId,
    string PrivacyMode, string DisplayStatus, IReadOnlyList<SessionView> Sessions,
    string? ServiceVersion = null, DateTimeOffset? CertificateNotAfter = null);
public sealed record ControlServiceInfo(int Schema, string Version, DateTimeOffset CertificateNotAfter, bool Monitoring);
public sealed record DisconnectRequest(int SessionId, string Ticket);
public sealed record DisconnectResult(bool Disconnected, string Message);
public sealed record ControlPairing(int Schema, string Address, int Port, string CertificateSha256, string Token);
