using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace _1RM.Service;

internal sealed class WorkspaceTab
{
    public string DataSource { get; set; } = "";
    public string ServerId { get; set; } = "";
    public string? DisplayName { get; set; }
    public bool Matches(WorkspaceTab other) => DataSource == other.DataSource && ServerId == other.ServerId;
}

internal sealed class WorkspaceWindow
{
    public string Id { get; set; } = "";
    public List<WorkspaceTab> Tabs { get; set; } = new();
    public int SelectedIndex { get; set; }
}

internal sealed class SessionWorkspaceStore
{
    private sealed class Document
    {
        public int Version { get; set; } = 1;
        public List<WorkspaceWindow> Windows { get; set; } = new();
    }

    private readonly string _path;
    private readonly Dictionary<string, WorkspaceWindow> _closed = new();
    internal SessionWorkspaceStore(string path) => _path = path;

    internal List<WorkspaceWindow> Load()
    {
        try
        {
            var document = JsonConvert.DeserializeObject<Document>(File.ReadAllText(_path));
            if (document?.Version != 1) return new();
            return (document.Windows ?? new()).Where(w => w != null && w.Tabs != null)
                .Select(w => new WorkspaceWindow
                {
                    Id = w.Id ?? "", SelectedIndex = w.SelectedIndex,
                    Tabs = w.Tabs.Where(t => t != null && !string.IsNullOrWhiteSpace(t.ServerId)).ToList()
                }).Where(w => w.Tabs.Count > 0).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    internal void Preserve(IEnumerable<WorkspaceWindow> closing)
    {
        foreach (var window in closing) _closed[window.Id] = window;
    }

    internal void NewConnection() => _closed.Clear();

    internal void Save(IEnumerable<WorkspaceWindow> current)
    {
        var merged = current.Where(w => w.Tabs.Count > 0).ToDictionary(w => w.Id);
        // Closing a whole window must survive the subsequent per-tab teardown.
        foreach (var pair in _closed) merged[pair.Key] = pair.Value;
        var json = JsonConvert.SerializeObject(new Document { Windows = merged.Values.ToList() }, Formatting.Indented);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        string pending = _path + ".tmp";
        File.WriteAllText(pending, json, Encoding.UTF8);
        if (File.Exists(_path)) File.Replace(pending, _path, null);
        else File.Move(pending, _path);
    }
}

internal sealed class SessionRestoreGate
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    internal async Task<bool> TryRunAsync(Func<Task> restore)
    {
        if (!await _gate.WaitAsync(0)) return false;
        try { await restore(); return true; }
        finally { _gate.Release(); }
    }
}
