using System.Text.Json.Nodes;
namespace OnimushaDualSense;
static class UserProfiles
{
    public static bool Enabled;
    public static float AnchorLevel;
    public static float[][] Sparks=[];
    public static float[] Deflect=[],Clash=[],Blade=[],Guard=[],Projectile=[];
    public static void Load()
    {
        SheatheRuntime.Load();ParrySpatial.Load();ParryContact.Load();ParryKinematics.Load();ParryResearch.Load();ParryMotion.Load();
        var manifest=Files.Read(Files.Data("user_profiles.json"));
        float[] Read(string name)
        {
            var row=manifest[name]!;string hash=row["Hash"]!.ToString();int length=row["Length"]!.GetValue<int>();
            if(hash.Length!=64||!hash.All(Uri.IsHexDigit)||length<=0||length>96000*6)throw new InvalidDataException("User profile manifest");
            var a=PreparedWaves.ReadWave(Files.Data("user/"+hash+".wav"),length,hash);
            double peak=a.Max(Math.Abs),limit=name=="blade"?.3:.34;
            if(a.Any(v=>!float.IsFinite(v)))throw new InvalidDataException("User profile values");
            if(peak>limit)for(int i=0;i<a.Length;i++)a[i]*=(float)(limit/peak);
            return a;
        }
        Deflect=Read("deflect");Clash=Read("clash");Blade=Read("blade");
        Guard=GuardContact(Deflect);Projectile=ContactVariant(Deflect,.18,.85,true);
        AnchorLevel=OriginalHaptics.PlaybackLevel(Configuration.Read().Gain);
        Sparks=Enumerable.Range(0,8).Select(i=>Fire(519+i*7919)).ToArray();Enabled=true;
    }
    public static float[] GuardContact(float[] source)
    {
        int start=Math.Max(0,UserImpact.Onset(source)),frames=19200;var result=new float[frames*2];
        for(int i=0;i<frames;i++)
        {
            double t=i/48000.0,tail=t<=.065?1:Math.Exp(-(t-.065)/.115);
            double edge=Math.Min(1,(frames-1-i)/960.0);
            for(int c=0;c<2;c++)
                result[i*2+c]=(float)((2*(start+i)+c<source.Length?source[2*(start+i)+c]:0)*.95*tail*edge);
        }
        return result;
    }
    public static float[] ContactVariant(float[] source,double seconds,double gain,bool sharp)
    {
        int onset=FeedbackTaste.Onset(source),count=Math.Min(source.Length/2,onset+(int)(seconds*48000));var result=new float[count*2];double[] low=new double[2];
        for(int i=0;i<count;i++)for(int c=0;c<2;c++)
        {
            double x=source[i*2+c];low[c]+=(1-Math.Exp(-2*Math.PI*150/48000))*(x-low[c]);
            double value=sharp?.80*x+.20*(x-low[c]):.55*low[c]+.45*x;
            double edge=Math.Min(1,(count-1-i)/960.0);result[i*2+c]=(float)(value*gain*edge);
        }
        return result;
    }
    public static double Fade(double u)=>u<=0?1:u>=1?0:Math.Pow(.5+.5*Math.Cos(Math.PI*u),1.3);
    public static float[] Fire(int seed)
    {
        // Same transient-only crackle approved in comparison tool v0.7.1.
        const int frames=144000;var a=new float[frames*2];var r=new Random(seed^1707);
        for(int i=0;i<frames;i++)r.NextDouble(); // retain the approved PRNG sequence after removing the bed
        var schedule=new Random(seed);double at=.04;
        while(at<2.85)
        {
            double amp=.055+Math.Pow(r.NextDouble(),2)*.145,decay=.004+r.NextDouble()*.018,freq=120+r.NextDouble()*170,phase=0,low=0;
            int start=(int)(at*48000),end=Math.Min(frames,start+(int)(decay*7*48000));
            for(int i=start;i<end;i++)
            {
                double t=(i-start)/48000.0,n=r.NextDouble()*2-1;low+=.15*(n-low);
                phase+=2*Math.PI*(freq+80*Math.Exp(-t/.005))/48000;
                double env=(1-Math.Exp(-t/.0004))*Math.Exp(-t/decay);
                float v=(float)(amp*env*(.50*Math.Sin(phase)+.22*Math.Sin(phase*1.61)+.28*(n-low)));
                a[2*i]+=v;a[2*i+1]+=v;
            }
            at+=.035+Math.Min(.46,-Math.Log(Math.Max(.000001,1-schedule.NextDouble()))*.16);
        }
        return a;
    }
}

static class UserObservation
{
    public static double Rate=1;
    public static double? Gauge;
    public static bool SwordReady, SwordHidden, WeaponKnown, OtherWeaponActive;
    public static int Category=-1, Action=-1;
    public static double ObservedAt=double.NegativeInfinity;
    public static string GaugeSource="unobserved";
    public static string WeaponReason="unobserved";
    public static string WeaponMode="unknown";
    public static int[] ActiveWeaponTypes=[];
    public static bool? BoostActive;
    public static void Read(JsonNode sample)
    {
        ObservedAt=Files.Now;
        Category=sample["action_ids"]?["base"]?["_Category"]?.GetValue<int>()??-1;
        Action=sample["action_ids"]?["base"]?["_Index"]?.GetValue<int>()??-1;
        var weapon=sample["weapon_gate"];
        var entries=weapon?["entries"] as JsonArray;
        var swords=entries?.Where(e=>e?["<WeaponType>k__BackingField"]?.GetValue<int>()==0).ToArray()??[];
        WeaponKnown=swords.Length==1 && swords[0]?["_IsWeaponOn"]!=null && swords[0]?["<IsWeaponVisible>k__BackingField"]!=null;
        SwordHidden=WeaponKnown && swords[0]!["_IsWeaponOn"]!.GetValue<bool>()==false && swords[0]!["<IsWeaponVisible>k__BackingField"]!.GetValue<bool>()==false;
        OtherWeaponActive=entries?.Any(e=>e?["<WeaponType>k__BackingField"]?.GetValue<int>() is int t && t!=0 && t!=2 && e?["_IsWeaponOn"]?.GetValue<bool>()==true)==true;
        // Missing or ambiguous fields never imply that the sword is ready.
        SwordReady=weapon?["sword_ready"]?.GetValue<bool>()==true;
        WeaponReason=weapon?["reason"]?.ToString()??"weapon_observation_missing";
        ActiveWeaponTypes=entries?.Where(e=>e?["_IsWeaponOn"]?.GetValue<bool>()==true).Select(e=>e?["<WeaponType>k__BackingField"]?.GetValue<int>()??-1).Distinct().Order().ToArray()??[];
        WeaponMode=WeaponRecognition.Classify(ActiveWeaponTypes,WeaponKnown,SwordReady);
        // An active non-sword object blocks sword-only fire, independently of boost duration.
        SwordReady=SwordReady && !OtherWeaponActive;
        if(OtherWeaponActive)WeaponReason="non_sword_active:"+WeaponMode;
        Gauge=sample["boost_gauge"]?["ratio"]?.GetValue<double>();
        if(Gauge is double g&&(!double.IsFinite(g)||g<0||g>1))Gauge=null;
        GaugeSource=Gauge==null?"fixed_55_percent_no_gauge_read":"measured_ratio";
        var timer=sample["boost_gauge"]?["param"]?["values"];
        bool? active=sample["targets"]?["<SoulBoostSupporter>k__BackingField"]?["values"]?["app.cCharacterSoulBoostSupporter.<IsSoulBoost>k__BackingField"]?.GetValue<bool>();
        BoostActive=active;
        double elapsed=timer?["_Timer"]?.GetValue<double>()??double.NaN;
        double limit=timer?["_Limit"]?.GetValue<double>()??double.NaN;
        if(active==false){Gauge=0;GaugeSource="inactive";}
        else if(active==true && timer?["_Enabled"]?.GetValue<bool>()==true && double.IsFinite(elapsed)&&double.IsFinite(limit)&&limit>0&&elapsed>=0&&elapsed<=limit)
        {Gauge=Math.Clamp(1-elapsed/limit,0,1);GaugeSource="elapsed_timer_remaining";}
        double scene=sample["engine_time"]?["scene_time_scale"]?.GetValue<double>()??1;
        double motion=sample["motion_speeds"]?["get_PlaySpeed"]?.GetValue<double>()??1;
        // Treat observed values as rate candidates; log both for in-game verification.
        Rate=Math.Clamp(Math.Min(double.IsFinite(scene)?scene:1,double.IsFinite(motion)?motion:1),0,2);
    }
}
