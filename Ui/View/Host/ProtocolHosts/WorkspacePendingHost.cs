using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using _1RM.Model.Protocol.Base;
using _1RM.Service;

namespace _1RM.View.Host.ProtocolHosts;

internal sealed class WorkspacePendingHost : HostBase
{
    private readonly Func<WorkspacePendingHost, Task> _retry;
    private bool _retrying;
    private readonly TextBlock _message;
    internal WorkspaceTab Entry { get; }
    internal WorkspacePendingHost(ProtocolBase profile, WorkspaceTab entry, bool profileUnavailable, Func<WorkspacePendingHost, Task> retry) : base(profile)
    {
        Entry = entry;
        _retry = retry;
        Status = ProtocolHostStatus.Disconnected;
        var panel = new StackPanel { Margin = new Thickness(24), VerticalAlignment = VerticalAlignment.Center };
        _message = new TextBlock { TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center };
        SetProfileUnavailable(profileUnavailable);
        panel.Children.Add(_message);
        var button = new Button { Margin = new Thickness(0, 12, 0, 0), MinWidth = 100, HorizontalAlignment = HorizontalAlignment.Center };
        button.SetResourceReference(ContentProperty, "Reconnect");
        button.Click += (_, _) => ReConn();
        panel.Children.Add(button);
        Content = panel;
    }
    internal void SetProfileUnavailable(bool unavailable) => _message.SetResourceReference(TextBlock.TextProperty,
        unavailable ? "Workspace.UnavailableProfileHint" : "Workspace.Pending");
    public override void Conn() { }
    public override async void ReConn()
    {
        if (_retrying) return;
        _retrying = true;
        IsEnabled = false;
        try { await _retry(this); }
        finally { _retrying = false; IsEnabled = true; }
    }
    public override ProtocolHostType GetProtocolHostType() => ProtocolHostType.Native;
    public override IntPtr GetHostHwnd() => IntPtr.Zero;
}
