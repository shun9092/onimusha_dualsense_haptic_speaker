using System.Text.Json.Nodes;
namespace OnimushaDualSense;
// Attack-break marks a candidate action. Only player hit postprocess may produce the contact effect.
static class StaggerFinisher
{
    public const string FallbackId="prototype_stagger_finisher",CutPrefix="stagger:cut:";
    public record Preemption(long Sequence,long Frame,double Time);
    public record Request(string Id,long Sequence,long Frame,double Time,JsonNode? Switches,string Signature);
    static readonly HashSet<string> eligible=[];static readonly HashSet<long> sourceSequences=[];static readonly HashSet<string> hitKeys=[];
    static readonly Queue<Request> pending=[];static readonly Queue<Preemption> preemptions=[];
    static double actionUntil=double.NegativeInfinity,lastHit=double.NegativeInfinity;
    static readonly object auditGate=new();
    static long auditStarts,auditFrames,auditCompleted,auditInterrupted,auditSkipped;
    static float auditPeak;static double auditEnergy;static string auditEnd="none";
    public static bool IsContactSample(string id)=>id=="ext:"+FallbackId;
    public static object OutputAudit {get{lock(auditGate)return new{starts=auditStarts,rendered_frames=auditFrames,rendered_seconds=auditFrames/48000.0,peak=auditPeak,energy=auditEnergy,completed=auditCompleted,interrupted=auditInterrupted,age_skipped_frames=auditSkipped,last_end=auditEnd};}}
    public static void AuditStart(){lock(auditGate)auditStarts++;}
    public static void AuditRender(int frames,float peak,double energy){lock(auditGate){auditFrames+=frames;auditPeak=Math.Max(auditPeak,peak);auditEnergy+=energy;}}
    public static void AuditSkip(long frames){lock(auditGate)auditSkipped+=frames;}
    public static void AuditEnd(string reason){lock(auditGate){if(reason=="completed")auditCompleted++;else auditInterrupted++;auditEnd=reason;}}
    public static float ContactPeak {get;private set;}=.78f;
    static float contactLevel=1;
    static long lastStart=-1,epoch;
    static string resultAttack="";
    static bool zeroBaseline;
    static readonly HashSet<string> resultKeys=[];
    public static string LastHitReason {get;private set;}="not_observed";
    public static void Clear(){resultAttack="";zeroBaseline=false;resultKeys.Clear();lastStart=-1;epoch=0;LastHitReason="not_observed";pending.Clear();preemptions.Clear();sourceSequences.Clear();hitKeys.Clear();actionUntil=lastHit=double.NegativeInfinity;}
    public static bool ObserveResults(JsonNode? result,int category,int action,long bits,long seq,long frame,double now,bool allowed,bool nativeZeroBaseline=false)
    {
        if(!allowed||category!=2||action!=72||bits!=262144){resultAttack="";zeroBaseline=false;resultKeys.Clear();return false;}
        if(result?["available"]?.GetValue<bool>()!=true||result["owner_is_player"]?.GetValue<bool>()!=true)return false;
        if(result["identity"]?["AttackInfoID"]==null||result["info_address"]==null||result["count"]==null)return false;
        string identity=result["info_address"]+":"+result["identity"]!["AttackInfoID"]+":"+result["identity"]?["AttackStartTime"];
        int count=result["count"]!.GetValue<int>();if(count<0||result["truncated"]?.GetValue<bool>()==true)return false;
        bool newAttack=identity!=resultAttack;
        if(newAttack){resultAttack=identity;zeroBaseline=false;resultKeys.Clear();}
        if(nativeZeroBaseline&&!zeroBaseline)resultKeys.Clear();
        if(count==0||nativeZeroBaseline)zeroBaseline=true;
        bool emitted=false;
        foreach(var row in result["results"] as JsonArray??[])
        {
            string address=row?["address"]?.ToString()??"",target=row?["references"]?["app.cAttackInfoBase.cResult.<Target>k__BackingField"]?["address"]?.ToString()??"";
            int? type=row?["values"]?["app.cAttackInfoBase.cResult.<Type>k__BackingField"]?["value"]?.GetValue<int>();
            if(address.Length==0||target.Length==0||target=="0"||type!=0)continue;
            if(!resultKeys.Add(address+":"+target))continue;
            if(!zeroBaseline||now-lastHit<.06)continue;
            lastHit=now;LastHitReason=nativeZeroBaseline?"native_attack_result_registered":"new_player_attack_result_after_empty_baseline";
            long contactSeq=10000000+seq;pending.Enqueue(new(FallbackId,-contactSeq,frame,now,null,identity));preemptions.Enqueue(new(contactSeq,frame,now));emitted=true;
        }
        return emitted;
    }
    public static string Signature(JsonNode h)
    {var c=h["context"];return $"{c?["action_ids"]?["base"]?["_Category"]}/{c?["action_ids"]?["base"]?["_Index"]}/bits:{c?["action_bits"]}/sub:{c?["action_ids"]?["sub"]?["_Category"]}/{c?["action_ids"]?["sub"]?["_Index"]}";}
    public static bool Known(JsonNode h)=>h["context"]?["action_ids"]?["base"]?["_Category"]?.GetValue<int>()==2&&h["context"]?["action_ids"]?["base"]?["_Index"]?.GetValue<int>()==72&&(h["context"]?["action_bits"]?.GetValue<long>()??0)==262144;
    public static void Register(IDictionary<string,float[]> samples,ExtendedEffects effects)
    {
        contactLevel=Configuration.Read().Gain is float g&&g>0?1/g:0;
        Clear();eligible.Clear();foreach(var e in effects.Available.Values.Where(e=>e.Kind is "attack" or "contact" or "special_motion" or "native_haptic"))eligible.Add(e.Id);
        ContactPeak=Files.Read(Files.At("config.json"))["stagger_finisher_contact_peak"]?.GetValue<float>()??.78f;
        if(!float.IsFinite(ContactPeak)||ContactPeak<.1||ContactPeak>.8)throw new InvalidDataException("stagger_finisher_contact_peak must be .1...8");
        int frames=11520;var material=new float[frames*2];var references=new List<string>();
        foreach(var pair in new[]{("sound_1716219749",1f),("sound_1167558127",.6f),("sound_1816713162",.6f)})
        {
            if(!effects.SoundChoices.TryGetValue(pair.Item1,out var choices)||choices.Length==0||!effects.CutSamples.TryGetValue(choices[0].SampleId,out string? cut))throw new InvalidDataException("Missing original Issen contact reference: "+pair.Item1);
            float[] source=samples[cut];int first=Math.Max(0,UserImpact.Onset(source));references.Add(cut);
            for(int n=0;n<material.Length&&n+first*2<source.Length;n++)material[n]+=source[n+first*2]*pair.Item2;
        }
        for(int f=0;f<frames;f++)
        {
            double attack=Math.Min(1,f/48.0),release=Math.Min(1,(frames-1-f)/960.0);float envelope=(float)(attack*release);
            material[f*2]*=envelope;material[f*2+1]*=envelope;
        }
        float peak=material.Max(Math.Abs);if(peak<.00001)throw new InvalidDataException("Silent contact reference");
        float requestedGain=Files.Read(Files.At("config.json"))["stagger_finisher_contact_gain"]?.GetValue<float>()??1.5f;
        if(!float.IsFinite(requestedGain)||requestedGain<.1f||requestedGain>2f)throw new InvalidDataException("Invalid stagger contact gain");
        float baselinePeak=ContactPeak;int limited=0;
        for(int n=0;n<material.Length;n++){float value=material[n]*baselinePeak/peak*requestedGain;if(Math.Abs(value)>.85f)limited++;material[n]=Math.Clamp(value,-.85f,.85f);}
        ContactPeak=material.Max(Math.Abs);
        samples["ext:"+FallbackId]=material;effects.Available[FallbackId]=new(FallbackId,"powers",15,.05,.24,0,0,1,Family:"cut");
        Files.Save(Files.At("stagger-contact-material.json"),new{references,seconds=.24,requested_gain=requestedGain,baseline_peak=baselinePeak,limited_samples=limited,target_output_peak=ContactPeak,rms=Math.Sqrt(material.Average(v=>(double)v*v)),master_gain_compensated=true,controller_output="not_opened"});
    }
    public static bool ImpactEvent(JsonNode hook,double now){if(!Known(hook))return false;long seq=hook["seq"]?.GetValue<long>()??-1;if(seq!=lastStart){epoch++;lastStart=seq;}actionUntil=now+.3;return true;}
    public static void ObserveAction(int category,int action,long bits,double now)
    {actionUntil=category==2&&action==72&&bits==262144?now+.3:double.NegativeInfinity;}
    // 262144 also occurs on ordinary attacks (observed 2/320,321,330).
    // The primary bridge can cancel a known finisher, but this shared bit alone
    // must never establish one and mute all ordinary weapon feedback.
    public static void SetPrimaryState(long bits,double now,bool allowed){if(!allowed||bits!=262144)actionUntil=double.NegativeInfinity;}
    public static void SoundEvent(JsonNode ev,double now,bool allowed)
    {if(allowed&&eligible.Contains(ev["id"]?.ToString()??"")&&ev["seq"]?.GetValue<long>() is long seq){sourceSequences.Add(seq);if(sourceSequences.Count>1024)sourceSequences.Clear();}}
    public static bool MuteSource(string id,long seq,double now)=>id!=FallbackId&&eligible.Contains(id)&&sourceSequences.Contains(seq)&&now<=actionUntil;
    public static bool HitEvent(JsonNode h,double now)
    {
        string name=h["name"]?.ToString()??"";
        if(name=="player_attack_sensor_hit"){LastHitReason="incoming_sensor_diagnostic_only";return false;}
        if(!Known(h)){LastHitReason="unmapped_action";return false;}
        if(name!="player_attack_hit"||h["seq"]?.GetValue<long>() is not long seq){LastHitReason="not_contact_path";return false;}
        string attack=h["context"]?["attack_id"]?.ToString()??"",hit=h["context"]?["hit_id"]?.ToString()??"",address=h["context"]?["hit_address"]?.ToString()??"";
        string key=attack.Length>0&&hit.Length>0?$"{epoch}:ids:{attack}:{hit}":address.Length>0?$"{epoch}:payload:{address}":"";
        if(key.Length==0){LastHitReason="hit_payload_missing";return false;}
        if(hitKeys.Contains(key)||now-lastHit<.06){LastHitReason="duplicate_or_same_contact_window";return false;}
        hitKeys.Add(key);if(hitKeys.Count>512){hitKeys.Clear();hitKeys.Add(key);}lastHit=now;LastHitReason=name=="player_attack_sensor_hit"?"sensor_contact_candidate":"postprocess_contact";
        long frame=h["frame"]?.GetValue<long>()??0;pending.Enqueue(new(FallbackId,-seq,frame,now,null,Signature(h)));preemptions.Enqueue(new(seq,frame,now));return true;
    }
    public static Preemption[] TakePreemptions(double now,bool allowed)
    {var result=new List<Preemption>();while(preemptions.TryDequeue(out var p))if(allowed&&now-p.Time is >=0 and <=.25)result.Add(p);return result.ToArray();}
    public static Request[] Take(double now,bool allowed)
    {if(!allowed){Clear();return [];}var result=new List<Request>();while(pending.TryDequeue(out var r))if(now-r.Time is >=0 and <=.25)result.Add(r);return result.ToArray();}
    public static bool Promote(string id,long seq,double now)=>false;
    public static void Skipped(string id,long seq,string reason){}
    public static void Played(string id,long seq){}
    public static float OutputLevel(string id,long seq,double now)=>id==FallbackId?contactLevel:1;
    public static string PrepareCut(IDictionary<string,float[]> samples,string source)=>source;
    static JsonNode Hook(bool hit=false,int action=72)=>new JsonObject{["name"]=hit?"player_attack_hit":"player_attack_break_other",["seq"]=hit?2L:1L,["frame"]=100L,["context"]=new JsonObject{["attack_id"]="a",["hit_id"]="b",["action_bits"]=262144L,["action_ids"]=new JsonObject{["base"]=new JsonObject{["_Category"]=2,["_Index"]=action}}}};
    public static void Check(IDictionary<string,float[]> samples,ExtendedEffects effects)
    {
        Register(samples,effects);ImpactEvent(Hook(),1);SetPrimaryState(262144,1,true);
        var e=new JsonObject{["id"]="sound_4148582128",["seq"]=10L};SoundEvent(e,1.01,true);
        if(!MuteSource("sound_4148582128",10,1.01)||Take(1.1,true).Length!=0||TakePreemptions(1.1,true).Length!=0)throw new Exception("Candidate start suppresses speculative sound but cannot vibrate or preempt");
        for(int i=1;i<=60;i++){ObserveAction(2,72,262144,1+i*.1);if(Take(1+i*.1,true).Length!=0)throw new Exception("Long approach cannot create timed fallback");}
        if(!HitEvent(Hook(true),7.1)||TakePreemptions(7.1,true).Length!=1||Take(7.1,true).Length!=1||HitEvent(Hook(true),7.2))throw new Exception("Actual hit outputs once and preempts");
        Clear();var sensor=Hook(true);sensor["name"]="player_attack_sensor_hit";sensor["context"]!["attack_id"]=null;sensor["context"]!["hit_id"]=null;sensor["context"]!["hit_address"]="fixture-hit";
        if(HitEvent(sensor,7.3)||Take(7.3,true).Length!=0)throw new Exception("Incoming player sensor must never synthesize outgoing finisher contact");
        if(HitEvent(Hook(true,88),8))throw new Exception("Issen/unknown type must keep original handling");
        ObserveAction(2,7,0,8);if(MuteSource("sound_4148582128",10,8))throw new Exception("Canceled action must release source gate");
        int restored=0;
        foreach(string id in eligible)
        foreach(int action in new[]{320,321,330,7,88})
        {
            Clear();ObserveAction(2,action,262144,10);SetPrimaryState(262144,10,true);
            SoundEvent(new JsonObject{["id"]=id,["seq"]=55L},10,true);
            if(MuteSource(id,55,10))throw new Exception("Shared attack bit muted non-finisher: "+id+" action="+action);
            restored++;
        }
        Clear();SetPrimaryState(262144,10,true);SoundEvent(e,10,true);
        if(MuteSource("sound_4148582128",10,10))throw new Exception("Unknown action must not mute source solely from shared primary bit");
        Files.Save(Files.At("attack-restoration-check.json"),new{result="passed",non_finisher_route_cases=restored,shared_bit_alone_never_mutes=true,known_finisher_wait_preserved=true,controller_output="not_opened"});
        Clear();HitEvent(Hook(true),9);if(Take(9.1,false).Length!=0)throw new Exception("Pause must discard hit");Clear();
    }
    public static void CheckQueue(IDictionary<string,float[]> samples,ExtendedEffects effects)
    {
        Clear();double clock=1;var logs=new List<string>();var mixer=new Mixer(samples,Configuration.Read().Gain,()=>clock){CatchUpToWallClock=false};var q=new FeedbackQueue(mixer,effects,logs.Add,()=>clock);
        q.SetDefense("deflect",clock);q.Extended("prototype_deflect_fallback",1,99,clock);q.Dispatch(true,clock);if(!mixer.Playing)throw new Exception("Requires active defense tail");
        ImpactEvent(Hook(),1);if(Take(1.2,true).Length!=0)throw new Exception("No start feedback");
        ObserveResults(ResultFixture(),2,72,262144,10,99,1.3,true);clock=2;ObserveResults(ResultFixture(1),2,72,262144,11,100,clock,true);foreach(var p in TakePreemptions(clock,true))q.BeginFinisher(p,clock);
        var output=new float[4096];mixer.Fill(output,1024);if(output.Any(v=>v!=0))throw new Exception("Actual hit must retire prior defense");
        var r=Take(clock,true).Single();q.Extended(r.Id,r.Sequence,r.Frame,r.Time,r.Switches,"issen");q.Dispatch(true,clock);
        double peak=0,energy=0;long count=0;for(int i=0;i<12;i++){mixer.Fill(output,1024);peak=Math.Max(peak,output.Max(Math.Abs));foreach(float v in output){energy+=v*v;count++;}}
        if(peak<ContactPeak*.99||peak>ContactPeak+.00001||!logs.Any(l=>l.Contains("PLAY id=")))throw new Exception("Contact PCM must reach intended peak independently of global gain");
        Files.Save(Files.At("stagger-contact-check.json"),new{no_start_feedback=true,six_second_approach_silent=true,actual_hit_preempts=true,duplicate_hit_rejected=true,output_peak=peak,target=ContactPeak,rms_four_channels=Math.Sqrt(energy/count),controller_output="not_opened",result="passed"});q.Clear();Clear();
    }
    public static void CheckProbe(IDictionary<string,float[]> samples)
    {
        Clear();string fixture=Path.Combine(Files.Data("startup-fixtures"),"contact-"+Guid.NewGuid().ToString("N"));string data=Path.Combine(fixture,"reframework","data");Directory.CreateDirectory(data);
        var mixer=new Mixer(samples,Configuration.Read().Gain);double now=Files.Now;
        using(var controller=new PrototypeController(fixture,mixer))
        {
            controller.Update(now,false,false);string token=Files.Read(Path.Combine(data,"onimusha_direction_probe_control.json"))["token"]!.ToString();
            JsonObject Sample(long seq,double elapsed,JsonNode results)=>new(){["seq"]=seq,["clock"]=10+elapsed,["elapsed"]=elapsed,["frame"]=100L+seq,["action_bits"]=262144L,["action_ids"]=new JsonObject{["base"]=new JsonObject{["_Category"]=2,["_Index"]=72}},["outgoing_attack_results"]=results};
            var state=new JsonObject{["probe_version"]="0.21.0",["token"]=token,["active"]=true,["simulation_tick_age"]=0,["pause_observation"]=new JsonObject{["available"]=true,["is_paused"]=false},["hook_events"]=new JsonArray(),["samples"]=new JsonArray(Sample(1,0,ResultFixture()),Sample(2,.05,ResultFixture(1)))};
            Files.Atomic(Path.Combine(data,"onimusha_direction_probe.json"),state);
            controller.Update(now+.1,true,true);
            if(controller.Blocked||Take(now+.1,true).Length!=1||TakePreemptions(now+.1,true).Length!=1)throw new Exception("Actual hit probe publication must reach contact/preemption request through controller");
        }
        Clear();mixer.Stop();
    }
    static JsonNode ResultFixture(int count=0)
    {
        var q=JsonNode.Parse("""{"available":true,"owner_is_player":true,"info_address":"attack-fixture","identity":{"AttackInfoID":1,"AttackStartTime":1},"count":0,"results":[],"truncated":false}""")!;
        q["count"]=count;if(count>0)q["results"]!.AsArray().Add(JsonNode.Parse("""{"address":"result-fixture","references":{"app.cAttackInfoBase.cResult.<Target>k__BackingField":{"address":"target-fixture"}},"values":{"app.cAttackInfoBase.cResult.<Type>k__BackingField":{"value":0}}}"""));return q;
    }
    public static void CheckResults()
    {
        Clear();ObserveResults(ResultFixture(),2,72,262144,1,99,1,true);if(Take(1.1,true).Length!=0)throw new Exception("Empty result is not contact");
        if(!ObserveResults(ResultFixture(1),2,72,262144,2,100,1.3,true)||Take(1.3,true).Length!=1||TakePreemptions(1.3,true).Length!=1)throw new Exception("New player result must request contact");
        if(ObserveResults(ResultFixture(1),2,72,262144,3,101,1.4,true)||Take(1.4,true).Length!=0)throw new Exception("Persistent result cannot retrigger");
        Clear();if(ObserveResults(ResultFixture(1),2,72,262144,4,102,2,true))throw new Exception("Startup with retained result must remain silent");
        Clear();var other=ResultFixture();other["owner_is_player"]=false;ObserveResults(other,2,72,262144,5,103,3,true);other=ResultFixture(1);other["owner_is_player"]=false;if(ObserveResults(other,2,72,262144,6,104,3.2,true))throw new Exception("Other attacker result must not qualify");
        Clear();if(!ObserveResults(ResultFixture(1),2,72,262144,7,105,4,true,true)||Take(4,true).Length!=1)throw new Exception("Native empty-before registration is explicit baseline");
        if(ObserveResults(ResultFixture(1),2,72,262144,8,106,4.1,true))throw new Exception("Native and snapshot cannot duplicate");Clear();
    }
    public static void CheckAudit(IDictionary<string,float[]> samples)
    {
        long starts,frames,interrupted,completed;lock(auditGate){starts=auditStarts;frames=auditFrames;interrupted=auditInterrupted;completed=auditCompleted;}
        var mixer=new Mixer(samples,Configuration.Read().Gain){CatchUpToWallClock=false};var output=new float[1024];
        mixer.Play("ext:"+FallbackId,level:contactLevel);mixer.Fill(output,256);mixer.Stop("selftest_interrupt");
        lock(auditGate)if(auditStarts!=starts+1||auditFrames<frames+256||auditInterrupted!=interrupted+1||auditEnd!="selftest_interrupt")throw new Exception("PCM audit must capture partial rendering and explicit stop cause");
        mixer.Play("ext:"+FallbackId,level:contactLevel);for(int i=0;i<46;i++)mixer.Fill(output,256);
        lock(auditGate)if(auditCompleted!=completed+1)throw new Exception("PCM audit must capture full contact completion");
        Files.Save(Files.At("stagger-output-audit-check.json"),new{result="passed",audit=OutputAudit,controller_output="not_opened"});mixer.Stop();
    }
    public static int Replay(string path)
    {
        Clear();var hits=new List<object>();double? start=null;bool lastKnown=false;
        foreach(string line in File.ReadLines(path))
        {
            var p=JsonNode.Parse(line)?["payload"];if(p?["type"]?.ToString()!="sample")continue;var s=p["state"]!;
            int category=s["Category"]!.GetValue<int>(),action=s["Action"]!.GetValue<int>();long bits=s["ActionBits"]!.GetValue<long>();double now=s["Elapsed"]!.GetValue<double>();
            bool known=category==2&&action==72&&bits==262144;if(known&&!lastKnown)start=now;lastKnown=known;
            ObserveResults(p["outgoing_attack_results"],category,action,bits,s["Sequence"]!.GetValue<long>(),0,now,s["Paused"]?.GetValue<bool>()!=true);
            TakePreemptions(now,true);foreach(var r in Take(now,true))hits.Add(new{elapsed=now,after_start=now-start,source=r.Signature});
        }
        Files.Save(Files.At("stagger-result-replay.json"),new{recording=Path.GetFullPath(path),hits,method="empty player-owned attack result list to new type0 target record; no fixed delay",controller_output="not_opened",result=hits.Count>0?"passed":"insufficient"});Clear();if(hits.Count==0)throw new Exception("No new result contacts in recording");Console.WriteLine($"PASS: {hits.Count} new player result contacts; stale results do not retrigger.");return 0;
    }
}
