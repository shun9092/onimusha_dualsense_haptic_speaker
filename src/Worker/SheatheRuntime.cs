using System.Text.Json.Nodes;
namespace OnimushaDualSense;

sealed class SheatheVoice
{
    record Command(int Stage,long Revision,double Started);
    Command command=new(0,0,0);long revision,seen=-1;double phase;int sample,previousStage,slideSamples;bool carry;int moving;double movingBlend;
    public void SetMoving(bool value)=>Volatile.Write(ref moving,value?1:0);
    public bool Inserting=>Volatile.Read(ref command).Stage==1;
    public bool Active=>Volatile.Read(ref command).Stage!=0;
    public void Start(double now)=>Volatile.Write(ref command,new(1,Interlocked.Increment(ref revision),now));
    public void Seat(double now)=>Volatile.Write(ref command,new(2,Interlocked.Increment(ref revision),now));
    public void Cancel()=>Volatile.Write(ref command,new(0,Interlocked.Increment(ref revision),0));
    public void Mix(float[] output,int frames,double now)
    {
        var c=Volatile.Read(ref command);if(c.Stage==0)return;
        if(now-c.Started>12){Interlocked.CompareExchange(ref command,new(0,c.Revision,0),c);return;}
        if(seen!=c.Revision)
        {
            carry=c.Stage==2&&previousStage==1;slideSamples=sample;seen=c.Revision;sample=0;
            if(c.Stage==1){phase=0;carry=false;movingBlend=0;}previousStage=c.Stage;
        }
        for(int i=0;i<frames;i++,sample++)
        {
            double t=sample/48000.0,value;
            if(c.Stage==1)
            {
                // Material strength matches approved 50% insertion friction.
                // Duration is bounded by the actual seat/cancel event, not a preview length.
                phase+=2*Math.PI*188/48000;
                value=.5*.055*Math.Min(1,t/.018)*(.80+.12*Math.Sin(2*Math.PI*5.3*t)+.08*Math.Sin(2*Math.PI*11.7*t+.6))
                    *(.8*Math.Sin(phase)+.2*Math.Sin(phase*1.57));
            }
            else
            {
                value=.7*.22*(1-Math.Exp(-t/.0006))*Math.Exp(-t/(Volatile.Read(ref moving)!=0?.024:.014))*(.75*Math.Sin(2*Math.PI*145*t)+.25*Math.Sin(2*Math.PI*265*t));
                if(carry&&t<.008)
                {
                    phase+=2*Math.PI*188/48000;double at=(slideSamples+sample)/48000.0;
                    value+=(1-t/.008)*.5*.055*Math.Min(1,at/.018)*(.80+.12*Math.Sin(2*Math.PI*5.3*at)+.08*Math.Sin(2*Math.PI*11.7*at+.6))*(.8*Math.Sin(phase)+.2*Math.Sin(phase*1.57));
                }
                if(t>=(Volatile.Read(ref moving)!=0?.16:.11)){Interlocked.CompareExchange(ref command,new(0,c.Revision,0),c);break;}
            }
            movingBlend+=((Volatile.Read(ref moving)!=0?1:0)-movingBlend)*.002;
            value*=1+(c.Stage==1?.4:.15)*movingBlend;
            output[i*4+2]+=(float)value;output[i*4+3]+=(float)value;
        }
    }
}
static class SheatheRuntime
{
    static readonly SheatheVoice voice=new();
    static bool stateSeat;
    static double walkingInsertOnset=.15;
    // 3.25.0: user asked for the walking/running seat about 0.1 s later (was 0.20 / 0.25 s after the completion cue).
    const double WalkSeatGrace=.30,RunSeatGrace=.35;
    static double walkingSeconds=.374,standingSeconds=1.027,continuationSeconds=2.30;
    static double insertProgress,lastObserve,armedUntil=double.NegativeInfinity;
    static bool standingOrigin;static double poseGameTime,poseLast;
    static int startAction,lastPoseCategory=-1,lastPoseAction=-1;
    internal static int Starts,Seats;
    internal static double LastStart;
    internal static bool Walking=>walkingSession;
    internal static string MotionProfile=>!walkingSession?(movingContinuation?"standing_to_move":"standing"):runningSession?"running":"walking";
    internal static string CompletionReason="none";
    static bool movingContinuation,walkingSession,runningSession;
    static double pendingSeatProgress=double.NaN;static string pendingSeatReason="";
    static uint seatSound;
    static uint start,seat;static HashSet<uint> cancels=[];
    public static bool Enabled {get;private set;}
    internal static bool Off; // 3.24.3 user switched sheathe feedback off in the version window
    public static bool Active=>Enabled&&voice.Active;
    public static double LeaseUntil;
    public static long RenderedFrames;
    static bool Preparing=>walkingSession&&!runningSession&&voice.Inserting&&Volatile.Read(ref insertProgress)<walkingInsertOnset;
    public static float StepBlendTarget=>!Active||Preparing?1:walkingSession&&(!voice.Inserting||!double.IsNaN(pendingSeatProgress)&&pendingSeatProgress-insertProgress<=.03)?.02f:.2f;
    public static string Stage=>!Active?"off":Preparing?"preparing":voice.Inserting?"friction":"seat";
    public static void Load()
    {
        var map=Files.Read(Files.Data("sheathe_routes.json"));
        walkingInsertOnset=map["walking_insert_onset_game_seconds"]?.GetValue<double>()??.15;
        if(!double.IsFinite(walkingInsertOnset)||walkingInsertOnset<0||walkingInsertOnset>.3)throw new InvalidDataException("Walking insertion onset calibration");
        walkingSeconds=map["walking_completion_game_seconds"]?.GetValue<double>()??.374;
        standingSeconds=map["standing_insert_game_seconds"]?.GetValue<double>()??1.027;
        continuationSeconds=map["standing_to_moving_pose_game_seconds"]?.GetValue<double>()??2.30;
        if(!double.IsFinite(walkingSeconds)||walkingSeconds<.2||walkingSeconds>1.5||!double.IsFinite(standingSeconds)||standingSeconds<.5||standingSeconds>2||!double.IsFinite(continuationSeconds)||continuationSeconds<1||continuationSeconds>4)throw new InvalidDataException("Sheathe timing calibration");
        Enabled=map["validated"]?.GetValue<bool>()==true;
        if(!Enabled)return;
        seatSound=map["seat_sound_candidate"]?.GetValue<uint>()??0;
        stateSeat=map["seat_source"]?.ToString()=="sword_hidden_in_sheath_action";
        start=map["start_event"]?.GetValue<uint>()??0;seat=map["seat_event"]?.GetValue<uint>()??0;
        cancels=map["cancel_events"]?.AsArray().Select(x=>x!.GetValue<uint>()).ToHashSet()??[];
        if(start==0||(!stateSeat&&seat==0)||start==seat||cancels.Contains(start)||cancels.Contains(seat))throw new InvalidDataException("Sheathe event mapping must be confirmed and unambiguous");
    }
    public static void Register(ExtendedEffects effects)
    {
        if(!Enabled)return;
        void Add(uint ev,string id)
        {if(effects.SoundEvents.ContainsKey(ev))throw new InvalidDataException("Sheathe route conflicts with existing event");effects.SoundEvents[ev]=new{id,family="sheathe",source="player",switches=false};}
        Add(start,"user_sheathe_start");if(seat>0)Add(seat,"user_sheathe_seat");foreach(uint ev in cancels)Add(ev,"user_sheathe_cancel");
    }
    public static bool Event(string id,double now)
    {
        if(!Enabled)return false;
        switch(id)
        {
            case "user_sheathe_start":
                if(!Active && CanStart(now)){Begin(now);}return true;
            case "user_sheathe_seat":Complete(now);return true;
            case "user_sheathe_cancel":voice.Cancel();return true;
            default:return false;
        }
    }
    static bool Locomotion()=>UserObservation.Category==0 && UserObservation.Action is 4 or 5 or 6 or 7 or 9 or 10 or 11 or 16;
    static void Begin(double now)
    {if(Off)return;pendingSeatProgress=double.NaN;armedUntil=double.NegativeInfinity;insertProgress=0;lastObserve=now;startAction=UserObservation.Action;movingContinuation=startAction!=4&&startAction!=6;walkingSession=startAction!=4&&!standingOrigin;runningSession=walkingSession&&startAction==10;voice.SetMoving(walkingSession);voice.Start(now);LastStart=now;Starts++;Files.Log($"Sheathe start: action=0/{startAction}, moving={movingContinuation}");}
    static void Complete(double now,string reason="audio_or_explicit"){voice.Seat(now);CompletionReason=reason;Seats++;}
    static void RequestComplete(double now,string reason)
    {
        if(!walkingSession){Complete(now,reason);return;}
        if(double.IsNaN(pendingSeatProgress)){pendingSeatProgress=insertProgress+(runningSession?RunSeatGrace:WalkSeatGrace);pendingSeatReason=reason;}
    }
    static bool CompletionDue()=>walkingSession?insertProgress>=walkingSeconds:movingContinuation&&standingOrigin?poseGameTime>=continuationSeconds:insertProgress>=standingSeconds;
    public static bool CanStart(double now)=>UserObservation.WeaponKnown && UserObservation.SwordReady && !UserObservation.OtherWeaponActive && (UserObservation.Category==0 && UserObservation.Action==4 || now<=armedUntil&&Locomotion()) && now-UserObservation.ObservedAt>=0 && now-UserObservation.ObservedAt<.3;
    public static void Observe(double now)
    {
        if(!Enabled||!stateSeat)return;
        bool entered=UserObservation.Category!=lastPoseCategory||UserObservation.Action!=lastPoseAction;
        bool walkingStop=walkingSession&&voice.Inserting&&lastPoseCategory==0&&lastPoseAction==6&&UserObservation.Category==0&&UserObservation.Action==7;
        bool standingToMoving=lastPoseCategory==0&&lastPoseAction==4&&UserObservation.Category==0&&UserObservation.Action is 5 or 9 or 10 or 11;
        bool movingTen=UserObservation.Category==0&&UserObservation.Action==10&&lastPoseCategory==2&&lastPoseAction is 7 or 8;
        lastPoseCategory=UserObservation.Category;lastPoseAction=UserObservation.Action;
        if(!Locomotion())standingOrigin=false;
        if(entered&&UserObservation.Category==0&&UserObservation.Action==4&&UserObservation.SwordReady)
        {armedUntil=now+4;standingOrigin=true;poseGameTime=0;poseLast=now;}
        if(standingOrigin){poseGameTime+=Math.Clamp(now-poseLast,0,.4)*UserObservation.Rate;poseLast=now;}
        if(!voice.Active&&entered&&(UserObservation.Category==0&&UserObservation.Action==6||movingTen||standingToMoving&&now<=armedUntil)&&UserObservation.WeaponKnown&&UserObservation.SwordReady&&!UserObservation.OtherWeaponActive)
            Begin(now);
        if(!voice.Inserting)return;
        if(!UserObservation.WeaponKnown||UserObservation.OtherWeaponActive||!Locomotion())
        {voice.Cancel();Files.Log("Sheathe canceled: weapon/action changed");}
        else
        {
            if(startAction==4&&UserObservation.Action!=4)movingContinuation=true;
            if(!standingOrigin&&(movingContinuation||startAction!=4))voice.SetMoving(true);
            insertProgress+=Math.Clamp(now-lastObserve,0,.4)*UserObservation.Rate;lastObserve=now;
            if(walkingSession&&!double.IsNaN(pendingSeatProgress)&&insertProgress>=pendingSeatProgress)
            {Complete(now,pendingSeatReason+(runningSession?"_plus350ms_run":"_plus300ms_walk"));pendingSeatProgress=double.NaN;return;}
            if((UserObservation.SwordHidden||walkingStop||CompletionDue())&&(!walkingSession||double.IsNaN(pendingSeatProgress)))
            {RequestComplete(now,UserObservation.SwordHidden?"weapon_hidden":walkingStop?"walking_stop_pose":walkingSession?"walking_calibrated_phase":"standing_calibrated_phase");Files.Log(walkingSession?$"Sheathe completion queued: {MotionProfile}, {(runningSession?350:300)}ms friction grace":$"Sheathe seat: {CompletionReason}; walking=False");}
        }
    }
    public static void Sound(JsonNode sound, double probeElapsed, double now)
    {
        string ev=sound["event"]?.ToString()??"";
        if(ev!=start.ToString()&&ev!=seatSound.ToString()&&ev!="3046094222")return;
        double age=probeElapsed-(sound["elapsed"]?.GetValue<double>()??double.NegativeInfinity);
        if(age<(walkingSession?-.06:0)||age>=.2)return;
        if(ev=="3046094222")
        {
            if(UserObservation.WeaponKnown&&UserObservation.SwordReady&&!UserObservation.OtherWeaponActive)
            {
                // Common weapon audio does not arm generic walking; only an observed sheath pose does.
                if(!Active&&UserObservation.Category==0&&UserObservation.Action==6)Begin(now);
            }
            return;
        }
        if(ev==seatSound.ToString())
        {
            if(voice.Inserting&&walkingSession&&Locomotion()&&!UserObservation.OtherWeaponActive&&insertProgress>=.2&&insertProgress<=1.2)
            {RequestComplete(now,"walking_seat_audio");Files.Log($"Sheathe completion cue: {MotionProfile} audio, {(runningSession?350:300)}ms friction grace queued");}
            else if(voice.Inserting&&!walkingSession&&CompletionDue()&&Locomotion()&&!UserObservation.OtherWeaponActive)
            {Complete(now);Files.Log("Sheathe seat: candidate audio event 1607542062");}
        }
        else Event("user_sheathe_start",now);
    }
    public static void Cancel(){voice.Cancel();armedUntil=double.NegativeInfinity;standingOrigin=false;pendingSeatProgress=double.NaN;}
    public static void Mix(float[] output,int frames,double now)
    {
        if(Active&&now<=Volatile.Read(ref LeaseUntil))
        {
            if(Preparing)return;
            voice.Mix(output,frames,now);Interlocked.Add(ref RenderedFrames,frames);
        }
    }
    public static void Check()
    {
        var v=new SheatheVoice();var a=new float[1024];v.Start(0);v.Mix(a,256,0);
        if(!v.Active||!a.Any(x=>x!=0))throw new Exception("Sheathe start material");
        Array.Clear(a);v.Mix(a,256,3);if(!v.Active||!a.Any(x=>x!=0))throw new Exception("No fixed preview-length seating");
        v.Seat(3);for(int i=0;i<24;i++){Array.Clear(a);v.Mix(a,256,3+i*256/48000.0);}
        if(v.Active)throw new Exception("Seat event finishes sheath");
        v.Start(4);v.Cancel();Array.Clear(a);v.Mix(a,256,4);if(a.Any(x=>x!=0))throw new Exception("Sheathe cancellation");
        if(Enabled)
        {
            double now=Files.Now;
            UserObservation.WeaponKnown=true;UserObservation.SwordReady=true;UserObservation.SwordHidden=false;
            UserObservation.OtherWeaponActive=false;UserObservation.Category=0;UserObservation.Action=4;UserObservation.ObservedAt=now;
            Event("user_sheathe_start",now);
            if(!voice.Inserting)throw new Exception("Gated sheath start");
            Event("user_sheathe_seat",now);
            if(voice.Inserting)throw new Exception("Seat audio must end friction immediately");
            Cancel();Event("user_sheathe_start",now);
            Observe(now+.1);if(!voice.Inserting)throw new Exception("No premature completion");
            for(int i=1;i<13;i++)Observe(now+.1+i*.1);
            if(voice.Inserting)throw new Exception("Fallback must not wait for late visibility");
            Cancel();Event("user_sheathe_start",now);UserObservation.Action=1;Observe(now+.1);
            if(Active)throw new Exception("Action cancellation blocks delayed seat");
        }
        if(Enabled)
        {
            double now=Files.Now;UserObservation.WeaponKnown=true;UserObservation.SwordReady=true;UserObservation.SwordHidden=false;
            UserObservation.OtherWeaponActive=false;UserObservation.ObservedAt=now;UserObservation.Category=0;UserObservation.Action=9;
            Cancel();Event("user_sheathe_start",now);if(Active)throw new Exception("Walking generic sound must not start sheath");
            UserObservation.Action=4;Observe(now);UserObservation.Action=9;Observe(now);
            Event("user_sheathe_start",now);if(!voice.Inserting)throw new Exception("Armed moving sheath start");
            UserObservation.Action=5;Observe(now+.1);if(!voice.Inserting)throw new Exception("Action 0/5 must preserve sheath");
            UserObservation.Action=10;Observe(now+.2);if(!voice.Inserting)throw new Exception("Movement must preserve sheath");
            Event("user_sheathe_seat",now+.2);
            if(voice.Inserting)throw new Exception("Moving seat audio must complete sheath");
            Cancel();UserObservation.Action=6;
            Sound(JsonNode.Parse("""{"event":"3046094222","elapsed":1}""")!,1,now);
            if(!voice.Inserting)throw new Exception("Fast moving sheath start");
            Observe(now+.15);Observe(now+.3);Observe(now+.4);
            if(!voice.Inserting)throw new Exception("Moving sheath must not finish at former .353s deadline");
            Sound(JsonNode.Parse("""{"event":"1607542062","elapsed":2}""")!,2,now+.4);
            if(!voice.Inserting)throw new Exception("Moving cue must preserve requested extra 100ms friction");
            Observe(now+.55);if(!voice.Inserting)throw new Exception("Walking seat must not arrive before grace");
            Observe(now+.65);if(!voice.Inserting)throw new Exception("Walking seat waits the extra 0.1 s (3.25.0)");
            Observe(now+.72);if(voice.Inserting)throw new Exception("Walking seat must complete after the 300ms grace");
            Cancel();UserObservation.Action=6;Sound(JsonNode.Parse("""{"event":"3046094222","elapsed":1}""")!,1,now);Observe(now+.15);Observe(now+.3);Observe(now+.4);
            Observe(now+.55);if(!voice.Inserting)throw new Exception("Walking fallback preserves 100ms grace");
            Observe(now+.65);if(!voice.Inserting)throw new Exception("Walking fallback waits the extra 0.1 s");
            Observe(now+.72);if(voice.Inserting)throw new Exception("Walking fallback matches normal completion window");
            if(CanStart(now+.4))throw new Exception("Later walking sounds must not restart completed fast sheath");
            Cancel();
        }
        if(Enabled)
        {
            Cancel();double now=Files.Now;lastPoseCategory=-1;lastPoseAction=-1;
            UserObservation.WeaponKnown=true;UserObservation.SwordReady=true;UserObservation.SwordHidden=false;UserObservation.OtherWeaponActive=false;
            UserObservation.Category=0;UserObservation.Action=4;UserObservation.ObservedAt=now;Observe(now);Event("user_sheathe_start",now);
            UserObservation.Action=5;
            for(int i=1;i<=22;i++)Observe(now+i*.1);
            if(!voice.Inserting)throw new Exception("Moving continuation must not complete before original pose deadline");
            Observe(now+2.32);if(voice.Inserting)throw new Exception("Moving continuation must not wait for late seat sound");
            Cancel();
        }
        if(Enabled)
        {
            Cancel();double now=Files.Now;
            UserObservation.WeaponKnown=true;UserObservation.SwordReady=true;UserObservation.SwordHidden=false;UserObservation.OtherWeaponActive=false;UserObservation.ObservedAt=now;
            UserObservation.Category=2;UserObservation.Action=8;Observe(now);
            UserObservation.Category=0;UserObservation.Action=10;Observe(now+.01);
            Observe(now+.2);Observe(now+.42);Observe(now+.57);
            if(!voice.Inserting||MotionProfile!="running")throw new Exception("Running-only extra150ms must not use walking deadline");
            Observe(now+.7);if(!voice.Inserting)throw new Exception("Running seat waits the extra 0.1 s (3.25.0)");
            Observe(now+.8);if(voice.Inserting)throw new Exception("Running fallback completes after the 350ms grace");Cancel();
        }
        if(Enabled)
        {
            Cancel();double now=Files.Now;UserObservation.WeaponKnown=true;UserObservation.SwordReady=true;UserObservation.SwordHidden=false;UserObservation.OtherWeaponActive=false;UserObservation.Category=2;UserObservation.Action=4;UserObservation.ObservedAt=now;
            Observe(now);UserObservation.Category=0;UserObservation.Action=6;Observe(now+.01);LeaseUntil=now+1;
            var quiet=new float[1024];Mix(quiet,256,now+.01);if(quiet.Any(v=>v!=0))throw new Exception("Walking preparation must not produce insertion friction");
            Observe(now+.21);Mix(quiet,256,now+.21);if(quiet.All(v=>v==0))throw new Exception("Walking insertion begins after onset delay");Cancel();
        }
        UserObservation.WeaponKnown=false;
        if(CanStart(Files.Now))throw new Exception("Unknown weapon must block sheath");
        Cancel();
    }
}
