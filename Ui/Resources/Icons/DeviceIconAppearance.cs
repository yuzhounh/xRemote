using System;
using System.Collections.Generic;
using System.IO;
using System.Resources;
using System.Windows.Media.Imaging;
using Shawn.Utils.Wpf.Image;

namespace _1RM.Resources.Icons
{
    // Upgrade only the two original device icons; retain stored/custom icons and connection data.
    internal static class DeviceIconAppearance
    {
        private static readonly ResourceManager Resources = new(
            typeof(DeviceIconAppearance).Assembly.GetName().Name + ".g", typeof(DeviceIconAppearance).Assembly);

        private static readonly Lazy<Dictionary<string, bool>> Originals = new(() =>
        {
            var originals = new Dictionary<string, bool>(StringComparer.Ordinal);
            foreach (var entry in new[] { ("000_OfficePC", false), ("004_Laptop", true) })
            {
                using var stream = OpenResource(entry.Item1);
                if (stream == null) continue;
                using var bytes = new System.IO.MemoryStream();
                stream.CopyTo(bytes);
                originals[Convert.ToBase64String(bytes.ToArray())] = entry.Item2;
                bytes.Position = 0;
                var bitmap = BitmapFrame.Create(bytes, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                using var drawing = bitmap.ToBitmap();
                originals[drawing.ToBitmapSource().ToBase64()] = entry.Item2;
            }
            return originals;
        });

        private static readonly Dictionary<string, BitmapSource> Images = new();

        private static Stream? OpenResource(string name) => Resources.GetStream(
            "resources/icons/000_device/" + name.ToLowerInvariant() + ".png");

        internal static BitmapSource? Get(string original, string name)
        {
            if (!Originals.Value.TryGetValue(original, out var laptop)) return null;
            string resource;
            if (laptop)
            {
                resource = name.Contains("MacBook", StringComparison.OrdinalIgnoreCase) ? "005_Laptop_Coral"
                    : name.Contains("Ubuntu", StringComparison.OrdinalIgnoreCase) ? "006_Laptop_Amber"
                    : name.Contains("X1", StringComparison.OrdinalIgnoreCase) ? "008_Laptop_Purple"
                    : "007_Laptop_Teal";
            }
            else
            {
                if (!name.Contains("LENOVO", StringComparison.OrdinalIgnoreCase)) return null;
                resource = "009_OfficePC_Teal";
            }
            lock (Images)
            {
                if (!Images.TryGetValue(resource, out var image))
                {
                    using var stream = OpenResource(resource);
                    if (stream == null) return null;
                    image = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    image.Freeze();
                    Images.Add(resource, image);
                }
                return image;
            }
        }
    }
}
