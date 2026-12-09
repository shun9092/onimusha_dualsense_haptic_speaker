using System.Diagnostics;
using System.Text.Json.Nodes;
namespace OnimushaDualSense;

// Per-game-run tally of sound events the game actually sent, so the version window can show
// "this run: N times, last HH:mm:ss" and the user can find which row a technique triggers.
// 3.24.4: also how many of them actually vibrated, why the others were skipped, and which other
// feedback fired at the same moment (same action) so overlapping PC/PS5 feedback is visible.
// Cheap on the hot path (dictionary increment); written at most every 2 s, only when changed.
static class FeedbackSeen
{
    public const string FileName = "feedback_seen.json";
    const double FlushSeconds = 2;
    const long TogetherMs = 120;
    sealed class Row { public int Count, Played; public DateTimeOffset Last; public readonly Dictionary<string, int> Skips = new(StringComparer.Ordinal), With = new(StringComparer.Ordinal); }
    static readonly object gate = new();
    static readonly Dictionary<string, Row> seen = new(StringComparer.Ordinal);
    static readonly List<(string Key, long At)> recent = [];
    static string game = "";
    static bool loaded, dirty;
    static double lastFlush = double.NegativeInfinity;

    // Route ids look like "sound_123", "ui_sound_123", "ps5_sound_123", "ui_ps5_sound_123", "sound_123_left".
    internal static bool TryEvent(string id, out uint ev)
    {
        ev = 0;
        if (id.EndsWith("_left", StringComparison.Ordinal)) id = id[..^5]; else if (id.EndsWith("_right", StringComparison.Ordinal)) id = id[..^6];
        int i = id.LastIndexOf('_');
        return i >= 0 && id.AsSpan(0, i).EndsWith("sound") && uint.TryParse(id.AsSpan(i + 1), out ev);
    }

    // Footstep routes carry a side ("sound_<n>_left"); the window lists the event once.
    // 3.24.6: the defense fallback (the feedback felt when the parry/deflect sound itself is not delivered) counts on its sound's row.
    internal static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> Aliases = new(StringComparer.Ordinal);
    internal static string Key(string id) => Aliases.TryGetValue(id, out var alias) ? alias : TryEvent(id, out uint ev) ? ev.ToString() : id;
    static bool Counted(string key) => key.Length > 0 && !key.StartsWith("prototype_", StringComparison.Ordinal);
    static Row? RowFor(string key)
    {
        if (!loaded) Load();
        if (seen.TryGetValue(key, out var r)) return r;
        if (seen.Count >= 2048) return null;
        return seen[key] = new Row();
    }

    internal static void Note(string id, DateTimeOffset when)
    {
        // Sound routes are keyed by event number (shared with the PS5 list); PC-mod effects by their id (e.g. "dodge").
        string key = Key(id);
        if (!Counted(key)) return;
        long at = Environment.TickCount64;
        lock (gate)
        {
            if (RowFor(key) is not Row row) return;
            row.Count++; row.Last = when; dirty = true;
            recent.RemoveAll(r => at - r.At > TogetherMs);
            foreach (var (other, _) in recent)
            {
                if (other == key) continue;
                Bump(row.With, other); if (seen.TryGetValue(other, out var o)) Bump(o.With, key);
            }
            if (!recent.Any(r => r.Key == key)) recent.Add((key, at));
        }
    }
    static void Bump(Dictionary<string, int> map, string key) { if (map.Count < 24 || map.ContainsKey(key)) map[key] = map.GetValueOrDefault(key) + 1; }

    internal static void Played(string id)
    {
        string key = Key(id); if (!Counted(key)) return;
        lock (gate) { if (RowFor(key) is Row row) { row.Played++; dirty = true; } }
    }
    internal static void Skipped(string id, string reason)
    {
        string key = Key(id); if (!Counted(key)) return;
        lock (gate) { if (RowFor(key) is Row row && (row.Skips.Count < 12 || row.Skips.ContainsKey(reason))) { row.Skips[reason] = row.Skips.GetValueOrDefault(reason) + 1; dirty = true; } }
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
        foreach (var (key, v) in seen.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            var row = new JsonObject { ["count"] = v.Count, ["played"] = v.Played, ["last"] = v.Last.ToString("o") };
            if (v.Skips.Count > 0) { var s = new JsonObject(); foreach (var (k, n) in v.Skips.OrderByDescending(x => x.Value)) s[k] = n; row["skips"] = s; }
            if (v.With.Count > 0) { var w = new JsonObject(); foreach (var (k, n) in v.With.OrderByDescending(x => x.Value).Take(8)) w[k] = n; row["with"] = w; }
            events[key] = row;
        }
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
                {
                    var row = new Row { Count = v["count"]!.GetValue<int>(), Played = v["played"]?.GetValue<int>() ?? 0, Last = DateTimeOffset.Parse(v["last"]!.ToString()) };
                    if (v["skips"] is JsonObject s) foreach (var x in s) row.Skips[x.Key] = x.Value!.GetValue<int>();
                    if (v["with"] is JsonObject w) foreach (var x in w) row.With[x.Key] = x.Value!.GetValue<int>();
                    seen[kv.Key] = row;
                }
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

    // Test hooks.
    internal static void Reset(string run) { lock (gate) { seen.Clear(); recent.Clear(); game = run; loaded = true; dirty = false; lastFlush = double.NegativeInfinity; } }
    internal static int Count(string key) { lock (gate) return seen.GetValueOrDefault(key)?.Count ?? 0; }
    internal static int PlayedCount(string key) { lock (gate) return seen.GetValueOrDefault(key)?.Played ?? 0; }
    internal static int Together(string key, string other) { lock (gate) return seen.GetValueOrDefault(key)?.With.GetValueOrDefault(other) ?? 0; }
}

// 3.24.3 per-feedback on/off for feedback that has only one version (config "haptic_off": ["<event id>" | "<effect id>" | "sheathe"]).
// Keys are the same as the tally keys, so a row in the version window switches exactly what it counts.
static class FeedbackOff
{
    static HashSet<string> off = new(StringComparer.Ordinal);
    internal static int Count => off.Count;
    internal static void Load(JsonNode? config)
    {
        var next = new HashSet<string>(StringComparer.Ordinal);
        if (config?["haptic_off"] is JsonArray list)
            foreach (var item in list)
            {
                string key = item?.ToString() ?? "";
                if (key.Length == 0 || key.Length > 64) throw new InvalidDataException("haptic_off: [\"<event id>\" | \"<effect id>\"]");
                next.Add(key);
            }
        off = next; SheatheRuntime.Off = off.Contains("sheathe");
        if (off.Count > 0) Files.Log($"Feedback switched off: {off.Count}");
    }
    internal static bool Has(string id) => off.Count > 0 && off.Contains(FeedbackSeen.Key(id));
}

// 3.25.0: per-feedback strength from the version window ("haptic_gains": {"<key>": percent}); 50 = the approved level.
static class FeedbackGain
{
    static Dictionary<string, float> gains = new(StringComparer.Ordinal);
    internal static int Count => gains.Count;
    internal static float Percent(JsonNode? node, string name)
    {
        double v = node == null ? 50 : double.Parse(node.ToJsonString(), System.Globalization.CultureInfo.InvariantCulture);
        if (!double.IsFinite(v) || v < 0 || v > 100) throw new InvalidDataException(name + " must be 0..100");
        return (float)v;
    }
    internal static void Load(JsonNode? config)
    {
        var next = new Dictionary<string, float>(StringComparer.Ordinal);
        if (config?["haptic_gains"] is JsonObject map)
            foreach (var (key, value) in map)
            {
                if (key.Length == 0 || key.Length > 64) throw new InvalidDataException("haptic_gains: {\"<event id>\": 0..100}");
                float pct = Percent(value, "haptic_gains." + key);
                if (pct != 50) next[key] = pct / 50f;
            }
        gains = next;
        if (gains.Count > 0) Files.Log($"Feedback strength adjusted: {gains.Count}");
    }
    internal static float For(string id) => gains.Count == 0 ? 1 : gains.TryGetValue(id.StartsWith("user_sheathe", StringComparison.Ordinal) ? "sheathe" : FeedbackSeen.Key(id), out var g) ? g : 1;
    // Overall strength ("haptic_strength", percent; 50 = 1.0).
    internal static float Master(JsonNode? config) => Percent(config?["haptic_strength"], "haptic_strength") / 50f;
}
