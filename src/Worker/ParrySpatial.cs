using System.Numerics;
using System.Text.Json.Nodes;
namespace OnimushaDualSense;
static class ParrySpatial
{
    record Observation(double Pan,double Expires);
    static Observation observation=new(0,0);
    static bool enabled;
    public static void Load()=>enabled=Files.Read(Files.At("config.json"))["parry_direction_mode"]?.ToString()is "blade_orientation_preview" or "contact_candidate_preview";
    public static void Clear()=>Volatile.Write(ref observation,new(0,0));
    public static double Target(double now){if(ParryContact.Target(now) is double contact)return contact;if(ParryKinematics.Pan(now) is double motion)return motion;var s=Volatile.Read(ref observation);return enabled&&now<=s.Expires?s.Pan:0;}
    static Vector3? Point(JsonNode? n)
    {
        if(n==null)return null;
        float x=n["x"]?.GetValue<float>()??float.NaN,y=n["y"]?.GetValue<float>()??float.NaN,z=n["z"]?.GetValue<float>()??float.NaN;
        return float.IsFinite(x)&&float.IsFinite(y)&&float.IsFinite(z)?new(x,y,z):null;
    }
    public static double? Measure(JsonNode sample)
    {
        var raw=sample["blade_joints"];var r=sample["camera_transform"]?["rotation"];
        if(raw?["available"]?.GetValue<bool>()!=true||r==null)return null;
        var entries=(raw["entries"] as JsonArray??[]).Where(e=>e?["weapon_type"]?.GetValue<int>()==0).ToArray();
        if(entries.Length!=1||entries[0]?["truncated"]?.GetValue<bool>()==true)return null;
        var joints=entries[0]?["joints"] as JsonArray??[];var chain=new List<Vector3>();
        for(int i=0;i<4;i++)
        {
            var matches=joints.Where(j=>j?["name"]?.ToString()==$"Blade_SCL_{i:00}").ToArray();
            if(matches.Length!=1||Point(matches[0]?["position"]) is not Vector3 p)return null;
            chain.Add(p);
        }
        for(int i=1;i<4;i++){float segment=Vector3.Distance(chain[i-1],chain[i]);if(segment<.02||segment>.8)return null;}
        var q=new Quaternion(r["x"]?.GetValue<float>()??float.NaN,r["y"]?.GetValue<float>()??float.NaN,r["z"]?.GetValue<float>()??float.NaN,r["w"]?.GetValue<float>()??float.NaN);
        if(!float.IsFinite(q.LengthSquared())||q.LengthSquared()<.5||q.LengthSquared()>1.5)return null;
        var axis=chain[3]-chain[0];float length=axis.Length();if(length<.15||length>2)return null;
        var screen=Vector3.Transform(axis,Quaternion.Conjugate(Quaternion.Normalize(q)))/length;
        if(Math.Sqrt(screen.X*screen.X+screen.Y*screen.Y)<.25)return 0;
        return Math.Abs(screen.X)<.08?0:.35*Math.Clamp(screen.X,-1,1);
    }
    public static void Update(JsonNode sample,double now,bool allowed)
    {
        var pan=allowed?Measure(sample):null;
        Volatile.Write(ref observation,new(pan??0,pan==null?0:now+.2));
    }
    public static int Replay(string path)
    {
        int samples=0,joints=0,valid=0,left=0,right=0,center=0;double min=1,max=-1;
        foreach(string line in File.ReadLines(path))
        {
            var p=JsonNode.Parse(line)?["payload"];if(p?["type"]?.ToString()!="sample")continue;samples++;
            if(p["blade_joints"]!=null)joints++;
            var pan=Measure(p);if(pan==null)continue;valid++;min=Math.Min(min,pan.Value);max=Math.Max(max,pan.Value);
            if(pan<-.03)left++;else if(pan>.03)right++;else center++;
        }
        if(valid<100||left==0||right==0)throw new Exception("Insufficient directional replay coverage");
        Files.Save(Files.At("parry-direction-replay.json"),new{recording=Path.GetFullPath(path),samples,joint_samples=joints,valid,left,right,center,min,max,contact_verified=false,method="blade axis preview, not contact trajectory",controller_output="not_opened",result="passed"});
        Console.WriteLine($"PASS: {valid}/{joints} joint samples classified; left={left}, right={right}, center={center}; no controller opened.");return 0;
    }
    public static void Check()
    {
        var sample=JsonNode.Parse("""{"blade_joints":{"available":true,"entries":[{"weapon_type":0,"joints":[{"name":"Blade_SCL_00","position":{"x":0,"y":0,"z":0}},{"name":"Blade_SCL_01","position":{"x":0.2,"y":0,"z":0}},{"name":"Blade_SCL_02","position":{"x":0.4,"y":0,"z":0}},{"name":"Blade_SCL_03","position":{"x":0.6,"y":0,"z":0}}]}]},"camera_transform":{"rotation":{"x":0,"y":0,"z":0,"w":1}}}""")!;
        if(Measure(sample) is not double right||Math.Abs(right-.35)>1e-5)throw new Exception("Blade screen-right pan");
        sample["camera_transform"]!["rotation"]!["y"]=1f;sample["camera_transform"]!["rotation"]!["w"]=0f;
        if(Measure(sample) is not double left||Math.Abs(left+.35)>1e-5)throw new Exception("Camera turn reverses side");
        bool saved=enabled;enabled=true;Update(sample,1,true);
        if(Target(1.1)>=0||Target(1.3)!=0)throw new Exception("Direction stale fallback");
        Update(sample,2,false);if(Target(2)!=0)throw new Exception("Menu/weapon gating");
        var voice=new EventParryVoice(new float[2]);double prior=0;
        for(int i=0;i<6000;i++)
        {var w=voice.SpatialWeights(i<3000?.65:-.65);if(Math.Abs(w.Left*w.Left+w.Right*w.Right-2)>1e-5||Math.Abs(w.Right-prior)>.005&&i>0)throw new Exception("Spatial energy and smooth reversal");prior=w.Right;}
        enabled=saved;Clear();
    }
}
