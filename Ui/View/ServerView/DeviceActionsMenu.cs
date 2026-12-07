using System.Linq;
using System.Windows;
using System.Windows.Controls;
using _1RM.Model;
using _1RM.Service;

namespace _1RM.View.ServerView;

// Device list/card menus share actions; launcher and session-tab menus keep their own presentation.
internal static class DeviceActionsMenu
{
    public static void Populate(ContextMenu menu, ProtocolBaseViewModel? model)
    {
        menu.Items.Clear();
        if (model == null) return;
        var actions = model.Server.GetActions(forDeviceMenu: true);

        void Add(ProtocolActionKind kind, string? labelKey = null)
        {
            var action = actions.FirstOrDefault(item => item.Kind == kind);
            if (action != null) menu.Items.Add(CreateItem(action, labelKey));
        }

        Add(ProtocolActionKind.Edit, "DeviceMenu.Edit");
        Add(ProtocolActionKind.Duplicate, "DeviceMenu.Duplicate");
        if (menu.Items.Count > 0) menu.Items.Add(new Separator());

        var connections = actions.Where(item => item.Kind is ProtocolActionKind.NewWindow or ProtocolActionKind.Connect).ToArray();
        if (connections.Length > 0)
        {
            var submenu = CreateHeader("DeviceMenu.ConnectionMethods");
            foreach (var action in connections)
                submenu.Items.Add(CreateItem(action, action.Kind == ProtocolActionKind.NewWindow ? "DeviceMenu.NewWindow" : null));
            menu.Items.Add(submenu);
        }

        Add(ProtocolActionKind.Sftp);
        Add(ProtocolActionKind.Shortcut);
        Add(ProtocolActionKind.ExportRdp, "DeviceMenu.ExportRdp");
        if (actions.Any(item => item.Kind == ProtocolActionKind.Delete))
        {
            menu.Items.Add(new Separator());
            Add(ProtocolActionKind.Delete, "DeviceMenu.Delete");
        }
    }

    private static MenuItem CreateHeader(string labelKey)
    {
        var item = new MenuItem();
        item.SetResourceReference(FrameworkElement.StyleProperty, "DeviceActionMenuItemStyle");
        UiText.Bind(item, HeaderedItemsControl.HeaderProperty, labelKey);
        return item;
    }

    private static MenuItem CreateItem(ProtocolAction action, string? labelKey)
    {
        var item = new MenuItem();
        item.SetResourceReference(FrameworkElement.StyleProperty, "DeviceActionMenuItemStyle");
        // A text header preserves the destructive color in the existing menu's hover template.
        var header = new TextBlock();
        if (labelKey == null) UiText.BindComputed(header, TextBlock.TextProperty, () => action.ActionName);
        else UiText.Bind(header, TextBlock.TextProperty, labelKey);
        if (action.Kind == ProtocolActionKind.Delete)
            header.SetResourceReference(TextBlock.ForegroundProperty, "DeviceMenuDestructiveBrush");
        item.Header = header;
        item.Click += (_, e) => { e.Handled = true; action.Run(); };
        return item;
    }
}
