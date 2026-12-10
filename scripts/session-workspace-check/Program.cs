using _1RM.Service;

var output = Path.GetFullPath(args[0]);
Directory.CreateDirectory(output);
var path = Path.Combine(output, "workspace.json");
var store = new SessionWorkspaceStore(path);
int checks = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new Exception(name);
    Console.WriteLine("PASS " + name);
    checks++;
}
WorkspaceTab Tab(string id, string source = "local") => new() { ServerId = id, DataSource = source };
WorkspaceWindow Window(string id, params WorkspaceTab[] tabs) => new() { Id = id, Tabs = tabs.ToList(), SelectedIndex = tabs.Length - 1 };
Check(store.Load().Count == 0, "missing workspace starts empty");
var a = Window("a", Tab("one"), Tab("two", "shared"));
var b = Window("b", Tab("three"));
store.Save(new[] { a, b });
var loaded = new SessionWorkspaceStore(path).Load();
Check(loaded.Count == 2 && loaded[0].Tabs[1].ServerId == "two" && loaded[0].SelectedIndex == 1,
    "window grouping, tab order and selected tab survive restart");
Check(loaded[0].Tabs[1].DataSource == "shared" && !Tab("one").Matches(Tab("one", "other")),
    "identical IDs from different data sources remain distinct");
Check(!File.ReadAllText(path).Contains("Password", StringComparison.OrdinalIgnoreCase), "snapshot contains references only");
store.Preserve(new[] { a });
store.Save(new[] { Window("a", Tab("one")), b });
Check(store.Load().First(w => w.Id == "a").Tabs.Count == 2, "whole-window teardown cannot overwrite its snapshot");
store.Preserve(new[] { b });
store.Save(Array.Empty<WorkspaceWindow>());
Check(store.Load().Count == 2, "closing several windows preserves the complete workspace");
store.NewConnection();
store.Save(new[] { Window("new", Tab("fresh")) });
Check(store.Load().Single().Tabs.Single().ServerId == "fresh", "new connections replace previously closed workspace");
store.Save(new[] { Window("new", Tab("kept"), Tab("removed")) });
store.Save(new[] { Window("new", Tab("kept")) });
Check(store.Load().Single().Tabs.Count == 1, "individually closed tabs stay removed");
store.Save(Array.Empty<WorkspaceWindow>());
Check(store.Load().Count == 0, "closing the final individual tab saves an empty workspace");
File.WriteAllText(path, "not JSON");
Check(store.Load().Count == 0, "corrupt snapshot does not prevent startup");
File.WriteAllText(path, "{\"Version\":99,\"Windows\":[]}");
Check(store.Load().Count == 0, "unknown snapshot version is ignored");
File.WriteAllText(path, "{\"Version\":1,\"Windows\":[null,{\"Id\":\"bad\",\"Tabs\":[null,{\"ServerId\":\"\"}]},{\"Id\":\"ok\",\"Tabs\":[{\"ServerId\":\"valid\"}]}]}");
Check(store.Load().Single().Tabs.Single().ServerId == "valid", "malformed entries are skipped without dropping valid tabs");
store.Save(new[] { a });
store.Save(new[] { b });
Check(store.Load().Single().Id == "b" && !File.Exists(path + ".tmp"), "atomic replacement leaves the latest complete document");
var gate = new SessionRestoreGate();
var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
var finish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
int restores = 0;
var first = gate.TryRunAsync(async () => { restores++; entered.SetResult(true); await finish.Task; });
await entered.Task;
Check(!await gate.TryRunAsync(() => { restores++; return Task.CompletedTask; }), "concurrent activation cannot duplicate restore");
finish.SetResult(true);
Check(await first && restores == 1, "original restore completes once");
try { await gate.TryRunAsync(() => throw new InvalidOperationException("fixture")); } catch (InvalidOperationException) { }
Check(await gate.TryRunAsync(() => Task.CompletedTask), "failed restore releases its gate for manual retry");
Console.WriteLine($"{checks} checks passed; no application profile or network connection used.");
