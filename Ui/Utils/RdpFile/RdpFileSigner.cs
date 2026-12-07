using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Newtonsoft.Json;
using _1RM.Model.Protocol;
using _1RM.Service;

namespace _1RM.Utils.RdpFile;

internal static class RdpFileSigner
{
    private sealed class SigningSettings
    {
        public string CertificateSha256 { get; set; } = "";
        public string[] ProfileIds { get; set; } = Array.Empty<string>();
    }

    // Explicit local opt-in; do not sign profiles or grant resources implicitly.
    public static void SignIfConfigured(RDP profile, string path)
    {
        var config = Path.Combine(AppPathHelper.Instance.LocalityDirPath, "rdp-signing.json");
        if (!File.Exists(config)) return;
        var settings = JsonConvert.DeserializeObject<SigningSettings>(File.ReadAllText(config))
            ?? throw new InvalidDataException("Invalid RDP signing configuration");
        if (!settings.ProfileIds.Contains(profile.Id, StringComparer.Ordinal)) return;
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly);
        using var sha = SHA256.Create();
        using var certificate = store.Certificates.Cast<X509Certificate2>().SingleOrDefault(c =>
            string.Equals(BitConverter.ToString(sha.ComputeHash(c.RawData)).Replace("-", ""),
                settings.CertificateSha256, StringComparison.OrdinalIgnoreCase));
        if (certificate == null || !certificate.HasPrivateKey || certificate.NotAfter <= DateTime.Now
            || certificate.NotBefore > DateTime.Now)
            throw new InvalidOperationException("The configured xRemote RDP signing certificate is unavailable or expired");

        // Final resource policy takes precedence over profile extras, before signing.
        var overrides = new[] {
            "redirectclipboard:i:1", "redirectdrives:i:0", "drivestoredirect:s:",
            "devicestoredirect:s:", "usbdevicestoredirect:s:", "camerastoredirect:s:",
            "redirectcomports:i:0", "redirectprinters:i:0", "redirectsmartcards:i:0",
            "redirectwebauthn:i:0", "redirectposdevices:i:0", "redirectdirectx:i:0",
            "audiocapturemode:i:0", "audiomode:i:2", "redirectlocation:i:0"
        };
        var keys = overrides.Select(s => s.Substring(0, s.IndexOf(':'))).ToArray();
        var lines = File.ReadAllLines(path).Where(line => !keys.Contains(
            line.Split(':')[0].Trim(), StringComparer.OrdinalIgnoreCase));
        File.WriteAllLines(path, lines.Concat(overrides), Encoding.Unicode);
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "rdpsign.exe")) {
            // /sha256 selects the signature digest; certificate lookup still uses its SHA-1 store ID.
            Arguments = "/sha256 " + certificate.Thumbprint + " /q \"" + path + "\"",
            UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden
        };
        using var signer = Process.Start(start) ?? throw new IOException("Could not start the RDP signer");
        if (!signer.WaitForExit(10000) || signer.ExitCode != 0
            || !File.ReadLines(path).Any(line => line.StartsWith("signature:s:", StringComparison.OrdinalIgnoreCase)))
            throw new IOException("RDP signing failed; the unsigned connection was not launched");
    }
}
