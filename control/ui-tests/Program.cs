using System.Reflection;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

internal static class Program
{
    [STAThread] static void Main(string[] args)
    {
        string bin = Path.GetFullPath(args[0]);
        AssemblyLoadContext.Default.Resolving += (_, name) => File.Exists(Path.Combine(bin, name.Name + ".dll"))
            ? AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(bin, name.Name + ".dll")) : null;
        var assembly = Assembly.LoadFrom(Path.Combine(bin, "1Remote.dll"));
        var app = new Application();
        foreach (var uri in new[] { "/Shawn.Utils.WpfResources;component/Converter/Converter.xaml", "/Shawn.Utils.WpfResources;component/Theme/Basic/Default.xaml",
            "/Shawn.Utils.WpfResources;component/Theme/DefaultTheme.xaml", "/1Remote;component/Resources/Converter/Converter.xaml", "/1Remote;component/Resources/Icons/SVG.xaml",
            "/1Remote;component/Resources/Theme/SettingsTextFallback.xaml", "/1Remote;component/Resources/Languages/en-us.xaml", "/1Remote;component/Resources/Languages/zh-cn.xaml",
            "/1Remote;component/Resources/Theme/DeviceUi.xaml" })
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(uri, UriKind.Relative) });
        int passed = 0;
        void Check(bool value, string label) { if (!value) throw new Exception(label); Console.WriteLine("PASS: " + label); passed++; }
        var parseRelease = assembly.GetType("_1RM.Service.XRemoteUpdateService")!.GetMethod("ParseRelease")!;
        var updateVersionType = parseRelease.GetParameters()[1].ParameterType;
        object Version(uint major, uint minor, uint patch, uint revision) =>
            Activator.CreateInstance(updateVersionType, major, minor, patch, revision, "")!;
        object CheckTag(string tag, object installed) =>
            parseRelease.Invoke(null, new[] { JsonSerializer.Serialize(new { tag_name = tag }), installed })!;
        var newRelease = CheckTag("v2.0.0", Version(1, 3, 0, 24));
        var previousRelease = CheckTag("v1.3.0-r24", Version(2, 0, 0, 0));
        var resultType = newRelease.GetType();
        Check((bool)resultType.GetField("NewerPublished")!.GetValue(newRelease)!
            && (string)resultType.GetField("NewerVersion")!.GetValue(newRelease)! == "2.0.0"
            && !(bool)resultType.GetField("NewerPublished")!.GetValue(previousRelease)!,
            "desktop recognizes the new release number and ignores an older revision release");
        var configType = assembly.GetType("_1RM.Utils.RdpFile.RdpConfig")!;
        var config = Activator.CreateInstance(configType, "fixture", "127.0.0.1", "", "", "AutoReconnection enabled:i:1\nautoreconnection enabled:i:1")!;
        configType.GetProperty("ForceDisableAutoReconnect")!.SetValue(config, true);
        var lines = config.ToString()!.Split('\n').Select(s => s.Trim()).Where(s => s.StartsWith("autoreconnection enabled:i:", StringComparison.OrdinalIgnoreCase)).ToArray();
        Check(lines.SequenceEqual(new[] { "autoreconnection enabled:i:0" }), "managed .rdp file cannot re-enable reconnect through additional settings");

        var vmType = assembly.GetType("_1RM.View.ProtocolBaseViewModel")!;
        var vm = RuntimeHelpers.GetUninitializedObject(vmType);
        var rdp = Activator.CreateInstance(assembly.GetType("_1RM.Model.Protocol.RDP")!)!;
        vmType.GetField("_server", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(vm, rdp);
        var setRemote = vmType.GetMethod("SetRemoteSessionStatus", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var setNetwork = vmType.GetMethod("SetConnectionStatus", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var statusType = setRemote.GetParameters()[0].ParameterType;
        object Snapshot(string sessions) => JsonSerializer.Deserialize("{\"machine\":\"fixture\",\"observedAt\":\"" +
            DateTimeOffset.UtcNow.ToString("O") + "\",\"consoleId\":1,\"privacyMode\":\"lock\",\"displayStatus\":\"fixture\",\"sessions\":" + sessions + "}",
            statusType, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        void Set(object? snapshot) { setRemote.Invoke(vm, new[] { snapshot }); setNetwork.Invoke(vm, new object?[] { true, "fixture", Array.Empty<object>() }); }
        Set(null);
        Check((string)vmType.GetProperty("ConnectionStatusText")!.GetValue(vm)! == (string)app.FindResource("Shell.Online")
            && (string)vmType.GetProperty("CardConnectionStatusText")!.GetValue(vm)! == (string)app.FindResource("Shell.Online")
            && (string)vmType.GetProperty("ConnectionStatusColor")!.GetValue(vm)! == "#34D399", "reachable device stays green and online when remote-use information is unknown");
        Check(((string)vmType.GetProperty("ConnectionStatusHint")!.GetValue(vm)!).Contains((string)app.FindResource("Shell.UnknownDetail")), "unavailable remote-use information is explained separately");
        setNetwork.Invoke(vm, new object?[] { null, "fixture", Array.Empty<object>() });
        Check((string)vmType.GetProperty("ConnectionStatusText")!.GetValue(vm)! == (string)app.FindResource("Shell.Checking")
            && (string)vmType.GetProperty("ConnectionStatusColor")!.GetValue(vm)! == "#FBBF24", "unknown reachability is yellow while checking");
        Set(Snapshot("[]"));
        Check((string)vmType.GetProperty("ConnectionStatusText")!.GetValue(vm)! == (string)app.FindResource("Shell.Online"), "verified device without active remote use remains online");
        Set(Snapshot("[{\"session\":{\"id\":2,\"user\":\"fixture\",\"client\":\"office\",\"protocol\":2,\"state\":0,\"locked\":false,\"logonTime\":100,\"connectTime\":200},\"ticket\":\"fixture\"}]"));
        Check((string)vmType.GetProperty("ConnectionStatusText")!.GetValue(vm)! == (string)app.FindResource("Shell.Online")
            && (int?)vmType.GetProperty("ActiveRemoteSessionCount")!.GetValue(vm) == 1, "active session is reported without changing port status");
        setNetwork.Invoke(vm, new object?[] { false, "fixture", Array.Empty<object>() });
        Check((string)vmType.GetProperty("ConnectionStatusText")!.GetValue(vm)! == (string)app.FindResource("Shell.Unreachable")
            && (string)vmType.GetProperty("CardConnectionStatusColor")!.GetValue(vm)! == "#F87171", "unreachable RDP is not disguised by known remote-use information");
        Set(null);
        var pastSummary = ((string)app.FindResource("Shell.PreviousSessionSummary")).Split('{')[0];
        var hint = (string)vmType.GetProperty("ConnectionStatusHint")!.GetValue(vm)!;
        Check(hint.Contains(pastSummary) && hint.Contains("fixture ·") &&
            (int?)vmType.GetProperty("ActiveRemoteSessionCount")!.GetValue(vm) == null,
            "a failed control refresh labels cached sessions as previous and leaves current use unknown");

        foreach (string type in new[] { "_1RM.Controls.ServerCardItem", "_1RM.Controls.ServerLineItem" })
        {
            var item = (UserControl)Activator.CreateInstance(assembly.GetType(type)!)!;
            item.DataContext = vm; item.Measure(new Size(800, 160)); item.Arrange(new Rect(0, 0, 800, 160)); item.UpdateLayout();
            if (type.EndsWith("ServerLineItem"))
            {
                var statusBorder = Descendants(item).OfType<Border>().Single(b =>
                    BindingOperations.GetBinding(b, FrameworkElement.ToolTipProperty)?.Path?.Path == "ConnectionStatusHint");
                Check(statusBorder.MinHeight >= 40, type + " binds the endpoint and session tooltip to its status row");
                var text = Descendants(statusBorder).OfType<TextBlock>().Single(t => BindingOperations.GetBinding(t, TextBlock.TextProperty)?.Path?.Path == "ConnectionStatusText");
                var dot = Descendants(statusBorder).OfType<System.Windows.Shapes.Ellipse>().Single();
                double center = text.TranslatePoint(new Point(0, text.ActualHeight / 2), item).Y;
                double dotCenter = dot.TranslatePoint(new Point(0, dot.ActualHeight / 2), item).Y;
                var name = Descendants(item).OfType<TextBlock>().Single(t => BindingOperations.GetBinding(t, TextBlock.TextProperty)?.Path?.Path == "Server.DisplayName");
                double nameCenter = name.TranslatePoint(new Point(0, name.ActualHeight / 2), item).Y;
                var protocol = Descendants(item).OfType<TextBlock>().Single(t => BindingOperations.GetBinding(t, TextBlock.TextProperty)?.Path?.Path == "Server.ProtocolDisplayName");
                var icon = Descendants(item).OfType<Image>().Single(i =>
                    BindingOperations.GetBinding(i, Image.SourceProperty)?.Path?.Path == "Server.IconImg");
                Check(Math.Abs(text.ActualHeight - text.DesiredSize.Height) < 0.1
                    && Math.Abs(center - dotCenter) < 0.1 && Math.Abs(center - nameCenter) < 0.1
                    && Math.Abs(center - protocol.TranslatePoint(new Point(0, protocol.ActualHeight / 2), item).Y) < 0.1
                    && Math.Abs(center - icon.TranslatePoint(new Point(0, icon.ActualHeight / 2), item).Y) < 0.1,
                    "status text, dot, device icon, name and protocol share vertical center without stretched text");
            }
            else
            {
                var action = Descendants(item).OfType<Button>().Single(b =>
                    BindingOperations.GetBinding(b, Button.CommandProperty)?.Path?.Path == "CmdManageRemoteSessions");
                Check(action.Command != null && action.MinHeight >= 40, type + " has bound session action and touch target");
            }
        }
        var windowType = assembly.GetType("_1RM.View.RemoteSessionsWindow")!;
        var displayText = windowType.GetMethod("DisplayStatusText", BindingFlags.NonPublic | BindingFlags.Static)!;
        Check((string)displayText.Invoke(null, new object[] { "locked" })! == (string)app.FindResource("Remote.DisplayLocked")
            && (string)displayText.Invoke(null, new object[] { "blanked" })! == (string)app.FindResource("Remote.DisplayBlanked")
            && (string)displayText.Invoke(null, new object[] { "blank_unavailable" })! == (string)app.FindResource("Remote.DisplayUnavailable")
            && (string)displayText.Invoke(null, new object[] { "System lock screen" })! == (string)app.FindResource("Remote.DisplayLocked"),
            "display status codes and legacy English strings both map to localized text");

        var matchTarget = windowType.GetMethod("MatchDisconnectTarget", BindingFlags.NonPublic | BindingFlags.Static)!;
        var initialSnap = Snapshot("[{\"session\":{\"id\":2,\"user\":\"PC\\\\u\",\"client\":\"office\",\"protocol\":2,\"state\":0,\"locked\":false,\"logonTime\":100,\"connectTime\":200},\"ticket\":null}]");
        var freshSnap = Snapshot("[{\"session\":{\"id\":2,\"user\":\"PC\\\\u\",\"client\":\"office\",\"protocol\":2,\"state\":0,\"locked\":false,\"logonTime\":100,\"connectTime\":200},\"ticket\":\"fresh-ticket\"}]");
        var changedSnap = Snapshot("[{\"session\":{\"id\":2,\"user\":\"PC\\\\u\",\"client\":\"other\",\"protocol\":2,\"state\":0,\"locked\":false,\"logonTime\":100,\"connectTime\":200},\"ticket\":\"other-ticket\"}]");
        var initialRow = ((System.Collections.IEnumerable)statusType.GetProperty("Sessions")!.GetValue(initialSnap)!).Cast<object>().Single();
        var initialSession = initialRow.GetType().GetProperty("Session")!.GetValue(initialRow)!;
        var matched = matchTarget.Invoke(null, new[] { freshSnap, initialSession });
        Check(matched != null && (string?)matched.GetType().GetProperty("Ticket")!.GetValue(matched) == "fresh-ticket"
            && matchTarget.Invoke(null, new[] { changedSnap, initialSession }) == null,
            "disconnect re-fetches and matches the exact session identity before issuing disconnect");

        var expiredJson = "{\"machine\":\"fixture\",\"observedAt\":\"" + DateTimeOffset.UtcNow.ToString("O")
            + "\",\"consoleId\":1,\"privacyMode\":\"lock\",\"displayStatus\":\"locked\",\"sessions\":[],\"certificateNotAfter\":\""
            + DateTimeOffset.UtcNow.AddDays(-2).ToString("O") + "\"}";
        var expiredSnap = JsonSerializer.Deserialize(expiredJson, statusType, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Set(expiredSnap);
        Check(((string)vmType.GetProperty("RemoteUsageText")!.GetValue(vm)!).Contains((string)app.FindResource("Remote.CertificateExpiredShort"))
            && (string)vmType.GetProperty("RemoteUsageColor")!.GetValue(vm)! == "#F87171"
            && ((string)vmType.GetProperty("RemoteUsageHint")!.GetValue(vm)!).Contains(((string)app.FindResource("Remote.CertificateExpired")).Split('{')[0]),
            "expired pinned certificate surfaces warning in list usage text, color and tooltip");

        var notified = new List<string?>();
        ((System.ComponentModel.INotifyPropertyChanged)vm).PropertyChanged += (_, args) => notified.Add(args.PropertyName);
        setNetwork.Invoke(vm, new object?[] { true, "fixture", Array.Empty<object>() });
        Check(notified.Count == 0, "unchanged reachability status emits zero redundant property notifications");

        var window = (Window)Activator.CreateInstance(windowType, "127.0.0.1", "fixture")!;
        Check(window.Content is DockPanel, "session management window constructs without opening or connecting"); window.Close();
        Console.WriteLine($"{passed} UI/config checks passed; no windows shown; no remote connection opened.");
        app.Shutdown();
    }
    static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i); yield return child;
            foreach (var nested in Descendants(child)) yield return nested;
        }
    }
}
