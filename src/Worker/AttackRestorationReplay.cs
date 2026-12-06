using System.Text.Json.Nodes;
namespace OnimushaDualSense;

// Recheck the exact recorded events that were wrongly gated. Isolated routing
// and generated PCM only: this does not establish in-game or physical delivery.
static class AttackRestorationReplay
{
    public static int Run(string path)
    {
        var root=Files.Read(Files.At("config.json"));
        PreparedWaves.ReadOnlyCachePath=Path.Combine(root["original_mod"]!.ToString(),"data","waves");
        UserProfiles.Load();PrototypeHost.Enabled=true;OriginalHaptics.PrototypeOwnsOutput=false;PrototypeHost.CurrentSpecialKind="";
        var prepared=PreparedWaves.Load();using var samples=prepared.Samples;
        DefenseAnchors.Configure(samples,prepared.Effects);OriginalHaptics.Load(samples,prepared.Effects);StaggerFinisher.Register(samples,prepared.Effects);
        double clock=100;var logs=new List<string>();var mixer=new Mixer(samples,Configuration.Read().Gain,()=>clock){CatchUpToWallClock=false};
        var queue=new FeedbackQueue(mixer,prepared.Effects,logs.Add,()=>clock);var results=new List<object>();
        foreach(var row in Files.Read(path)["wrongly_gated_events"] as JsonArray??[])
        {
            clock+=2;queue.Clear();logs.Clear();StaggerFinisher.Clear();
            var ev=row!["recorded_event"]!;string id=ev["id"]!.ToString();long seq=ev["seq"]!.GetValue<long>();
            StaggerFinisher.ObserveAction(row["category"]!.GetValue<int>(),row["action"]!.GetValue<int>(),row["bits"]!.GetValue<long>(),clock);
            StaggerFinisher.SetPrimaryState(row["bits"]!.GetValue<long>(),clock,true);StaggerFinisher.SoundEvent(ev,clock,true);
            if(StaggerFinisher.MuteSource(id,seq,clock))throw new Exception("Recorded ordinary attack still muted: "+id);
            string defense=ev["defense_kind"]?.ToString()??row["defense"]?.ToString()??"none";queue.SetDefense(defense,clock);
            queue.Extended(id,seq,ev["frame"]!.GetValue<long>(),clock,ev["switches"],ev["technique"]?.ToString()??"",defense);queue.Dispatch(true,clock);
            if(!logs.Any(l=>l.Contains("PLAY ")))throw new Exception("Restored event did not reach mixer: "+string.Join(";",logs));
            var output=new float[4096];double peak=0;
            for(int i=0;i<64;i++){mixer.Fill(output,1024);peak=Math.Max(peak,output.Max(Math.Abs));}
            if(peak<=.00001||!double.IsFinite(peak))throw new Exception("Restored attack generated silent PCM: "+id);
            results.Add(new{id,seq,category=row["category"]!.GetValue<int>(),action=row["action"]!.GetValue<int>(),peak,result="PCM_generated"});
        }
        if(results.Count==0)throw new Exception("No recorded regression cases");
        Files.Save(Files.At("attack-restoration-replay.json"),new{result="passed",count=results.Count,results,recording_evidence=Path.GetFullPath(path),controller_output="not_opened",limitations="isolated event replay; not full game timeline or device delivery"});
        Console.WriteLine($"PASS: {results.Count} recorded non-finisher events restored to PCM; no device opened.");return 0;
    }
}
