using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using _1RM.Controls.NoteDisplay;
using _1RM.Model;
using _1RM.Model.Protocol;
using _1RM.Model.Protocol.Base;
using _1RM.Service;
using _1RM.Service.DataSource;
using _1RM.Service.DataSource.Model;
using _1RM.Service.Locality;
using _1RM.View.Launcher;
using Shawn.Utils;
using Shawn.Utils.Wpf;
using Stylet;

namespace _1RM.View
{
    public class ProtocolBaseViewModel : NotifyPropertyChangedBase
    {
        public DataSourceBase? DataSource => Server.DataSource;
        public string DataSourceName => DataSource?.DataSourceName ?? "";
        private string _dataSourceNameForLauncher = "";
        public string DataSourceNameForLauncher
        {
            get => _dataSourceNameForLauncher;
            set => SetAndNotifyIfChanged(ref _dataSourceNameForLauncher, value);
        }

        /// <summary>
        /// Order in Main window list view
        /// </summary>
        private int _customOrder = 0;
        public int CustomOrder
        {
            get => _customOrder;
            set => SetAndNotifyIfChanged(ref _customOrder, value);
        }

        public double KeywordMark = double.MinValue;

        #region Grouped
        public string GroupedOrder
        {
            get
            {
                var i = LocalityListViewService.GroupedOrderGet(dataSourceName: DataSourceName);
                var mark = IoC.Get<DataSourceService>().LocalDataSource == DataSource ? '!' : '#'; // ! for local, # for remote to make local first when i is same.
                return $"{i}_{mark}_{DataSource}";
            }
        }


        private bool? _groupedIsExpanded = null;
        public bool GroupedIsExpanded
        {
            set
            {
                if (IoC.TryGet<LocalityService>() != null
                    && SetAndNotifyIfChanged(ref _groupedIsExpanded, value))
                {
                    LocalityListViewService.GroupedIsExpandedSet(DataSourceName, value);
                }
            }
            get
            {
                var ret = LocalityListViewService.GroupedIsExpandedGet(DataSourceName);
                _groupedIsExpanded = LocalityListViewService.GroupedIsExpandedGet(DataSourceName);
                return ret;
            }
        }
        #endregion

        public bool IsEditable { get; private set; } = false;
        public bool IsViewable { get; private set; } = false;

        public string Id => Server.Id;

        public string DisplayName => Server.DisplayName;
        public string SubTitle => Server.SubTitle;
        public string ProtocolDisplayNameInShort => Server.ProtocolDisplayName;

        /// <summary>
        /// like: "#work #asd", display in launcher page.
        /// </summary>
        public string TagString { get; private set; } = "";

        public List<Tag> Tags { get; private set; } = new List<Tag>();

        public void ReLoadTags()
        {
            Tags = IoC.TryGet<GlobalData>()?.TagList.Where(x => _server.Tags.Contains(x.Name)).OrderBy(x => x.CustomOrder).ThenBy(x => x.Name).ToList() ?? new List<Tag>();
            RaisePropertyChanged(nameof(Tags));
        }

        private ProtocolBase _server;
        private string _connectionStatusText = "Shell.Checking";
        private string _connectionStatusColor = "#FBBF24";
        private string _connectionStatusHint = "Shell.CheckingHint";
        private object[] _connectionHintArguments = Array.Empty<object>();
        private bool? _connectionOnline;
        private string _remoteState = "Shell.Unknown";
        private bool _hasRemoteStatus;
        private XRemote.Control.ControlStatus? _remoteStatus;
        public XRemote.Control.ControlStatus? RemoteStatus => _remoteStatus;
        public bool HasFreshRemoteStatus => _hasRemoteStatus && _remoteStatus != null
            && DateTimeOffset.UtcNow - _remoteStatus.ObservedAt is var age
            && age >= TimeSpan.FromSeconds(-30) && age <= TimeSpan.FromSeconds(90);
        public int? ActiveRemoteSessionCount => HasFreshRemoteStatus
            ? _remoteStatus!.Sessions.Count(s => s.Session.IsRemoteActive) : null;
        private bool IsCertificateExpired => HasFreshRemoteStatus
            && _remoteStatus!.CertificateNotAfter is DateTimeOffset expires && expires <= DateTimeOffset.UtcNow;
        private bool IsCertificateExpiring => HasFreshRemoteStatus
            && _remoteStatus!.CertificateNotAfter is DateTimeOffset expires
            && expires > DateTimeOffset.UtcNow && expires < DateTimeOffset.UtcNow.AddDays(30);
        public string RemoteUsageText
        {
            get
            {
                if (!HasFreshRemoteStatus) return UiText.Get("Device.UsageUnknown");
                var text = ActiveRemoteSessionCount > 0 ? UiText.Get("Device.RemoteCount", ActiveRemoteSessionCount)
                    : _remoteState == "Shell.Local" ? UiText.Get("Shell.Local") : UiText.Get("Device.NoRemote");
                if (IsCertificateExpired) return text + " · " + UiText.Get("Remote.CertificateExpiredShort");
                if (IsCertificateExpiring) return text + " · " + UiText.Get("Remote.CertificateExpiringShort");
                return text;
            }
        }
        public string RemoteUsageColor => !HasFreshRemoteStatus ? "#9CA3AF"
            : IsCertificateExpired ? "#F87171"
            : ActiveRemoteSessionCount > 0 ? "#FBBF24"
            : IsCertificateExpiring ? "#FBBF24"
            : _remoteState == "Shell.Local" ? "#60A5FA" : "#34D399";
        public string RemoteUsageHint
        {
            get
            {
                if (!HasFreshRemoteStatus) return UiText.Get("Device.UsageUnknownHint");
                var text = UiText.Get("Device.ObservedAt", _remoteStatus!.ObservedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"));
                if (DeviceControlClient.CertificateWarning(_remoteStatus.CertificateNotAfter) is { } warning)
                    text += "\n" + warning;
                return text;
            }
        }
        public System.Windows.Visibility RemoteUsageVisibility => Server is RDP
            ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        public string ConnectionStatusText => UiText.Get(_connectionStatusText);
        public int ConnectionStatusOrder => Server is not ProtocolBaseWithAddressPort ? 3 : _connectionOnline switch
        {
            true => 0,
            null => 1,
            false => 2
        };
        public string ConnectionStatusColor => _connectionStatusColor;
        public string CardConnectionStatusColor => _connectionOnline == false ? "#F87171" : _connectionStatusColor;
        public string CardConnectionStatusText => _connectionOnline == false ? UiText.Get("Shell.PrimaryEndpointUnreachable") : ConnectionStatusText;
        public string ConnectionStatusHint
        {
            get
            {
                var endpoint = string.IsNullOrEmpty(_connectionStatusHint)
                    ? ""
                    : UiText.Get(_connectionStatusHint, _connectionHintArguments ?? Array.Empty<object>());
                if (_remoteStatus is not { } status)
                    return endpoint + "\n" + UiText.Get("Shell.UnknownDetail");
                var observedAt = status.ObservedAt.ToLocalTime().ToString("HH:mm:ss");
                var summary = HasFreshRemoteStatus
                    ? UiText.Get("Shell.SessionSummary", UiText.Get(_remoteState), observedAt)
                    : UiText.Get("Shell.PreviousSessionSummary", observedAt);
                var sessions = string.Join("\n", status.Sessions.Select(s =>
                    $"{s.Session.User} · {UiText.Get(s.Session.IsRemoteActive ? "Shell.Remote" : s.Session.State == 4 ? "Remote.Disconnected" : "Shell.LocalOther")} · {s.Session.Client}"));
                var result = endpoint + "\n" + summary + "\n" + sessions;
                if (DeviceControlClient.CertificateWarning(status.CertificateNotAfter) is { } warning)
                    result += "\n" + warning;
                return result;
            }
        }
        internal void SetRemoteSessionStatus(XRemote.Control.ControlStatus? status)
        {
            var prevStatus = _remoteStatus;
            var prevHasRemote = _hasRemoteStatus;
            var prevFresh = HasFreshRemoteStatus;
            var prevCount = ActiveRemoteSessionCount;
            var prevUsageText = RemoteUsageText;
            var prevUsageColor = RemoteUsageColor;
            var prevUsageHint = RemoteUsageHint;
            var prevConnHint = ConnectionStatusHint;

            var active = status?.Sessions.Where(s => s.Session.IsRemoteActive).ToArray();
            if (status != null) _remoteStatus = status;
            _hasRemoteStatus = status != null;
            _remoteState = Server is not RDP ? "Shell.Online" : status == null ? "Shell.Unknown" : active!.Length > 0 ? "Shell.Remote" :
                status.Sessions.Any(s => s.Session.Protocol == 0 && s.Session.State == 0 && s.Session.Locked == false) ? "Shell.Local" : "Shell.Idle";

            if (!ReferenceEquals(prevStatus, _remoteStatus) || prevHasRemote != _hasRemoteStatus)
                RaisePropertyChanged(nameof(RemoteStatus));
            if (prevFresh != HasFreshRemoteStatus)
                RaisePropertyChanged(nameof(HasFreshRemoteStatus));
            if (prevCount != ActiveRemoteSessionCount)
                RaisePropertyChanged(nameof(ActiveRemoteSessionCount));
            if (!string.Equals(prevUsageText, RemoteUsageText, StringComparison.Ordinal))
                RaisePropertyChanged(nameof(RemoteUsageText));
            if (!string.Equals(prevUsageColor, RemoteUsageColor, StringComparison.Ordinal))
                RaisePropertyChanged(nameof(RemoteUsageColor));
            if (!string.Equals(prevUsageHint, RemoteUsageHint, StringComparison.Ordinal))
                RaisePropertyChanged(nameof(RemoteUsageHint));
            if (!string.Equals(prevConnHint, ConnectionStatusHint, StringComparison.Ordinal))
                RaisePropertyChanged(nameof(ConnectionStatusHint));
        }
        public System.Windows.Visibility ConnectionStatusVisibility => Server is ProtocolBaseWithAddressPort
            ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;

        internal void SetConnectionStatus(bool? online, string hint, params object[] hintArguments)
        {
            var prevText = _connectionStatusText;
            var prevColor = _connectionStatusColor;
            var statusChanged = _connectionOnline != online;
            var hintChanged = !string.Equals(_connectionStatusHint, hint, StringComparison.Ordinal)
                || !HintArgumentsEqual(_connectionHintArguments, hintArguments);
            _connectionOnline = online;
            _connectionStatusText = online == true
                ? "Shell.Online"
                : online == false ? "Shell.Unreachable" : "Shell.Checking";
            _connectionStatusColor = online == true ? "#34D399" : online == false ? "#9CA3AF" : "#FBBF24";
            _connectionStatusHint = hint;
            _connectionHintArguments = hintArguments;
            if (statusChanged) RaisePropertyChanged(nameof(ConnectionStatusOrder));
            if (statusChanged || !string.Equals(prevText, _connectionStatusText, StringComparison.Ordinal))
            {
                RaisePropertyChanged(nameof(ConnectionStatusText));
                RaisePropertyChanged(nameof(CardConnectionStatusText));
            }
            if (statusChanged || !string.Equals(prevColor, _connectionStatusColor, StringComparison.Ordinal))
            {
                RaisePropertyChanged(nameof(ConnectionStatusColor));
                RaisePropertyChanged(nameof(CardConnectionStatusColor));
            }
            if (hintChanged) RaisePropertyChanged(nameof(ConnectionStatusHint));
        }

        private static bool HintArgumentsEqual(object[]? left, object[]? right)
        {
            if (ReferenceEquals(left, right)) return true;
            if (left == null || right == null || left.Length != right.Length) return false;
            for (var i = 0; i < left.Length; i++)
                if (!Equals(left[i], right[i])) return false;
            return true;
        }

        internal void RefreshLanguage()
        {
            NotifyReachability();
            NotifyRemoteUsage();
        }

        private void NotifyReachability()
        {
            RaisePropertyChanged(nameof(ConnectionStatusText));
            RaisePropertyChanged(nameof(ConnectionStatusColor));
            RaisePropertyChanged(nameof(CardConnectionStatusColor));
            RaisePropertyChanged(nameof(CardConnectionStatusText));
            RaisePropertyChanged(nameof(ConnectionStatusHint));
            RaisePropertyChanged(nameof(ConnectionStatusVisibility));
        }

        private void NotifyRemoteUsage()
        {
            RaisePropertyChanged(nameof(RemoteStatus));
            RaisePropertyChanged(nameof(RemoteUsageText));
            RaisePropertyChanged(nameof(RemoteUsageColor));
            RaisePropertyChanged(nameof(RemoteUsageHint));
            RaisePropertyChanged(nameof(RemoteUsageVisibility));
            RaisePropertyChanged(nameof(ActiveRemoteSessionCount));
            RaisePropertyChanged(nameof(HasFreshRemoteStatus));
        }

        public ProtocolBase Server
        {
            get => _server;
            set
            {
                if (_server != value)
                {
                    _server = value;
                    _remoteStatus = null;
                    SetRemoteSessionStatus(null);
                    SetConnectionStatus(null, "Shell.CheckingHint");
                    _server.Tags = _server.Tags.Select(x => x.ToLower()).ToList();

                    if (ConverterNoteToVisibility.IsVisible(_server.Note))
                    {
                        Execute.OnUIThreadSync(() =>
                        {
                            HoverNoteDisplayControl = new NoteIcon(_server);
                        });
                    }
                    LastConnectTime = LocalityConnectRecorder.ConnectTimeGet(_server);
                    TagString = string.Join(" ", _server.Tags.Select(x => "#" + x));
                    RaisePropertyChanged(nameof(TagString));
                    ReLoadTags();
                    RaisePropertyChanged(nameof(Id));
                    RaisePropertyChanged(nameof(DisplayName));
                    RaisePropertyChanged(nameof(SubTitle));
                    RaisePropertyChanged(nameof(ProtocolDisplayNameInShort));
                    IsViewable = IsEditable = _server.DataSource?.IsWritable == true;
                    RaisePropertyChanged(nameof(DataSource));
                    RaisePropertyChanged(nameof(IsViewable));
                    RaisePropertyChanged(nameof(IsEditable));
                    LauncherMainTitleViewModel = null;
                    LauncherSubTitleViewModel = null;
                }
                RaisePropertyChanged();
            }
        }

        public ProtocolBaseViewModel(ProtocolBase psb)
        {
            Server = psb;
            _server = psb;
            
            // Initialize CustomOrder
            CustomOrder = LocalityListViewService.Settings.ServerCustomOrder.GetValueOrDefault(psb.Id, 0);

            if (ConverterNoteToVisibility.IsVisible(Server.Note))
            {
                Execute.OnUIThreadSync(() =>
                {
                    HoverNoteDisplayControl = new NoteIcon(this.Server);
                });
            }
        }

        private ServerTitleViewModel? _launcherMainTitleViewModel;
        public ServerTitleViewModel? LauncherMainTitleViewModel
        {
            get => _launcherMainTitleViewModel ??= new ServerTitleViewModel(Server.DisplayName);
            private set => SetAndNotifyIfChanged(ref _launcherMainTitleViewModel, value);
        }


        private ServerTitleViewModel? _launcherSubTitleViewModel = null;
        public ServerTitleViewModel? LauncherSubTitleViewModel
        {
            get => _launcherSubTitleViewModel ??= new ServerTitleViewModel(Server.SubTitle);
            private set => SetAndNotifyIfChanged(ref _launcherSubTitleViewModel, value);
        }

        private NoteIcon? _hoverNoteDisplayControl = null;
        public NoteIcon? HoverNoteDisplayControl
        {
            get => _hoverNoteDisplayControl;
            set => SetAndNotifyIfChanged(ref _hoverNoteDisplayControl, value);
        }

        private bool _isSelected = false;
        /// <summary>
        /// is selected in list of MainWindow?
        /// </summary>
        public bool IsSelected
        {
            get => _isSelected;
            set => SetAndNotifyIfChanged(ref _isSelected, value);
        }


        private bool _isVisible = true;
        public bool IsVisible
        {
            get => _isVisible;
            private set => SetAndNotifyIfChanged(ref _isVisible, value);
        }

        public virtual void SetIsVisible(bool isVisible)
        {
            IsVisible = isVisible;
        }

        private DateTime _lastConnectTime = DateTime.MinValue;
        public DateTime LastConnectTime
        {
            get => _lastConnectTime;
            set => SetAndNotifyIfChanged(ref _lastConnectTime, value);
        }

        private List<ProtocolAction>? _actions;

        public List<ProtocolAction>? Actions
        {
            get => _actions;
            set => SetAndNotifyIfChanged(ref _actions, value);
        }

        public void ClearActions()
        {
            Actions = null;
        }
        public void BuildActions()
        {
            Actions = this.GetActions();
        }


        #region CMD
        private RelayCommand? _cmdShowDeviceDetails;
        public RelayCommand CmdShowDeviceDetails => _cmdShowDeviceDetails ??= new RelayCommand(_ =>
        {
            if (IoC.Get<MainWindowViewModel>().View is MainWindowView main) main.ShowDeviceDetails(this);
        });
        private RelayCommand? _cmdManageRemoteSessions;
        public RelayCommand CmdManageRemoteSessions => _cmdManageRemoteSessions ??= new RelayCommand(_ =>
        {
            if (Server is ProtocolBaseWithAddressPort endpoint)
                new RemoteSessionsWindow(endpoint.Address, Server.DisplayName).Show();
        });

        private RelayCommand? _cmdConnServer;
        public RelayCommand? CmdConnServer
        {
            get
            {
                return _cmdConnServer ??= new RelayCommand(o =>
                {
                    GlobalEventHelper.OnRequestServerConnect?.Invoke(Server, fromView: nameof(MainWindowView));
                });
            }
        }

        private RelayCommand? _cmdEditServer;
        public RelayCommand CmdEditServer
        {
            get
            {
                return _cmdEditServer ??= new RelayCommand((o) =>
                {
                    GlobalEventHelper.OnRequestGoToServerEditPage?.Invoke(server: Server, showAnimation: true);
                });
            }
        }

        #endregion CMD
    }

    public class ProtocolBaseViewModelDummy : ProtocolBaseViewModel
    {
        public ProtocolBaseViewModelDummy(DataSourceBase source) : base(new Dummy() { DataSource = source })
        {
            base.SetIsVisible(false);
        }

        public override void SetIsVisible(bool isVisible)
        {
            base.SetIsVisible(false);
        }
    }
}
