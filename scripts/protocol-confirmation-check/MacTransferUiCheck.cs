using System;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;

internal static class MacTransferUiCheck
{
    internal static void Run(Assembly asm, Application app)
    {
        foreach (var language in new[] { "en-us", "zh-cn", "zh-tw" })
        {
            var resources = new ResourceDictionary { Source = new Uri("/1Remote;component/Resources/Languages/" + language + ".xaml", UriKind.Relative) };
            app.Resources.MergedDictionaries.Add(resources);
            var type = asm.GetType("_1RM.View.MacTransferWindow")!;
            var ctor = type.GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single();
            // Do not show/raise Loaded: this verifies the real compiled view without sending any data.
            var window = (Window)ctor.Invoke(new object?[] { "fixture", null });
            var content = (StackPanel)type.GetProperty("DialogContent")!.GetValue(window)!;
            var status = (TextBlock)content.Children[0];
            var button = (Button)content.Children[2];
            if (window.Title != (string)resources["MacTransfer.Title"] || status.Text != (string)resources["MacTransfer.Copying"]
                || button.Style == null || window.ShowInTaskbar)
                throw new Exception("Transfer view resources or bindings failed: " + language);
            window.Close();
            app.Resources.MergedDictionaries.Remove(resources);
            Console.WriteLine("PASS compiled transfer view and bindings: " + language);
        }
    }
}
