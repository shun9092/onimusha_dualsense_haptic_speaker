using System.Numerics;
using System.Text.Json.Nodes;
namespace OnimushaDualSense;

// Animation-driven spatial cues, explicitly separate from sensor contact proof.
static class ParryKinematics
{
    internal record Pose(Vector3 Body,Quaternion BodyQ,Quaternion CameraQ,Vector3 Hand,Quaternion HandQ,Vector3 Forearm,Quaternion ForearmQ,Vector3 ArmCenter,Vector3 Root,Vector3 Tip,Quaternion BladeQ,double Clock);
    record Observation(double Pan,double Vertical,double Twist,double Expires,string Reason,string Source="none",double HandSpeed=0,double BladeTwist=0,double WristTwist=0);
    static Observation observation=new(0,0,0,0,"unobserved");
    static Pose? previous;static bool latched,enabled;static double lastClock=double.NaN;
    public static object Status=>Volatile.Read(ref observation);
    public static void Load()=>enabled=Files.Read(Files.At("config.json"))["parry_motion_direction"]?.GetValue<bool>()==true;
    public static void Clear(){previous=null;latched=false;lastClock=double.NaN;Volatile.Write(ref observation,new(0,0,0,0,"reset"));}
    public static double? Pan(double now){var s=Volatile.Read(ref observation);return enabled&&now<=s.Expires&&s.Reason=="tracked"?s.Pan:null;}
    public static (double Vertical,double Twist) Texture(double now){var s=Volatile.Read(ref observation);return enabled&&now<=s.Expires&&s.Reason=="tracked"?(s.Vertical,s.Twist):(0,0);}
    static Vector3? V(JsonNode? n)
    {if(n==null)return null;float x=n["x"]?.GetValue<float>()??float.NaN,y=n["y"]?.GetValue<float>()??float.NaN,z=n["z"]?.GetValue<float>()??float.NaN;return float.IsFinite(x)&&float.IsFinite(y)&&float.IsFinite(z)?new(x,y,z):null;}
    static Quaternion? Q(JsonNode? n)
    {if(n==null)return null;var q=new Quaternion(n["x"]?.GetValue<float>()??float.NaN,n["y"]?.GetValue<float>()??float.NaN,n["z"]?.GetValue<float>()??float.NaN,n["w"]?.GetValue<float>()??float.NaN);return float.IsFinite(q.LengthSquared())&&q.LengthSquared() is >.5f and <1.5f?Quaternion.Normalize(q):null;}
    static JsonNode? Joint(JsonArray entries,string name){var found=entries.Where(j=>j?["name"]?.ToString()==name).Take(2).ToArray();return found.Length==1?found[0]:null;}
    internal static Pose? Read(JsonNode sample)
    {
        double clock=sample["clock"]?.GetValue<double>()??double.NaN;
        var rig=sample["player_rig"];var blade=sample["blade_joints"];
        if(!double.IsFinite(clock)||rig?["available"]?.GetValue<bool>()!=true||blade?["available"]?.GetValue<bool>()!=true||Math.Abs(clock-(rig["clock"]?.GetValue<double>()??-1))>.18||Math.Abs(clock-(blade["clock"]?.GetValue<double>()??-1))>.08)return null;
        var swords=(blade["entries"] as JsonArray??[]).Where(e=>e?["weapon_type"]?.GetValue<int>()==0).ToArray();if(swords.Length!=1||swords[0]?["truncated"]?.GetValue<bool>()==true)return null;
        var joints=swords[0]?["joints"] as JsonArray??[];var bones=rig["entries"] as JsonArray??[];
        var root=Joint(joints,"root")??Joint(joints,"Base")??Joint(joints,"Blade_SCL_00");
        if(V(root?["position"]) is not Vector3 a||V(Joint(joints,"Blade_SCL_03")?["position"]) is not Vector3 b||Q(root?["rotation"]) is not Quaternion bladeQ||(b-a).Length() is <.15f or >2f)return null;
        if(V(sample["player_transform"]?["position"]) is not Vector3 body||Q(sample["player_transform"]?["rotation"]) is not Quaternion bodyQ||Q(sample["camera_transform"]?["rotation"]) is not Quaternion cameraQ)return null;
        var hands=new[]{Joint(bones,"R_Hand"),Joint(bones,"L_Hand")}.Where(h=>V(h?["position"])!=null).OrderBy(h=>Vector3.Distance(a,V(h?["position"])!.Value)).ToArray();
        if(hands.Length==0)return null;var hand=hands[0];string side=hand!["name"]!.ToString()[..1];var forearm=Joint(bones,side+"_Forearm");
        if(V(hand["position"]) is not Vector3 hp||Q(hand["rotation"]) is not Quaternion hq||V(forearm?["position"]) is not Vector3 fp||Q(forearm?["rotation"]) is not Quaternion fq||Vector3.Distance(a,hp)>.45f||Vector3.Distance(hp,fp) is <.04f or >.65f)return null;
        var other=Joint(bones,(side=="R"?"L":"R")+"_Forearm");var center=V(other?["position"]) is Vector3 op?(fp+op)*.5f:fp;
        return new(body,bodyQ,cameraQ,hp,hq,fp,fq,center,a,b,bladeQ,clock);
    }
    static Vector3 Local(Vector3 p,Pose pose)=>Vector3.Transform(p-pose.Body,Quaternion.Conjugate(pose.BodyQ));
    static Quaternion Local(Quaternion q,Pose pose)=>Quaternion.Normalize(Quaternion.Conjugate(pose.BodyQ)*q);
    internal static Vector3 Angular(Quaternion before,Quaternion after,double dt)
    {
        var q=Quaternion.Normalize(after*Quaternion.Conjugate(before));if(q.W<0)q=new(-q.X,-q.Y,-q.Z,-q.W);
        var xyz=new Vector3(q.X,q.Y,q.Z);float n=xyz.Length();return n<1e-6?Vector3.Zero:xyz/n*(float)(2*Math.Atan2(n,Math.Clamp(q.W,-1,1))/dt);
    }
    internal static (double Pan,double Vertical,double Twist,double HandSpeed,double BladeTwist,double WristTwist)? Measure(Pose before,Pose after)
    {
        double dt=after.Clock-before.Clock;if(dt<.006||dt>.2)return null;
        float length=Vector3.Distance(after.Root,after.Tip);
        // A material midpoint is a motion estimate, never an inferred sliding collision.
        Vector3 point=Vector3.Lerp(after.Root,after.Tip,.55f),oldPoint=Vector3.Lerp(before.Root,before.Tip,.55f);
        var localDelta=Local(point,after)-Local(oldPoint,before);if(localDelta.Length()>.7f)return null;
        var localVelocity=localDelta/(float)dt;
        var screenVelocity=Vector3.Transform(Vector3.Transform(localVelocity,after.BodyQ),Quaternion.Conjugate(after.CameraQ));
        var screenOffset=Vector3.Transform(point-after.ArmCenter,Quaternion.Conjugate(after.CameraQ));
        double positionPan=Math.Clamp(screenOffset.X/Math.Max(.5f,length)*.85,-.65,.65);
        double vx=screenVelocity.X;
        double movementPan=.65*Math.Tanh(Math.CopySign(Math.Max(0,Math.Abs(vx)-.03),vx)/.35);
        double pan=Math.Clamp(positionPan*.10+movementPan*.90,-.65,.65);
        var axis=Vector3.Normalize(Vector3.Transform(after.Tip-after.Root,Quaternion.Conjugate(after.BodyQ)));
        double bladeTwist=Vector3.Dot(Angular(Local(before.BladeQ,before),Local(after.BladeQ,after),dt),axis);
        var handAngular=Angular(Local(before.HandQ,before),Local(after.HandQ,after),dt);
        var forearmAngular=Angular(Local(before.ForearmQ,before),Local(after.ForearmQ,after),dt);
        double wristTwist=Vector3.Dot(handAngular-forearmAngular,axis);
        if(localVelocity.Length()>15||Math.Abs(bladeTwist)>35||Math.Abs(wristTwist)>45)return null;
        // Physical-time velocity naturally decreases in slow motion. Do not divide
        // by time scale and accidentally restore full-speed texture during slow.
        return(pan,Math.Clamp(screenVelocity.Y/2.5,-1,1),Math.Clamp((bladeTwist*.7+wristTwist*.3)/10,-1,1),Vector3.Distance(Local(after.Hand,after),Local(before.Hand,before))/dt,bladeTwist,wristTwist);
    }
    public static void Update(JsonNode state,JsonNode sample,double now,bool allowed)
    {
        void Reject(string reason){previous=null;Volatile.Write(ref observation,new(0,0,0,0,reason));}
        if(!enabled||!allowed){Clear();return;}
        double clock=sample["clock"]?.GetValue<double>()??double.NaN;
        long bits=sample["action_bits"]?.GetValue<long>()??sample["state"]?["ActionBits"]?.GetValue<long>()??0;
        if((bits&268435456)==0){latched=false;Reject("not_parry_state");lastClock=clock;return;}
        bool confirmation=(state["hook_events"] as JsonArray??[]).Any(h=>h?["name"]?.ToString()=="confirmed_defense:parry"&&h?["result"]?.GetValue<bool>()==true&&Math.Abs((h?["clock"]?.GetValue<double>()??-10)-clock)<.2);
        latched|=confirmation;
        if(!latched){Reject("awaiting_parry_success");lastClock=clock;return;}
        if((state["clock"]?.GetValue<double>()??clock)-clock>.12||Read(sample) is not Pose pose){Reject("stale_or_invalid_hand_arm_blade");return;}
        if(clock==lastClock)return;lastClock=clock;
        if(previous is Pose prior&&Measure(prior,pose) is {} cue)
            Volatile.Write(ref observation,new(cue.Pan,cue.Vertical,cue.Twist,now+.15,"tracked","animation_motion_estimate",cue.HandSpeed,cue.BladeTwist,cue.WristTwist));
        else Volatile.Write(ref observation,new(0,0,0,0,"awaiting_continuous_rig"));
        previous=pose;
    }
    public static int Replay(string path)
    {
        bool saved=enabled;enabled=true;Clear();var hooks=new JsonArray();int tracked=0,left=0,right=0,vertical=0,twist=0,total=0;var reasons=new Dictionary<string,int>();
        try
        {
            foreach(string line in File.ReadLines(path))
            {
                var p=JsonNode.Parse(line)?["payload"];string kind=p?["type"]?.ToString()??"";
                if(kind=="parry_defense_confirmation"){hooks.Add(p!["data"]!.DeepClone());if(hooks.Count>16)hooks.RemoveAt(0);}
                if(kind!="sample")continue;total++;double clock=p!["clock"]?.GetValue<double>()??-1;
                var state=new JsonObject{["clock"]=clock,["hook_events"]=hooks.DeepClone()};Update(state,p,clock,true);
                var o=observation;reasons[o.Reason]=reasons.GetValueOrDefault(o.Reason)+1;
                if(Pan(clock)!=null){tracked++;if(o.Pan<-.03)left++;if(o.Pan>.03)right++;if(Math.Abs(o.Vertical)>.05)vertical++;if(Math.Abs(o.Twist)>.05)twist++;}
            }
        }
        finally{enabled=saved;Clear();}
        Files.Save(Files.At("parry-kinematics-replay.json"),new{recording=Path.GetFullPath(path),total,tracked,left,right,vertical,twist,reasons,actual_contact_verified=false,controller_output="not_opened"});
        if(tracked==0)throw new Exception("No valid parry rig observations in recording");Console.WriteLine($"PASS: {tracked} parry rig cues; left={left}, right={right}, vertical={vertical}, twist={twist}; animation estimate, no device opened.");return 0;
    }
    public static void Check()
    {
        Pose P(double clock)=>new(Vector3.Zero,Quaternion.Identity,Quaternion.Identity,new(.05f,1,0),Quaternion.Identity,new(0,.8f,0),Quaternion.Identity,new(0,.8f,0),new(.05f,1,0),new(.65f,1,0),Quaternion.Identity,clock);
        var a=P(1);var b=P(1.1) with{Root=new(.15f,1.1f,0),Tip=new(.75f,1.1f,0),Hand=new(.15f,1.1f,0)};
        var cue=Measure(a,b)!.Value;if(cue.Vertical<=0||cue.Pan<=0)throw new Exception("Parry upward and right motion");
        var smallLeft=P(1.1) with{Root=new(0,1,0),Tip=new(.60f,1,0),Hand=new(0,1,0)};
        var smallRight=P(1.1) with{Root=new(.10f,1,0),Tip=new(.70f,1,0),Hand=new(.10f,1,0)};
        if(Measure(a,smallLeft)!.Value.Pan>=-.3||Measure(a,smallRight)!.Value.Pan<=.3)throw new Exception("Small measured reversals must cross spatial center despite pose bias");
        var jitter=P(1.1) with{Root=new(.051f,1,0),Tip=new(.651f,1,0)};if(Math.Abs(Measure(a,jitter)!.Value.Pan)>.1)throw new Exception("Tiny coordinate noise must not create a full reversal");
        var q=Quaternion.CreateFromAxisAngle(Vector3.UnitY,.7f);Vector3 t=new(4,0,2);
        Pose Rigid(Pose p)=>p with{Body=t,BodyQ=q,Hand=Vector3.Transform(p.Hand,q)+t,HandQ=q*p.HandQ,Forearm=Vector3.Transform(p.Forearm,q)+t,ForearmQ=q*p.ForearmQ,ArmCenter=Vector3.Transform(p.ArmCenter,q)+t,Root=Vector3.Transform(p.Root,q)+t,Tip=Vector3.Transform(p.Tip,q)+t,BladeQ=q*p.BladeQ};
        var rigid=Measure(a,Rigid(P(1.1)))!.Value;if(Math.Abs(rigid.Vertical)>1e-4||Math.Abs(rigid.Twist)>1e-4||rigid.HandSpeed>1e-4)throw new Exception("Character rigid motion must not fabricate wrist motion");
        var roll=Quaternion.CreateFromAxisAngle(Vector3.UnitX,.5f);var rotating=P(1.1) with{BladeQ=roll,HandQ=roll};var rolled=Measure(a,rotating)!.Value;if(rolled.Twist<=.1)throw new Exception("Blade and wrist axial roll");
        var negative=rotating with{BladeQ=new(-roll.X,-roll.Y,-roll.Z,-roll.W),HandQ=new(-roll.X,-roll.Y,-roll.Z,-roll.W)};if(Math.Abs(Measure(a,negative)!.Value.Twist-rolled.Twist)>1e-5)throw new Exception("Quaternion sign flip is not a rotation jump");
        var reverse=Measure(a,b with{CameraQ=Quaternion.CreateFromAxisAngle(Vector3.UnitY,MathF.PI)})!.Value;if(reverse.Pan>=0)throw new Exception("Camera turn reverses spatial side");
        var slow=Measure(a,b with{Clock=1.2})!.Value;if(Math.Abs(slow.Vertical)>=Math.Abs(cue.Vertical))throw new Exception("Slow motion reduces motion texture speed");
        if(Measure(a,b with{Root=new(8,1,0),Tip=new(9,1,0)})!=null)throw new Exception("Animation discontinuity must reset");
        var buffer=new float[9600];for(int i=0;i<buffer.Length;i+=2)buffer[i]=.1f;
        var voice=new EventParryVoice(buffer);for(int i=0;i<3000;i++)if(!float.IsFinite(voice.Next(.25,.5,i<1500?1:-1,i<1500?1:-1)))throw new Exception("Spatial texture must stay finite through reversals");
        JsonNode Fixture(Pose p,long bits=268435456)=>System.Text.Json.JsonSerializer.SerializeToNode(new{
            clock=p.Clock,action_bits=bits,
            player_transform=new{position=new{x=p.Body.X,y=p.Body.Y,z=p.Body.Z},rotation=new{x=p.BodyQ.X,y=p.BodyQ.Y,z=p.BodyQ.Z,w=p.BodyQ.W}},
            camera_transform=new{rotation=new{x=p.CameraQ.X,y=p.CameraQ.Y,z=p.CameraQ.Z,w=p.CameraQ.W}},
            player_rig=new{available=true,clock=p.Clock,entries=new[]{
                new{name="R_Hand",position=new{x=p.Hand.X,y=p.Hand.Y,z=p.Hand.Z},rotation=new{x=p.HandQ.X,y=p.HandQ.Y,z=p.HandQ.Z,w=p.HandQ.W}},
                new{name="R_Forearm",position=new{x=p.Forearm.X,y=p.Forearm.Y,z=p.Forearm.Z},rotation=new{x=p.ForearmQ.X,y=p.ForearmQ.Y,z=p.ForearmQ.Z,w=p.ForearmQ.W}}}},
            blade_joints=new{available=true,clock=p.Clock,entries=new[]{new{weapon_type=0,joints=new[]{
                new{name="root",position=new{x=p.Root.X,y=p.Root.Y,z=p.Root.Z},rotation=new{x=p.BladeQ.X,y=p.BladeQ.Y,z=p.BladeQ.Z,w=p.BladeQ.W}},
                new{name="Blade_SCL_03",position=new{x=p.Tip.X,y=p.Tip.Y,z=p.Tip.Z},rotation=new{x=p.BladeQ.X,y=p.BladeQ.Y,z=p.BladeQ.Z,w=p.BladeQ.W}}}}}}})!;
        bool saved=enabled;enabled=true;Clear();
        try
        {
            var state=JsonNode.Parse("""{"clock":1,"hook_events":[{"clock":1,"name":"confirmed_defense:parry","result":true}]}""")!;
            Update(state,Fixture(a),10,true);Update(state,Fixture(b),10.1,true);if(Pan(10.1)==null||Texture(10.1).Vertical<=0)throw new Exception("Confirmed parry activates rig cue");
            Update(state,Fixture(b),10.1,false);if(Pan(10.1)!=null)throw new Exception("Pause must reset rig cue");
            state["hook_events"]=new JsonArray();Update(state,Fixture(a),10,true);Update(state,Fixture(b),10.1,true);if(Pan(10.1)!=null)throw new Exception("Parry posture without success must remain neutral");
            state["hook_events"]=JsonNode.Parse("""[{"clock":1,"name":"confirmed_defense:parry","result":true}]""");Update(state,Fixture(a,16777216),10,true);if(Pan(10)!=null)throw new Exception("Guard cannot activate parry rig cue");
            Update(state,Fixture(a),10,true);Update(state,Fixture(b),10.1,true);state["clock"]=2d;Update(state,Fixture(b),11,true);if(Pan(11)!=null)throw new Exception("Stale publication cannot keep spatial cue");
        }
        finally{enabled=saved;Clear();}
        Files.Save(Files.At("parry-kinematics-check.json"),new{result="passed",rigid_body_compensation=true,camera_reversal=true,quaternion_sign_invariance=true,slow_motion=true,contact_verified=false,controller_output="not_opened"});
    }
}
