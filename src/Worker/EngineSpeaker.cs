using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Text.Json.Nodes;
namespace OnimushaDualSense;

sealed class EngineSpeakerLease:IDisposable
{
    readonly MemoryMappedFile map;readonly MemoryMappedViewAccessor view;readonly Process? game;
    bool stopped;internal int GamePid{get;}internal string StatusPath{get;}="";
    internal EngineSpeakerLease(string gameFolder,int mode)
    {
        var candidates=Process.GetProcessesByName("OnimushaWotS");
        try
        {
            var matches=candidates.Where(p=>string.Equals(Path.GetFullPath(p.MainModule!.FileName),Path.GetFullPath(Path.Combine(gameFolder,"OnimushaWotS.exe")),StringComparison.OrdinalIgnoreCase)).ToArray();
            if(matches.Length!=1)throw new InvalidOperationException("Steam에서 귀무자를 먼저 실행하고 로딩하세요.");
            game=matches[0];GamePid=game.Id;foreach(var p in candidates)if(p!=game)p.Dispose();
        }
        catch{foreach(var p in candidates)p.Dispose();throw;}
        StatusPath=Path.Combine(gameFolder,"reframework/data/onimusha_engine_speaker_status.json");
        (map,view)=Open("Local\\Onimusha.EngineSpeaker."+GamePid,mode);
    }
    EngineSpeakerLease(string name,int mode,bool fixture){if(!fixture)throw new ArgumentException("Fixture constructor only");GamePid=123;(map,view)=Open(name,mode);}
    static (MemoryMappedFile,MemoryMappedViewAccessor) Open(string name,int mode)
    {
        var m=MemoryMappedFile.CreateOrOpen(name,64,MemoryMappedFileAccess.ReadWrite);var v=m.CreateViewAccessor(0,64);
        if(v.ReadUInt32(0)==0x4f485350&&v.ReadUInt32(8)!=(uint)Environment.ProcessId&&v.ReadInt64(16)>0&&
            (Stopwatch.GetTimestamp()-v.ReadInt64(16))/(double)Stopwatch.Frequency<1&&v.ReadUInt32(12)!=0)
        {v.Dispose();m.Dispose();throw new InvalidOperationException("다른 엔진 스피커 시험이 실행 중입니다.");}
        v.Write(40,0UL);v.Write(36,0u);v.Write(12,0u);v.Write(24,0u);v.Write(28,0f);v.Write(4,1u);v.Write(8,(uint)Environment.ProcessId);
        v.Write(32,(uint)Random.Shared.Next(1,int.MaxValue));v.Write(0,0x4f485350u);v.Write(16,Stopwatch.GetTimestamp());v.Write(12,(uint)mode);
        return(m,v);
    }
    internal void SetSpatial(bool enabled){view.Write(36,0u);if(enabled)throw new InvalidOperationException("공간 음원 리스너 시험은 무음 회귀로 비활성화했습니다. --engine-spatial 옵션을 제거하세요.");}
    internal void EnableRouting(){if(!stopped)view.Write(12,2u);}
    internal void UseExistingListener(bool enabled)=>view.Write(40,enabled?4UL:0UL);
    internal uint Token=>view.ReadUInt32(32);
    internal void SetObservation(bool enabled)=>view.Write(36,enabled?2u:0u);
    internal bool GameAlive=>game is not {HasExited:true};
    internal void Tick(bool audible,float volume)
    {
        if(stopped)return;
        if(!float.IsFinite(volume)||volume is <0 or >1)throw new InvalidDataException("엔진 스피커 음량은 0~100%입니다.");
        view.Write(28,volume);view.Write(24,audible?1u:0u);view.Write(16,Stopwatch.GetTimestamp());
    }
    internal JsonNode? ReadStatus()
    {
        try
        {
            if((DateTime.UtcNow-File.GetLastWriteTimeUtc(StatusPath)).TotalSeconds>3)return null;
            var value=Files.Read(StatusPath);return value["game_pid"]?.GetValue<int>()==GamePid?value:null;
        }
        catch(Exception e)when(e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException){return null;}
    }
    internal void Stop(){if(stopped)return;view.Write(40,0UL);view.Write(36,0u);view.Write(24,0u);view.Write(28,0f);view.Write(12,0u);view.Write(16,Stopwatch.GetTimestamp());stopped=true;}
    public void Dispose(){Stop();view.Dispose();map.Dispose();game?.Dispose();}
    internal static float VolumeArgument(string[] args)
    {
        string? raw=Automation.Arg(args,"--engine-volume");if(raw==null)return .5f;
        if(!int.TryParse(raw,out int percent)||percent is <0 or >100)throw new InvalidDataException("engine-volume must be 0..100");
        return percent/100f;
    }
    internal static int Check()
    {
        string name="Local\\Onimusha.EngineSpeaker.Fixture."+Guid.NewGuid().ToString("N");int cases=0;
        using var lease=new EngineSpeakerLease(name,2,true);using var observer=MemoryMappedFile.OpenExisting(name);using var v=observer.CreateViewAccessor();
        if(v.ReadUInt32(0)!=0x4f485350||v.ReadUInt32(4)!=1||v.ReadUInt32(12)!=2||v.ReadUInt32(24)!=0)throw new Exception("Lease initial state");cases++;
        bool blocked=false;try{lease.SetSpatial(true);}catch(InvalidOperationException){blocked=true;}if(!blocked||v.ReadUInt32(36)!=0)throw new Exception("Spatial regression guard");cases++;lease.SetSpatial(false);if(v.ReadUInt32(36)!=0)throw new Exception("Spatial flag off");cases++;
        lease.SetObservation(true);if(v.ReadUInt32(36)!=2)throw new Exception("Observation isolated flag");cases++;
        lease.UseExistingListener(true);if(v.ReadUInt64(40)!=4)throw new Exception("Existing listener selection");cases++;
        lease.Tick(true,.7f);if(v.ReadUInt32(24)!=1||Math.Abs(v.ReadSingle(28)-.7f)>.000001||v.ReadInt64(16)<=0)throw new Exception("Lease heartbeat/volume");cases++;
        lease.Stop();if(v.ReadUInt32(12)!=0||v.ReadUInt32(24)!=0||v.ReadSingle(28)!=0||v.ReadUInt32(36)!=0||v.ReadUInt64(40)!=0)throw new Exception("Lease stop");cases++;
        if(VolumeArgument(["--engine-volume","100"])!=1||VolumeArgument(["--engine-volume","0"])!=0)throw new Exception("Volume range");cases++;
        Files.Save(Files.At("engine-speaker-lease-check.json"),new{passed=true,cases,game_or_device_opened=false});Console.WriteLine($"PASS: engine speaker lease {cases} cases; no game/device opened.");return 0;
    }
}
static class EngineSpeakerRunner
{
    internal static int Run(string[] args,bool diagnostic)
    {
        bool silent=args.Contains("--silent-route");
        Mutex? mutex=null;
        if(!diagnostic&&!silent)
        {
            mutex=new Mutex(false,@"Local\OnimushaDualSenseBridge",out bool unique);
            if(!unique){mutex.Dispose();throw new InvalidOperationException("다른 햅틱 프로그램을 먼저 중지하세요.");}
            var devices=Hid.Find();if(devices.Count!=1||devices[0].Transport!=HidTransport.Usb){mutex.Dispose();throw new InvalidOperationException("듀얼센스를 USB로 연결하세요.");}
        }
        using var outputOwner=mutex;
        bool existingRequested=args.Contains("--engine-existing-listener"),routingArmed=diagnostic||!args.Contains("--engine-existing-listener");
        var config=Configuration.Read();using var lease=new EngineSpeakerLease(config.Game,diagnostic||existingRequested?1:2);
        lease.SetSpatial(args.Contains("--engine-spatial"));
        lease.SetObservation(args.Contains("--engine-observe"));
        lease.UseExistingListener(args.Contains("--engine-existing-listener"));
        using var hid=diagnostic||silent?null:new HidRecovery(()=>new Hid(),Files.Log);
        float volume=EngineSpeakerLease.VolumeArgument(args);var snapshots=new List<JsonNode>();var observedVoices=new List<JsonNode>();long voiceSequence=0,voiceRowsLost=0;string? previous=null;
        void CaptureVoices(JsonNode? status){
            if(status?["engine_voices"] is not JsonObject vo)return;
            if(vo["token"]?.GetValue<uint>()==lease.Token&&vo["rows"] is JsonArray rows)
                foreach(var row in rows){long seq=row?["seq"]?.GetValue<long>()??0;if(seq<=voiceSequence)continue;if(seq>voiceSequence+1)voiceRowsLost+=seq-voiceSequence-1;voiceSequence=seq;if(observedVoices.Count>=4096){voiceRowsLost++;continue;}observedVoices.Add(row!.DeepClone());}
            vo.Remove("rows");
        }
        File.Delete(Files.Data("stop.request"));bool ready=false;double began=Files.Now,nextStatus=0,nextDevice=0;bool usb=false;int result=0;long hidSends=0,hidFailures=0;
        try
        {
            Console.WriteLine(diagnostic?"엔진 출력 연결 진단: 장치 생성이나 버스 변경을 하지 않습니다.":"엔진 스피커 시험 시작. 게임 화면으로 돌아가 평소대로 플레이하세요.");
            while(!File.Exists(Files.Data("stop.request"))&&lease.GameAlive)
            {
                double now=Files.Now;
                if(!diagnostic&&!silent&&now>=nextDevice){var devices=Hid.Find();usb=devices.Count==1&&devices[0].Transport==HidTransport.Usb;nextDevice=now+.5;}
                bool allow=!diagnostic&&!silent&&usb&&Focus.IsGame();lease.Tick(allow,volume);
                if(hid!=null){hidSends++;if(!hid.TrySend(Protocol.Report(audio:false,speakerVolume:allow?ControllerSpeaker.HardwareVolume:(byte)0),now))hidFailures++;}
                if(now>=nextStatus)
                {
                    var status=lease.ReadStatus();if(status!=null)
                    {
                        status["sample_elapsed_seconds"]=Math.Round(now-began,3);CaptureVoices(status);string text=status.ToJsonString();if(text!=previous){if(snapshots.Count>=256)snapshots.RemoveAt(1);snapshots.Add(status.DeepClone());previous=text;Console.WriteLine(status["reason"]?.ToString());}
                        ready=status["exports_verified"]?.GetValue<bool>()==true&&status["initialized"]?.GetValue<bool>()==true&&status["main_channels"]?.GetValue<int>()>0&&status["device_id"]?.GetValue<uint>()>0;
                        if(!diagnostic&&existingRequested&&!routingArmed){var target=status["existing_listener"];bool eligible=target?["pose_result"]?.GetValue<int>()==1&&target?["spatial_result"]?.GetValue<int>()==1&&target?["main_pose_result"]?.GetValue<int>()==1;if(eligible){lease.EnableRouting();routingArmed=true;Console.WriteLine("기존 리스너 4 등록 확인. 전용 출력 연결을 시작합니다.");}else ready=false;}
                        if(status["fault"]?.GetValue<bool>()==true){result=2;break;}
                        if(silent&&ready&&status["route_requested"]?.GetValue<bool>()==true&&status["output_opened"]?.GetValue<bool>()==true){Console.WriteLine("무음 엔진 출력 경로 연결 확인 완료");break;}
                    }
                    nextStatus=now+1;
                }
                if(diagnostic&&ready)break;
                if(silent&&now-began>20){Console.Error.WriteLine("무음 출력 경로 연결 완료를 확인하지 못했습니다.");result=2;break;}
                if(!ready&&now-began>20){Console.Error.WriteLine(existingRequested?"기존 리스너가 준비되지 않았습니다. 이어하기로 실제 플레이 장소까지 로딩한 뒤 다시 시작하세요.":"엔진 플러그인/USB 장치 응답이 준비되지 않았습니다. 플러그인 설치 후 게임을 다시 실행하세요.");result=2;break;}
                Thread.Sleep(100);
            }
        }
        finally
        {
            lease.Stop();hid?.TrySend(Protocol.Report(audio:false,speakerVolume:0),Files.Now);hid?.Release();
            double until=Files.Now+2;while(!diagnostic&&lease.GameAlive&&Files.Now<until){var status=lease.ReadStatus();if(status?["route_requested"]?.GetValue<bool>()==false&&status?["output_opened"]?.GetValue<bool>()==false)break;Thread.Sleep(100);}
            var final=lease.ReadStatus();CaptureVoices(final);
            if(!diagnostic&&(final==null||final["route_requested"]?.GetValue<bool>()==true||final["output_opened"]?.GetValue<bool>()==true))result=2;
            Directory.CreateDirectory(Files.Data("engine-speaker-tests"));Files.Save(Files.Data("engine-speaker-tests/"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Environment.ProcessId+".json"),new{version="3.22.6",diagnostic,silent,volume,ready,result,hidSends,hidFailures,final,snapshots,observedVoices,voiceRowsLost});
            Console.WriteLine("엔진 시험 중지 및 기록 저장 완료. 게임은 종료하지 않습니다.");
        }
        return result;
    }
}
