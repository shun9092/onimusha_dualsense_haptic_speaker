using System.Text.Json.Nodes;

namespace OnimushaDualSense;

// Replays selected PC authored media through our existing PCM output. This is
// not an implementation or injection of the proprietary Wwise Motion sink.
static class OriginalHaptics
{
    internal static string Mode = "hybrid";
    internal static float OutputLevel = 1;
    internal static bool PrototypeOwnsOutput;
    internal static readonly uint[] Events = [986179995,1102909873,1372651514,3216246043,3437552762];
    internal static bool CanPlay(string mode,string defense,string special) => mode=="hybrid"
        && defense is ("none" or "dodge") && special is not ("BLADE_LOCK" or "DEAD_HEAT");
    internal static float PlaybackLevel(float masterGain) => masterGain>0 ? 1/masterGain : 0;
    internal static void Load(IDictionary<string,float[]> samples,ExtendedEffects effects)
    {
        if(Mode is not ("hybrid" or "observe" or "off")) throw new InvalidDataException("native_haptics_mode: hybrid, observe or off");
        if(Mode=="off") return;
        OutputLevel=PlaybackLevel(Configuration.Read().Gain);
        var manifest=Files.Read(Files.Data("native_haptics.json"));
        if(manifest["format"]?.GetValue<int>()!=1 || manifest["bank_sha256"]?.ToString()!=
            "69e3807cba8cedeafbd8ca3773e4c3b0fa3cd70255e952bf8a28f9bbe06b59d5")
            throw new InvalidDataException("Unknown authored haptics bank");
        var rows=manifest["events"]!.AsArray();
        if(rows.Count!=Events.Length) throw new InvalidDataException("Incomplete authored event map");
        var seen=new HashSet<uint>();
        foreach(var row in rows)
        {
            uint ev=row!["event"]!.GetValue<uint>();
            if(!Events.Contains(ev) || !seen.Add(ev) || effects.SoundEvents.ContainsKey(ev))
                throw new InvalidDataException("Duplicate/unknown authored event");
            string hash=row["wave_hash"]!.ToString();
            if(hash.Length!=64 || !hash.All(Uri.IsHexDigit)) throw new InvalidDataException("Invalid authored wave hash");
            int length=row["length"]!.GetValue<int>();
            if(length<=0 || length>48000*2*2 || length%2!=0) throw new InvalidDataException("Invalid authored wave duration");
            string path=Files.Data("native/"+hash+".wav");
            var wave=PreparedWaves.ReadWave(path,length,hash);
            if(wave.Any(v=>!float.IsFinite(v) || Math.Abs(v)>.15001f)) throw new InvalidDataException("Authored preview amplitude limit exceeded");
            string id="native_haptic_"+ev;
            samples["ext:"+id]=wave;
            effects.Available[id]=new(id,"combat",5,.08,length/96000.0,0,0,1,Family:"native_haptic");
            // Source ownership is still verified by the unmodified Lua bridge.
            effects.SoundEvents[ev]=new{id,family="native_haptic",source="player",switches=false};
        }
        Files.Log($"Authored haptics routes={seen.Count} mode={Mode}; PC media, not full PS5 sink emulation");
    }
    internal static int Validate()
    {
        using var samples=new SampleStore();var effects=new ExtendedEffects();Load(samples,effects);
        if(effects.SoundEvents.Count!=5) throw new Exception("Missing authored routes");
        var logs=new List<string>();var mixer=new Mixer(samples,3);var queue=new FeedbackQueue(mixer,effects,logs.Add);
        string id="native_haptic_"+Events[0];double now=Files.Now;
        queue.SetDefense("parry",now);queue.Extended(id,1,1,now,defenseKind:"none");
        if(queue.HasWork) throw new Exception("Native event bypassed existing parry ownership");
        queue.SetDefense("none",now);Mode="observe";queue.Extended(id,2,2,now);
        if(queue.HasWork) throw new Exception("Observe mode queued output");
        Mode="hybrid";PrototypeOwnsOutput=true;queue.Extended(id,3,3,now);
        if(queue.HasWork) throw new Exception("Native event bypassed synthetic ownership");
        PrototypeOwnsOutput=false;queue.Extended(id,4,4,now);queue.Dispatch(true,now);
        if(!mixer.Playing) throw new Exception("Native event did not reach PCM mixer");
        var buffer=new float[256*4];mixer.Fill(buffer,256);
        if(buffer.Any(v=>!float.IsFinite(v) || Math.Abs(v)>.1001f) || buffer.Where((v,i)=>i%4<2).Any(v=>v!=0)
            || !buffer.Any(v=>v!=0)) throw new Exception("Native stereo channel/gain checks failed");
        if(CanPlay("observe","none","") || CanPlay("off","none","") || CanPlay("hybrid","parry","")
            || CanPlay("hybrid","deflect","") || CanPlay("hybrid","none","DEAD_HEAT") || CanPlay("hybrid","none","BLADE_LOCK")
            || !CanPlay("hybrid","none","") || PlaybackLevel(0)!=0 || Math.Abs(PlaybackLevel(3)*3-1)>1e-6)
            throw new Exception("Authored ownership/gain checks failed");
        Console.WriteLine("5 authored PC waves verified; defense/synthetic ownership, observe/off, event-to-PCM, stereo channel routing and gain checks passed. No device opened.");
        return 0;
    }
    internal static int Preview()
    {
        if(Files.GameRunning()!=false) throw new InvalidOperationException("Close the game for the isolated authored preview.");
        using var mutex=new Mutex(false,@"Local\OnimushaDualSenseBridge",out bool created);
        if(!created) throw new InvalidOperationException("Stop the other mod console first.");
        if(Hid.Find().Count!=1) throw new InvalidOperationException("Connect exactly one DualSense/Edge.");
        using var samples=new SampleStore();var effects=new ExtendedEffects();Load(samples,effects);
        var config=Configuration.Read();var mixer=new Mixer(samples,config.Gain);
        using var hid=new HidRecovery(()=>new Hid(),Files.Log);
        using var output=new RuntimeOutputCoordinator(hid,Files.Log,()=>new Audio(mixer),()=>new BluetoothHaptics(mixer,hid,Files.Log),Hid.Find);
        File.Delete(Files.Data("stop.request"));double start=Files.Now;int next=0;
        Console.WriteLine("PC authored media 1..5. These numbers do not identify combat techniques. Low gain preview.");
        try
        {
            while(Files.Now-start<18 && !File.Exists(Files.Data("stop.request")))
            {
                double now=Files.Now;output.Update(now);hid.TrySend(Protocol.Report(),now);
                if(now-start>2 && !output.HasSink) throw new InvalidOperationException("Haptic output unavailable.");
                if(next<Events.Length && now-start>=2+next*3)
                {
                    uint ev=Events[next++];mixer.Stop();Console.WriteLine($"Authored {next}/5 event={ev}");
                    if(!mixer.Play("ext:native_haptic_"+ev,level:PlaybackLevel(config.Gain))) throw new IOException("Cannot play authored media");
                }
                Thread.Sleep(8);
            }
        }
        finally{mixer.Stop();hid.Release();}
        return 0;
    }
}
