using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using _1RM.Service;
using _1RM.View.Utils;

namespace _1RM.View;

internal sealed class MacTransferWindow : DialogWindowBase
{
    private readonly CancellationTokenSource cancellation = new();
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14) };
    private readonly ProgressBar progress = new() { IsIndeterminate = true, Height = 5, Margin = new Thickness(0, 0, 0, 18) };
    private readonly Button action = new() { MinWidth = 80, HorizontalAlignment = HorizontalAlignment.Right };
    private bool busy = true;
    private bool closed;

    internal MacTransferWindow(string? text, MacTransferPlan? files)
    {
        UiText.Bind(this, TitleProperty, "MacTransfer.Title");
        var content = new StackPanel { Margin = new Thickness(22) };
        content.Children.Add(status); content.Children.Add(progress);
        action.SetResourceReference(StyleProperty, "ButtonPrimaryStyle");
        UiText.Bind(action, ContentProperty, "Cancel");
        action.Click += (_, _) => OnDialogClose(); content.Children.Add(action); DialogContent = content;
        status.Text = UiText.Get(files == null ? "MacTransfer.Copying" : "MacTransfer.Preparing");
        Loaded += async (_, _) =>
        {
            try
            {
                if (files == null)
                {
                    await MacTransferService.SendClipboardAsync(text!, cancellation.Token);
                    status.Text = UiText.Get("MacTransfer.ClipboardDone");
                }
                else
                {
                    var observer = new Progress<MacTransferProgress>(value =>
                    {
                        if (busy && !closed && !cancellation.IsCancellationRequested) status.Text = UiText.Get("MacTransfer.FileProgress", value.Current, value.Total, value.FileName);
                    });
                    await MacTransferService.SendFilesAsync(files, observer, cancellation.Token);
                    status.Text = UiText.Get("MacTransfer.FilesDone", files.Files.Count, files.RemoteDirectory);
                }
            }
            catch (OperationCanceledException) { status.Text = UiText.Get(files == null ? "MacTransfer.Cancelled" : "MacTransfer.FilesCancelled"); }
            catch (Exception exception) { status.Text = UiText.Get("MacTransfer.Failed", exception.Message); }
            finally
            {
                busy = false;
                if (closed) cancellation.Dispose();
                else { progress.Visibility = Visibility.Collapsed; UiText.Bind(action, ContentProperty, "Close"); action.IsEnabled = true; }
            }
        };
        Closed += (_, _) => { closed = true; cancellation.Cancel(); if (!busy) cancellation.Dispose(); };
    }

    protected override void OnDialogClose()
    {
        if (!busy) { Close(); return; }
        action.IsEnabled = false; status.Text = UiText.Get("MacTransfer.Cancelling");
        cancellation.Cancel();
    }
}
