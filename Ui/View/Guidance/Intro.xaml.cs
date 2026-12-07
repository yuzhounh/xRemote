using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Resources;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using _1RM.Model;

namespace _1RM.View.Guidance
{
    /// <summary>
    /// Intro.xaml interaction logic
    /// </summary>
    public partial class Intro : UserControl
    {
        private bool _loadedOnce;

        public Intro()
        {
            InitializeComponent();
            Loaded += Intro_Loaded;
            Unloaded += Intro_Unloaded;
        }

        private void Intro_Loaded(object sender, RoutedEventArgs e)
        {
            ApplyProductBranding();
            LoadBrandImages();
            if (_loadedOnce) return;
            _loadedOnce = true;
            GlobalEventHelper.OnLanguageChanged += ApplyProductBranding;
        }

        private void Intro_Unloaded(object sender, RoutedEventArgs e)
        {
            if (!_loadedOnce) return;
            _loadedOnce = false;
            GlobalEventHelper.OnLanguageChanged -= ApplyProductBranding;
        }

        /// <summary>
        /// the welcome text follows the upstream guidance_introduce text containing the upstream brand name "1Remote".
        /// here, replace uniformly at the display layer with this product's display name (xRemote), no need to change resource files per language.
        /// </summary>
        private void ApplyProductBranding()
        {
            if (IntroText == null)
                return;
            if (TryFindResource("guidance_introduce") is string raw && !string.IsNullOrEmpty(raw))
            {
                IntroText.Text = raw.Replace("1Remote", Assert.APP_DISPLAY_NAME);
            }
        }

        /// <summary>
        /// Read the image directly from the embedded assembly resource, bypassing pack URI  parsing.
        /// When the main assembly is loaded by a standalone launcher,pack://application  site assembly may not be this assembly,
        /// would cause image resource parsing to fail (blank welcome-page image), so an embedded resource stream is used here for stable display.
        /// </summary>
        private void LoadBrandImages()
        {
            SetImageFromResource(LogoImage, "resources/image/logo/logo64.png");
            SetImageFromResource(LauncherImage, "view/guidance/resources/launcher_main1.png");
            SetImageFromResource(DemoImage, "view/guidance/resources/demo.png");
        }

        private static void SetImageFromResource(Image? image, string resourceKey)
        {
            if (image == null)
                return;
            try
            {
                var assembly = typeof(Intro).Assembly;
                using var container = assembly.GetManifestResourceStream(assembly.GetName().Name + ".g.resources");
                if (container == null)
                    return;
                using var reader = new ResourceReader(container);
                foreach (DictionaryEntry entry in reader)
                {
                    if (!(entry.Key is string key) || !string.Equals(key, resourceKey, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (entry.Value is Stream imageStream)
                    {
                        var bitmap = new BitmapImage();
                        bitmap.BeginInit();
                        bitmap.CacheOption = BitmapCacheOption.OnLoad;
                        bitmap.StreamSource = imageStream;
                        bitmap.EndInit();
                        bitmap.Freeze();
                        image.Source = bitmap;
                    }
                    return;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Intro] load image '{resourceKey}' failed: {ex.Message}");
            }
        }
    }
}
