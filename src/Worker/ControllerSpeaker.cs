using System.Text.Json;
using System.Text.Json.Nodes;
namespace OnimushaDualSense;

// A separate audio bus: these samples never enter the haptic channels or their priority queue.
sealed class SpeakerPcm
{
    internal const float PeakLimit=.70f;
    internal static float Limit(float value)=>(float)(PeakLimit*Math.Tanh(value/PeakLimit));
    sealed class Voice(float[] data, double start, double rate, float level, bool ui)
    { public readonly float[] Data=data; public readonly double Start=start,Rate=rate;public readonly float Level=level;public readonly bool Ui=ui;public double Position=double.NaN; }
    readonly object gate=new();readonly List<Voice> voices=[];
    long frames;float peak;
    public long RenderedFrames=>Interlocked.Read(ref frames);
    public float Peak=>Volatile.Read(ref peak);
    public void Play(float[] data,double start,double rate,float level,bool ui)
    {lock(gate){if(voices.Count>=8)voices.RemoveAt(0);voices.Add(new(data,start,rate,level,ui));}}
    public void Stop(bool keepUi=false){lock(gate){if(keepUi)voices.RemoveAll(x=>!x.Ui);else voices.Clear();}}
    public void Mix(float[] output,int count,double now)
    {
        long rendered=0;float maximum=0;
        lock(gate)
        {
            for(int i=voices.Count-1;i>=0;i--)
            {
                var v=voices[i];bool completed=false;
                double expected=(now-v.Start)*48000*v.Rate;
                if(double.IsNaN(v.Position)||expected-v.Position>2400*v.Rate)v.Position=expected;
                for(int f=0;f<count;f++)
                {
                    double p=v.Position+f*v.Rate;
                    if(p<0)continue;
                    if(p>=v.Data.Length){completed=true;break;}
                    int a=(int)p,b=Math.Min(a+1,v.Data.Length-1);
                    float value=(v.Data[a]+(v.Data[b]-v.Data[a])*(float)(p-a))*v.Level;
                    // Two milliseconds at either edge prevents an output discontinuity.
                    value*=Math.Min(1,Math.Min((float)p/96,(v.Data.Length-1-(float)p)/96));
                    output[f*4]+=value;output[f*4+1]+=value;rendered++;
                }
                v.Position+=count*v.Rate;
                if(completed)voices.RemoveAt(i);
            }
        }
        for(int f=0;f<count;f++)
        {float x=Limit(output[f*4]);output[f*4]=output[f*4+1]=x;maximum=Math.Max(maximum,Math.Abs(x));}
        Interlocked.Add(ref frames,rendered);if(maximum>peak)Volatile.Write(ref peak,maximum);
    }
}

sealed class SpeakerNode
{
    public uint Id{get;set;} public string Type{get;set;}="";
    public Dictionary<string,JsonElement> Props{get;set;}=[];
    public string[] Blocked{get;set;}=[];public SpeakerNode[] Children{get;set;}=[];
    public uint Media{get;set;} public int Avoid{get;set;} public bool Weighted{get;set;}
    public SpeakerPlaylist[] Playlist{get;set;}=[];
    public uint Group{get;set;} public int GroupType{get;set;} public uint Default{get;set;}
    public SpeakerSwitch[] Switches{get;set;}=[];
}
sealed record SpeakerPlaylist(uint Id,double Weight);
sealed record SpeakerSwitch(uint Value,uint[] Children);
sealed record SpeakerAncestor(uint Id,Dictionary<string,JsonElement> Props,string[] Blocked);
sealed record SpeakerRoot(uint Action,SpeakerNode Tree,SpeakerAncestor[] Inherited,double ActionDelayMs);
sealed record SpeakerEvent(string Bank,string PcBank,SpeakerRoot[] Roots,bool Ui);
sealed record SpeakerFile(string File,string Sha256);
sealed record SpeakerManifest(int Format,Dictionary<string,SpeakerEvent> Events,Dictionary<string,SpeakerFile> Media);
sealed record SpeakerDecision(double Clock,uint Event,uint Media,string Result);

sealed class ControllerSpeaker : IDisposable
{
    internal const byte HardwareVolume=100;
    internal const int DefaultVolume=100;
    internal const double ReferenceGain=.35,MaximumBoost=5;
    internal static double SoftwareGain(int percent)=>ReferenceGain*MaximumBoost*percent/100;
    readonly int volume;
    readonly double softwareGain;
    internal static int VolumeArgument(string[] args)
    {
        string? value=Automation.Arg(args,"--speaker-volume");
        if(value==null)return DefaultVolume;
        if(!int.TryParse(value,out int percent)||percent is <0 or >100)throw new InvalidDataException("speaker-volume must be 0..100");
        return percent;
    }
    internal static readonly JsonSerializerOptions JsonOptions=new(){PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower};
    readonly SpeakerManifest manifest;readonly Dictionary<string,float[]> samples=[];
    readonly Random random;readonly Dictionary<string,Queue<uint>> history=[];
    readonly List<SpeakerDecision> audit=[];readonly Dictionary<string,long> skipped=[];
    internal readonly SpeakerPcm Pcm=new();
    long accepted,selected;bool connected;string? session;
    internal int EventCount=>manifest.Events.Count;
    internal long Selected=>selected;
    internal long Accepted=>accepted;
    internal IReadOnlyList<SpeakerDecision> Decisions=>audit;
    public ControllerSpeaker(string path,int? seed=null,int volumePercent=DefaultVolume)
    {
        if(volumePercent is <0 or >100)throw new InvalidDataException("Speaker volume must be 0..100");
        volume=volumePercent;softwareGain=SoftwareGain(volumePercent);
        random=seed is int s?new Random(s):new Random();
        manifest=JsonSerializer.Deserialize<SpeakerManifest>(File.ReadAllText(path),JsonOptions)??throw new InvalidDataException("Invalid speaker manifest");
        if(manifest.Format!=1)throw new InvalidDataException("Unsupported speaker manifest");
        string folder=Path.GetDirectoryName(path)!;
        foreach(var (key,file) in manifest.Media)
        {
            if(Path.GetFileName(file.File)!=file.File)throw new InvalidDataException("Invalid speaker file path");
            string source=Path.Combine(folder,file.File);
            if(Files.Sha(source)!=file.Sha256)throw new InvalidDataException("Speaker source checksum mismatch: "+key);
            var data=SoundHaptics.ReadSource(source);
            if(data.Length>48000*10)throw new InvalidDataException("Speaker one-shot exceeds ten seconds");
            samples[key]=data;
        }
    }
    internal object Status()=>new{enabled=true,usb_output=connected,volume_percent=volume,boost_multiplier=MaximumBoost*volume/100,reference_software_gain=ReferenceGain,software_gain=softwareGain,hardware_volume=HardwareVolume,pcm_peak_limit=SpeakerPcm.PeakLimit,events=EventCount,accepted,selected,pcm_frames=Pcm.RenderedFrames,peak=Pcm.Peak,skipped};
    internal void Activity(bool usb,bool gameplay,bool ui,string? currentSession)
    {
        if(session!=currentSession){session=currentSession;history.Clear();Pcm.Stop();}
        connected=usb;
        if(!usb||(!gameplay&&!ui))Pcm.Stop();else if(!gameplay)Pcm.Stop(keepUi:true);
    }
    internal void Stop()=>Pcm.Stop();
    void Skip(string reason){skipped[reason]=skipped.GetValueOrDefault(reason)+1;}
    void Record(double now,uint ev,uint media,string result)
    {if(audit.Count==2048)audit.RemoveRange(0,512);audit.Add(new(now,ev,media,result));}
    internal bool Observe(string id,JsonNode? switches,double time,double now,bool allowed)
    {
        string suffix=id[(id.LastIndexOf('_')+1)..];
        if(!uint.TryParse(suffix,out uint eid)||!manifest.Events.TryGetValue(suffix,out var ev))return false;
        accepted++;
        if(!allowed||!connected){Skip("inactive_or_no_usb");return false;}
        if(now-time>=Inbox.EventLifetimeSeconds||now<time){Skip("stale_event");return false;}
        long before=selected;
        foreach(var root in ev.Roots)
        {
            if(root.Inherited.Any(a=>a.Blocked.Length>0)){Skip("inherited_conditions_unavailable");Record(now,eid,0,"blocked_inherited:"+string.Join(',',root.Inherited.SelectMany(a=>a.Blocked)));continue;}
            double pitch=0,delay=root.ActionDelayMs/1000,db=0;
            foreach(var a in root.Inherited)Apply(a.Props,ref pitch,ref delay,ref db);
            Select(root.Tree,ev,eid,switches,time,now,pitch,delay,db,0);
        }
        return selected>before;
    }
    void Apply(Dictionary<string,JsonElement> props,ref double pitch,ref double delay,ref double db)
    {
        double Value(string name)
        {
            double value=props.TryGetValue(name,out var fixedValue)?fixedValue.GetDouble():0;
            if(props.TryGetValue("random_"+name,out var range))value+=range[0].GetDouble()+random.NextDouble()*(range[1].GetDouble()-range[0].GetDouble());
            return value;
        }
        pitch+=Value("Pitch");db+=Value("Volume");delay+=Value("InitialDelay")+Value("DelayTime")/1000;
    }
    void Select(SpeakerNode node,SpeakerEvent ev,uint eid,JsonNode? switches,double time,double now,double pitch,double delay,double db,int depth)
    {
        if(depth>32||node.Blocked.Length>0){Skip("unsupported_branch");Record(now,eid,0,"blocked_node_"+node.Id+":"+string.Join(',',node.Blocked));return;}
        Apply(node.Props,ref pitch,ref delay,ref db);
        if(node.Type=="CAkSound")
        {
            if(!samples.TryGetValue(ev.Bank+"/"+node.Media,out var data)){Skip("unmatched_media");return;}
            if(db<=-90){Skip("authored_silent");return;}
            double start=time+Math.Clamp(delay,0,10),rate=Math.Pow(2,Math.Clamp(pitch,-2400,2400)/1200);
            if(now>=start+data.Length/(48000*rate)){Skip("expired_source");return;}
            Pcm.Play(data,start,rate,(float)(softwareGain*Math.Pow(10,Math.Clamp(db,-90,6)/20)),ev.Ui);
            selected++;Record(now,eid,node.Media,"selected");return;
        }
        IEnumerable<SpeakerNode> chosen=node.Children;
        if(node.Type=="CAkRanSeqCntr")
        {
            string key=ev.Bank+"/"+node.Id;
            if(!history.TryGetValue(key,out var recent))history[key]=recent=new();
            var candidates=node.Children.Where(c=>!recent.Contains(c.Id)).ToArray();
            if(candidates.Length==0)candidates=node.Children;
            if(candidates.Length==0)return;
            double Weight(SpeakerNode c)=>node.Weighted?Math.Max(0,node.Playlist.FirstOrDefault(p=>p.Id==c.Id)?.Weight??0):1;
            double total=candidates.Sum(Weight);
            if(total<=0){Skip("zero_random_weight");return;}
            double draw=random.NextDouble()*total;var pick=candidates[^1];
            foreach(var c in candidates){draw-=Weight(c);if(draw<0){pick=c;break;}}
            recent.Enqueue(pick.Id);while(recent.Count>Math.Min(node.Avoid,node.Children.Length-1))recent.Dequeue();
            chosen=[pick];
        }
        else if(node.Type=="CAkSwitchCntr")
        {
            // Missing request dictionary entries do not prove the engine's current switch/default.
            if(node.GroupType!=0||switches?[node.Group.ToString()] is not JsonNode value){Skip("switch_or_state_unknown");Record(now,eid,0,"missing_switch_or_state:"+node.Group);return;}
            uint state=value.GetValue<uint>();var branch=node.Switches.FirstOrDefault(s=>s.Value==state)??node.Switches.FirstOrDefault(s=>s.Value==node.Default);
            if(branch==null){Skip("switch_no_branch");return;}
            chosen=node.Children.Where(c=>branch.Children.Contains(c.Id));
        }
        else if(node.Type is not ("CAkActorMixer" or "CAkLayerCntr")){Skip("container_not_supported");return;}
        foreach(var child in chosen)Select(child,ev,eid,switches,time,now,pitch,delay,db,depth+1);
    }
    public void Dispose()
    {
        Stop();Directory.CreateDirectory(Files.Data("speaker-tests"));
        Files.Save(Files.Data("speaker-tests/"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Environment.ProcessId+".json"),new{version="3.21.2",ps5_live_verified=false,random_selection="independent PS5-authored container rules",status=Status(),decisions=audit});
    }
}
