using System;
using System.IO;
using System.Linq;
using System.Reflection;

internal static class RdpLocalChecks
{
    public static void Run(Assembly asm)
    {
        var root = Path.GetFullPath(Path.Combine("tmp", "rdp-signing", "production-check"));
        Directory.CreateDirectory(Path.Combine(root, ".locality"));
        var paths = asm.GetType("_1RM.Service.AppPathHelper")!;
        paths.GetProperty("Instance")!.SetValue(null, Activator.CreateInstance(paths, root, root));
        var type = asm.GetType("_1RM.Model.Protocol.RDP")!;
        var rdp = Activator.CreateInstance(type)!;
        void Set(string name, object value) => type.GetProperty(name)!.SetValue(rdp, value);
        Set("Id", "signing-test"); Set("Address", "192.0.2.1");
        var mode = asm.GetType("_1RM.Model.Protocol.ERdpWindowResizeMode")!;
        foreach (var (name, smart) in new[] { ("StretchFullScreen",1), ("FixedFullScreen",0) })
        {
            Set("RdpWindowResizeMode", Enum.Parse(mode, name));
            var output = type.GetMethod("ToRdpConfig")!.Invoke(rdp, null)!;
            if ((int)output.GetType().GetProperty("SmartSizing")!.GetValue(output)! != smart
                || (int)output.GetType().GetProperty("DynamicResolution")!.GetValue(output)! != 0)
                throw new Exception(name + " generated incompatible resize settings");
        }
        var sourceConfig = Path.GetFullPath(Path.Combine("artifacts", "xRemote-daily", ".locality", "rdp-signing.json"));
        var certificateHash = System.Text.Json.JsonDocument.Parse(File.ReadAllText(sourceConfig)).RootElement.GetProperty("CertificateSha256").GetString();
        File.WriteAllText(Path.Combine(root, ".locality", "rdp-signing.json"),
            System.Text.Json.JsonSerializer.Serialize(new { CertificateSha256=certificateHash, ProfileIds=new[]{"signing-test"} }));
        var signer = asm.GetType("_1RM.Utils.RdpFile.RdpFileSigner")!.GetMethod("SignIfConfigured")!;
        var path = Path.Combine(root, "production.rdp");
        var input = "full address:s:192.0.2.1\r\nremoteapplicationmode:i:0\r\nredirectclipboard:i:0\r\nredirectdrives:i:1\r\nredirectwebauthn:i:1\r\ndevicestoredirect:s:*\r\ncamerastoredirect:s:*\r\n";
        File.WriteAllText(path,input);
        Set("Id", "not-opted-in"); signer.Invoke(null, new[]{rdp,path});
        if(File.ReadAllText(path)!=input) throw new Exception("Unsigned profile was modified");
        Set("Id", "signing-test"); signer.Invoke(null, new[]{rdp,path});
        var lines = File.ReadAllLines(path);
        foreach(var line in new[]{"redirectclipboard:i:1","redirectdrives:i:0","redirectwebauthn:i:0","devicestoredirect:s:","camerastoredirect:s:"})
            if(!lines.Contains(line)) throw new Exception("Missing resource policy: "+line);
        if(lines.Any(l=>l=="redirectdrives:i:1"||l=="redirectwebauthn:i:1")
            ||!lines.Any(l=>l.StartsWith("signature:s:"))) throw new Exception("Unsafe or unsigned RDP output");
        Console.WriteLine("PASS: stretch/fixed resize, opt-in isolation, clipboard-only overrides and production RDP signing");
        Console.WriteLine(path);
    }
}
