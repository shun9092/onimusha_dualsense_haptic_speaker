using System.Text.Json;
using System.Text.Json.Nodes;
namespace OnimushaDualSense;
static class ControllerSpeakerChecks
{
    internal static int Run()
    {
        int checks=0;void Check(bool condition,string name){if(!condition)throw new InvalidDataException("Speaker check failed: "+name);checks++;}
        var plain=Protocol.Report(Protocol.Off,Protocol.Off,true);
        var enabled=Protocol.Report(Protocol.Off,Protocol.Off,true,ControllerSpeaker.HardwareVolume);
        Check(enabled[0]==2&&enabled[1]==(plain[1]|0xa0)&&enabled[6]==100&&enabled[8]==0x30,"speaker flag/volume/route offsets");
        Check(enabled.AsSpan(11,22).SequenceEqual(plain.AsSpan(11,22)),"both trigger blocks unchanged");
        Check(Enumerable.Range(0,48).Where(i=>i is not (1 or 6 or 8)).All(i=>plain[i]==enabled[i]),"no headphone/mic/rumble mutation");
        var mute=Protocol.Report(audio:false,speakerVolume:0);Check(mute[6]==0&&mute[8]==0,"speaker release");
        string folder=Files.Data("speaker-check-fixture");Directory.CreateDirectory(folder);
        float[] wave=Enumerable.Range(0,4800).Select(i=>(float)(.5*Math.Sin(i*.05))).SelectMany(x=>new[]{x,x}).ToArray();
        string file=Path.Combine(folder,"test.wav");SoundHaptics.Write(file,wave);
        var sound1=new SpeakerNode{Id=11,Type="CAkSound",Media=1};var sound2=new SpeakerNode{Id=12,Type="CAkSound",Media=2};
        var random=new SpeakerNode{Id=20,Type="CAkRanSeqCntr",Avoid=1,Children=[sound1,sound2]};
        var sw=new SpeakerNode{Id=30,Type="CAkSwitchCntr",Group=77,Children=[sound1,sound2],Switches=[new(4,[12])],Default=4};
        var blocked=new SpeakerNode{Id=40,Type="CAkSound",Media=1,Blocked=["dynamic_tonal_rtpc"]};
        var events=new Dictionary<string,SpeakerEvent>{["1"]=new("test","test",[new(10,random,[],0)],false),["2"]=new("test","test",[new(10,sw,[],0)],false),["3"]=new("test","test",[new(10,blocked,[],0)],false),["4"]=new("test","test",[new(10,sound1,[],0)],true)};
        string manifest=Path.Combine(folder,"routes.json");
        // Write with the same naming convention as local extracted manifests.
        File.WriteAllText(manifest,JsonSerializer.Serialize(new SpeakerManifest(1,events,new(){["test/1"]=new("test.wav",Files.Sha(file)),["test/2"]=new("test.wav",Files.Sha(file))}),ControllerSpeaker.JsonOptions));
        using(var speaker=new ControllerSpeaker(manifest,seed:1))
        {
            speaker.Activity(true,true,false,"fixture");
            Check(!speaker.Observe("sound_1",null,0,1,true),"late events are dropped");
            Check(!speaker.Observe("sound_1",null,1,1,false),"disallowed events are dropped");
            Check(speaker.Observe("sound_1",null,1,1,true)&&speaker.Selected==1,"one random child, not every candidate");
            Check(speaker.Observe("sound_1",null,1,1,true)&&speaker.Selected==2,"second random event accepted");
            Check(speaker.Decisions[0].Media!=speaker.Decisions[1].Media,"authored avoid-repeat honored");
            Check(!speaker.Observe("sound_2",null,1,1,true),"unknown switch does not invent a value");
            Check(speaker.Observe("sound_2",JsonNode.Parse("{\"77\":4}"),1,1,true),"explicit switch branch selected");
            Check(!speaker.Observe("sound_3",null,1,1,true),"unavailable dynamic branch stays silent");
            var mix=new Mixer(new Dictionary<string,float[]>{{"h",wave}},1,()=>1){Speaker=speaker.Pcm,CatchUpToWallClock=false};
            mix.Play("h");var buffer=new float[256*4];mix.Fill(buffer,256,1.002);
            Check(Enumerable.Range(0,256).Any(f=>buffer[f*4]!=0),"speaker PCM in channels 0/1");
            Check(Enumerable.Range(0,256).Any(f=>buffer[f*4+2]!=0),"haptic PCM survives speaker mix");
            Check(Enumerable.Range(0,256).All(f=>buffer[f*4]==buffer[f*4+1]&&Math.Abs(buffer[f*4])<=SpeakerPcm.PeakLimit),"mono speaker bounded independently");
            var baseline=new Mixer(new Dictionary<string,float[]>{{"h",wave}},1,()=>1){CatchUpToWallClock=false};baseline.Play("h");var expected=new float[256*4];baseline.Fill(expected,256,1.002);
            Check(Enumerable.Range(0,256).All(f=>buffer[f*4+2]==expected[f*4+2]&&buffer[f*4+3]==expected[f*4+3]),"haptic output bit identical");
            speaker.Activity(false,true,false,"fixture");Array.Clear(buffer);speaker.Pcm.Mix(buffer,256,1.01);
            Check(buffer.All(x=>x==0),"disconnect stops queued voices");
            speaker.Activity(true,true,false,"fixture");speaker.Observe("sound_4",null,2,2,true);speaker.Activity(true,false,true,"fixture");Array.Clear(buffer);speaker.Pcm.Mix(buffer,256,2.002);
            Check(buffer.Any(x=>x!=0),"UI audio retained only while UI allowed");
            speaker.Activity(true,false,false,"fixture");Array.Clear(buffer);speaker.Pcm.Mix(buffer,256,2.01);Check(buffer.All(x=>x==0),"focus/pause stop");
        }
        // Pure sample-continuity check under callback timing jitter.
        var pcm=new SpeakerPcm();pcm.Play(wave.Where((_,i)=>i%2==0).ToArray(),0,1,.2f,false);var a=new float[256*4];var b=new float[256*4];pcm.Mix(a,256,0);pcm.Mix(b,256,.006);
        Check(Math.Abs(b[0]-SpeakerPcm.Limit(wave[512]*.2f))<1e-6,"callback jitter does not skip PCM");
        Check(ControllerSpeaker.VolumeArgument([])==100&&ControllerSpeaker.VolumeArgument(["--speaker-volume","100"])==100,"volume defaults and CLI");
        Check(Math.Abs(ControllerSpeaker.SoftwareGain(100)/ControllerSpeaker.ReferenceGain-5)<1e-9&&Math.Abs(ControllerSpeaker.SoftwareGain(80)/ControllerSpeaker.ReferenceGain-4)<1e-9,"unambiguous initial-reference 0..5 boost");
        var limited=new SpeakerPcm();limited.Play(Enumerable.Repeat(1f,4096).ToArray(),0,1,100,false);var loud=new float[256*4];limited.Mix(loud,256,.01);
        Check(Enumerable.Range(0,256).All(f=>float.IsFinite(loud[f*4])&&Math.Abs(loud[f*4])<=SpeakerPcm.PeakLimit&&loud[f*4+2]==0&&loud[f*4+3]==0),"high-volume limiter stays on speaker channels");
        using(var muted=new ControllerSpeaker(manifest,seed:1,volumePercent:0)){muted.Activity(true,true,false,"mute");muted.Observe("sound_1",null,0,0,true);var silence=new float[256*4];muted.Pcm.Mix(silence,256,.002);Check(silence.All(x=>x==0),"zero volume is silent");}
        Files.Save(Files.At("speaker-output-check.json"),new{version="3.21.2",checks,passed=true,hardware_output_tested=false});
        Console.WriteLine($"Speaker graph/output checks passed: {checks}; no hardware output sent.");return 0;
    }
    internal static int ActualGraphs()
    {
        string path=Files.Data("speaker/routes.json");
        var manifest=JsonSerializer.Deserialize<SpeakerManifest>(File.ReadAllText(path),ControllerSpeaker.JsonOptions)!;
        var results=new List<object>();int audible=0;double clock=0;
        using var speaker=new ControllerSpeaker(path,seed:3);speaker.Activity(true,true,true,"graph-validation");
        foreach(var (id,ev) in manifest.Events)
        {
            clock+=20;speaker.Stop();long before=speaker.Selected;
            bool played=speaker.Observe((ev.Ui?"ui_sound_":"sound_")+id,null,clock,clock,true);
            var pcm=new float[256*4];double peak=0;
            for(int i=0;i<1880;i++)
            {
                Array.Clear(pcm);speaker.Pcm.Mix(pcm,256,clock+i*256d/48000);
                for(int f=0;f<256;f++)
                {peak=Math.Max(peak,Math.Abs(pcm[f*4]));if(pcm[f*4+2]!=0||pcm[f*4+3]!=0)throw new InvalidDataException("Speaker graph contaminated haptic channels");}
            }
            if(played&&peak==0)throw new InvalidDataException("Selected speaker event produced silent PCM: "+id);
            if(peak>SpeakerPcm.PeakLimit+.000001)throw new InvalidDataException("Speaker peak limit failed");
            if(peak>0)audible++;
            results.Add(new{event_id=id,ev.Bank,selected=speaker.Selected-before,pcm_peak=peak});
        }
        if(audible!=16)throw new InvalidDataException("Expected 16 currently usable matched speaker event graphs; got "+audible);
        Files.Save(Files.At("speaker-graph-check.json"),new{version="3.21.2",events=results.Count,audible_graphs=audible,unsupported_graphs=results.Count-audible,passed=true,controller_output="not_opened",ps5_live_verified=false,results});
        Console.WriteLine($"PASS: {results.Count} real matched graphs; {audible} generated speaker PCM, remaining branches blocked; no device opened.");return 0;
    }
    internal static int Preview(string[] args)
    {
        using var mutex=new Mutex(false,@"Local\OnimushaDualSenseBridge",out bool unique);
        if(!unique)throw new InvalidOperationException("다른 햅틱 프로그램을 먼저 중지하세요. 게임은 켜 두어도 됩니다.");
        var devices=Hid.Find();if(devices.Count!=1||devices[0].Transport!=HidTransport.Usb)throw new InvalidOperationException("듀얼센스를 USB로 연결하세요.");
        using var speaker=new ControllerSpeaker(Files.Data("speaker/routes.json"),volumePercent:ControllerSpeaker.VolumeArgument(args));
        using var hid=new HidRecovery(()=>new Hid(),Files.Log);
        var mixer=new Mixer(new Dictionary<string,float[]>(),0){Speaker=speaker.Pcm};
        using var audio=new Audio(mixer);
        try
        {
            File.Delete(Files.Data("stop.request"));
            double now=Files.Now;speaker.Activity(true,true,true,"preview");
            if(!hid.TrySend(Protocol.Report(audio:false,speakerVolume:ControllerSpeaker.HardwareVolume),now))throw new IOException("듀얼센스 스피커 출력 경로를 설정하지 못했습니다. USB 연결과 다른 출력 프로그램을 확인하세요.");
            string eid=Automation.Arg(args,"--event")??"250823922";
            if(!speaker.Observe("sound_"+eid,null,now,now,true))throw new InvalidOperationException("이 이벤트는 재생 조건이 부족하거나 지원 목록에 없습니다.");
            double end=now+4;while(Files.Now<end&&!File.Exists(Files.Data("stop.request"))){audio.CheckHealth();Thread.Sleep(10);}
            return 0;
        }
        finally{speaker.Stop();hid.TrySend(Protocol.Report(audio:false,speakerVolume:0),Files.Now);hid.Release();}
    }
}
