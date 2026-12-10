using System.IO.Compression;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using XRemote.Updating;

if (args.Length == 5 && args[0] == "--interrupt-local")
{
    UpdateCore.ApplyLocal(args[1], args[2], File.ReadAllText(args[3]), file =>
    {
        if (file == "xRemote.App.exe")
        {
            File.WriteAllText(args[4], file);
            Thread.Sleep(Timeout.Infinite);
        }
    });
    throw new Exception("The interrupted-update child passed the checkpoint without being terminated");
}

if (args.Length == 4 && args[0] == "--verify-package")
{
    var envelope = File.ReadAllText(Path.Combine(args[1], UpdateCore.ManifestAsset));
    var manifest = UpdateCore.Verify(envelope, File.ReadAllText(args[2]));
    UpdateCore.ExtractVerified(Path.Combine(args[1], manifest.Package), args[3], manifest);
    foreach (var file in new[] { "xRemote.exe", "xRemote.App.exe", "1Remote.dll" })
        if (System.Diagnostics.FileVersionInfo.GetVersionInfo(Path.Combine(args[3], file)).FileVersion != manifest.Version)
            throw new Exception("Packaged binary version mismatch: " + file);
    Console.WriteLine("PASS final production-signed full package, every component checksum and executable version: " + manifest.Version);
    return;
}

var root = Path.GetFullPath(args.Length > 0 ? args[0] : "tmp/update-tests");
Directory.CreateDirectory(root);
using var rsa = RSA.Create(2048);
var publicKey = rsa.ToXmlString(false);
int passed = 0;
void Check(string name, Action test)
{
    test();
    Console.WriteLine("PASS " + name);
    passed++;
}
void Need(bool condition, string why) { if (!condition) throw new Exception(why); }
void Reject(Action action) { try { action(); } catch (InvalidDataException) { return; } throw new Exception("Expected rejection"); }
string Sign(UpdateManifest manifest)
{
    var data = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(manifest));
    return JsonConvert.SerializeObject(new SignedUpdate { Payload = Convert.ToBase64String(data), Signature = Convert.ToBase64String(rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)) });
}
(string Target, string State, UpdateManifest Manifest, string Envelope) Fixture(string name, bool extra = false)
{
    var directory = Path.Combine(root, name + "-" + Guid.NewGuid().ToString("N"));
    var target = Path.Combine(directory, "app");
    var state = Path.Combine(directory, "state");
    Directory.CreateDirectory(target);
    Directory.CreateDirectory(state);
    File.WriteAllText(Path.Combine(target, "xRemote.exe"), "old executable");
    File.WriteAllText(Path.Combine(target, "1Remote.dll"), "old component");
    var files = new Dictionary<string, string> { ["xRemote.exe"] = "new executable", ["xRemote.App.exe"] = "new app host", ["1Remote.dll"] = "new component", ["updater/xRemote.Updater.exe"] = "new helper", ["resources/new.txt"] = "new resource" };
    var m = new UpdateManifest { Schema = 1, Version = "2.0.0.0", Tag = "v2.0.0", Package = "xRemote-v2.0.0-x64.zip" };
    using (var archive = ZipFile.Open(Path.Combine(state, m.Package), ZipArchiveMode.Create))
    {
        foreach (var pair in files)
        {
            var bytes = Encoding.UTF8.GetBytes(pair.Value);
            var entry = archive.CreateEntry(pair.Key);
            using var output = entry.Open();
            output.Write(bytes);
            m.Files.Add(new PackageFile { Path = pair.Key, Sha256 = UpdateCore.Hash(bytes), Size = bytes.Length });
        }
        archive.CreateEntry("FORCE_INTO_PORTABLE_MODE");
        if (extra) archive.CreateEntry("../data/config.json");
    }
    var zip = Path.Combine(state, m.Package);
    m.Size = new FileInfo(zip).Length;
    m.Sha256 = UpdateCore.HashFile(zip);
    var envelope = Sign(m);
    File.WriteAllText(Path.Combine(state, "pending.json"), envelope);
    return (target, state, m, envelope);
}

Check("valid signature and exact version/package binding", () =>
{
    var f = Fixture("signature");
    Need(UpdateCore.Verify(f.Envelope, publicKey).Version == f.Manifest.Version, "Version changed");
    var tampered = JsonConvert.DeserializeObject<SignedUpdate>(f.Envelope)!;
    tampered.Payload = Convert.ToBase64String(Encoding.UTF8.GetBytes("{}"));
    Reject(() => UpdateCore.Verify(JsonConvert.SerializeObject(tampered), publicKey));
    f.Manifest.Tag = "v2.0.1";
    f.Manifest.Package = "xRemote-v2.0.1-x64.zip";
    Reject(() => UpdateCore.Verify(Sign(f.Manifest), publicKey));
    f.Manifest.Tag = "v1.3.0-r24";
    f.Manifest.Package = "xRemote-v1.3.0-r24-x64.zip";
    f.Manifest.Version = "1.3.0.24";
    Need(UpdateCore.Verify(Sign(f.Manifest), publicKey).Tag == "v1.3.0-r24", "Legacy signed tag rejected");
    Need(UpdateCore.ParseReleaseTag("v2.0.0")! > UpdateCore.ParseReleaseTag("v1.3.0-r24")!,
        "The new version scheme did not advance the installed version");
    Need(UpdateCore.ParseReleaseTag("v2.0.0-preview") is null, "Preview tag treated as a stable release");
});
Check("reject traversal and every protected profile location", () =>
{
    foreach (var path in new[] { "../xRemote.exe", "a/../../data", "C:/temp/evil", "a\\b", "a/file:stream", ".locality/password.json", "Protocols/custom.exe", "data/config.json", "1Remote.json", "1Remote.db-wal", "1Remote.dataSources.json", "nested/test.sqlite", "FORCE_INTO_APPDATA_MODE", "unins000.dat" })
        Reject(() => UpdateCore.ValidateProgramPath(path));
});
foreach (var mode in new[] { "installed", "portable" })
Check(mode + ": full replacement preserves settings, data, mode and custom files", () =>
{
    var f = Fixture(mode);
    var protectedFiles = new[] { "1Remote.json", "1Remote.db", "1Remote.dataSources.json", ".locality/.rdp-passwords.json", ".icons/custom.png", "Protocols/custom.json", "KiTTY/session", "PuTTY/session", "my-custom-files.txt", mode == "portable" ? "FORCE_INTO_PORTABLE_MODE" : "FORCE_INTO_APPDATA_MODE" };
    foreach (var path in protectedFiles)
    {
        var full = Path.Combine(f.Target, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, "private " + path);
    }
    var hashes = protectedFiles.ToDictionary(p => p, p => UpdateCore.HashFile(Path.Combine(f.Target, p)));
    UpdateCore.Apply(f.Target, f.State, publicKey);
    Need(File.ReadAllText(Path.Combine(f.Target, "xRemote.exe")) == "new executable", "EXE not updated");
    Need(File.ReadAllText(Path.Combine(f.Target, "1Remote.dll")) == "new component", "DLL not updated");
    foreach (var p in protectedFiles) Need(UpdateCore.HashFile(Path.Combine(f.Target, p)) == hashes[p], "Data overwritten: " + p);
    Need(!File.Exists(Path.Combine(f.State, "pending.json")) && !File.Exists(Path.Combine(f.State, "transaction.json")), "Update not committed");
    Need(!Directory.Exists(Path.Combine(f.State, "rollback")) && !Directory.EnumerateDirectories(f.State, "stage-*").Any()
        && !File.Exists(Path.Combine(f.State, f.Manifest.Package)), "Committed update must clean up staging, rollback and consumed zip");
    Need(!File.Exists(Path.Combine(f.Target, mode == "portable" ? "FORCE_INTO_APPDATA_MODE" : "FORCE_INTO_PORTABLE_MODE")), "Storage mode changed");
});
Check("corrupt download cannot alter installed files", () =>
{
    var f = Fixture("corrupt");
    File.AppendAllText(Path.Combine(f.State, f.Manifest.Package), "corrupt");
    Reject(() => UpdateCore.Apply(f.Target, f.State, publicKey));
    Need(File.ReadAllText(Path.Combine(f.Target, "xRemote.exe")) == "old executable", "Corrupt package applied");
});
Check("unlisted ZIP entries are rejected before installation", () =>
{
    var f = Fixture("extra", true);
    Reject(() => UpdateCore.Apply(f.Target, f.State, publicKey));
    Need(File.ReadAllText(Path.Combine(f.Target, "xRemote.exe")) == "old executable", "Partial update applied");
});
Check("interrupted transaction restores old files and removes newly added components", () =>
{
    var f = Fixture("interrupted");
    Directory.CreateDirectory(Path.Combine(f.State, "rollback"));
    File.Copy(Path.Combine(f.Target, "xRemote.exe"), Path.Combine(f.State, "rollback/xRemote.exe"));
    File.WriteAllText(Path.Combine(f.Target, "xRemote.exe"), "half applied");
    File.WriteAllText(Path.Combine(f.Target, "new.dll"), "partial new component");
    UpdateCore.WriteAtomic(Path.Combine(f.State, "transaction.json"), JsonConvert.SerializeObject(new UpdateTransaction { Files = new List<BackupFile> { new() { Path = "xRemote.exe", Existed = true }, new() { Path = "new.dll", Existed = false } } }));
    UpdateCore.Recover(f.Target, f.State);
    Need(File.ReadAllText(Path.Combine(f.Target, "xRemote.exe")) == "old executable", "Rollback failed");
    Need(!File.Exists(Path.Combine(f.Target, "new.dll")), "Partial added file retained");
    UpdateCore.Apply(f.Target, f.State, publicKey);
    Need(File.ReadAllText(Path.Combine(f.Target, "xRemote.exe")) == "new executable", "Retry after recovery failed");
});
Check("committed crash recovery keeps new files and clears pending state", () =>
{
    var f = Fixture("committed");
    UpdateCore.WriteAtomic(Path.Combine(f.State, "transaction.json"), JsonConvert.SerializeObject(new UpdateTransaction { Committed = true }));
    UpdateCore.Recover(f.Target, f.State);
    Need(!File.Exists(Path.Combine(f.State, "pending.json")), "Committed version would be applied again");
});
Check("hard-stop of a same-version local update restores all old programs and allows retry", () =>
{
    var f = Fixture("local-child");
    var launcher = Path.Combine(f.Target, "xRemote.exe");
    File.Copy(typeof(UpdateCore).Assembly.Location, launcher, true);
    var version = Version.Parse(FileVersionInfo.GetVersionInfo(launcher).FileVersion!);
    f.Manifest.Version = version.ToString();
    f.Manifest.Tag = version.Revision == 0 ? $"v{version.ToString(3)}" : $"v{version.ToString(3)}-r{version.Revision}";
    var originalPackage = Path.Combine(f.State, f.Manifest.Package);
    f.Manifest.Package = $"xRemote-{f.Manifest.Tag}-x64.zip";
    File.Move(originalPackage, Path.Combine(f.State, f.Manifest.Package));
    var manifestFile = Path.Combine(f.State, "local.json");
    File.WriteAllText(manifestFile, Sign(f.Manifest));
    Reject(() => UpdateCore.ApplyLocal(f.Target, manifestFile, publicKey));
    f.Manifest.LocalRecovery = true;
    File.WriteAllText(manifestFile, Sign(f.Manifest));
    Reject(() => UpdateCore.ApplyLocal(f.Target, manifestFile, publicKey, installerPath: launcher));
    var settings = Path.Combine(f.Target, "1Remote.json");
    File.WriteAllText(settings, "unchanged settings");
    var originalLauncherHash = UpdateCore.HashFile(launcher);
    var marker = Path.Combine(f.State, "first-components-replaced");
    var keyFile = Path.Combine(f.State, "fixture-public-key.xml");
    File.WriteAllText(keyFile, publicKey);

    var childInfo = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
    if (Path.GetFileNameWithoutExtension(childInfo.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        childInfo.ArgumentList.Add(typeof(UpdateCore).Assembly.Location);
    foreach (var argument in new[] { "--interrupt-local", f.Target, manifestFile, keyFile, marker })
        childInfo.ArgumentList.Add(argument);
    using (var child = Process.Start(childInfo)!)
    {
        try
        {
            Need(SpinWait.SpinUntil(() => File.Exists(marker) || child.HasExited, TimeSpan.FromSeconds(15)) &&
                File.Exists(marker) && !child.HasExited, "Update child did not reach the replacement checkpoint");
            Need(File.ReadAllText(launcher) == "new executable" &&
                File.ReadAllText(Path.Combine(f.Target, "xRemote.App.exe")) == "new app host", "Child had not installed the first components");
            Need(File.ReadAllText(Path.Combine(f.Target, "1Remote.dll")) == "old component", "Interruption was not before the remaining files");
        }
        finally
        {
            if (!child.HasExited) child.Kill();
            Need(child.WaitForExit(5000), "Update child failed to terminate");
        }
    }
    var localState = UpdateCore.LocalStateDirectory(f.Target);
    Need(File.Exists(Path.Combine(localState, "transaction.json")), "Hard stop lost the recovery journal");
    UpdateCore.Recover(f.Target, localState);
    Need(UpdateCore.HashFile(launcher) == originalLauncherHash, "Original launcher was not restored");
    Need(File.ReadAllText(Path.Combine(f.Target, "1Remote.dll")) == "old component" &&
        !File.Exists(Path.Combine(f.Target, "xRemote.App.exe")), "Recovery left a mixed program set");
    Need(File.ReadAllText(settings) == "unchanged settings" &&
        !File.Exists(Path.Combine(localState, "transaction.json")), "Recovery changed settings or left an unfinished journal");
    UpdateCore.ApplyLocal(f.Target, manifestFile, publicKey);
    Need(File.ReadAllText(Path.Combine(f.Target, "1Remote.dll")) == "new component" &&
        File.Exists(Path.Combine(f.Target, "updater/xRemote.Updater.exe")) &&
        File.ReadAllText(settings) == "unchanged settings", "The same-version retry did not finish cleanly");
});
Check("installation failure during replacement restores earlier replacements", () =>
{
    var f = Fixture("rollback");
    // A directory where a new component should go fails after the two old binaries were replaced.
    Directory.CreateDirectory(Path.Combine(f.Target, "updater/xRemote.Updater.exe"));
    try { UpdateCore.Apply(f.Target, f.State, publicKey); throw new Exception("Expected installation failure"); }
    catch (IOException) { }
    Need(File.ReadAllText(Path.Combine(f.Target, "xRemote.exe")) == "old executable", "EXE not restored");
    Need(File.ReadAllText(Path.Combine(f.Target, "1Remote.dll")) == "old component", "DLL not restored");
    Need(!File.Exists(Path.Combine(f.State, "transaction.json")), "Rollback unfinished");
});
Check("per-install cache identity is stable and distinct", () =>
{
    Need(UpdateCore.StateDirectory(root) == UpdateCore.StateDirectory(root + "\\"), "Same install got two caches");
    Need(UpdateCore.StateDirectory(root) != UpdateCore.StateDirectory(root + "-other"), "Install caches overlap");
});
Console.WriteLine($"{passed} update checks passed; fixtures: {root}");
