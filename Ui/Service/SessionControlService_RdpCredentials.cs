using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using _1RM.Model.Protocol;
using _1RM.Model.Protocol.Base;
using _1RM.Utils;
using _1RM.View.Editor;
using _1RM.View.Utils;
using Newtonsoft.Json;
using Shawn.Utils.Wpf;
using Shawn.Utils.Wpf.Controls;
using Stylet;

namespace _1RM.Service;

public partial class SessionControlService
{
    private void RememberRdpPasswordAfterLogin(RDP connection, ProtocolBase profile, string password)
    {
        connection.SavePasswordAfterLogin = () =>
        {
            try
            {
                LocalRdpPasswordStore.Remember(connection, password);
                var current = _appData.GetItemById(profile.DataSource?.DataSourceName ?? "", profile.Id)?.Server ?? profile;
                var configured = (RDP)current.Clone();
                configured.UserName = connection.UserName;
                configured.AskPasswordWhenConnect = false;
                var saved = _appData.UpdateServer(configured);
                if (!saved.IsSuccess) MessageBoxHelper.Warning(UiText.Get("Shell.PasswordProfile"));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or JsonException)
            {
                MessageBoxHelper.Warning(UiText.Get("Shell.PasswordLocal"));
            }
        };
    }

    internal async Task<bool> RequestRdpCredentialsAsync(RDP connection, CancellationToken cancellation)
    {
        if (_automaticWorkspaceConnections.TryRemove(connection, out _)) return false;
        var profile = _appData.GetItemById(connection.DataSource?.DataSourceName ?? "", connection.Id)?.Server;
        var dialog = new PasswordPopupDialogViewModel(false, profile != null && !connection.IsTmpSession())
        {
            Title = $"{UiText.Get("Remote.InvalidCredentials")} — {connection.DisplayName} ({connection.Address}:{connection.Port})",
            UserName = connection.UserName
        };
        if (dialog.CanRememberInfo) dialog.IsRememberInfo = true;
        connection.SavePasswordAfterLogin = null;
        connection.Password = "";
        try
        {
            cancellation.ThrowIfCancellationRequested();
            Execute.OnUIThreadSync(() => MaskLayerController.ShowWindowWithMask(dialog));
            using var registration = cancellation.Register(() => Execute.OnUIThread(() => dialog.RequestClose(false)));
            if (await dialog.WaitDialogResult() != true || cancellation.IsCancellationRequested) return false;
            connection.UserName = dialog.UserName;
            connection.Password = dialog.Password;
            connection.UsePrivateKeyForConnect = false;
            connection.PrivateKey = "";
            if (profile != null && dialog.IsRememberInfo && !string.IsNullOrEmpty(dialog.Password))
                RememberRdpPasswordAfterLogin(connection, profile, dialog.Password);
            return true;
        }
        finally
        {
            dialog.Password = "";
            dialog.PrivateKey = "";
        }
    }
}
