using System.Numerics;
using System.Text.Json.Nodes;
namespace OnimushaDualSense;
static class ParryMotion
{
    record Observation(double Turn,double Expires,string Reason,double AngularSpeed,double SampleClock=0);
    static Observation observation=new(0,0,"unobserved",0);
    static bool enabled;static Vector3? lastAxis;static double lastClock=double.NaN,filtered;
    public static object Status=>Volatile.Read(ref observation);
    public static void Load()=>enabled=Files.Read(Files.At("config.json"))["parry_rotation_texture"]?.GetValue<bool>()==true;
    public static void Clear(){lastAxis=null;lastClock=double.NaN;filtered=0;Volatile.Write(ref observation,new(0,0,"reset",0));}
    public static double Target(double now){var o=Volatile.Read(ref observation);return enabled&&now<=o.Expires?o.Turn:0;}
    static Vector3? Point(JsonNode? n)
    {
        if(n==null)return null;float x=n["x"]?.GetValue<float>()??float.NaN,y=n["y"]?.GetValue<float>()??float.NaN,z=n["z"]?.GetValue<float>()??float.NaN;
        return float.IsFinite(x)&&float.IsFinite(y)&&float.IsFinite(z)?new(x,y,z):null;
    }
    static Vector3? BodyAxis(JsonNode sample)
    {
        var rig=sample["blade_joints"];var r=sample["player_transform"]?["rotation"];
        if(rig?["available"]?.GetValue<bool>()!=true||r==null)return null;
        var entries=(rig["entries"] as JsonArray??[]).Where(e=>e?["weapon_type"]?.GetValue<int>()==0).ToArray();if(entries.Length!=1)return null;
        var j=entries[0]?["joints"] as JsonArray??[];
        var bases=j.Where(n=>n?["name"]?.ToString()=="Blade_SCL_00").ToArray();var tips=j.Where(n=>n?["name"]?.ToString()=="Blade_SCL_03").ToArray();
        if(bases.Length!=1||tips.Length!=1||Point(bases[0]?["position"]) is not Vector3 a||Point(tips[0]?["position"]) is not Vector3 b)return null;
        var q=new Quaternion(r["x"]?.GetValue<float>()??float.NaN,r["y"]?.GetValue<float>()??float.NaN,r["z"]?.GetValue<float>()??float.NaN,r["w"]?.GetValue<float>()??float.NaN);
        if(!float.IsFinite(q.LengthSquared())||q.LengthSquared()<.5||q.LengthSquared()>1.5||(b-a).Length()<.15||(b-a).Length()>2)return null;
        return Vector3.Normalize(Vector3.Transform(b-a,Quaternion.Conjugate(Quaternion.Normalize(q))));
    }
    internal static double Speed(Vector3 a,Vector3 b,double seconds)=>Math.Acos(Math.Clamp(Vector3.Dot(a,b),-1,1))/seconds;
    public static void Update(JsonNode sample,double now,bool allowed,double rate)
    {
        double clock=sample["clock"]?.GetValue<double>()??double.NaN;
        if(!allowed||!double.IsFinite(clock)||BodyAxis(sample) is not Vector3 axis||rate<.05){Clear();return;}
        if(clock==lastClock)return;
        double dt=clock-lastClock;
        if(lastAxis is Vector3 prior&&dt>=.02&&dt<=.2)
        {
            double speed=Speed(prior,axis,dt*Math.Clamp(rate,.05,2));
            // Large discontinuities are animation cuts rather than a tactile rotation cue.
            if(speed>14){Clear();lastAxis=axis;lastClock=clock;return;}
            filtered+=(Math.Clamp((speed-.35)/5,0,1)-filtered)*(1-Math.Exp(-dt/.08));
            Volatile.Write(ref observation,new(filtered,now+.2,"body_relative_blade_axis_turn_not_twist",speed,clock));
        }
        else Volatile.Write(ref observation,new(0,0,"awaiting_continuous_axes",0));
        lastAxis=axis;lastClock=clock;
    }
    public static void Check()
    {
        if(Math.Abs(Speed(Vector3.UnitX,Vector3.UnitY,.1)-Math.PI/2/.1)>1e-5)throw new Exception("Blade angular speed");
        var q=Quaternion.CreateFromAxisAngle(Vector3.UnitY,.7f);
        var axis=Vector3.Transform(Vector3.Transform(Vector3.UnitX,q),Quaternion.Conjugate(q));
        if(Vector3.Distance(axis,Vector3.UnitX)>1e-5)throw new Exception("Body turn compensation");
        var p=new float[9600];for(int i=0;i<p.Length;i+=2)p[i]=.1f;
        var original=new EventParryVoice(p);var neutral=new EventParryVoice(p);var rotating=new EventParryVoice(p);double delta=0;
        for(int i=0;i<3000;i++){float a=original.Next(1),b=neutral.Next(1,0),c=rotating.Next(1,1);if(a!=b||!float.IsFinite(c)||Math.Abs(c)>.14)throw new Exception("Rotation texture bounds and neutral compatibility");delta+=Math.Abs(a-c);}
        if(delta<1||original.Position!=rotating.Position)throw new Exception("Texture changes without changing source timing");
        JsonNode Fixture(double clock,Vector3 axis,Quaternion body)=>System.Text.Json.JsonSerializer.SerializeToNode(new{
            clock,player_transform=new{rotation=new{x=body.X,y=body.Y,z=body.Z,w=body.W}},blade_joints=new{available=true,entries=new[]{new{weapon_type=0,joints=new[]{new{name="Blade_SCL_00",position=new{x=0f,y=0f,z=0f}},new{name="Blade_SCL_03",position=new{x=axis.X*.6f,y=axis.Y*.6f,z=axis.Z*.6f}}}}}}})!;
        bool saved=enabled;enabled=true;Clear();Update(Fixture(1,Vector3.UnitX,Quaternion.Identity),1,true,1);
        var rotation=Quaternion.CreateFromAxisAngle(Vector3.UnitZ,.4f);Update(Fixture(1.1,Vector3.Transform(Vector3.UnitX,rotation),Quaternion.Identity),1.1,true,1);
        if(Target(1.1)<=0)throw new Exception("Observed blade turn activates bounded texture");
        Clear();Update(Fixture(2,Vector3.UnitX,Quaternion.Identity),2,true,1);
        Update(Fixture(2.1,Vector3.Transform(Vector3.UnitX,rotation),rotation),2.1,true,1);
        if(Target(2.1)>1e-4)throw new Exception("Body-only turn must remain neutral");
        Update(Fixture(2.2,Vector3.UnitY,Quaternion.Identity),2.2,false,1);if(Target(2.2)!=0)throw new Exception("Pause/weapon gate resets texture");
        enabled=saved;
        Clear();if(Target(Files.Now)!=0)throw new Exception("Invalid observation must be neutral");
    }
}
