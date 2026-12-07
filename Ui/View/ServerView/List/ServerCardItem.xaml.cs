using System;
using System.Windows;
using System.Windows.Controls;
using _1RM.Controls.NoteDisplay;
using _1RM.Model;
using _1RM.View;
using _1RM.View.ServerView;
using Shawn.Utils;

namespace _1RM.Controls
{
    public partial class ServerCardItem : UserControl
    {
        public static readonly DependencyProperty ProtocolServerViewModelProperty =
            DependencyProperty.Register("ProtocolBaseViewModel", typeof(ProtocolBaseViewModel), typeof(ServerCardItem),
                new PropertyMetadata(null, new PropertyChangedCallback(OnServerDataChanged)));

        private static void OnServerDataChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var value = (ProtocolBaseViewModel)e.NewValue;
            ((ServerCardItem)d).DataContext = value;
            if (value?.HoverNoteDisplayControl != null)
            {
                value.HoverNoteDisplayControl.IsBriefNoteShown = false;
            }
        }

        public ProtocolBaseViewModel? ProtocolBaseViewModel
        {
            get => GetValue(ProtocolServerViewModelProperty) as ProtocolBaseViewModel;
            set => SetValue(ProtocolServerViewModelProperty, value);
        }

        public ServerCardItem()
        {
            InitializeComponent();
        }

        private void DeviceMenu_OnClosed(object sender, RoutedEventArgs e) => PopupCardSettingMenu.Items.Clear();

        private void DeviceMenu_OnOpening(object sender, ContextMenuEventArgs e)
        {
            DeviceActionsMenu.Populate(PopupCardSettingMenu, ProtocolBaseViewModel);
            PopupCardSettingMenu.PlacementTarget = this;
            PopupCardSettingMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
        }

        private void BtnSettingMenu_OnClick(object sender, RoutedEventArgs e)
        {
            DeviceActionsMenu.Populate(PopupCardSettingMenu, ProtocolBaseViewModel);
            PopupCardSettingMenu.PlacementTarget = BtnSettingMenu;
            PopupCardSettingMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            PopupCardSettingMenu.IsOpen = true;
            e.Handled = true;
        }

        private void ItemsCheckBox_OnClick(object sender, RoutedEventArgs e)
        {
            ServerListPageView.ItemsCheckBox_OnClick_Static(sender, e);
        }
    }
}
