using System.Text.Json.Nodes;
namespace OnimushaDualSense;
static class SheatheReplay
{
    public static int Run(string path)
    {
        SheatheRuntime.Load();var events=new List<(double Time,JsonNode Data,bool Sample)>();
        foreach(string line in File.ReadLines(path))
        {
            var p=JsonNode.Parse(line)?["payload"];if(p==null)continue;
            if(p["type"]?.ToString()=="sample")events.Add((p["state"]!["Elapsed"]!.GetValue<double>(),p,true));
            else if(p["type"]?.ToString()=="weapon_sound")events.Add((p["data"]!["elapsed"]!.GetValue<double>(),p["data"]!,false));
        }
        int begin=SheatheRuntime.Starts,seat=SheatheRuntime.Seats;double prior=0;var starts=new List<object>();var ends=new List<object>();
        foreach(var e in events.OrderBy(e=>e.Time).ThenBy(e=>e.Sample?0:1))
        {
            // Advance only the audio renderer, bounded to the interval between observations.
            for(double at=prior;at<e.Time;at+=.01){SheatheRuntime.LeaseUntil=at+.02;SheatheRuntime.Mix(new float[1920],480,at);}
            prior=e.Time;int was=SheatheRuntime.Starts,wasSeat=SheatheRuntime.Seats;
            if(e.Sample)
            {
                var state=e.Data["state"]!;var sample=new JsonObject{["weapon_gate"]=e.Data["weapon_gate"]?.DeepClone(),["action_ids"]=new JsonObject{["base"]=new JsonObject{["_Category"]=state["Category"]?.DeepClone(),["_Index"]=state["Action"]?.DeepClone()}}};
                UserObservation.Read(sample);UserObservation.ObservedAt=e.Time;
                SheatheRuntime.Observe(e.Time);
            }
            else SheatheRuntime.Sound(e.Data,e.Time,e.Time);
            if(SheatheRuntime.Seats>wasSeat)ends.Add(new{elapsed=e.Time,duration=e.Time-SheatheRuntime.LastStart,walking=SheatheRuntime.Walking,profile=SheatheRuntime.MotionProfile,reason=SheatheRuntime.CompletionReason});
            if(SheatheRuntime.Starts>was)starts.Add(new{elapsed=e.Time,category=UserObservation.Category,action=UserObservation.Action});
        }
        int count=SheatheRuntime.Starts-begin,completions=SheatheRuntime.Seats-seat;
        if(count<1||completions<count)throw new Exception($"Recorded sheath replay lacks completion: starts={count}, seats={completions}");
        Files.Save(Files.At("sheathe-recording-replay.json"),new{recording=Path.GetFullPath(path),starts=count,seats=completions,episodes=starts,completions=ends,result="passed",scope="sample+sound timeline; full live suppression and render scheduling pending",controller_output="not_opened"});
        SheatheRuntime.Cancel();Console.WriteLine($"PASS: recorded sheath starts={count}, completions={completions}; no controller opened.");return 0;
    }
}
