using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
namespace OnimushaDualSense;

// 3.24.0 per-feedback haptic version (config "haptic_choices": {"<event id>": "ps5" | "pc"}; default pc).
// The user's PC mod is always the base. For a game event that the PS5 data routes to the controller
// haptics bus, choosing "ps5" plays the PS5 rendition instead: the same game sound, at its PS5 aux-send
// level, through the PS5 bus EQ (60 Hz high-pass, Q 3). PS5-only events (one version only) are always applied.
// Waves are rendered at install time from the user's own PAK. No game audio is shipped.
static class Ps5Haptics
{
    internal const string SpecName="ps5_haptics_spec.json",ManifestName="ps5_haptics.json";
    internal static bool Enabled;
    static HashSet<uint> chosen=[];
    internal static float OutputLevel=1;
    internal const string Alias="~b";
    static readonly Dictionary<string,uint> routeEvent=new(StringComparer.Ordinal);
    static readonly Dictionary<uint,Dictionary<uint,string>> eventMedia=[];
    static readonly Dictionary<uint,string[]> eventSamples=[];
    static readonly Dictionary<string,int> cursor=new(StringComparer.Ordinal);
    internal static int SharedEvents,AddedEvents,LoadedWaves;

    internal static HashSet<uint> Choices(JsonNode? config)
    {
        var result=new HashSet<uint>();
        if(config?["haptic_choices"] is JsonObject map)
            foreach(var (key,value) in map)
            {
                string pick=value?.ToString()??"";
                if(!uint.TryParse(key,out uint ev)||pick is not ("ps5" or "pc"))throw new InvalidDataException("haptic_choices: \"<event id>\": \"ps5\" | \"pc\"");
                if(pick=="ps5")result.Add(ev);
            }
        return result;
    }

    // ---------- install time ----------
    public static int Prepare(string[] args)
    {
        string root=Path.GetFullPath(Automation.Arg(args,"--root")??throw new InvalidDataException("Missing asset root"));
        string game=Automation.Arg(args,"--game")??throw new InvalidDataException("Missing game");
        if(Files.GameRunning()!=false)throw new InvalidOperationException("게임을 종료한 뒤 설치하세요.");
        var spec=Files.Read(Files.Bundled(SpecName));
        Console.WriteLine("STEP: PS5 햅틱 자료 준비 중");
        string pak=Setup.Download("pak"),decoder=Setup.Download("decoder");
        string scratch=Path.Combine(root,"data","ps5-extract-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(scratch);
        string output=Path.Combine(root,"data","ps5"),staged=output+".pending-"+Guid.NewGuid().ToString("N");
        try
        {
            var banks=spec["banks"]!.AsArray();
            string list=Path.Combine(scratch,"paths.list"),extracted=Path.Combine(scratch,"extracted");
            File.WriteAllText(list,string.Join('\n',banks.Select(b=>b!["path"]!.ToString()))+"\n");
            foreach(string pack in new[]{Path.Combine(game,"re_chunk_000.pak")}.Concat(Directory.GetFiles(game,"re_chunk_000.pak.patch_*.pak").Order(StringComparer.Ordinal)))
                Setup.Exec(pak,"unpack","-p",list,"-i",pack,"-o",extracted,"--skip-unknown","--override");
            var media=new Dictionary<string,(byte[] Data,Dictionary<uint,(int Offset,int Size)> Index)>();
            foreach(var b in banks)
            {
                string rel=b!["path"]!.ToString();byte[] data=File.ReadAllBytes(Path.Combine(extracted,rel));
                if(Convert.ToHexStringLower(SHA256.HashData(data))!=b["sha256"]!.ToString())throw new InvalidDataException("지원하지 않는 게임 사운드 버전: "+rel);
                var chunks=Setup.Chunks(data);var index=new Dictionary<uint,(int,int)>();
                for(int i=0;i+12<=chunks["DIDX"].Length;i+=12)index[BitConverter.ToUInt32(chunks["DIDX"],i)]=(checked((int)BitConverter.ToUInt32(chunks["DIDX"],i+4)),checked((int)BitConverter.ToUInt32(chunks["DIDX"],i+8)));
                media[rel]=(chunks["DATA"],index);
            }
            Directory.CreateDirectory(staged);
            double maxSeconds=spec["max_seconds"]!.GetValue<double>(),fade=spec["fade_seconds"]!.GetValue<double>();
            var decoded=new Dictionary<uint,float[]>();var waves=new JsonObject();var events=new JsonArray();int n=0;
            foreach(var ev in spec["events"]!.AsArray())
            {
                var rows=new JsonArray();
                foreach(var v in ev!["variants"]!.AsArray())
                {
                    uint id=v!["media"]!.GetValue<uint>();double db=v["send_db"]!.GetValue<double>();string bank=v["bank"]!.ToString();
                    string key=id+"@"+db.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture);
                    if(!waves.ContainsKey(key))
                    {
                        if(!decoded.TryGetValue(id,out var source))
                        {
                            var (data,index)=media[bank];if(!index.TryGetValue(id,out var span))throw new InvalidDataException("PS5 햅틱 음원 위치 검사 실패: "+id);
                            string wem=Path.Combine(scratch,"m.wem"),wav=Path.Combine(scratch,"m.wav");
                            File.WriteAllBytes(wem,data[span.Offset..checked(span.Offset+span.Size)]);Setup.Exec(decoder,"-i","-o",wav,wem);
                            decoded[id]=source=SoundHaptics.ReadSource(wav,stereo:true);
                        }
                        var wave=Render(source,db,maxSeconds,fade);
                        string hash=Convert.ToHexStringLower(SHA256.HashData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(wave.AsSpan())));
                        PreparedWaves.WriteWave(Path.Combine(staged,hash+".wav"),wave);
                        waves[key]=new JsonObject{["media"]=id,["send_db"]=db,["hash"]=hash,["length"]=wave.Length};
                        if(++n%25==0)Console.WriteLine("STEP: PS5 햅틱 파형 변환 "+n);
                    }
                    rows.Add(key);
                }
                events.Add(new JsonObject{["event"]=ev["event"]!.GetValue<uint>(),["bank"]=ev["bank"]!.ToString(),["ui"]=ev["ui"]!.GetValue<bool>(),["source"]=ev["source"]!.ToString(),
                    ["category"]=ev["category"]!.ToString(),["name"]=ev["name"]!.ToString(),["shared"]=ev["shared"]!.GetValue<bool>(),["waves"]=rows});
            }
            if(Directory.Exists(output))Directory.Delete(output,true);Directory.Move(staged,output);
            Files.Save(Path.Combine(root,"data",ManifestName),new JsonObject{["version"]=spec["version"]!.ToString(),["spec_sha256"]=Files.Sha(Files.Bundled(SpecName)),["waves"]=waves,["events"]=events});
        }
        finally{Directory.Delete(scratch,true);if(Directory.Exists(staged))Directory.Delete(staged,true);}
        if(!Ready(root))throw new InvalidDataException("PS5 햅틱 자료 검사에 실패했습니다.");
        Console.WriteLine("STEP: PS5 햅틱 자료 준비 완료");return 0;
    }

    // PS5 bus rendition: send gain, 3 s cap (looping effects), 60 Hz Q3 high-pass + 5 ms tapers, digital full scale.
    internal static float[] Render(float[] stereo,double sendDb,double maxSeconds,double fadeSeconds)
    {
        int frames=Math.Min(stereo.Length/2,(int)(maxSeconds*48000));bool trimmed=frames<stereo.Length/2;
        var src=new float[frames*2];float gain=(float)Math.Pow(10,sendDb/20);
        for(int i=0;i<src.Length;i++)src[i]=stereo[i]*gain;
        if(trimmed){int f=(int)(fadeSeconds*48000);for(int i=0;i<f&&i<frames;i++){float t=i/(float)f;src[(frames-1-i)*2]*=t;src[(frames-1-i)*2+1]*=t;}}
        var filtered=AutoAssets.Filter(src);
        // Drop the inaudible tail (below -60 dBFS on the actuator) so memory stays small; 5 ms taper on the new end.
        int end=filtered.Length/2;while(end>240&&Math.Abs(filtered[end*2-1])<.001&&Math.Abs(filtered[end*2-2])<.001)end--;
        var result=new float[end*2];
        for(int i=0;i<result.Length;i++)result[i]=(float)Math.Clamp(filtered[i],-1,1);
        if(end<filtered.Length/2){int n=Math.Min(240,end);for(int i=0;i<n;i++){float t=i/(float)n;result[(end-1-i)*2]*=t;result[(end-1-i)*2+1]*=t;}}
        return result;
    }

    internal static bool Ready(string root)
    {
        try
        {
            var m=Files.Read(Path.Combine(root,"data",ManifestName));
            if(m["spec_sha256"]?.ToString()!=Files.Sha(Files.Bundled(SpecName)))return false;
            var waves=m["waves"]!.AsObject();if(waves.Count==0)return false;
            foreach(var w in waves){string hash=w.Value!["hash"]!.ToString();var f=new FileInfo(Path.Combine(root,"data/ps5",hash+".wav"));if(!f.Exists||f.Length!=56L+w.Value["length"]!.GetValue<int>()*4L)return false;}
            return m["events"]!.AsArray().Count>0;
        }
        catch(Exception e)when(e is IOException or JsonException or InvalidOperationException or NullReferenceException or FileNotFoundException){return false;}
    }

    // ---------- runtime ----------
    static readonly List<uint> addedEvents=[];
    internal static void Load(IDictionary<string,float[]> samples,ExtendedEffects effects,HashSet<uint> choices,float masterGain,string? root=null)
    {
        Enabled=false;chosen=choices;routeEvent.Clear();eventMedia.Clear();eventSamples.Clear();cursor.Clear();SharedEvents=AddedEvents=LoadedWaves=0;
        // 3.24.2: PS5-only events have a single version, so they are always applied; only shared events are a choice.
        foreach(uint old in addedEvents){effects.SoundEvents.Remove(old);foreach(string id in new[]{"ps5_sound_"+old,"ui_ps5_sound_"+old}){effects.Available.Remove(id);effects.Variants.Remove(id);}}addedEvents.Clear();
        string data=root==null?Files.Data(""):Path.Combine(root,"data");
        string manifestPath=Path.Combine(data,ManifestName);
        if(!File.Exists(manifestPath)){Files.Log("PS5 haptic mode requested but PS5 waves are not prepared; PC mode kept.");return;}
        var m=Files.Read(manifestPath);var waves=m["waves"]!.AsObject();
        foreach(var (ev,route) in effects.SoundEvents)if(RouteId(route) is string id)routeEvent[id]=ev;
        var sampleOf=new Dictionary<string,string>();var lengths=new Dictionary<string,int>();
        string Sample(string key)
        {
            if(sampleOf.TryGetValue(key,out var s))return s;
            var w=waves[key]!;string hash=w["hash"]!.ToString(),path=Path.Combine(data,"ps5",hash+".wav");int length=w["length"]!.GetValue<int>();
            s="ext:ps5m:"+key;lengths[s]=length;
            // Read from disk on first use (LRU budget). The second key lets the same sound start again while it still rings.
            if(samples.ContainsKey(s)){}else if(samples is SampleStore store){store.RegisterWave(s,path,length,hash);store.RegisterWave(s+Alias,path,length,hash);}
            else{var wave=PreparedWaves.ReadWave(path,length,hash);samples[s]=wave;samples[s+Alias]=wave;}
            LoadedWaves++;return sampleOf[key]=s;
        }
        foreach(var row in m["events"]!.AsArray())
        {
            uint ev=row!["event"]!.GetValue<uint>();bool shared=effects.SoundEvents.ContainsKey(ev);if(shared&&!choices.Contains(ev))continue;var keys=row["waves"]!.AsArray().Select(k=>k!.ToString()).ToArray();if(keys.Length==0)continue;
            var byMedia=new Dictionary<uint,string>();foreach(string k in keys){uint media=waves[k]!["media"]!.GetValue<uint>();if(!byMedia.ContainsKey(media))byMedia[media]=Sample(k);}
            eventMedia[ev]=byMedia;eventSamples[ev]=keys.Select(Sample).Distinct().ToArray();
            if(shared){SharedEvents++;continue;}
            bool ui=row["ui"]!.GetValue<bool>();string id=(ui?"ui_":"")+"ps5_sound_"+ev;
            double duration=eventSamples[ev].Max(s=>lengths[s])/96000.0;
            effects.Available[id]=new ExtraEffect(id,ui?"ui":"ps5",3,.05,duration,0,0,1,Family:"ps5_"+ev);
            effects.Variants[id]=eventSamples[ev];
            effects.SoundEvents[ev]=new{id,family="ps5",source=row["source"]!.ToString(),switches=false};
            routeEvent[id]=ev;addedEvents.Add(ev);AddedEvents++;
        }
        OutputLevel=masterGain>0?1/masterGain:0;Enabled=SharedEvents+AddedEvents>0;
        Files.Log($"PS5 haptic choices: shared={SharedEvents} added={AddedEvents} waves={LoadedWaves}; PS5 send levels at unity, PC base kept for every other event.");
    }
    static string? RouteId(object route)=>route switch{JsonNode n=>n["id"]?.ToString(),_=>JsonSerializer.SerializeToNode(route)?["id"]?.ToString()};
    internal static bool IsAdded(ExtraEffect effect)=>effect.Family.StartsWith("ps5_",StringComparison.Ordinal);
    static uint? EventOf(string id)
    {
        if(routeEvent.TryGetValue(id,out uint ev))return ev;
        foreach(string side in new[]{"_left","_right"})if(id.EndsWith(side,StringComparison.Ordinal)&&routeEvent.TryGetValue(id[..^side.Length],out ev))return ev;
        return null;
    }
    // For an event both versions have: the PS5 rendition of the very sound the PC mod selected
    // (same switch/random branch). A branch the PS5 data does not send to haptics stays silent, like PS5.
    internal static bool TryReplace(string id,string selected,ExtendedEffects effects,out string? replacement)
    {
        replacement=null;
        if(!Enabled||EventOf(id) is not uint ev||!eventMedia.TryGetValue(ev,out var byMedia))return false;
        if(effects.SoundInfo.TryGetValue(selected,out var info)){byMedia.TryGetValue(info.Media,out replacement);return true;}
        var list=eventSamples[ev];int i=cursor.GetValueOrDefault(id);cursor[id]=i+1;replacement=list[i%list.Length];return true;
    }

    // ---------- checks (no device, no game) ----------
    // Coverage against an installed cache: "ps5-haptics-coverage <waves-folder> <ps5-root>". Read-only.
    internal static int Coverage(string waves,string ps5Root)
    {
        PreparedWaves.ReadOnlyCachePath=waves;var prepared=PreparedWaves.Load();using var samples=prepared.Samples;
        PrototypeHost.Enabled=true;OriginalHaptics.Load(samples,prepared.Effects);
        int before=prepared.Effects.SoundEvents.Count;var all=Files.Read(Path.Combine(ps5Root,"data",ManifestName))["events"]!.AsArray().Select(e=>e!["event"]!.GetValue<uint>()).ToHashSet();Load(samples,prepared.Effects,all,3,ps5Root);
        int replaced=0,silent=0;
        foreach(var (id,ev) in routeEvent.ToArray())
            if(prepared.Effects.Variants.TryGetValue(id,out var v)&&!id.Contains("ps5_"))
                foreach(var sample in v){if(TryReplace(id,sample,prepared.Effects,out var r)){if(r!=null)replaced++;else silent++;}}
        Console.WriteLine($"PC routes={before} PS5 shared={SharedEvents} added={AddedEvents} waves={LoadedWaves} routes_now={prepared.Effects.SoundEvents.Count} shared_variants_with_ps5={replaced} shared_variants_silent_on_ps5={silent}");
        return SharedEvents>0&&AddedEvents>0?0:1;
    }
    internal static int Check()
    {
        int cases=0;void Ok(bool c,string what){if(!c)throw new Exception("PS5 haptics: "+what);cases++;}
        Ok(Choices(null).Count==0&&Choices(new JsonObject{["haptic_choices"]=new JsonObject{["5"]="ps5",["6"]="pc"}}).SetEquals([5u]),"choices default PC / parse");
        bool bad=false;try{Choices(new JsonObject{["haptic_choices"]=new JsonObject{["5"]="x"}});}catch(InvalidDataException){bad=true;}Ok(bad,"choice validation");
        var spec=Files.Read(Files.Bundled(SpecName));var events=spec["events"]!.AsArray();
        Ok(events.Count>=150&&spec["banks"]!.AsArray().Count>0,"spec contents");
        Ok(events.All(e=>e!["variants"]!.AsArray().All(v=>v!["send_db"]!.GetValue<double>() is > -60 and <= 12)),"send range");
        var tone=new float[48000*8];for(int i=0;i<tone.Length/2;i++)tone[i*2]=tone[i*2+1]=(float)(.5*Math.Sin(2*Math.PI*150*i/48000.0));
        var r=Render(tone,-6,3,.3);Ok(r.Length<=48000*3*2&&r.Length>48000*2*2,"3 s cap");
        float peak=r.Skip(48000).Take(48000).Max(Math.Abs);double x=150/60.0,hp=x*x/Math.Sqrt(Math.Pow(1-x*x,2)+Math.Pow(x/3,2));Ok(Math.Abs(peak-.5*Math.Pow(10,-6/20.0)*hp)<.01,"send gain + 60 Hz Q3 EQ response");
        Ok(Math.Abs(r[^2])<1e-6&&Math.Abs(r[0])<1e-6,"tapers");
        var low=new float[48000*2];for(int i=0;i<low.Length/2;i++)low[i*2]=low[i*2+1]=(float)(.5*Math.Sin(2*Math.PI*20*i/48000.0));
        Ok(Render(low,0,3,.3).Skip(48000).Max(Math.Abs)<.1,"60 Hz high-pass");
        var loud=tone.Select(v=>v*4).ToArray();Ok(Render(loud,11,3,.3).All(v=>v is >= -1 and <= 1),"full-scale clip");
        // Runtime wiring against a fixture manifest.
        string root=Path.Combine(Path.GetTempPath(),"ps5-haptics-check-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(Path.Combine(root,"data/ps5"));
        try
        {
            var w1=Render(tone,0,.2,.05);var w2=Render(tone,-12,.2,.05);
            string H(float[] w)=>Convert.ToHexStringLower(SHA256.HashData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(w.AsSpan())));
            PreparedWaves.WriteWave(Path.Combine(root,"data/ps5",H(w1)+".wav"),w1);PreparedWaves.WriteWave(Path.Combine(root,"data/ps5",H(w2)+".wav"),w2);
            Files.Save(Path.Combine(root,"data",ManifestName),new JsonObject{["waves"]=new JsonObject{["11@0"]=new JsonObject{["media"]=11u,["send_db"]=0,["hash"]=H(w1),["length"]=w1.Length},["22@-12"]=new JsonObject{["media"]=22u,["send_db"]=-12,["hash"]=H(w2),["length"]=w2.Length}},
                ["events"]=new JsonArray(new JsonObject{["event"]=100u,["ui"]=false,["source"]="any",["waves"]=new JsonArray("11@0")},new JsonObject{["event"]=200u,["ui"]=true,["source"]="GUI",["waves"]=new JsonArray("22@-12")})});
            using var samples=new SampleStore();var fx=new ExtendedEffects();
            fx.SoundEvents[100]=new{id="sound_100",family="contact",source="TrgPos",switches=true};
            fx.SoundInfo["ext:sound_100#0"]=new(11,1,0,1,0,0,0,false,false,false);fx.SoundInfo["ext:sound_100#1"]=new(99,1,0,1,0,0,0,false,false,false);
            Load(samples,fx,[],3,root);Ok(Enabled&&SharedEvents==0&&AddedEvents==1&&fx.SoundEvents.ContainsKey(200)&&!TryReplace("sound_100","ext:sound_100#0",fx,out _),"all PC: shared untouched, PS5-only always applied");
            Load(samples,fx,[100u],3,root);Ok(Enabled&&SharedEvents==1&&AddedEvents==1&&fx.SoundEvents.Count==2&&TryReplace("sound_100","ext:sound_100#0",fx,out var only)&&only!=null,"per-feedback choice: only the chosen shared event changes; reload keeps one PS5-only route");
            Load(samples,fx,[100u],3,root);
            Ok(Enabled&&SharedEvents==1&&AddedEvents==1&&fx.SoundEvents.ContainsKey(200)&&fx.Available.ContainsKey("ui_ps5_sound_200"),"PS5-only event added as UI route");
            Ok(TryReplace("sound_100","ext:sound_100#0",fx,out var rep)&&rep=="ext:ps5m:11@0","shared event uses PS5 rendition of the selected sound");
            Ok(TryReplace("sound_100","ext:sound_100#1",fx,out rep)&&rep==null,"non-haptic PS5 branch stays silent");
            Ok(!TryReplace("sound_555","x",fx,out _),"PC-only events keep PC haptics");
            Ok(Math.Abs(OutputLevel*3-1)<1e-6,"unity output level");
            // Queue: PS5 replacement reaches the mixer, PC mode does not change anything.
            var mixer=new Mixer(samples,3);var logs=new List<string>();var queue=new FeedbackQueue(mixer,fx,logs.Add);
            samples["ext:sound_100#0"]=w1;fx.Available["sound_100"]=new ExtraEffect("sound_100","ui",4,.07,.2,0,0,1,Family:"ui");fx.Variants["sound_100"]=["ext:sound_100#0"];
            double now=Files.Now;queue.SetActivity(true,true);queue.Extended("sound_100",1,1,now);queue.Dispatch(true,now);
            Ok(mixer.Playing&&logs.Any(l=>l.Contains("ps5m:11@0")),"PS5 rendition dispatched");
            mixer.Stop();queue.Extended("ui_ps5_sound_200",2,2,now+1);queue.Dispatch(true,now+1);
            Ok(mixer.Playing&&logs.Any(l=>l.Contains("ui_ps5_sound_200")),"PS5-only event dispatched");
            Load(samples,fx,[],3,root);mixer.Stop();queue.Extended("ui_ps5_sound_200",3,3,now+2);queue.Dispatch(true,now+2);
            Ok(mixer.Playing&&logs.Count(l=>l.Contains("ui_ps5_sound_200"))>=2,"PS5-only event always applied even when every shared choice is PC");
        }
        finally{Directory.Delete(root,true);Enabled=false;}
        Files.Save(Files.At("ps5-haptics-check.json"),new{passed=true,cases,device_opened=false});
        {   // in-game tally used by the version window
            Ok(FeedbackSeen.TryEvent("sound_123",out uint e1)&&e1==123&&FeedbackSeen.TryEvent("ui_ps5_sound_7",out uint e2)&&e2==7,"tally id parse");
            Ok(!FeedbackSeen.TryEvent("foot_left",out _)&&!FeedbackSeen.TryEvent("prototype_x_fallback",out _),"tally ignores named routes");
            string saved=Files.Root;string tmp=Path.Combine(Path.GetTempPath(),"onimusha-seen-"+Environment.ProcessId);Directory.CreateDirectory(Path.Combine(tmp,"data"));
            try{Files.Root=tmp;FeedbackSeen.Reset("run-a");FeedbackSeen.Note("sound_5",DateTimeOffset.Now);FeedbackSeen.Note("sound_5",DateTimeOffset.Now);FeedbackSeen.Note("ui_sound_9",DateTimeOffset.Now);FeedbackSeen.Note("dodge",DateTimeOffset.Now);FeedbackSeen.Note("prototype_parry_fallback",DateTimeOffset.Now);
                FeedbackSeen.Flush(10);var doc=Files.Read(Files.Data(FeedbackSeen.FileName));
                Ok(doc["game"]!.ToString()=="run-a"&&doc["events"]!["5"]!["count"]!.GetValue<int>()==2&&doc["events"]!["9"]!["count"]!.GetValue<int>()==1&&doc["events"]!["dodge"]!["count"]!.GetValue<int>()==1&&doc["events"]!["prototype_parry_fallback"]==null,"tally written (sound numbers + PC effect ids)");
                FeedbackSeen.Note("sound_5",DateTimeOffset.Now);FeedbackSeen.Flush(11);Ok(Files.Read(Files.Data(FeedbackSeen.FileName))["events"]!["5"]!["count"]!.GetValue<int>()==2,"tally write is rate limited");
                FeedbackSeen.Flush(11,force:true);Ok(Files.Read(Files.Data(FeedbackSeen.FileName))["events"]!["5"]!["count"]!.GetValue<int>()==3,"tally forced flush");}
            finally{Files.Root=saved;FeedbackSeen.Reset("");try{Directory.Delete(tmp,true);}catch{}}
        }
        Console.WriteLine($"PASS: PS5 haptic mode {cases} cases; no game/device opened.");return 0;
    }
}
