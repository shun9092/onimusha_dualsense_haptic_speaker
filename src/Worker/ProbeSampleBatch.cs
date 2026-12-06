using System.Text.Json.Nodes;
namespace OnimushaDualSense;
static class ProbeSampleBatch
{
    public static IEnumerable<JsonObject> Valid(JsonNode state)
    {
        if(state["samples"] is not JsonArray rows)yield break;
        foreach(var node in rows)
        {
            if(node is not JsonObject sample||sample["seq"] is not JsonValue seq||sample["elapsed"] is not JsonValue elapsed)continue;
            if(!seq.TryGetValue<long>(out _)||!elapsed.TryGetValue<double>(out double time)||!double.IsFinite(time))continue;
            yield return sample;
        }
    }
    public static JsonObject? Latest(JsonNode state)=>Valid(state).LastOrDefault();
}
static class StartupProbeChecks
{
    public static void Run()
    {
        string fixture=Path.Combine(Files.Data("startup-fixtures"),Guid.NewGuid().ToString("N"));
        string data=Path.Combine(fixture,"reframework","data");Directory.CreateDirectory(data);
        var mixer=new Mixer(new Dictionary<string,float[]>(),1);
        using var controller=new PrototypeController(fixture,mixer);
        FlickMotion.Clear();controller.OutputHealth(0,0,0,false);
        controller.Update(Files.Now,false,false);
        controller.OutputHealth(.013,0,0,false);
        var control=Files.Read(Path.Combine(data,"onimusha_direction_probe_control.json"));
        var state=new JsonObject{["probe_version"]="0.9.0",["token"]=control["token"]!.ToString(),["active"]=true,["simulation_tick_age"]=0,
            ["pause_observation"]=new JsonObject{["available"]=true,["is_paused"]=false}};
        JsonNode?[] batches=[null,new JsonArray(),new JsonArray((JsonNode?)null),new JsonArray(new JsonObject()),new JsonArray(new JsonObject{["seq"]="bad",["elapsed"]=0})];
        int i=0;
        foreach(var batch in batches)
        {
            state["samples"]=batch?.DeepClone();Write();controller.Update(Files.Now+(++i)*.1,true,true);
            if(!controller.Blocked||controller.OwnsOutput)throw new Exception("Empty/partial startup samples must wait silently");
        }
        state.Remove("samples");Write();controller.Update(Files.Now+(++i)*.1,true,true);
        if(!controller.Blocked)throw new Exception("Missing samples startup gate");
        state["samples"]=new JsonArray(new JsonObject{["seq"]=1,["elapsed"]=.1});Write();controller.Update(Files.Now+(++i)*.1,true,true);
        if(controller.Blocked)throw new Exception("First valid sample must resume without restart");
        state["samples"]=null;Write();controller.Update(Files.Now+(++i)*.1,true,true);
        if(!controller.Blocked)throw new Exception("Null sample regression after valid state");
        state["samples"]=new JsonArray((JsonNode?)null,new JsonObject{["seq"]=2,["elapsed"]=.2},(JsonNode?)null);Write();controller.Update(Files.Now+(++i)*.1,true,true);
        if(controller.Blocked)throw new Exception("Null entries must not hide valid sample");
        string path=Path.Combine(data,"onimusha_direction_probe.json");
        state["samples"]=new JsonArray(new JsonObject{["seq"]=3,["elapsed"]=.3});Write();
        using(var busy=new FileStream(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None))
        {
            controller.Update(Files.Now+(++i)*.1,true,true);
            if(controller.Blocked)throw new Exception("Transient publisher lock must not discard fresh accepted state");
        }
        File.WriteAllText(path,"{");controller.Update(Files.Now+(++i)*.1,true,true);
        if(controller.Blocked)throw new Exception("Partial JSON must not discard fresh accepted state");
        Write();File.SetLastWriteTimeUtc(path,DateTime.UtcNow.AddSeconds(-1));controller.Update(Files.Now+(++i)*.1,true,true);
        if(!controller.Blocked)throw new Exception("Retained snapshot must still expire at original timestamp");
        state["samples"]=new JsonArray(new JsonObject{["seq"]=4,["elapsed"]=.4});Write();controller.Update(Files.Now+(++i)*.1,true,true);
        if(controller.Blocked)throw new Exception("Publisher recovers without restarting companion");
        state["samples"]=new JsonArray(new JsonObject{["seq"]=3,["elapsed"]=.3,["engine_time"]=new JsonObject{["scene_time_scale"]="bad"}});Write();controller.Update(Files.Now+(++i)*.1,true,true);
        if(!controller.Blocked)throw new Exception("Malformed fresh state must not refresh old gameplay");
        state["probe_version"]="0.10.0";state["samples"]=new JsonArray(new JsonObject{["seq"]=4,["elapsed"]=.4});
        state["weapon_sound_events"]=new JsonArray(new JsonObject{["seq"]=1,["event"]="123",["source"]="Player_00"});Write();controller.Update(Files.Now+(++i)*.1,true,true);
        if(controller.Blocked)throw new Exception("New weapon/gauge probe format must resume");
        void Write()=>File.WriteAllText(Path.Combine(data,"onimusha_direction_probe.json"),state.ToJsonString());
    }
}
