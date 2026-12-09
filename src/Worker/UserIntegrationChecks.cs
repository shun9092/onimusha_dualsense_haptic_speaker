using System.Text.Json.Nodes;
namespace OnimushaDualSense;
static class UserIntegrationChecks
{
    public static int Run()
    {
        if(!PrototypeHost.DurationAllowed(1800,true)||PrototypeHost.DurationAllowed(300,false))throw new Exception("Play mode duration contract");
        static void Check(bool value,string message){if(!value)throw new Exception(message);}
        var root=Files.Read(Files.At("config.json"));
        PreparedWaves.ReadOnlyCachePath=Path.Combine(root["original_mod"]!.ToString(),"data","waves");
        UserProfiles.Load();PrototypeHost.Enabled=true;
        var prepared=PreparedWaves.Load();using var samples=prepared.Samples;
        DefenseAnchors.Configure(samples,prepared.Effects);OriginalHaptics.Load(samples,prepared.Effects);SheatheRuntime.Register(prepared.Effects);FlickMotion.Register(samples,prepared.Effects);StaggerFinisher.Register(samples,prepared.Effects);
        double clock=0;var mixer=new Mixer(samples,Configuration.Read().Gain,()=>clock){CatchUpToWallClock=false};
        var logs=new List<string>();var queue=new FeedbackQueue(mixer,prepared.Effects,logs.Add,()=>clock);
        string[] ids=prepared.Effects.Available.Values.Where(e=>e.Kind is "contact" or "guard" or "parry" or "deflect").Select(e=>e.Id).ToArray();long seq=0;int cases=0;
        foreach(string id in ids)foreach(string kind in new[]{"guard","parry","deflect"})
        {
            clock+=1;queue.Clear();logs.Clear();queue.SetDefense(kind,clock);queue.Extended(id,++seq,seq,clock,defenseKind:kind);queue.Dispatch(true,clock);
            Check(logs.Any(x=>x.Contains("PLAY ")&&x.Contains(kind=="parry"?"sample="+EventParry.Prefix:"sample="+UserImpact.Prefix+kind+":")),"Player defense must select profile: "+id+"/"+kind);cases++;
        }
        // An empty guard stance cannot queue audio. Only a contact event selects B.
        queue.Clear();queue.SetDefense("guard",++clock);queue.Dispatch(true,clock);Check(!mixer.Playing,"Guard stance alone must be silent");
        Check(samples[DefenseAnchors.Sample("guard")].Length<samples[DefenseAnchors.Sample("deflect")].Length,"Guard uses shorter B variant");
        Check(DefenseAnchors.Resolve("contact","none","guard",false)==null,"Explicit non-defense metadata stays non-defense");
        Check(DefenseAnchors.Resolve("contact","guard","parry",false)=="guard","Event guard metadata beats later parry state");
        Check(DefenseAnchors.Resolve("contact","guard","guard",true)==null,"Special cut not reclassified as guard");
        queue.Clear();logs.Clear();queue.SetDefense("guard",++clock);
        string guardId=ids.First(id=>prepared.Effects.Available[id].Kind=="guard");
        queue.Extended(guardId,++seq,seq,clock,defenseKind:"guard");queue.Dispatch(true,clock);var guardFirst=new float[1024];mixer.Fill(guardFirst,256);
        clock+=.1;queue.Extended(guardId,++seq,seq,clock,defenseKind:"guard");queue.Dispatch(true,clock);var guardAgain=new float[1024];mixer.Fill(guardAgain,256);
        Check(guardFirst.SequenceEqual(guardAgain)&&logs.Count(x=>x.Contains("PLAY "))==2,"Guard retriggers without stacking tails");
        logs.Clear();clock+=.01;queue.SetDefense("none",clock);queue.Extended("damage",++seq,seq,clock,defenseKind:"none");queue.Dispatch(true,clock);
        Check(logs.Any(x=>x.Contains("PLAY id=damage ")),"Guard tail cannot mask damage after guard break");
        Check(guardFirst.Where((v,i)=>i%4<2).All(v=>v==0),"Guard actuator channel routing");
        queue.Clear();logs.Clear();queue.SetDefense("none",++clock);queue.Extended("guard",++seq,seq,clock);queue.Dispatch(true,clock);
        Check(logs.Any(x=>x.Contains("PLAY ")&&x.Contains("sample="+UserImpact.Prefix+"guard:")),"Verified player guard fallback does not need lingering posture bits");
        Check(!OriginalHaptics.CanPlay("hybrid","guard",""),"Native wave cannot double guard");
        queue.Clear();logs.Clear();queue.SetDefense("none",++clock);PrototypeHost.CurrentSpecialKind="DEAD_HEAT";
        string clashId=ids.First(id=>DefenseAnchors.IsClash(prepared.Effects.Available[id].Kind,"DEAD_HEAT"));
        queue.Extended(clashId,++seq,seq,clock,technique:"deadheat");queue.Dispatch(true,clock);var first=new float[1024];mixer.Fill(first,256);
        clock+=.1;queue.Extended(clashId,++seq,seq,clock,technique:"deadheat");queue.Dispatch(true,clock);var second=new float[1024];mixer.Fill(second,256);
        Check(first.SequenceEqual(second),"Clash replaces previous tail");PrototypeHost.CurrentSpecialKind="";
        var synth=new UserSynth();var command=new SynthCommand("BOOST:EMBER",0,1,0,10,1,1,1,true);var buffer=new float[1024];
        synth.Mix(buffer,256,0,command,false);Check(buffer.All(v=>v==0),"Spark schedule begins with no bed");
        foreach(var blocked in new[]{command with{SwordReady=false},command with{Gauge=0},command with{LeaseUntil=-1}})
        {Array.Clear(buffer);synth.Mix(buffer,256,0,blocked,false);Check(buffer.All(v=>v==0),"Boost weapon/gauge/lease gate");}
        Array.Clear(buffer);synth.Mix(buffer,256,0,command,true);Check(buffer.All(v=>v==0),"Boost yields to original effect");
        EventParryChecks.Run(samples,prepared.Effects);
        StaggerFinisher.Check(samples,prepared.Effects);StaggerFinisher.CheckQueue(samples,prepared.Effects);StaggerFinisher.CheckProbe(samples);StaggerFinisher.CheckResults();StaggerFinisher.CheckAudit(samples);SheatheStepChecks.Run(samples,prepared.Effects);FlickMotion.Check();FlickMotion.CheckQueue(samples);FinisherFlick.Check();FinisherFlick.CheckQueue(samples);ParryMotion.Check();ParrySpatial.Check();ParryContact.Check();ParryKinematics.Check();ParryContrast.Check();ParryRollChecks.Run();ParryPoseStream.Check();ParryResearch.Check();ParryDirection.Check();ObservationChecks.Run();StartupProbeChecks.Run();PlayModeChecks.Run();ContactAndL2Checks.Run(samples);ResidualAndPostureChecks.Run();SheatheRuntime.Check();
        UserObservation.Read(JsonNode.Parse("{}")!);Check(!UserObservation.SwordReady&&UserObservation.Gauge==null,"Unknown weapon/gauge blocks ember");
        Check(UserProfiles.Deflect.Max(Math.Abs)<=.34001&&UserProfiles.Clash.Max(Math.Abs)<=.34001&&UserProfiles.Blade.Max(Math.Abs)<=.30001,"Profile bounds");
        Files.Save(Files.At("integration-selftest.json"),new{version="3.20.0",sheathe="sound + action 0/4; visibility-based seat timing proxy; other weapons untested",publication_race="exclusive write and partial JSON retain original snapshot expiry",startup_samples="missing/null/empty/partial then valid passed",result="passed",defense_cases=cases,guard_material="approved B onset at 95% signal level, shortened continuous tail",guard_stance="silent without contact event",guard_retrigger="passed; replaces tail",clash_tail_replacement="passed",boost_weapon_gauge_stale_gate="passed",boost_yields_to_original="passed",parry_continuous="source envelope and explicit stop; passed",controller_output="not_opened",game_observation="candidate fields; verify in gameplay",sword_contact_direction="not integrated"});
        Console.WriteLine("PASS: "+cases+" defense routes, tail replacement, boost gates, continuous parry; no controller opened.");return 0;
    }
}
