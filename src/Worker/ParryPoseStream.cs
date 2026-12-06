using System.Text.Json.Nodes;
namespace OnimushaDualSense;

// A small 50ms pose publication avoids losing intermediate reversals between
// large diagnostic snapshots. Failed reads never refresh the original lease.
sealed class ParryPoseStream
{
    readonly ChangedJsonReader reader=new();double nextRead,lastGood=double.NegativeInfinity;
    public long Sequence {get;private set;}
    public double ProbeClock {get;private set;}
    public bool Fresh(double now)=>now-lastGood<.18&&(DateTime.UtcNow-reader.LastWriteTimeUtc).TotalSeconds<.18;
    internal static JsonNode? Sample(JsonNode? state,string token)=>state?["token"]?.ToString()==token&&state["active"]?.GetValue<bool>()==true&&state["pause_observation"]?["available"]?.GetValue<bool>()==true&&state["pause_observation"]?["is_paused"]?.GetValue<bool>()==false&&state["sample"] is JsonObject sample?sample:null;
    public bool Update(string data,string token,double now,bool allowed)
    {
        if(!allowed){lastGood=double.NegativeInfinity;return false;}
        if(now<nextRead)return false;nextRead=now+.02;
        try
        {
            var state=reader.ReadChanged(Path.Combine(data,"onimusha_parry_pose.json"));if(state==null)return false;
            if(Sample(state,token) is not JsonNode sample||(DateTime.UtcNow-reader.LastWriteTimeUtc).TotalSeconds>=.18){lastGood=double.NegativeInfinity;return false;}
            ParryKinematics.Update(state,sample,now,true);lastGood=now;
            Sequence=sample["seq"]?.GetValue<long>()??0;ProbeClock=sample["clock"]?.GetValue<double>()??0;return true;
        }
        catch(Exception e) when(e is IOException or System.Text.Json.JsonException or InvalidOperationException){return false;}
    }
    public static void Check()
    {
        var state=JsonNode.Parse("""{"token":"a","active":true,"pause_observation":{"available":true,"is_paused":false},"sample":{"seq":1,"clock":1}}""")!;
        if(Sample(state,"a")==null||Sample(state,"b")!=null)throw new Exception("Fast pose token validation");
        state["pause_observation"]!["is_paused"]=true;if(Sample(state,"a")!=null)throw new Exception("Fast pose pause gate");
        state["pause_observation"]!["is_paused"]=false;state["active"]=false;if(Sample(state,"a")!=null)throw new Exception("Fast pose active gate");
        state["active"]=true;
        string folder=Path.Combine(Files.Data("startup-fixtures"),"fast-pose-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,"onimusha_parry_pose.json");File.WriteAllText(path,state.ToJsonString());
        var stream=new ParryPoseStream();
        if(!stream.Update(folder,"a",10,true)||!stream.Fresh(10))throw new Exception("Fresh pose publication");
        if(stream.Update(folder,"a",10.1,true)||stream.Fresh(10.3))throw new Exception("Duplicate pose must not extend lease");
        File.SetLastWriteTimeUtc(path,DateTime.UtcNow.AddSeconds(-1));if(stream.Update(folder,"a",10.4,true)||stream.Fresh(10.4))throw new Exception("Old file must not revive pose");
        File.WriteAllText(path,state.ToJsonString());if(!stream.Update(folder,"a",10.5,true))throw new Exception("Pose publisher recovery");
        File.WriteAllText(path,"{");stream.Update(folder,"a",10.6,true);if(!stream.Fresh(10.6)||stream.Fresh(10.8))throw new Exception("Partial write retains only original lease");
        File.WriteAllText(path,state.ToJsonString());stream.Update(folder,"wrong",11,true);if(stream.Fresh(11))throw new Exception("Wrong session must not revive pose");
    }
}
