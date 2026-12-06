using System.Text.Json.Nodes;
namespace OnimushaDualSense;
static class FlickMotion
{
    public const string EventId="prototype_blade_flick_motion";
    public record Cue(long Sequence,double Clock,double RelativeHeight,double DownwardSpeed,double Drop);
    static bool armed,raised,fired,ready,queued;static double impactClock,start,lastClock=double.NaN,lastHeight,low,high,cueAt;
    static string reason="idle";static Cue? cue;
    static double? LogNumber(double value)=>double.IsFinite(value)?value:null;
    public static object Status=>new{armed,raised,fired,ready,queued,reason,impactClock=LogNumber(impactClock),lastClock=LogNumber(lastClock)};
    public static void Register(IDictionary<string,float[]> samples,ExtendedEffects effects)
    {
        string key=UserImpact.Prefix+"flick:actual_motion";samples[key]=FinisherFlick.Material;
        effects.Available[EventId]=new ExtraEffect(EventId,"combat",14,.2,.30,0,0,1,Family:"blade_flick");effects.Variants[EventId]=[key];
    }
    public static void Clear(){armed=raised=fired=ready=queued=false;start=impactClock=0;lastClock=double.NaN;cue=null;low=high=0;reason="idle";}
    public static void ArmImpact(double clock,double now)
    {if(!double.IsFinite(clock)||!double.IsFinite(now))return;Clear();armed=true;impactClock=clock;start=now;reason="confirmed_player_issen_impact";}
    public static bool Authorized(double now)=>ready&&!fired&&now-start<8&&now-cueAt<=.25;
    public static Cue? TakeCue(double now){if(!Authorized(now)||queued)return null;queued=true;return cue;}
    public static void Commit(){fired=true;ready=false;reason="pcm_started";}
    static double? Height(JsonNode sample)
    {
        var rig=sample["blade_joints"];double? body=sample["player_transform"]?["position"]?["y"]?.GetValue<double>();
        if(rig?["available"]?.GetValue<bool>()!=true||body==null||!double.IsFinite(body.Value))return null;
        var entries=(rig["entries"] as JsonArray??[]).Where(e=>e?["weapon_type"]?.GetValue<int>()==0).ToArray();if(entries.Length!=1)return null;
        var points=(entries[0]?["joints"] as JsonArray??[]).Where(j=>j?["name"]?.ToString()=="Blade_SCL_03").ToArray();
        if(points.Length!=1)return null;double? y=points[0]?["position"]?["y"]?.GetValue<double>();
        return y!=null&&double.IsFinite(y.Value)?y.Value-body.Value:null;
    }
    public static bool SwordAllowed(JsonNode sample)
    {
        var entries=sample["weapon_gate"]?["entries"] as JsonArray??[];
        return entries.Count(e=>e?["<WeaponType>k__BackingField"]?.GetValue<int>()==0&&e?["_IsWeaponOn"]?.GetValue<bool>()==true&&e?["<IsWeaponVisible>k__BackingField"]?.GetValue<bool>()==true)==1
            && !entries.Any(e=>e?["_IsWeaponOn"]?.GetValue<bool>()==true&&e?["<WeaponType>k__BackingField"]?.GetValue<int>() is int t&&t is not (0 or 2 or 16));
    }
    public static void Update(JsonNode sample,int category,int action,long seq,double now,bool allowed)
    {
        double clock=sample["clock"]?.GetValue<double>()??sample["blade_joints"]?["clock"]?.GetValue<double>()??double.NaN;
        // Joint capture must belong to this sample; cached positions cannot establish a stroke.
        double rigClock=sample["blade_joints"]?["clock"]?.GetValue<double>()??double.NaN;
        Push(category,action,seq,clock,double.IsFinite(rigClock)&&Math.Abs(clock-rigClock)<.12?Height(sample):null,now,allowed);
    }
    internal static void Push(int category,int action,long seq,double clock,double? height,double now,bool allowed)
    {
        if(!allowed){Clear();reason="paused_weapon_or_gameplay_blocked";return;}
        if(!armed){reason="waiting_for_player_issen_impact";return;}
        if(now-start>8||clock-impactClock>8){Clear();reason="impact_window_expired";return;}
        if(fired||ready)return;
        if(!double.IsFinite(clock)||clock<impactClock)return;
        if(clock-impactClock<.45){lastClock=double.NaN;reason="initial_cut_excluded";return;}
        if(height==null){lastClock=double.NaN;reason="waiting_for_fresh_blade_joints";return;}
        if(double.IsFinite(lastClock)&&clock==lastClock)return;
        double dt=clock-lastClock;
        if(!double.IsFinite(lastClock)||dt<.02||dt>.2){high=low=lastHeight=height.Value;lastClock=clock;raised=false;reason="tracking_post_impact_blade";return;}
        double speed=(height.Value-lastHeight)/dt;low=Math.Min(low,height.Value);high=Math.Max(high,height.Value);
        if(!raised&&height.Value>=1.45&&height.Value-low>=.12&&speed>.6){raised=true;high=height.Value;reason="post_impact_blade_raised";}
        if(raised&&speed< -1.5&&speed> -25&&high-height.Value>=.12)
        {cue=new(seq,clock,height.Value,speed,high-height.Value);ready=true;cueAt=now;reason="post_impact_downstroke";}
        lastHeight=height.Value;lastClock=clock;
    }
    public static void Check()
    {
        Clear();var initial=System.Text.Json.JsonSerializer.SerializeToNode(Status)!;
        if(initial["lastClock"]!=null)throw new Exception("Unobserved blade clock must serialize as null");
        ArmImpact(3,3);System.Text.Json.JsonSerializer.Serialize(Status);
        Clear();Push(4,86,1,1,1.2,1,true);Push(4,87,2,1.1,1.8,1.1,true);Push(4,88,3,1.2,1,1.2,true);
        if(TakeCue(1.2)!=null)throw new Exception("Guessed action numbers cannot authorize cleanup");
        void Raise(){ArmImpact(3,3);Push(4,5,1,3.1,2,3.1,true);Push(4,5,2,3.2,1,3.2,true);if(TakeCue(3.2)!=null)throw new Exception("Initial cut cannot become cleanup");Push(2,7,3,3.6,1.3,3.6,true);Push(2,9,4,3.65,1.6,3.65,true);}
        Raise();Push(2,219,5,3.7,1.8,3.7,true);if(TakeCue(3.7)!=null)throw new Exception("Raise alone cannot trigger");Push(2,116,6,3.75,1.45,3.75,true);if(TakeCue(3.75)==null||TakeCue(3.76)!=null)throw new Exception("Impact plus raise and downstroke must trigger once across actions");Commit();if(Authorized(3.76))throw new Exception("PCM commit consumes cue");
        Raise();Push(2,116,5,3.7,1.2,3.7,false);if(TakeCue(3.7)!=null)throw new Exception("Pause cancels cleanup");
        Raise();Push(2,116,5,3.7,1.2,3.7,true);if(TakeCue(4)!=null)throw new Exception("Stale cue must expire");
        ArmImpact(3,3);Push(2,116,1,12,1.2,12,true);if(TakeCue(12)!=null)throw new Exception("Old impact must expire");Clear();
    }
    public static void CheckQueue(IDictionary<string,float[]> samples)
    {
        Clear();double clock=Files.Now;var effects=new ExtendedEffects();Register(samples,effects);
        var mixer=new Mixer(samples,Configuration.Read().Gain,()=>clock){CatchUpToWallClock=false};var logs=new List<string>();var queue=new FeedbackQueue(mixer,effects,logs.Add,()=>clock);
        ArmImpact(clock,clock);Push(4,47,1,clock+.5,1.2,clock+.5,true);Push(2,7,2,clock+.55,1.7,clock+.55,true);Push(2,9,3,clock+.6,1.3,clock+.6,true);clock+=.6;var c=TakeCue(clock);
        if(c==null)throw new Exception("Confirmed impact motion fixture must qualify");
        queue.Extended(EventId,-c.Sequence,c.Sequence,clock,technique:"flick_motion");queue.Dispatch(true,clock);
        long before=FinisherFlick.RenderedFrames;var output=new float[1024];mixer.Fill(output,256);
        if(FinisherFlick.RenderedFrames<=before||output.All(v=>v==0)||Authorized(clock)||!logs.Any(l=>l.Contains("sample="+UserImpact.Prefix+"flick:actual_motion")))throw new Exception("Impact motion cue must render PCM and commit");
        mixer.Stop();Clear();
    }
    public static void CheckController()
    {
        string fixture=Path.Combine(Files.Data("startup-fixtures"),"impact-"+Guid.NewGuid().ToString("N"));
        string data=Path.Combine(fixture,"reframework","data");Directory.CreateDirectory(data);
        var mixer=new Mixer(new Dictionary<string,float[]>(),1);
        double now=Files.Now;
        using(var controller=new PrototypeController(fixture,mixer))
        {
            controller.Update(now,false,false);
            string token=Files.Read(Path.Combine(data,"onimusha_direction_probe_control.json"))["token"]!.ToString();
            JsonObject Sample(long seq,double clock,double h,int action)=>new()
            {
                ["seq"]=seq,["clock"]=clock,["elapsed"]=clock-10,["action_bits"]=0,
                ["action_ids"]=new JsonObject{["base"]=new JsonObject{["_Category"]=2,["_Index"]=action}},
                ["player_transform"]=new JsonObject{["position"]=new JsonObject{["y"]=0}},
                ["weapon_gate"]=JsonNode.Parse("""{"sword_ready":true,"entries":[{"<WeaponType>k__BackingField":0,"_IsWeaponOn":true,"<IsWeaponVisible>k__BackingField":true}]}"""),
                ["blade_joints"]=new JsonObject{["available"]=true,["clock"]=clock,["entries"]=new JsonArray(new JsonObject{["weapon_type"]=0,["joints"]=new JsonArray(new JsonObject{["name"]="Blade_SCL_03",["position"]=new JsonObject{["y"]=h}})})}
            };
            var state=new JsonObject
            {
                ["probe_version"]="0.15.0",["token"]=token,["active"]=true,["simulation_tick_age"]=0,
                ["pause_observation"]=new JsonObject{["available"]=true,["is_paused"]=false},
                ["hook_status"]=new JsonObject{["attackBreakImpactNotice"]="installed"},
                ["hook_events"]=new JsonArray(new JsonObject{["seq"]=1,["clock"]=10,["elapsed"]=0,["name"]="player_issen_impact"}),
                ["samples"]=new JsonArray(Sample(1,10,2,7),Sample(2,10.5,1.2,7),Sample(3,10.55,1.7,9),Sample(4,10.6,1.3,219))
            };
            Files.Atomic(Path.Combine(data,"onimusha_direction_probe.json"),state);
            controller.Update(now+.7,true,true);
            if(controller.Blocked||TakeCue(now+.7)==null)throw new Exception("Real probe hook batch must arm and detect across changing action IDs");
        }
        Clear();mixer.Stop();
    }
    public static int Replay(string path)
    {
        Clear();int impacts=0;var hits=new List<object>();
        foreach(string line in File.ReadLines(path))
        {
            var p=JsonNode.Parse(line)?["payload"];if(p==null)continue;
            if(p["type"]?.ToString()=="finisher_impact"&&p["data"]?["name"]?.ToString()=="player_issen_impact")
            {ArmImpact(p["data"]!["clock"]!.GetValue<double>(),p["data"]!["elapsed"]!.GetValue<double>());impacts++;continue;}
            if(p["type"]?.ToString()!="sample")continue;var s=p["state"]!;double t=s["Elapsed"]!.GetValue<double>();
            Update(p,s["Category"]!.GetValue<int>(),s["Action"]!.GetValue<int>(),s["Sequence"]!.GetValue<long>(),t,SwordAllowed(p)&&s["Paused"]?.GetValue<bool>()!=true);
            if(TakeCue(t) is Cue c){hits.Add(new{elapsed=t,c.DownwardSpeed,c.Drop});Commit();}
        }
        Files.Save(Files.At("flick-motion-replay.json"),new{recording=Path.GetFullPath(path),impacts,cues=hits,result=impacts==0?"unsupported_old_recording_no_impact_hook":"observed",controller_output="not_opened"});Clear();Console.WriteLine($"Impact markers={impacts}; cues={hits.Count}. Old action-number recordings cannot validate this detector.");return 0;
    }
}
