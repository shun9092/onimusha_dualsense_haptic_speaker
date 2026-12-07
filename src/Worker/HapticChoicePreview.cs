using System.Text.Json.Nodes;
namespace OnimushaDualSense;

// 3.24.0 sample preview for the manager's version window. Started by the manager while the game is closed;
// commands on stdin, one per line: "pair <key>" (PS5 once, short pause, PC once), "play <key> ps5|pc", "stop", "quit".
// <key> = a sound event number, or (3.24.2) a PC-mod effect id such as "dodge" or "foot_left" (PC side only).
// Replies on stdout: READY | PLAY <event> <side> | NONE <event> <side> | DONE <event> | ERROR <text>.
// PC side = the mod's base waveform for that event (live processing such as parry friction is not included).
// PS5 side = the installed PS5 rendition at unity, as in the game.
static class HapticChoicePreview
{
    internal static int Run(string[] args)
    {
        Console.OutputEncoding=System.Text.Encoding.UTF8;Files.EchoLogsToConsole=false;
        try
        {
            if(Files.GameRunning()!=false)throw new InvalidOperationException("게임을 종료하면 샘플을 재생할 수 있습니다.");
            using var mutex=new Mutex(false,@"Local\OnimushaDualSenseBridge",out bool created);
            if(!created)throw new InvalidOperationException("다른 햅틱 출력 프로그램이 실행 중입니다. 먼저 종료하세요.");
            if(Hid.Find().Count!=1)throw new InvalidOperationException("듀얼센스 한 대를 USB로 연결하세요.");
            var config=Configuration.Read();var root=Files.Read(Files.At("config.json"));
            var ps5=Files.Read(Files.Data(Ps5Haptics.ManifestName));var waves=ps5["waves"]!.AsObject();
            var ps5Rows=ps5["events"]!.AsArray().ToDictionary(e=>e!["event"]!.GetValue<uint>(),e=>e!);
            string cache=root["original_mod"]?.ToString()??"";string wavesDir=Path.Combine(cache,"data/waves");
            var index=File.Exists(Path.Combine(wavesDir,"index.json"))?Files.Read(Path.Combine(wavesDir,"index.json")):null;
            var native=File.Exists(Files.Data("native_haptics.json"))?Files.Read(Files.Data("native_haptics.json")):null;
            using var samples=new SampleStore();var mixer=new Mixer(samples,config.Gain);
            float unity=config.Gain>0?1/config.Gain:0;
            (string Key,float Level,int Frames)? PcWave(string route)
            {
                string? sample=index?["Variants"]?[route]?.AsArray() is {Count:>0} v?v[0]!.ToString():index?["Available"]?[route]?["SampleId"]?.ToString();
                if(sample==null||index!["Waves"]?[sample] is not JsonNode info)return null;string pc="pc:"+sample;
                if(!samples.ContainsKey(pc))samples.RegisterWave(pc,Path.Combine(wavesDir,info["File"]!.ToString()),info["Length"]!.GetValue<int>(),info["Hash"]!.ToString());
                return (pc,1f,info["Length"]!.GetValue<int>()/2);
            }
            (string Key,float Level,int Frames)? Resolve(string what,string side)
            {
                if(!uint.TryParse(what,out uint ev))return side=="pc"?PcWave(what):null;
                if(side=="ps5")
                {
                    if(!ps5Rows.TryGetValue(ev,out var row))return null;
                    // Loudest PS5 variant, so the preview is the clearest example of the event.
                    string key=row["waves"]!.AsArray().Select(k=>k!.ToString()).OrderByDescending(k=>waves[k]!["send_db"]!.GetValue<double>()).First();
                    var w=waves[key]!;string id="ps5:"+key;
                    if(!samples.ContainsKey(id))samples.RegisterWave(id,Files.Data("ps5/"+w["hash"]+".wav"),w["length"]!.GetValue<int>(),w["hash"]!.ToString());
                    return (id,unity,w["length"]!.GetValue<int>()/2);
                }
                if(native?["events"]?.AsArray().FirstOrDefault(r=>r?["event"]?.GetValue<uint>()==ev) is JsonNode n)
                {
                    string id="native:"+ev,hash=n["wave_hash"]!.ToString();
                    if(!samples.ContainsKey(id))samples.RegisterWave(id,Files.Data("native/"+hash+".wav"),n["length"]!.GetValue<int>(),hash);
                    return (id,unity,n["length"]!.GetValue<int>()/2);
                }
                if(index?["Events"]?[ev.ToString()]?["id"]?.ToString() is not string route)return null;
                return PcWave(route);
            }
            using var hid=new HidRecovery(()=>new Hid(),Files.Log);
            using var output=new RuntimeOutputCoordinator(hid,Files.Log,()=>new Audio(mixer),()=>new BluetoothHaptics(mixer,hid,Files.Log),Hid.Find);
            var commands=new System.Collections.Concurrent.ConcurrentQueue<string?>();
            var reader=new Thread(()=>{while(true){string? line=Console.In.ReadLine();commands.Enqueue(line);if(line==null)break;}}){IsBackground=true};reader.Start();
            double start=Files.Now;bool ready=false;(string Event,double At)? second=null;double doneAt=double.NaN;string doneEvent="";
            bool Start(string ev,string side)
            {
                doneEvent=ev;var pick=Resolve(ev,side);
                if(pick==null){Console.WriteLine($"NONE {ev} {side}");return false;}
                mixer.Stop();mixer.Play(pick.Value.Key,level:pick.Value.Level);Console.WriteLine($"PLAY {ev} {side}");
                doneAt=Files.Now+pick.Value.Frames/48000.0;doneEvent=ev;return true;
            }
            try
            {
                while(true)
                {
                    double now=Files.Now;output.Update(now);hid.TrySend(Protocol.Report(),now);
                    if(!ready&&output.HasSink){ready=true;Console.WriteLine("READY");}
                    if(!ready&&now-start>5)throw new InvalidOperationException("햅틱 출력 장치를 열지 못했습니다.");
                    if(second is {} s2&&now>=s2.At){second=null;if(!Start(s2.Event,"pc"))doneAt=now;}
                    if(second==null&&!double.IsNaN(doneAt)&&now>=doneAt){doneAt=double.NaN;Console.WriteLine($"DONE {doneEvent}");}
                    while(commands.TryDequeue(out string? line))
                    {
                        if(line==null||line=="quit")return 0;
                        var part=line.Split(' ',StringSplitOptions.RemoveEmptyEntries);
                        if(part.Length==1&&part[0]=="stop"){mixer.Stop();second=null;doneAt=double.NaN;continue;}
                        if(part.Length==2&&part[0]=="pair"&&part[1] is string pe)
                        {
                            try{second=null;double gap=Start(pe,"ps5")?Math.Min(doneAt-Files.Now,3)+.8:0;second=(pe,Files.Now+gap);}
                            catch(Exception e)when(e is IOException or InvalidDataException){Console.WriteLine("ERROR 샘플을 읽지 못했습니다: "+e.Message);}
                            continue;
                        }
                        if(part.Length!=3||part[0]!="play"||part[1] is not string ev||part[2] is not ("ps5" or "pc")){Console.WriteLine("ERROR 잘못된 명령");continue;}
                        try
                        {
                            second=null;Start(ev,part[2]);
                        }
                        catch(Exception e)when(e is IOException or InvalidDataException){Console.WriteLine("ERROR 샘플을 읽지 못했습니다: "+e.Message);}
                    }
                    Thread.Sleep(8);
                }
            }
            finally{mixer.Stop();hid.Release();}
        }
        catch(Exception e)when(e is InvalidOperationException or IOException or InvalidDataException or UnauthorizedAccessException)
        {Console.WriteLine("ERROR "+e.Message);return 2;}
    }
}
