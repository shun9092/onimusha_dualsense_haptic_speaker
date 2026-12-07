using System.Diagnostics;
using System.Text.Json.Nodes;
namespace OnimushaDualSense;

// Per-game-run tally of sound events the game actually sent, so the version window can show
// "this run: N times, last HH:mm:ss" and the user can find which row a technique triggers.
// Cheap on the hot path (dictionary increment); written at most every 2 s, only when changed.
static class FeedbackSeen
{
    public const string FileName = "feedback_seen.json";
    const double FlushSeconds = 2;
    static readonly object gate = new();
    static readonly Dictionary<string, (int Count, DateTimeOffset Last)> seen = new(StringComparer.Ordinal);
    static string game = "";
    static bool loaded, dirty;
    static double lastFlush = double.NegativeInfinity;

    // Route ids look like "sound_123", "ui_sound_123", "ps5_sound_123", "ui_ps5_sound_123".
    internal static bool TryEvent(string id, out uint ev)
    {
        ev = 0; int i = id.LastIndexOf('_');
        return i >= 0 && id.AsSpan(0, i).EndsWith("sound") && uint.TryParse(id.AsSpan(i + 1), out ev);
    }

    internal static void Note(string id, DateTimeOffset when)
    {
        // Sound routes are keyed by event number (shared with the PS5 list); PC-mod effects by their id (e.g. "dodge").
        string key = TryEvent(id, out uint ev) ? ev.ToString() : id;
        if (key.Length == 0 || key.StartsWith("prototype_", StringComparison.Ordinal)) return;
        lock (gate)
        {
            if (!loaded) Load();
            if (!seen.ContainsKey(key) && seen.Count >= 2048) return;
            var c = seen.GetValueOrDefault(key); seen[key] = (c.Count + 1, when); dirty = true;
        }
    }

    internal static void Flush(double now, bool force = false)
    {
        JsonObject doc;
        lock (gate)
        {
            if (!dirty || (!force && now - lastFlush < FlushSeconds)) return;
            lastFlush = now; dirty = false; doc = Document();
        }
        try { Files.Atomic(Files.Data(FileName), doc); } catch (Exception e) { Files.Log("feedback_seen write failed: " + e.Message); }
    }

    static JsonObject Document()
    {
        var events = new JsonObject();
        foreach (var (key, v) in seen.OrderBy(x => x.Key, StringComparer.Ordinal)) events[key] = new JsonObject { ["count"] = v.Count, ["last"] = v.Last.ToString("o") };
        return new JsonObject { ["game"] = game, ["updated"] = DateTimeOffset.Now.ToString("o"), ["events"] = events };
    }

    // Continue the tally when the worker restarts inside the same game run (e.g. after a save in the window).
    static void Load()
    {
        loaded = true; game = GameRun();
        try
        {
            string path = Files.Data(FileName);
            if (game.Length == 0 || !File.Exists(path)) return;
            var old = Files.Read(path);
            if (old["game"]?.ToString() != game) return;
            foreach (var kv in old["events"]!.AsObject())
                if (kv.Value is JsonNode v)
                    seen[kv.Key] = (v["count"]!.GetValue<int>(), DateTimeOffset.Parse(v["last"]!.ToString()));
        }
        catch (Exception e) { Files.Log("feedback_seen read failed: " + e.Message); seen.Clear(); }
    }

    static string GameRun()
    {
        var all = Process.GetProcessesByName("OnimushaWotS");
        try { return all.Length == 1 ? all[0].Id + "@" + all[0].StartTime.ToUniversalTime().ToString("o") : ""; }
        catch { return ""; }
        finally { foreach (var p in all) p.Dispose(); }
    }

    // Test hook: reset in-memory state for a given game-run key.
    internal static void Reset(string run) { lock (gate) { seen.Clear(); game = run; loaded = true; dirty = false; lastFlush = double.NegativeInfinity; } }
    internal static int Count(string key) { lock (gate) return seen.GetValueOrDefault(key).Count; }
}
