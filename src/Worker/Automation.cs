using System.Runtime.InteropServices;
using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Text.Json.Nodes;
namespace OnimushaDualSense;

static class Automation
{
    public static OwnedJob? OwnedChildren;
    public static string? Arg(string[] args,string key){int i=Array.IndexOf(args,key);return i>=0&&i+1<args.Length?args[i+1]:null;}
    public static string GameId(Process p)=>$"{p.Id}-{p.StartTime.ToUniversalTime().ToFileTimeUtc()}";
    public static Process BindGame(int pid,long created,string game)
    {
        var p=Process.GetProcessById(pid);
        if(p.HasExited||p.StartTime.ToUniversalTime().ToFileTimeUtc()!=created||!string.Equals(Path.GetFullPath(p.MainModule!.FileName),Path.GetFullPath(Path.Combine(game,"OnimushaWotS.exe")),StringComparison.OrdinalIgnoreCase))
        {p.Dispose();throw new InvalidDataException("Game PID, path or creation time mismatch");}
        return p;
    }
    public static bool ValidRequest(JsonNode request,string gameId,string supervisorSession,string lastId)
    {string id=request["id"]?.ToString()??"",command=request["command"]?.ToString()??"";return request["game_id"]?.ToString()==gameId&&id.Length>0&&id!=lastId&&(command=="stop"||command is "resume" or "restart"&&request["supervisor_session"]?.ToString()==supervisorSession);}
    public static bool Fatal(Exception e)=>e is InvalidDataException or FileNotFoundException or DirectoryNotFoundException or FormatException;
    public static bool UserStopped(string path,string gameId)
    {try{return File.Exists(path)&&Files.Read(path)["game_id"]?.ToString()==gameId;}catch(Exception e) when(e is IOException or System.Text.Json.JsonException){return false;}}
    public static void ReleaseHardware()
    {
        // Only called after our own child has exited. Never terminate/open another worker.
        try{using var hid=new HidRecovery(()=>new Hid(),Files.Log);hid.TrySend(Protocol.Report(audio:false),Files.Now);hid.Release();}catch(Exception e){Files.Log("Neutral release failed: "+e.Message);}
    }
    public static void Neutralize()
    {
        try
        {
            using(var probe=new Mutex(false,@"Local\OnimushaDualSenseBridge",out bool free)){if(!free)return;}
            if(Environment.GetEnvironmentVariable("ONIMUSHA_CHILD_LAUNCH")!="1"){var s=AppHost.StartInfo("release-output");if(OutsideLaunch.TryStart(s.FileName,OutsideLaunch.Quote(s.ArgumentList),s.WorkingDirectory,out _))return;}
            using var release=AppHost.Launch("release-output");OwnedChildren?.Add(release);
            if(!release.WaitForExit(1500)){release.Kill();release.WaitForExit(1000);}
        }
        catch(Exception e){Files.Log("Neutral helper failed: "+e.Message);}
    }
}

sealed class RestartBudget
{
    int failures;
    public double? Failed(double now,int code)
    {
        if(code==78)return null;
        failures++;return failures>3?null:new[]{1d,2d,5d}[failures-1];
    }
    public void Reset()=>failures=0;
}

sealed class WorkerHeartbeat:IDisposable
{
    const int Magic=0x4f483431;
    readonly MemoryMappedFile map;readonly MemoryMappedViewAccessor view;
    public string Name {get;}
    public WorkerHeartbeat(string name,bool create,int parent)
    {
        Name=name;map=create?MemoryMappedFile.CreateNew(name,64):MemoryMappedFile.OpenExisting(name,MemoryMappedFileRights.ReadWrite);
        view=map.CreateViewAccessor(0,64);
        if(create){view.Write(0,Magic);view.Write(4,1);view.Write(8,parent);ParentBeat();}
        else if(view.ReadInt32(0)!=Magic||view.ReadInt32(4)!=1||view.ReadInt32(8)!=parent)throw new InvalidDataException("Worker lease version/owner mismatch");
    }
    public void ParentBeat()=>view.Write(16,Stopwatch.GetTimestamp());
    public void WorkerBeat()=>view.Write(24,Stopwatch.GetTimestamp());
    public void Ready(){WorkerBeat();view.Write(32,1);}
    public bool IsReady=>view.ReadInt32(32)==1;
    public int WorkerPid=>view.ReadInt32(40);
    public void PublishWorkerPid()=>view.Write(40,Environment.ProcessId);
    public double WorkerAge=>Age(24);
    public double ParentAge=>Age(16);
    double Age(long offset){long value=view.ReadInt64(offset);return value==0?double.PositiveInfinity:(Stopwatch.GetTimestamp()-value)/(double)Stopwatch.Frequency;}
    public void Dispose(){view.Dispose();map.Dispose();}
}

static class SupervisedWorker
{
    static WorkerHeartbeat? lease;static Process? game;
    public static bool Active=>lease!=null;
    public static void Configure(string[] args)
    {
        if(!args.Contains("--supervised"))return;
        string name=Automation.Arg(args,"--lease")??throw new InvalidDataException("Missing worker lease");
        int parent=int.Parse(Automation.Arg(args,"--parent-pid")!);
        if(!name.StartsWith($"Local\\OnimushaHaptics.{parent}.",StringComparison.Ordinal))throw new InvalidDataException("Invalid lease name");
        var config=Configuration.Read();game=Automation.BindGame(int.Parse(Automation.Arg(args,"--game-pid")!),long.Parse(Automation.Arg(args,"--game-created")!),config.Game);
        lease=new(name,false,parent);lease.PublishWorkerPid();lease.WorkerBeat();
        try{using var self=Process.GetCurrentProcess();Files.Save(Files.Data("worker-launch.json"),new{version="3.26.1",pid=Environment.ProcessId,steam_overlay_in_process=self.Modules.Cast<ProcessModule>().Any(m=>m.ModuleName.StartsWith("gameoverlayrenderer",StringComparison.OrdinalIgnoreCase)),dualsense_hid_visible=Hid.Find().Count,steam_env=Environment.GetEnvironmentVariable("SteamGameId")!=null,at=DateTimeOffset.Now.ToString("o")});}catch(Exception e){Files.Log("Worker diagnostics skipped: "+e.Message);}
    }
    public static bool Tick()
    {if(lease==null)return true;lease.WorkerBeat();return lease.ParentAge<6&&game?.HasExited==false;}
    public static void Ready()=>lease?.Ready();
    public static void Close(){lease?.Dispose();lease=null;game?.Dispose();game=null;}
}

static class Supervisor
{
    public static bool Hung(bool ready,double age,double uptime,double heartbeatTimeout=6,double startupTimeout=60)=>ready?age>heartbeatTimeout:uptime>startupTimeout;
    // 3.23.0: DualSense speaker joins the same worker when the manager enabled it (read on each launch).
    internal static string[] SpeakerArguments()=>SpeakerArguments(File.Exists(Files.At("config.json"))?Files.Read(Files.At("config.json")):new JsonObject());
    internal static string[] SpeakerArguments(JsonNode config)
    {
        if(config["engine_speaker"]?.GetValue<bool>()!=true)return [];
        int volume=config["engine_speaker_volume"]?.GetValue<int>()??50;
        if(volume is <0 or >100)throw new InvalidDataException("engine_speaker_volume must be 0..100");
        return ["--engine-speaker","--engine-volume",volume.ToString(System.Globalization.CultureInfo.InvariantCulture)];
    }
    public static int Run(string[] args)
    {
        Files.ReducedLogging=true;Files.EchoLogsToConsole=false;
        var config=Configuration.Read();int gamePid=int.Parse(Automation.Arg(args,"--game-pid")!);long created=long.Parse(Automation.Arg(args,"--game-created")!);
        using var game=Automation.BindGame(gamePid,created,config.Game);string gameId=Automation.GameId(game);
        using var mutex=new Mutex(false,$"Local\\OnimushaHapticsSupervisor.{gameId}",out bool sole);if(!sole)return 64;
        string? loaderName=Automation.Arg(args,"--loader-lease");
        if(loaderName!=null&&loaderName!="Local\\OnimushaHaptics.Loader."+gameId)throw new InvalidDataException("Loader session mismatch");
        using var loader=loaderName==null?null:new WorkerHeartbeat(loaderName,false,gamePid);loader?.Ready();
        using var children=new OwnedJob();Automation.OwnedChildren=children;
        string uiData=Path.Combine(config.Game,"reframework","data"),stopPath=Files.Data("supervisor.stop.json"),requestPath=Path.Combine(uiData,"onimusha_haptics_request.json"),faultPath=Files.Data("supervisor.fault.json");
        var budget=new RestartBudget();Process? worker=null;WorkerHeartbeat? lease=null;double launched=0,nextStart=Files.Now,nextStatus=0;
        bool manual=Automation.UserStopped(stopPath,gameId),fault=Automation.UserStopped(faultPath,gameId);string supervisorSession=Guid.NewGuid().ToString("N");string reason=manual?"user_stopped":fault?"restart_limit_reached":"starting",lastRequest="";int generation=0;
        DateTime lastRequestStamp=DateTime.MinValue;
        void Status()
        {
            var state=new{version="3.26.1",supervisor_pid=Environment.ProcessId,supervisor_session=supervisorSession,game_id=gameId,game_pid=gamePid,running=!game.HasExited,worker_pid=worker?.Id,worker_running=worker!=null&&!worker.HasExited,generation,manual_stop=manual,fault,reason};
            Files.Atomic(Files.Data("supervisor.status.json"),state);Files.Atomic(Path.Combine(uiData,"onimusha_haptics_status.json"),state);
        }
        void StopOwned()
        {
            if(worker==null)return;
            if(!worker.HasExited)
            {
                File.WriteAllText(Files.Data("stop.request"),"supervisor-stop");
                if(!worker.WaitForExit(2500)){worker.Kill();worker.WaitForExit(2500);}
            }
            worker.Dispose();worker=null;lease?.Dispose();lease=null;Automation.Neutralize();
        }
        try
        {
            while(!game.HasExited)
            {
                double now=Files.Now;loader?.WorkerBeat();lease?.ParentBeat();
                // Requests are bound to this exact game lifetime, not just its PID.
                if(File.Exists(requestPath)&&File.GetLastWriteTimeUtc(requestPath)!=lastRequestStamp)
                {
                    try
                    {
                        var request=Files.Read(requestPath);string id=request["id"]?.ToString()??"";
                        if(Automation.ValidRequest(request,gameId,supervisorSession,lastRequest))
                        {
                            lastRequest=id;string command=request["command"]?.ToString()??"";
                            if(command=="stop"){Files.Atomic(stopPath,new{game_id=gameId});manual=true;reason="user_stopped";}
                            else if(command is "resume" or "restart")
                            {StopOwned();File.Delete(stopPath);File.Delete(faultPath);File.Delete(Files.Data("stop.request"));manual=false;fault=false;budget.Reset();nextStart=now;reason="user_resumed";}
                        }
                        lastRequestStamp=File.GetLastWriteTimeUtc(requestPath);
                    }
                    catch(Exception e) when(e is IOException or System.Text.Json.JsonException){ }
                }
                if(Automation.UserStopped(stopPath,gameId)){manual=true;reason="user_stopped";}
                if(worker!=null&&File.Exists(Files.Data("stop.request"))&&File.GetLastWriteTimeUtc(Files.Data("stop.request"))>=worker.StartTime.ToUniversalTime())
                {Files.Atomic(stopPath,new{game_id=gameId});manual=true;reason="user_stopped";}
                if(fault&&!Automation.UserStopped(faultPath,gameId))Files.Atomic(faultPath,new{game_id=gameId,reason});
                if(manual||fault){StopOwned();}
                else if(worker!=null)
                {
                    if(lease!.IsReady&&now-launched>60&&lease.WorkerAge<1)budget.Reset();
                    bool exited=worker.HasExited;
                    if(exited||Hung(lease!.IsReady,lease.WorkerAge,now-launched))
                    {
                        int code=exited?worker.ExitCode:1;reason=exited?"worker_exited":"worker_unresponsive";
                        StopOwned();double? delay=budget.Failed(now,code);File.Delete(Files.Data("stop.request"));
                        if(delay==null){fault=true;reason=code==78?"configuration_error":"restart_limit_reached";}
                        else nextStart=now+delay.Value;
                    }
                }
                else if(now>=nextStart)
                {
                    // Do not compete with a manually launched mod instance.
                    bool free;using(var bridgeMutex=new Mutex(false,@"Local\OnimushaDualSenseBridge",out bool available)){free=available;}
                    if(!free){reason="another_output_running";nextStart=now+1;}
                    else
                    {
                        try
                        {
                            File.Delete(Files.Data("stop.request"));
                            string name=$"Local\\OnimushaHaptics.{Environment.ProcessId}.{Guid.NewGuid():N}";
                            lease=new(name,true,Environment.ProcessId);generation++;
                            worker=OutsideLaunch.StartWorker([.."prototype --play --supervised --lease".Split(' '),name,"--parent-pid",Environment.ProcessId.ToString(),"--game-pid",gamePid.ToString(),"--game-created",created.ToString(),..SpeakerArguments()],lease,Files.Log);
                            if(!children.TryAdd(worker))Files.Log("Worker not in job; heartbeat stop still applies: "+Marshal.GetLastWin32Error());launched=now;reason="running";
                        }
                        catch(Exception e)
                        {worker?.Dispose();worker=null;lease?.Dispose();lease=null;double? delay=budget.Failed(now,Automation.Fatal(e)?78:1);fault=delay==null;nextStart=now+(delay??0);reason="launch_failed: "+e.Message;}
                    }
                }
                if(now>=nextStatus){Status();nextStatus=now+1;}
                Thread.Sleep(200);
            }
            reason="game_exited";return 0;
        }
        finally{StopOwned();Status();Automation.OwnedChildren=null;}
    }
}
