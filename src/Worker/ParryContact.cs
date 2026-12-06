using System.Numerics;
using System.Text.Json.Nodes;
namespace OnimushaDualSense;

// Experimental sensor position candidates. Geometric consistency is not proof of
// the engine field's coordinate space or the exact physical blade contact.
static class ParryContact
{
    record Observation(double Pan,double Expires,string Reason,long Sequence=0,double BladeFraction=0,double Distance=0,string Field="");
    static Observation observation=new(0,0,"not_observed");
    static bool enabled;
    public static object Status=>Volatile.Read(ref observation);
    public static void Load()=>enabled=Files.Read(Files.At("config.json"))["parry_direction_mode"]?.ToString()=="contact_candidate_preview";
    public static void Clear()=>Volatile.Write(ref observation,new(0,0,"reset"));
    public static double? Target(double now){var o=Volatile.Read(ref observation);return enabled&&now<=o.Expires&&o.Reason=="sensor_position_candidate"?o.Pan:null;}
    static Vector3? Point(JsonNode? n)
    {
        if(n==null)return null;
        float x=n["x"]?.GetValue<float>()??float.NaN,y=n["y"]?.GetValue<float>()??float.NaN,z=n["z"]?.GetValue<float>()??float.NaN;
        return float.IsFinite(x)&&float.IsFinite(y)&&float.IsFinite(z)?new(x,y,z):null;
    }
    static bool PositionField(string field)
    {string n=field.ToLowerInvariant();return (n.Contains("position")||n.Contains("contactpoint")||n.Contains("hitpoint")||n.EndsWith(".pos")||n.EndsWith("._pos"))&&!n.Contains("normal")&&!n.Contains("direction")&&!n.Contains("offset")&&!n.Contains("local");}
    internal static (double Fraction,double Distance,Vector3 Nearest)? Locate(Vector3 point,IReadOnlyList<Vector3> chain)
    {
        if(chain.Count!=4)return null;
        double total=0;var lengths=new double[3];
        for(int i=0;i<3;i++){lengths[i]=Vector3.Distance(chain[i],chain[i+1]);if(lengths[i]<.02||lengths[i]>.8)return null;total+=lengths[i];}
        if(total<.15||total>2)return null;
        double best=double.PositiveInfinity,u=0,offset=0;Vector3 closest=default;
        for(int i=0;i<3;i++)
        {
            var segment=chain[i+1]-chain[i];double t=Math.Clamp(Vector3.Dot(point-chain[i],segment)/segment.LengthSquared(),0,1);
            var p=chain[i]+segment*(float)t;double distance=Vector3.Distance(point,p);
            if(distance<best){best=distance;u=(offset+t*lengths[i])/total;closest=p;}offset+=lengths[i];
        }
        return (u,best,closest);
    }
    public static void Update(JsonNode state,JsonNode sample,double now,bool allowed)
    {
        void Reject(string reason)=>Volatile.Write(ref observation,new(0,0,reason));
        if(!allowed){Reject("gameplay_or_sword_gate");return;}
        if(!enabled){Reject("disabled");return;}
        double clock=sample["clock"]?.GetValue<double>()??double.NaN;
        var hooks=state["hook_events"] as JsonArray??[];
        // An incoming hit alone never means parry. Require the independent success confirmation.
        var confirmed=hooks.Where(h=>h?["name"]?.ToString()=="confirmed_defense:parry"&&h?["result"]?.GetValue<bool>()==true).ToArray();
        if(!double.IsFinite(clock)||(state["clock"]?.GetValue<double>()??clock)-clock>.12||!confirmed.Any(h=>Math.Abs((h?["clock"]?.GetValue<double>()??-1)-clock)<=.18)){Reject("no_fresh_parry_confirmation");return;}
        var rig=sample["blade_joints"];var entries=(rig?["entries"] as JsonArray??[]).Where(e=>e?["weapon_type"]?.GetValue<int>()==0).ToArray();
        if(rig?["available"]?.GetValue<bool>()!=true||entries.Length!=1||entries[0]?["truncated"]?.GetValue<bool>()==true||Math.Abs(clock-(rig["clock"]?.GetValue<double>()??clock))>.08){Reject("blade_unavailable_or_stale");return;}
        var joints=entries[0]?["joints"] as JsonArray??[];var chain=new List<Vector3>();
        for(int i=0;i<4;i++)
        {var matches=joints.Where(j=>j?["name"]?.ToString()==$"Blade_SCL_{i:00}").ToArray();if(matches.Length!=1||Point(matches[0]?["position"]) is not Vector3 p){Reject("blade_chain_incomplete");return;}chain.Add(p);}
        var r=sample["camera_transform"]?["rotation"];
        if(r==null){Reject("camera_unavailable");return;}
        var q=new Quaternion(r["x"]?.GetValue<float>()??float.NaN,r["y"]?.GetValue<float>()??float.NaN,r["z"]?.GetValue<float>()??float.NaN,r["w"]?.GetValue<float>()??float.NaN);
        if(!float.IsFinite(q.LengthSquared())||q.LengthSquared()<.5||q.LengthSquared()>1.5){Reject("invalid_camera");return;}
        var candidates=new List<(double Fraction,double Distance,Vector3 Nearest,string Field,long Seq)>();
        foreach(var h in hooks.Where(h=>h?["name"]?.ToString()=="player_attack_sensor_hit"&&h?["result"]?.GetValue<bool>()==true))
        {
            double hitClock=h?["clock"]?.GetValue<double>()??double.NaN;
            if(!double.IsFinite(hitClock)||Math.Abs(clock-hitClock)>.08||!confirmed.Any(c=>Math.Abs((c?["clock"]?.GetValue<double>()??-1)-hitClock)<=.15))continue;
            foreach(var arg in h?["context"]?["arguments"] as JsonArray??[])
            foreach(var v in arg?["contact_geometry"]?["vectors"] as JsonArray??[])
            {
                string field=v?["field"]?.ToString()??"";
                if(!PositionField(field)||Point(v?["value"]) is not Vector3 p||Locate(p,chain) is not {} located||located.Distance>.16)continue;
                candidates.Add((located.Fraction,located.Distance,located.Nearest,field,h?["seq"]?.GetValue<long>()??0));
            }
        }
        if(candidates.Count==0){Reject("no_near_blade_position_candidate");return;}
        var best=candidates.OrderBy(c=>c.Distance).First();
        if(candidates.Any(c=>Math.Abs(c.Fraction-best.Fraction)>.2&&c.Distance<=best.Distance+.03)){Reject("ambiguous_position_candidates");return;}
        var axis=chain[3]-chain[0];float length=axis.Length();if(length<.15||length>2){Reject("invalid_blade_length");return;}
        var screen=Vector3.Transform(best.Nearest-(chain[0]+chain[3])*.5f,Quaternion.Conjugate(Quaternion.Normalize(q)));
        double pan=Math.Clamp(screen.X/length*1.3,-.65,.65);
        // Short lease only: never invent a continuing slide from one collision point.
        Volatile.Write(ref observation,new(pan,now+.10,"sensor_position_candidate",best.Seq,best.Fraction,best.Distance,best.Field));
    }
    public static void Check()
    {
        Vector3[] chain=[new(0,0,0),new(.2f,0,0),new(.4f,0,0),new(.6f,0,0)];
        var a=Locate(new(.15f,.02f,0),chain)!.Value;
        if(Math.Abs(a.Fraction-.25)>1e-5||Math.Abs(a.Distance-.02)>1e-5)throw new Exception("Contact projection onto blade chain");
        if(Locate(Vector3.Zero,[Vector3.Zero,Vector3.Zero,Vector3.Zero,Vector3.Zero])!=null)throw new Exception("Reject collapsed blade");
        if(PositionField("app.Hit._Normal")||PositionField("app.Hit._LocalPosition")||!PositionField("app.Hit._HitPosition"))throw new Exception("Position field filter");
        JsonNode Fixture()=>System.Text.Json.JsonSerializer.SerializeToNode(new {clock=1.0,blade_joints=new{available=true,clock=1.0,entries=new[]{new{weapon_type=0,joints=chain.Select((p,i)=>new{name=$"Blade_SCL_{i:00}",position=new{x=p.X,y=p.Y,z=p.Z}}).ToArray()}}},camera_transform=new{rotation=new{x=0f,y=0f,z=0f,w=1f}}})!;
        var state=JsonNode.Parse("""{"hook_events":[{"seq":1,"clock":1,"name":"confirmed_defense:parry","result":true},{"seq":2,"clock":1,"name":"player_attack_sensor_hit","result":true,"context":{"arguments":[{"contact_geometry":{"vectors":[{"field":"app.Hit._HitPosition","value":{"x":0.5,"y":0.01,"z":0}}]}}]}}]}""")!;
        bool saved=enabled;enabled=true;
        try
        {
            var s=Fixture();Update(state,s,10,true);if(Target(10) is not >.3||Target(10.2)!=null)throw new Exception("Fresh candidate and expiry");
            s["camera_transform"]!["rotation"]!["y"]=1f;s["camera_transform"]!["rotation"]!["w"]=0f;Update(state,s,10,true);if(Target(10) is not < -.3)throw new Exception("Camera turn reverses contact pan");
            Update(state,s,10,false);if(Target(10)!=null)throw new Exception("Pause cancels contact");
            var vectors=(JsonArray)state["hook_events"]![1]!["context"]!["arguments"]![0]!["contact_geometry"]!["vectors"]!;
            vectors.Add(JsonNode.Parse("""{"field":"app.Hit._ContactPoint","value":{"x":0.1,"y":0.01,"z":0}}"""));Update(state,s,10,true);if(Target(10)!=null)throw new Exception("Ambiguous candidates must not choose arbitrary side");vectors.RemoveAt(1);
            vectors[0]!["value"]!["y"]=4f;Update(state,s,10,true);if(Target(10)!=null)throw new Exception("Far coordinate is not blade contact");vectors[0]!["value"]!["y"]=.01f;
            state["clock"]=1.3;Update(state,s,10,true);if(Target(10)!=null)throw new Exception("Old samples must not refresh geometry lease");state.AsObject().Remove("clock");
            state["hook_events"]![0]!["name"]="confirmed_defense:deflect";Update(state,s,10,true);if(Target(10)!=null)throw new Exception("Deflect cannot masquerade as parry");
        }
        finally{enabled=saved;Clear();}
        Files.Save(Files.At("parry-contact-check.json"),new{result="passed",coordinate_space_verified=false,mode="experimental_geometric_candidate",controller_output="not_opened"});
    }
}
