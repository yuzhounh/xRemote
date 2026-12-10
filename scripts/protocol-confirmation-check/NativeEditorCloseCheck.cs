using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

internal static class NativeEditorCloseCheck
{
    internal static void Run(Assembly asm, Application app)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(app.Dispatcher));
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var type = asm.GetType("_1RM.View.Editor.ServerEditorWindowView")!;
        var save = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ctor = type.GetConstructor(flags, null,
            new[] { typeof(FrameworkElement), typeof(bool), typeof(Func<Task<bool>>), typeof(Func<bool>) }, null)!;
        var window = (Window)ctor.Invoke(new object[] { new Grid(), true,
            (Func<Task<bool>>)(() => save.Task), (Func<bool>)(() => false) });
        window.ShowActivated = false;
        window.ShowInTaskbar = true;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -32000; window.Top = -32000;
        window.Show(); // Exercise native Closing on a realized window without taking focus.
        var caption = type.GetField("_nativeTitleBar", flags)!.GetValue(window)!;
        if (!(bool)caption.GetType().GetProperty("UsesTallNativeTitleBar", flags)!.GetValue(caption)!)
            throw new Exception("Native caption did not initialize: " + caption.GetType().GetProperty("InitializationError", flags)!.GetValue(caption));
        bool closed = false;
        window.Closed += (_, _) => closed = true;
        var close = (Task<bool>)type.GetMethod("RequestCloseAsync", flags)!.Invoke(window, null)!;
        if (close.IsCompleted) throw new Exception("Close did not await save");
        save.SetResult(true);
        var frame = new DispatcherFrame();
        var deadline = DateTime.UtcNow.AddSeconds(3);
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(20), DispatcherPriority.Normal,
            (_, _) => { if (closed || DateTime.UtcNow >= deadline) frame.Continue = false; }, app.Dispatcher);
        Dispatcher.PushFrame(frame);
        timer.Stop();
        if (!closed || !close.IsCompletedSuccessfully || !close.Result || app.Windows.Cast<Window>().Contains(window))
            throw new Exception("Approved asynchronous editor close left its native window open");
        Console.WriteLine("PASS asynchronous save closes the actual native editor window");
    }
}
