using System.Text.Json.Nodes;

namespace OnimushaDualSense;

// PS5-vs-PC haptic A/B lab. Plays pairs prepared by work/ps5-haptics/build_ab.py through the same
// mixer and DualSense output path the mod uses. PS5 side is played at unity (1.0 = full scale);
// PC side is played exactly like the mod (extended samples at master gain, authored natives at unity).
static class HapticAb
{
    internal static int Run(string[] args)
    {
        string dir = Path.GetFullPath(args.Length > 1 ? args[1] : Files.At("ab"));
        if (Files.GameRunning() != false) throw new InvalidOperationException("게임을 종료한 뒤 비교 체험을 실행하세요.");
        using var mutex = new Mutex(false, @"Local\OnimushaDualSenseBridge", out bool created);
        if (!created) throw new InvalidOperationException("햅틱 출력 프로그램이 이미 실행 중입니다. 먼저 종료하세요.");
        if (Hid.Find().Count != 1) throw new InvalidOperationException("DualSense/Edge 한 대를 USB로 연결하세요.");
        var items = Files.Read(Path.Combine(dir, "ab.json"))["items"]!.AsArray().Select(n => n!).ToList();
        using var samples = new SampleStore();
        var rms = new Dictionary<string, double>();
        foreach (var item in items)
            foreach (string side in new[] { "ps5", "pc" })
            {
                string? file = item[side + "_file"]?.GetValue<string>();
                if (file == null) continue;
                var data = SoundHaptics.ReadSource(Path.Combine(dir, file), stereo: true);
                string key = Key(item, side); samples[key] = data;
                rms[key] = Math.Sqrt(data.Select(v => (double)v * v).DefaultIfEmpty(0).Average());
            }
        var config = Configuration.Read();
        var mixer = new Mixer(samples, config.Gain);
        float unity = config.Gain > 0 ? 1 / config.Gain : 0;
        using var hid = new HidRecovery(() => new Hid(), Files.Log);
        using var output = new RuntimeOutputCoordinator(hid, Files.Log, () => new Audio(mixer), () => new BluetoothHaptics(mixer, hid, Files.Log), Hid.Find);
        Files.EchoLogsToConsole = false;
        int selected = 0; bool matched = false; string status = "";
        (string Key, float Level, double At)? queued = null;
        double start = Files.Now;
        float Level(string key, string side)
        {
            bool native = key.Contains("native");
            float baseLevel = side == "ps5" || native ? unity : 1f;
            if (side != "ps5" || !matched) return baseLevel;
            // Loudness match: PS5 RMS scaled to the PC sample the mod would play.
            string pc = key.Replace(":ps5:", ":pc:");
            if (!rms.TryGetValue(pc, out double target) || rms[key] <= 0) return baseLevel;
            float pcLevel = native ? unity : 1f;
            return (float)(target * pcLevel / rms[key]);
        }
        void Play(string side, double delay = 0)
        {
            var item = items[selected]; string key = Key(item, side);
            if (!samples.ContainsKey(key)) { status = side == "ps5" ? "PS5에는 이 동작의 햅틱이 없습니다 (무진동)." : "PC 모드 샘플이 없습니다."; return; }
            float level = Level(key, side);
            if (delay > 0) { queued = (key, level, Files.Now + delay); return; }
            mixer.Stop(); mixer.Play(key, level: level); status = (side == "ps5" ? "▶ PS5 방식 재생" : "▶ 사용자 PC 모드 재생") + $"  (레벨 {level * config.Gain:0.00})";
        }
        void Draw()
        {
            try { Console.Clear(); } catch (IOException) { }
            Console.WriteLine("귀무자 햅틱 PS5 ↔ PC 비교 체험");
            Console.WriteLine("↑↓ 선택   A: PS5 방식   B: 사용자 PC 모드   Space: A 다음 B   M: 음량 맞춤 " + (matched ? "켜짐" : "꺼짐") + "   Q: 종료");
            Console.WriteLine();
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                string tag = it["ps5_file"] == null ? " [PS5 없음]" : it["pc_file"] == null ? " [PC 없음]" : "";
                Console.WriteLine((i == selected ? " ▶ " : "   ") + it["title"] + tag);
            }
            Console.WriteLine(); Console.WriteLine(status);
        }
        Draw();
        try
        {
            while (true)
            {
                double now = Files.Now; output.Update(now); hid.TrySend(Protocol.Report(), now);
                if (now - start > 3 && !output.HasSink) throw new InvalidOperationException("햅틱 출력 장치를 열지 못했습니다.");
                if (queued is { } q && now >= q.At) { mixer.Stop(); mixer.Play(q.Key, level: q.Level); status = "▶ 사용자 PC 모드 재생"; queued = null; Draw(); }
                if (Console.KeyAvailable)
                {
                    var k = Console.ReadKey(true).Key;
                    if (k is ConsoleKey.Q or ConsoleKey.Escape) break;
                    if (k == ConsoleKey.UpArrow) selected = (selected + items.Count - 1) % items.Count;
                    if (k == ConsoleKey.DownArrow) selected = (selected + 1) % items.Count;
                    if (k == ConsoleKey.M) matched = !matched;
                    if (k == ConsoleKey.A) Play("ps5");
                    if (k == ConsoleKey.B) Play("pc");
                    if (k == ConsoleKey.Spacebar)
                    {
                        Play("ps5");
                        var it = items[selected]; string ps5 = Key(it, "ps5");
                        double len = samples.ContainsKey(ps5) ? samples[ps5].Length / 2 / 48000.0 : 0;
                        Play("pc", Math.Min(len, 4) + .7);
                    }
                    Draw();
                }
                Thread.Sleep(8);
            }
        }
        finally { mixer.Stop(); hid.Release(); }
        return 0;
    }
    static string Key(JsonNode item, string side) => "ab:" + side + ":" + item["n"]!.GetValue<int>() + ":" + item["key"]!.GetValue<string>();
}
