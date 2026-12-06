using System.Text.Json.Nodes;
namespace OnimushaDualSense;
static class PlayModeChecks
{
    public static void Run()
    {
        bool saved=PrototypeHost.PlayMode;PrototypeHost.PlayMode=true;
        string fixture=Path.Combine(Files.Data("startup-fixtures"),"play-"+Guid.NewGuid().ToString("N"));
        string data=Path.Combine(fixture,"reframework","data");Directory.CreateDirectory(data);
        var before=Directory.GetFiles(Files.Data("prototype-tests")).ToHashSet();
        try
        {
            using var controller=new PrototypeController(fixture,new Mixer(new Dictionary<string,float[]>(),1));
            // Control is published on the first update, like the normal startup.
            controller.Update(Files.Now,false,false);var control=Files.Read(Path.Combine(data,"onimusha_direction_probe_control.json"));
            if(control["play_mode"]?.GetValue<bool>()!=true)throw new Exception("Play mode not sent to probe");
            var state=new JsonObject{["probe_version"]="0.26.0",["token"]=control["token"]!.ToString(),["active"]=true,["simulation_tick_age"]=0,
                ["pause_observation"]=new JsonObject{["available"]=true,["is_paused"]=false},
                ["samples"]=new JsonArray(new JsonObject{["seq"]=1,["elapsed"]=301d,["clock"]=301d})};
            File.WriteAllText(Path.Combine(data,"onimusha_direction_probe.json"),state.ToJsonString());
            controller.Update(Files.Now+301,true,true);if(controller.Blocked)throw new Exception("Play session stopped after the old five-minute deadline");
        }
        finally{PrototypeHost.PlayMode=saved;}
        var added=Directory.GetFiles(Files.Data("prototype-tests")).Where(p=>!before.Contains(p)).ToArray();
        foreach(string file in added)foreach(string line in File.ReadLines(file))
        {string? kind=JsonNode.Parse(line)?["payload"]?["type"]?.ToString();if(kind is not ("start" or "stop" or "output_health"))throw new Exception("Play mode wrote high-volume diagnostic rows");}
        Files.Save(Files.At("play-mode-check.json"),new{result="passed",past_five_minutes=true,detailed_rows_disabled=true,controller_output="not_opened"});
    }
}
