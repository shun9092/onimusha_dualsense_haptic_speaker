using System.Text.Json.Nodes;
namespace OnimushaDualSense;
static class FinisherFlick
{
    static bool armed,recovery,fired,alternate;static double until;static int lastCategory=-1,lastAction=-1;
    public record Deferred(double Time,long Sequence,long Frame,string? Technique,JsonNode? Switches);
    static Deferred? deferred;
    public static long RenderedFrames;static float renderPeak;
    public static float RenderPeak=>Volatile.Read(ref renderPeak);
    public static void RecordRender(int frames,float peak){Interlocked.Add(ref RenderedFrames,frames);if(peak>Volatile.Read(ref renderPeak))Volatile.Write(ref renderPeak,peak);}
    public static object Status=>new{rendered_frames=Interlocked.Read(ref RenderedFrames),render_peak=RenderPeak,armed,recovery,fired,until,alternate,lastCategory,lastAction,deferred=deferred!=null};
    public static readonly float[] PreviousMaterial=Create();
    public static readonly float[] Material=CreateDetailed();
    static float[] Create()
    {
        var a=new float[17280];double phase=0;
        for(int i=0;i<a.Length/2;i++){double t=i/48000.0;phase+=2*Math.PI*(95+145*Math.Exp(-t/.035))/48000;float v=(float)(.12*(1-Math.Exp(-t/.003))*Math.Exp(-t/.04)*Math.Sin(phase)*Math.Min(1,(.18-t)/.02));a[i*2]=a[i*2+1]=v;}
        return a;
    }
    static float[] CreateDetailed()
    {
        // Continuous phase, smooth envelope: preload -> downward acceleration -> wrist arrest -> blade settling.
        double[] times=[0,.030,.075,.105,.145,.300],envelopes=[0,.015,.075,.10,.03,0],frequencies=[95,130,225,165,130,95];
        var a=new float[28800];double phase=0;int segment=0;
        for(int i=0;i<a.Length/2;i++)
        {
            double t=i/48000.0;while(segment<times.Length-2&&t>=times[segment+1])segment++;
            double u=(t-times[segment])/(times[segment+1]-times[segment]);u=u*u*(3-2*u);
            double env=envelopes[segment]+(envelopes[segment+1]-envelopes[segment])*u;
            double hz=frequencies[segment]+(frequencies[segment+1]-frequencies[segment])*u;
            phase+=2*Math.PI*hz/48000;
            float v=(float)(env*(.78*Math.Sin(phase)+.16*Math.Sin(phase*1.63)+.06*Math.Sin(phase*2.17)));a[i*2]=a[i*2+1]=v;
        }
        float scale=PreviousMaterial.Max(Math.Abs)/a.Max(Math.Abs);for(int i=0;i<a.Length;i++)a[i]*=scale;
        a[^1]=a[^2]=0;return a;
    }
    static double Energy95(float[] a)
    {
        double total=0,cumulative=0;for(int i=0;i<a.Length;i+=2)total+=a[i]*a[i];
        for(int i=0;i<a.Length;i+=2){cumulative+=a[i]*a[i];if(cumulative>=total*.95)return i/2/48000.0;}return 0;
    }
    public static void CheckMaterial()
    {
        double oldPeak=PreviousMaterial.Max(Math.Abs),peak=Material.Max(Math.Abs),oldE=0,energy=0,maxStep=0;
        for(int i=0;i<PreviousMaterial.Length;i+=2)oldE+=PreviousMaterial[i]*PreviousMaterial[i];
        for(int i=0;i<Material.Length;i+=2){energy+=Material[i]*Material[i];if(i>0)maxStep=Math.Max(maxStep,Math.Abs(Material[i]-Material[i-2]));}
        if(Math.Abs(peak-oldPeak)>1e-6||Material[0]!=0||Material[^1]!=0||maxStep>.015||Energy95(Material)<Energy95(PreviousMaterial)+.06||energy/oldE>2)throw new Exception("Detailed flick envelope/peak/tail bounds");
        Files.Save(Files.At("flick-waveform-validation.json"),new{old_seconds=PreviousMaterial.Length/96000.0,new_seconds=Material.Length/96000.0,old_peak=oldPeak,new_peak=peak,old_energy95_ms=Energy95(PreviousMaterial)*1000,new_energy95_ms=Energy95(Material)*1000,energy_ratio=energy/oldE,max_adjacent_step=maxStep,result="passed",controller_output="not_opened"});
    }
    public static void Clear(){armed=false;recovery=false;fired=false;alternate=false;until=0;lastCategory=-1;lastAction=-1;deferred=null;}
    public static void ObserveState(string kind,bool active,int category,int action,double now,bool allowed)
    {
        if(!allowed){Clear();return;}
        if(kind=="FATAL_BLOW"&&active){armed=true;recovery=false;fired=false;alternate=false;}
        else if(kind==""&&category==4&&action==86)
        {if(lastCategory!=4||lastAction!=86){armed=true;recovery=false;fired=false;alternate=true;deferred=null;}}
        else if(armed&&((!alternate&&kind!="FATAL_BLOW"&&category==4&&action==47)||(alternate&&kind==""&&category==4&&action==87&&(recovery||lastCategory==4&&lastAction==86))))
        {if(!recovery)until=now+2;recovery=true;if(now>until)Clear();}
        else if(kind!="FATAL_BLOW")Clear();
        lastCategory=category;lastAction=action;
    }
    public static bool AllowsTechnique(string? technique)=>technique=="issen"||alternate&&technique is null or "" or "none";
    public static bool CanSelect(string id,double now)=>id=="sound_3296016075"&&armed&&recovery&&!alternate&&!fired&&now<=until;
    public static void Remember(string id,double now,long sequence,long frame,string? technique,JsonNode? switches)
    {
        if(id=="sound_3296016075"&&alternate&&armed&&!recovery&&lastCategory==4&&lastAction==86)
            deferred=new(now,sequence,frame,technique,switches?.DeepClone());
    }
    public static Deferred? TakeDeferred(double now)
    {
        var cue=deferred;
        if(cue==null)return null;
        if(now-cue.Time>1.0){deferred=null;return null;}
        if(!CanSelect("sound_3296016075",now))return null;
        deferred=null;return cue;
    }
    public static void Commit()=>fired=true;
    public static bool TrySelect(string id,double now)
    {if(!CanSelect(id,now))return false;Commit();return true;}
    public static void Check()
    {
        CheckMaterial();
        Clear();if(TrySelect("sound_3296016075",0))throw new Exception("Ordinary attacks must not become recovery flicks");
        ObserveState("FATAL_BLOW",true,4,47,1,true);if(TrySelect("sound_3296016075",1))throw new Exception("Active finisher is not cleanup");
        ObserveState("",false,4,47,2,true);if(!TrySelect("sound_3296016075",2.7)||TrySelect("sound_3296016075",2.8))throw new Exception("One candidate flick per recovery episode");
        ObserveState("FATAL_BLOW",true,4,47,3,true);ObserveState("",false,2,7,4,true);if(TrySelect("sound_3296016075",4.1))throw new Exception("Canceled recovery cannot fire");
        Clear();ObserveState("",false,4,86,5,true);Remember("sound_3296016075",5.1,1,1,"none",null);
        if(TakeDeferred(5.12)!=null||CanSelect("sound_3296016075",5.12))throw new Exception("Unconfirmed attack cannot emit cleanup");
        ObserveState("",false,4,87,5.15,true);if(TakeDeferred(5.16)!=null||CanSelect("sound_3296016075",5.16))throw new Exception("Preparation phase87 must not trigger blade flick");
        Clear();ObserveState("",false,4,86,6,true);ObserveState("",false,2,7,6.1,true);if(CanSelect("sound_3296016075",6.2))throw new Exception("Alternate cancellation cannot emit cleanup");
        if(Material.Any(v=>!float.IsFinite(v)||Math.Abs(v)>.121))throw new Exception("Flick signal bounded");Clear();
    }
    public static void CheckQueue(IDictionary<string,float[]> samples)
    {
        double clock=Files.Now;var logs=new List<string>();var effects=new ExtendedEffects();
        const string id="sound_3296016075";
        effects.Available[id]=new ExtraEffect(id,"combat",4,.1,.18,0,0,1,Family:"attack");
        var wave=new float[9600];for(int i=0;i<wave.Length/2;i++)wave[i*2]=wave[i*2+1]=(float)(.1*Math.Sin(2*Math.PI*200*i/48000.0));samples["ext:"+id]=wave;
        var mixer=new Mixer(samples,1,()=>clock){CatchUpToWallClock=false};var queue=new FeedbackQueue(mixer,effects,logs.Add,()=>clock);
        effects.Available["old_cut"]=new ExtraEffect("old_cut","combat",13,.1,1,0,0,1,Family:"attack");samples["ext:old_cut"]=Enumerable.Repeat(.05f,96000).ToArray();
        queue.Extended("old_cut",0,0,clock,technique:"issen");queue.Dispatch(true,clock);
        Clear();ObserveState("FATAL_BLOW",true,4,47,clock,true);ObserveState("",false,4,47,clock+.1,true);
        clock+=.2;queue.Extended(id,1,1,clock,technique:"issen");queue.Dispatch(true,clock);
        if(!logs.Any(l=>l.Contains("sample="+UserImpact.Prefix+"flick:")))throw new Exception("Recovery candidate must select authored flick material");
        long beforeRender=Interlocked.Read(ref RenderedFrames);var output=new float[1024];mixer.Fill(output,256);
        if(Interlocked.Read(ref RenderedFrames)<=beforeRender||RenderPeak<=0)throw new Exception("Flick voice must actually render PCM frames, not only enter queue");if(output.All(v=>v==0)||output.Where((v,i)=>i%4<2).Any(v=>v!=0))throw new Exception("Flick PCM routes to haptic actuator channels");
        if(CanSelect(id,clock))throw new Exception("Recovery selection is committed only after PCM playback succeeds");
        effects.Available["damage"]=new ExtraEffect("damage","combat",10,.01,.1,0,0,1,Family:"damage");samples["ext:damage"]=wave;
        clock+=.03;queue.Extended("damage",2,2,clock);queue.Dispatch(true,clock);
        if(!logs.Any(l=>l.Contains("PLAY id=damage ")))throw new Exception("Damage must interrupt recovery flick");
        Clear();mixer.Stop();
    }
    public static int Replay(string path)
    {
        Clear();var events=new List<(double T,JsonNode P,bool Sample)>();
        foreach(string line in File.ReadLines(path))
        {
            var p=JsonNode.Parse(line)?["payload"];if(p==null)continue;
            if(p["type"]?.ToString()=="sample")events.Add((p["state"]!["Elapsed"]!.GetValue<double>(),p,true));
            else if(p["type"]?.ToString()=="weapon_sound")events.Add((p["data"]!["elapsed"]!.GetValue<double>(),p["data"]!,false));
        }
        var hits=new List<double>();int ignored=0;
        foreach(var e in events.OrderBy(x=>x.T).ThenBy(x=>x.Sample?0:1))
        {
            if(e.Sample)
            {
                var s=e.P["state"]!;var entries=e.P["weapon_gate"]?["entries"] as JsonArray??[];
                bool blade=entries.Any(x=>x?["<WeaponType>k__BackingField"]?.GetValue<int>()==0&&x?["_IsWeaponOn"]?.GetValue<bool>()==true&&x?["<IsWeaponVisible>k__BackingField"]?.GetValue<bool>()==true);
                bool active=s["Present"]?.GetValue<bool>()==true&&s["Initialized"]?.GetValue<bool>()==true&&s["Finished"]?.GetValue<bool>()!=true&&s["Canceled"]?.GetValue<bool>()!=true;
                ObserveState(s["Kind"]!.ToString(),active,s["Category"]!.GetValue<int>(),s["Action"]!.GetValue<int>(),e.T,blade&&s["Paused"]?.GetValue<bool>()!=true);
                if(TakeDeferred(e.T)!=null&&TrySelect("sound_3296016075",e.T)){hits.Add(e.T);ignored--;}
            }
            else if(e.P["event"]?.ToString()=="3296016075") {if(TrySelect("sound_3296016075",e.T))hits.Add(e.T);else {Remember("sound_3296016075",e.T,0,0,"none",null);ignored++;}}
        }
        if(hits.Count==0)throw new Exception("Recording does not contain a qualified recovery audio candidate");
        Files.Save(Files.At("finisher-recovery-replay.json"),new{recording=Path.GetFullPath(path),candidate_times=hits,ignored_other_occurrences=ignored,identity="post-FATAL_BLOW 4/47 or ordered4/86->87 + player audio candidate; visual timing pending",result="passed",controller_output="not_opened"});Clear();
        Console.WriteLine($"PASS: {hits.Count} finisher recovery audio candidate(s), {ignored} ordinary occurrences ignored.");return 0;
    }
}
