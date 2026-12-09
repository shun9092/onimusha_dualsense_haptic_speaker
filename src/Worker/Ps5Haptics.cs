using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
namespace OnimushaDualSense;

// 3.24.0 per-feedback haptic version (config "haptic_choices": {"<event id>": "ps5" | "pc"}; default pc).
// The user's PC mod is always the base. For a game event that the PS5 data routes to the controller
// haptics bus, choosing "ps5" plays the PS5 rendition instead: the same game sound, at its PS5 aux-send
// level, through the PS5 bus EQ (60 Hz high-pass, Q 3). PS5-only events (one version only) are on unless switched off (config "haptic_off").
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
    // 3.24.3: shared events whose PS5 haptics sit on sounds the PC game never plays (menus): no PC branch maps, so cycle the PS5 waves.
    static readonly HashSet<uint> cycleEvents=[];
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
        Enabled=false;chosen=choices;routeEvent.Clear();eventMedia.Clear();eventSamples.Clear();cursor.Clear();cycleEvents.Clear();SharedEvents=AddedEvents=LoadedWaves=0;
        // 3.24.2: PS5-only events have a single version, so they are always loaded; 3.24.3 lets the user switch each off (FeedbackOff).
        foreach(uint old in addedEvents){effects.SoundEvents.Remove(old);foreach(string id in new[]{"ps5_sound_"+old,"ui_ps5_sound_"+old,Ps5Loops.StopId(old)}){effects.Available.Remove(id);effects.Variants.Remove(id);}}addedEvents.Clear();
        string data=root==null?Files.Data(""):Path.Combine(root,"data");
        string manifestPath=Path.Combine(data,ManifestName);
        if(!File.Exists(manifestPath)){Files.Log("PS5 haptic mode requested but PS5 waves are not prepared; PC mode kept.");return;}
        var m=Files.Read(manifestPath);var waves=m["waves"]!.AsObject();
        foreach(var (ev,route) in effects.SoundEvents)if(RouteId(route) is string id)routeEvent[id]=ev;
        // 3.24.6: the parry/deflect fallback plays when the defense sound itself is not delivered; it follows that sound's PC/PS5 choice.
        var manifestEvents=m["events"]!.AsArray().Select(e=>e!["event"]!.GetValue<uint>()).ToHashSet();
        foreach(var (ev,route) in effects.SoundEvents.ToArray().OrderBy(r=>r.Key))
        {
            if(RouteId(route) is not string did||!did.StartsWith("defense_sound_",StringComparison.Ordinal)||!manifestEvents.Contains(ev))continue;
            string fb="prototype_"+JsonSerializer.SerializeToNode(route)?["family"]?.ToString()+"_fallback";
            if(!effects.Available.ContainsKey(fb)||routeEvent.ContainsKey(fb))continue;
            routeEvent[fb]=ev;FeedbackSeen.Aliases[fb]=ev.ToString();
        }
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
            if(shared)
            {
                SharedEvents++;bool anyInfo=false,anyMapped=false;
                foreach(var (rid,rev) in routeEvent)if(rev==ev)foreach(string vid in new[]{rid,rid+"_left",rid+"_right"})
                    if(effects.Variants.TryGetValue(vid,out var pcv))foreach(string sm in pcv)if(effects.SoundInfo.TryGetValue(sm,out var pi)){anyInfo=true;anyMapped|=byMedia.ContainsKey(pi.Media);}
                if(anyInfo&&!anyMapped)cycleEvents.Add(ev);
                continue;
            }
            bool ui=row["ui"]!.GetValue<bool>();string id=(ui?"ui_":"")+"ps5_sound_"+ev;
            double duration=eventSamples[ev].Max(s=>lengths[s])/96000.0;
            effects.Available[id]=new ExtraEffect(id,ui?"ui":"ps5",3,.05,duration,0,0,1,Family:"ps5_"+ev);
            effects.Variants[id]=eventSamples[ev];
            effects.SoundEvents[ev]=new{id,family="ps5",source=row["source"]!.ToString(),switches=false};
            routeEvent[id]=ev;addedEvents.Add(ev);AddedEvents++;
            // 3.24.4 looping PS5 effects: the game stops them with a separate Stop event; route that event too.
            if(Ps5Loops.Definition(ev) is {} loop&&!effects.SoundEvents.ContainsKey(loop.Stop))
            {
                string stopId=Ps5Loops.StopId(loop.Stop);
                effects.SoundEvents[loop.Stop]=new{id=stopId,family="ps5_stop",source="any",switches=false,stops=ev.ToString()};
                effects.Available[stopId]=new ExtraEffect(stopId,"ps5",0,0,0,0,0,1,Family:"ps5stop_"+ev);
                routeEvent[stopId]=loop.Stop;addedEvents.Add(loop.Stop);
            }
        }
        OutputLevel=masterGain>0?1/masterGain:0;Enabled=SharedEvents+AddedEvents>0;
        Files.Log($"PS5 haptic choices: shared={SharedEvents} cycled={cycleEvents.Count} added={AddedEvents} waves={LoadedWaves}; PS5 send levels at unity, PC base kept for every other event.");
    }
    internal static string[] Samples(uint ev)=>eventSamples.TryGetValue(ev,out var s)?s:[];
    internal static uint? Event(string id)=>EventOf(id);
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
        if(effects.SoundInfo.TryGetValue(selected,out var info)&&!cycleEvents.Contains(ev)){byMedia.TryGetValue(info.Media,out replacement);return true;}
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
    // 3.24.6: replay every shared event through the real queue with the installed data, PC then PS5 (live reload), and report which really switch.
    internal static int LiveReplay(string waves,string ps5Root,string output)
    {
        PreparedWaves.ReadOnlyCachePath=waves;UserProfiles.Load();PrototypeHost.Enabled=true;OriginalHaptics.PrototypeOwnsOutput=false;
        var prepared=PreparedWaves.Load();using var samples=prepared.Samples;var fx=prepared.Effects;
        DefenseAnchors.Configure(samples,fx);OriginalHaptics.Load(samples,fx);StaggerFinisher.Register(samples,fx);
        var rows=Files.Read(Path.Combine(ps5Root,"data",ManifestName))["events"]!.AsArray().Where(e=>e!["shared"]?.GetValue<bool>()==true).ToList();
        var all=rows.Select(e=>e!["event"]!.GetValue<uint>()).ToHashSet();
        double clock=100;var logs=new List<string>();var mixer=new Mixer(samples,3,()=>clock){CatchUpToWallClock=false};
        var queue=new FeedbackQueue(mixer,fx,logs.Add,()=>clock);var results=new List<object>();int switched=0,same=0,none=0;long seq=1;
        string? Run(string id,string family)
        {
            clock+=3;queue.Clear();mixer.Stop();logs.Clear();StaggerFinisher.Clear();
            string defense=family is "parry" or "deflect" or "guard" ? family : "none";queue.SetDefense(defense,clock);
            queue.Extended(id,seq,seq,clock,null,"",defense);seq++;queue.Dispatch(true,clock);
            return logs.FirstOrDefault(l=>l.Contains("PS5 haptic PLAY"))??logs.FirstOrDefault(l=>l.Contains("PLAY"));
        }
        foreach(var row in rows)
        {
            uint ev=row!["event"]!.GetValue<uint>();if(!fx.SoundEvents.TryGetValue(ev,out var route))continue;
            string id=RouteId(route)!;string family=JsonSerializer.SerializeToNode(route)?["family"]?.ToString()??"";
            Load(samples,fx,[],3,ps5Root);string? pc=Run(id,family);var pcLogs=logs.ToArray();
            Load(samples,fx,all,3,ps5Root);string? ps5=Run(id,family);
            bool isPs5=ps5?.Contains("PS5 haptic PLAY")==true;
            if(pc==null&&ps5==null)none++;else if(isPs5)switched++;else same++;
            results.Add(new{ev,id,family,name=row["name"]?.ToString(),category=row["category"]?.ToString(),switched=isPs5,pc,ps5,logs=isPs5?null:logs.Take(6).ToArray(),pc_logs=pc==null?pcLogs.Take(6).ToArray():null});
        }
        foreach(string fb in new[]{"prototype_deflect_fallback","prototype_parry_fallback"})
        {
            if(!FeedbackSeen.Aliases.TryGetValue(fb,out var evText))continue;string fam=fb.Split('_')[1];
            Load(samples,fx,[],3,ps5Root);string? pc=Run(fb,fam);Load(samples,fx,all,3,ps5Root);string? ps5=Run(fb,fam);bool isPs5=ps5?.Contains("PS5 haptic PLAY")==true;
            if(isPs5)switched++;else same++;results.Add(new{ev=evText,id=fb,family=fam,name="fallback",category="",switched=isPs5,pc,ps5,logs=isPs5?null:logs.Take(6).ToArray(),pc_logs=(string[]?)null});
        }
        Files.Save(output,new{switched,unchanged=same,no_play=none,results});
        Console.WriteLine($"shared={rows.Count} switched_to_ps5={switched} unchanged={same} no_play={none} -> {output}");return 0;
    }
    internal static int Check()
    {
        int cases=0;void Ok(bool c,string what){if(!c)throw new Exception("PS5 haptics: "+what);cases++;}
        // 3.25.0 strength: per-feedback gains (50% = 1.0) and the overall strength, plus the sample command tokens.
        FeedbackGain.Load(new JsonObject{["haptic_gains"]=new JsonObject{["5"]=100,["sheathe"]=25,["dodge"]=50}});
        Ok(FeedbackGain.For("sound_5")==2&&FeedbackGain.For("ps5_sound_5")==2&&FeedbackGain.For("user_sheathe_start")==.5f&&FeedbackGain.For("dodge")==1&&FeedbackGain.For("sound_6")==1&&FeedbackGain.Count==2,"per-feedback strength keys");
        Ok(FeedbackGain.Master(null)==1&&FeedbackGain.Master(new JsonObject{["haptic_strength"]=75})==1.5f,"overall strength 50% = 1.0");
        bool badGain=false;try{FeedbackGain.Load(new JsonObject{["haptic_gains"]=new JsonObject{["5"]=150}});}catch(InvalidDataException){badGain=true;}Ok(badGain,"strength range 0..100");FeedbackGain.Load(null);
        var stripped=PreviewScale.Strip(["play","5","pc","x1.20","m0.50"],out float rowGain,out float masterGain);Ok(stripped.Length==3&&Math.Abs(rowGain-1.2f)<1e-6&&Math.Abs(masterGain-.5f)<1e-6,"sample command carries the strength");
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
                ["events"]=new JsonArray(new JsonObject{["event"]=100u,["ui"]=false,["source"]="any",["waves"]=new JsonArray("11@0")},new JsonObject{["event"]=200u,["ui"]=true,["source"]="GUI",["waves"]=new JsonArray("22@-12")},new JsonObject{["event"]=300u,["ui"]=true,["source"]="GUI",["waves"]=new JsonArray("11@0","22@-12")},new JsonObject{["event"]=3368859482u,["ui"]=false,["source"]="any",["waves"]=new JsonArray("22@-12")})});
            using var samples=new SampleStore();var fx=new ExtendedEffects();
            fx.SoundEvents[100]=new{id="sound_100",family="contact",source="TrgPos",switches=true};
            fx.SoundInfo["ext:sound_100#0"]=new(11,1,0,1,0,0,0,false,false,false);fx.SoundInfo["ext:sound_100#1"]=new(99,1,0,1,0,0,0,false,false,false);
            fx.SoundEvents[300]=new{id="ui_sound_300",family="ui",source="GUI",switches=false};fx.Variants["ui_sound_300"]=["ext:ui_sound_300#0"];fx.SoundInfo["ext:ui_sound_300#0"]=new(77,1,0,1,0,0,0,false,false,false);
            Load(samples,fx,[],3,root);Ok(Enabled&&SharedEvents==0&&AddedEvents==2&&fx.SoundEvents.ContainsKey(200)&&!TryReplace("sound_100","ext:sound_100#0",fx,out _),"all PC: shared untouched, PS5-only always applied");
            Load(samples,fx,[100u],3,root);Ok(Enabled&&SharedEvents==1&&AddedEvents==2&&fx.SoundEvents.Count==5&&TryReplace("sound_100","ext:sound_100#0",fx,out var only)&&only!=null,"per-feedback choice: only the chosen shared event changes; reload keeps one PS5-only route");
            Load(samples,fx,[100u],3,root);
            Ok(Enabled&&SharedEvents==1&&AddedEvents==2&&fx.SoundEvents.ContainsKey(200)&&fx.Available.ContainsKey("ui_ps5_sound_200"),"PS5-only event added as UI route");
            Ok(TryReplace("sound_100","ext:sound_100#0",fx,out var rep)&&rep=="ext:ps5m:11@0","shared event uses PS5 rendition of the selected sound");
            Ok(TryReplace("sound_100","ext:sound_100#1",fx,out rep)&&rep==null,"non-haptic PS5 branch stays silent");
            Ok(!TryReplace("sound_555","x",fx,out _),"PC-only events keep PC haptics");
            Load(samples,fx,[100u,300u],3,root);
            Ok(TryReplace("ui_sound_300","ext:ui_sound_300#0",fx,out var c1)&&TryReplace("ui_sound_300","ext:ui_sound_300#0",fx,out var c2)&&c1!=null&&c2!=null&&c1!=c2,"menu event with no PC branch on a PS5 sound cycles PS5 waves instead of silence");
            Ok(TryReplace("sound_100","ext:sound_100#1",fx,out rep)&&rep==null,"partially mapped event keeps PS5 silence on its non-haptic branch");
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
            // 3.24.4: a PS5 branch without haptics is filled with the PC feedback instead of silence.
            Load(samples,fx,[100u],3,root);mixer.Stop();samples["ext:sound_100#1"]=w2;fx.Variants["sound_100"]=["ext:sound_100#0","ext:sound_100#1"];
            queue.Extended("sound_100",10,10,now+3);queue.Dispatch(true,now+3);mixer.Stop();queue.Extended("sound_100",11,11,now+4);queue.Dispatch(true,now+4);
            Ok(logs.Any(l=>l.Contains("PS5 gap filled with PC"))&&logs.Any(l=>l.Contains("Extended haptic PLAY")&&l.Contains("sound_100#1")),"PS5 gap filled with the PC feedback");
            // 3.24.4: a silent PC variant is never chosen while an audible one exists.
            samples["ext:sound_400#0"]=new float[480];samples["ext:sound_400#1"]=w1;fx.Available["sound_400"]=new ExtraEffect("sound_400","ui",4,.07,.2,0,0,1,Family:"ui");fx.Variants["sound_400"]=["ext:sound_400#0","ext:sound_400#1"];
            mixer.Stop();queue.Extended("sound_400",12,12,now+5);queue.Dispatch(true,now+5);
            Ok(logs.Any(l=>l.Contains("Silent variant replaced id=sound_400")),"silent PC variant replaced by an audible one");
            // 3.24.4: looping PS5 effect (Kien 01) runs until its Stop event, survives other feedback, pauses with gameplay.
            Ok(fx.SoundEvents.ContainsKey(198235508)&&fx.Available.ContainsKey("ps5_stop_198235508"),"loop Stop event routed");
            mixer.Stop();queue.Extended("ps5_sound_3368859482",13,13,now+6);Ps5Loops.Tick(now+6,mixer,true);
            Ok(Ps5Loops.IsActive(3368859482)&&mixer.ExtraPlaying("ps5loop:3368859482"),"loop starts");Ok(mixer.ExtrasActive,"extra voice keeps the controller in audio-haptic mode");
            var buffer=new float[480*4];int loopFrames=mixer.SampleFrames(Samples(3368859482)[0]);for(int n=0;n<=loopFrames/480*3+2;n++)mixer.Fill(buffer,480);
            Ok(mixer.ExtraPlaying("ps5loop:3368859482")&&buffer.Any(v=>v!=0),"loop keeps playing past its length");
            mixer.Stop("replace_by:test");Ok(mixer.ExtraPlaying("ps5loop:3368859482"),"other feedback does not cut the loop");
            Ps5Loops.Tick(now+7,mixer,false);for(int n=0;n<30;n++)mixer.Fill(buffer,480);Ok(!mixer.ExtraPlaying("ps5loop:3368859482")&&Ps5Loops.IsActive(3368859482),"loop silent while paused");
            Ps5Loops.Tick(now+8,mixer,true);Ok(mixer.ExtraPlaying("ps5loop:3368859482"),"loop resumes after pause");
            Ok(Ps5Loops.StopEvent("3368859482",mixer)&&!Ps5Loops.IsActive(3368859482),"Stop event ends the loop");
            for(int n=0;n<60;n++)mixer.Fill(buffer,480);Ok(!mixer.ExtraPlaying("ps5loop:3368859482"),"loop fades out");Ok(!mixer.ExtrasActive,"audio-haptic hold released after the extra ends");
            queue.Extended("ps5_sound_3368859482",14,14,now+9);Ok(Ps5Loops.StopRoute("ps5_stop_198235508",mixer)&&!Ps5Loops.IsActive(3368859482),"Stop route from older Lua also ends the loop");
            queue.Extended("ps5_sound_3368859482",15,15,now+10);Ps5Loops.Tick(now+10,mixer,true);Ps5Loops.Tick(now+10+Ps5Loops.MaxSeconds+1,mixer,true);Ok(!Ps5Loops.IsActive(3368859482),"loop safety limit");
            Ps5Loops.Clear(mixer);
        }
        finally{Directory.Delete(root,true);Enabled=false;}
        Files.Save(Files.At("ps5-haptics-check.json"),new{passed=true,cases,device_opened=false});
        {   // in-game tally used by the version window
            Ok(FeedbackSeen.TryEvent("sound_123",out uint e1)&&e1==123&&FeedbackSeen.TryEvent("ui_ps5_sound_7",out uint e2)&&e2==7,"tally id parse");
            Ok(!FeedbackSeen.TryEvent("foot_left",out _)&&!FeedbackSeen.TryEvent("prototype_x_fallback",out _),"tally ignores named routes");
            Ok(FeedbackSeen.Key("sound_4166287898_left")=="4166287898"&&FeedbackSeen.Key("sound_4166287898_right")=="4166287898"&&FeedbackSeen.Key("foot_left")=="foot_left","footstep sides counted on one row");
            FeedbackOff.Load(new JsonObject{["haptic_off"]=new JsonArray("200","power","sheathe","4166287898")});
            Ok(FeedbackOff.Has("ui_ps5_sound_200")&&FeedbackOff.Has("power")&&FeedbackOff.Has("sound_4166287898_left")&&!FeedbackOff.Has("sound_100")&&!FeedbackOff.Has("soul")&&SheatheRuntime.Off,"single-version on/off keys");
            FeedbackOff.Load(null);Ok(!FeedbackOff.Has("power")&&!SheatheRuntime.Off&&FeedbackOff.Count==0,"on/off default: everything on");
            bool badOff=false;try{FeedbackOff.Load(new JsonObject{["haptic_off"]=new JsonArray("")});}catch(InvalidDataException){badOff=true;}Ok(badOff,"on/off validation");
            string saved=Files.Root;string tmp=Path.Combine(Path.GetTempPath(),"onimusha-seen-"+Environment.ProcessId);Directory.CreateDirectory(Path.Combine(tmp,"data"));
            try{Files.Root=tmp;FeedbackSeen.Reset("run-a");FeedbackSeen.Note("sound_5",DateTimeOffset.Now);FeedbackSeen.Note("sound_5",DateTimeOffset.Now);FeedbackSeen.Note("ui_sound_9",DateTimeOffset.Now);FeedbackSeen.Note("dodge",DateTimeOffset.Now);FeedbackSeen.Note("prototype_parry_fallback",DateTimeOffset.Now);
                FeedbackSeen.Flush(10);var doc=Files.Read(Files.Data(FeedbackSeen.FileName));
                Ok(doc["game"]!.ToString()=="run-a"&&doc["events"]!["5"]!["count"]!.GetValue<int>()==2&&doc["events"]!["9"]!["count"]!.GetValue<int>()==1&&doc["events"]!["dodge"]!["count"]!.GetValue<int>()==1&&doc["events"]!["prototype_parry_fallback"]==null,"tally written (sound numbers + PC effect ids)");
                FeedbackSeen.Note("sound_5",DateTimeOffset.Now);FeedbackSeen.Flush(11);Ok(Files.Read(Files.Data(FeedbackSeen.FileName))["events"]!["5"]!["count"]!.GetValue<int>()==2,"tally write is rate limited");
                FeedbackSeen.Flush(11,force:true);Ok(Files.Read(Files.Data(FeedbackSeen.FileName))["events"]!["5"]!["count"]!.GetValue<int>()==3,"tally forced flush");
                FeedbackSeen.Note("sound_7",DateTimeOffset.Now);FeedbackSeen.Note("soul",DateTimeOffset.Now);FeedbackSeen.Played("sound_7");FeedbackSeen.Skipped("soul","cooldown");
                Ok(FeedbackSeen.PlayedCount("7")==1&&FeedbackSeen.Together("7","soul")==1&&FeedbackSeen.Together("soul","7")==1,"tally: vibrated count and feedback fired together");
                FeedbackSeen.Flush(20,force:true);var tally=Files.Read(Files.Data(FeedbackSeen.FileName))["events"]!;
                Ok(tally["7"]!["played"]!.GetValue<int>()==1&&tally["soul"]!["skips"]!["cooldown"]!.GetValue<int>()==1&&tally["7"]!["with"]!["soul"]!.GetValue<int>()==1,"tally written with played/skips/with");
                // In-game preview request/status protocol (no device: the mixer only records the voice).
                Files.Save(Files.At("config.json"),new{});using(var store=new SampleStore()){var pm=new Mixer(store,3);var pv=new InGamePreview(new PreviewResolver(store,3),pm);
                Files.Save(Files.Data("preview_request.json"),new{id="r1",cmd="play nothing pc"});File.SetLastWriteTimeUtc(Files.Data("preview_request.json"),DateTime.UtcNow.AddSeconds(5));pv.Tick(100);
                Ok(Files.Read(Files.Data("preview_status.json"))["lines"]!.AsArray().Any(l=>l!.ToString()=="NONE nothing pc"),"in-game preview answers through the status file");}
                }
            finally{Files.Root=saved;FeedbackSeen.Reset("");try{Directory.Delete(tmp,true);}catch{}}
        }
        Console.WriteLine($"PASS: PS5 haptic mode {cases} cases; no game/device opened.");return 0;
    }
}

// 3.24.4 PS5 effects that Wwise loops until the game posts their Stop event (pl_cmn_efx).
// 01 = event 3368859482: one 3 s sound, Loop=infinite; Stop event 198235508 (0.5 s fade).
// 31 = event 3119196566: random container of six short sounds, played continuously; Stop event 1067274292 (0.8 s fade).
// While gameplay is paused the loop is silent and resumes afterwards; a safety limit ends a loop whose Stop never arrived.
static class Ps5Loops
{
    internal readonly record struct Loop(uint Event,uint Stop,double Fade);
    static readonly Loop[] all=[new(3368859482,198235508,.5),new(3119196566,1067274292,.8)];
    internal const double MaxSeconds=300;
    static readonly Dictionary<uint,double> active=[];
    internal static Loop? Definition(uint ev){foreach(var l in all)if(l.Event==ev)return l;return null;}
    internal static string StopId(uint stop)=>"ps5_stop_"+stop;
    static string Key(uint ev)=>"ps5loop:"+ev;
    internal static int Active=>active.Count;
    internal static bool IsActive(uint ev)=>active.ContainsKey(ev);
    // Called from the queue for a PS5-only route; true when the event is a loop (started or already running).
    internal static bool TryStart(string id,double now)
    {
        if(Ps5Haptics.Event(id) is not uint ev||Definition(ev)==null)return false;
        active[ev]=now;return true;
    }
    internal static bool StopEvent(string stopsEvent,Mixer mixer)
    {
        if(!uint.TryParse(stopsEvent,out uint ev)||Definition(ev) is not {} l)return false;
        active.Remove(ev);mixer.StopExtra(Key(ev),l.Fade);return true;
    }
    internal static bool StopRoute(string id,Mixer mixer)
    {
        if(!id.StartsWith("ps5_stop_",StringComparison.Ordinal))return false;
        if(uint.TryParse(id.AsSpan(9),out uint stop))foreach(var l in all)if(l.Stop==stop)StopEvent(l.Event.ToString(),mixer);
        return true;
    }
    internal static void Tick(double now,Mixer mixer,bool gameplay)
    {
        foreach(var (ev,started) in active.ToArray())
        {
            string key=Key(ev);
            if(now-started>MaxSeconds||FeedbackOff.Has("ps5_sound_"+ev)||!Ps5Haptics.Enabled){active.Remove(ev);mixer.StopExtra(key,1);Files.Log($"PS5 loop {ev} ended (limit/off)");continue;}
            if(!gameplay){mixer.StopExtra(key,.1);continue;}
            if(mixer.ExtraPlaying(key))continue;
            var parts=Ps5Haptics.Samples(ev);if(parts.Length==0){active.Remove(ev);continue;}
            bool capped=parts.Any(p=>mixer.SampleFrames(p)>=48000*2.9);
            if(mixer.PlayExtra(key,parts,Ps5Haptics.OutputLevel*FeedbackGain.For(ev.ToString()),loop:true,loopTailFrames:capped?(int)(.3*48000):0))Files.Log($"PS5 loop {ev} playing ({parts.Length} sounds)");
        }
    }
    internal static void Clear(Mixer mixer){active.Clear();mixer.StopExtras("ps5loop:");}
}
