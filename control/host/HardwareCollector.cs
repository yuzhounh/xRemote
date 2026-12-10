using System.Management;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace XRemote.ControlHost;

public static class HardwareCollector
{
    public static JsonNode Collect(bool storageOnly, DateTimeOffset deadline, CancellationToken token)
    {
        var issues = new List<string>();
        var disks = new JsonArray();
        var volumes = new JsonArray();
        var mapping = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        foreach (var disk in Section(issues, "Disks", () => Query("SELECT Index, Model, Size, DeviceID FROM Win32_DiskDrive", TimeSpan.FromSeconds(5), deadline, token)))
        {
            using (disk)
            {
                var size = Long(disk, "Size");
                if (size is not > 0) continue;
                var index = Convert.ToInt32(disk["Index"] ?? 0);
                Section(issues, "DiskMapping", () =>
                {
                    using var partitions = disk.GetRelated("Win32_DiskPartition");
                    foreach (ManagementObject partition in partitions)
                    {
                        using (partition)
                        using (var logicalDisks = partition.GetRelated("Win32_LogicalDisk"))
                        {
                            foreach (ManagementObject logical in logicalDisks)
                            {
                                using (logical)
                                {
                                    var letter = Convert.ToString(logical["DeviceID"]) ?? "";
                                    if (letter.Length == 0) continue;
                                    if (!mapping.TryGetValue(letter, out var indexes)) mapping[letter] = indexes = [];
                                    if (!indexes.Contains(index)) indexes.Add(index);
                                }
                            }
                        }
                    }
                    return [];
                });
                disks.Add(new JsonObject
                {
                    ["index"] = index,
                    ["model"] = (Convert.ToString(disk["Model"]) ?? "").Trim(),
                    ["sizeBytes"] = size
                });
            }
        }
        foreach (var volume in Section(issues, "Volumes", () => Query("SELECT DeviceID, VolumeName, FileSystem, Size, FreeSpace FROM Win32_LogicalDisk WHERE DriveType=3", TimeSpan.FromSeconds(5), deadline, token)))
        {
            using (volume)
            {
                var size = Long(volume, "Size");
                long? free = null;
                var reported = Long(volume, "FreeSpace");
                if (size is > 0 && reported is >= 0 and var value && value <= size) free = value;
                var drive = Convert.ToString(volume["DeviceID"]) ?? "";
                var numbers = new JsonArray();
                if (mapping.TryGetValue(drive, out var indexes)) foreach (var index in indexes) numbers.Add(index);
                volumes.Add(new JsonObject
                {
                    ["drive"] = drive,
                    ["label"] = Convert.ToString(volume["VolumeName"]) ?? "",
                    ["fileSystem"] = Convert.ToString(volume["FileSystem"]) ?? "",
                    ["sizeBytes"] = size,
                    ["freeBytes"] = free,
                    ["diskNumbers"] = numbers
                });
            }
        }
        var root = new JsonObject
        {
            ["schema"] = 1,
            ["machine"] = Environment.MachineName,
            ["observedAt"] = DateTimeOffset.UtcNow.ToString("o"),
            ["disks"] = disks,
            ["volumes"] = volumes,
            ["unavailable"] = new JsonArray(issues.Distinct(StringComparer.Ordinal).OrderBy(name => name, StringComparer.Ordinal).Select(name => (JsonNode)name).ToArray())
        };
        if (storageOnly) return root;

        var processors = Section(issues, "CPU", () => Query("SELECT Name, NumberOfCores, NumberOfLogicalProcessors FROM Win32_Processor", TimeSpan.FromSeconds(8), deadline, token));
        long cores = 0, threads = 0;
        var models = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var processor in processors)
        {
            using (processor)
            {
                var name = Regex.Replace(Convert.ToString(processor["Name"]) ?? "", @"\s+", " ").Trim();
                if (name.Length > 0) models.Add(name);
                cores += Convert.ToInt64(processor["NumberOfCores"] ?? 0);
                threads += Convert.ToInt64(processor["NumberOfLogicalProcessors"] ?? 0);
            }
        }
        long? memory = null;
        var modules = Section(issues, "Memory", () => Query("SELECT Capacity FROM Win32_PhysicalMemory", TimeSpan.FromSeconds(5), deadline, token));
        if (modules.Count > 0)
        {
            long sum = 0;
            foreach (var module in modules) { using (module) sum += Long(module, "Capacity") ?? 0; }
            if (sum > 0) memory = sum;
        }
        JsonObject? windows = null;
        var systems = Section(issues, "Windows", () => Query("SELECT Caption, Version, BuildNumber, OSArchitecture, LastBootUpTime FROM Win32_OperatingSystem", TimeSpan.FromSeconds(5), deadline, token));
        if (systems.Count > 0)
        {
            using var os = systems[0];
            string? display = null;
            var build = Convert.ToString(os["BuildNumber"]) ?? "";
            try
            {
                token.ThrowIfCancellationRequested();
                using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
                display = key?.GetValue("DisplayVersion") as string;
                if (key?.GetValue("UBR") != null && build.Length > 0) build += "." + key.GetValue("UBR");
            }
            catch (Exception) { issues.Add("WindowsVersion"); }
            var boot = Convert.ToString(os["LastBootUpTime"]);
            windows = new JsonObject
            {
                ["name"] = Convert.ToString(os["Caption"]) ?? "",
                ["version"] = Convert.ToString(os["Version"]) ?? "",
                ["displayVersion"] = display ?? "",
                ["build"] = build,
                ["architecture"] = Convert.ToString(os["OSArchitecture"]) ?? "",
                ["lastBootAt"] = string.IsNullOrEmpty(boot) ? null : ManagementDateTimeConverter.ToDateTime(boot).ToUniversalTime().ToString("o")
            };
            for (int i = 1; i < systems.Count; i++) systems[i].Dispose();
        }
        var gpus = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var gpu in Section(issues, "GPU", () => Query("SELECT Name, PNPDeviceID FROM Win32_VideoController", TimeSpan.FromSeconds(5), deadline, token)))
        {
            using (gpu)
            {
                var id = Convert.ToString(gpu["PNPDeviceID"]) ?? "";
                var name = (Convert.ToString(gpu["Name"]) ?? "").Trim();
                if (!id.StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase) || name.Length == 0
                    || Regex.IsMatch(name, "Remote|Indirect|Basic Render", RegexOptions.IgnoreCase)) continue;
                gpus.Add(name);
            }
        }
        root["cpu"] = new JsonObject
        {
            ["models"] = new JsonArray(models.Select(model => (JsonNode)model).ToArray()),
            ["sockets"] = processors.Count,
            ["cores"] = cores,
            ["threads"] = threads
        };
        root["memoryBytes"] = memory;
        root["windows"] = windows;
        root["gpus"] = new JsonArray(gpus.Select(name => (JsonNode)name).ToArray());
        return root;
    }

    private static List<ManagementObject> Section(List<string> issues, string name, Func<List<ManagementObject>> read)
    {
        try { return read(); }
        catch (OperationCanceledException) { throw; }
        catch (TimeoutException) { throw; }
        catch (Exception) { issues.Add(name); return []; }
    }

    private static List<ManagementObject> Query(string wql, TimeSpan timeout, DateTimeOffset deadline, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (DateTimeOffset.UtcNow > deadline) throw new TimeoutException("Hardware information read timed out; please refresh later");
        using var searcher = new ManagementObjectSearcher(wql);
        searcher.Options.Timeout = timeout;
        using var rows = searcher.Get();
        return rows.Cast<ManagementObject>().ToList();
    }

    private static long? Long(ManagementObject item, string name)
    {
        var value = item[name];
        if (value == null) return null;
        var number = Convert.ToInt64(value);
        return number;
    }
}
