using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
namespace OnimushaDualSense;
static class AutomationChecks
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int LoaderAbi();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl,CharSet=CharSet.Unicode)]delegate int LeaseProbe([MarshalAs(UnmanagedType.LPWStr)]string name,int parent);
    public static int Fixture(string[] args)
    {
        using var lease=new WorkerHeartbeat(Automation.Arg(args,"--lease")!,false,int.Parse(Automation.Arg(args,"--parent-pid")!));
        string mode=Automation.Arg(args,"--mode")??"clean";lease.Ready();
        if(mode=="crash"){Thread.Sleep(60);return 42;}
        if(mode=="hang"){while(lease.ParentAge<6)Thread.Sleep(20);return 0;}
        double until=Files.Now+.4;while(Files.Now<until&&lease.ParentAge<6){lease.WorkerBeat();Thread.Sleep(20);}return 0;
    }
    public static int Run()
    {
        var budget=new RestartBudget();
        if(budget.Failed(0,1)!=1||budget.Failed(1,1)!=2||budget.Failed(2,1)!=5||budget.Failed(3,1)!=null||budget.Failed(70,1)!=null||budget.Failed(71,78)!=null)throw new Exception("Restart backoff/circuit budget");
        budget.Reset();if(budget.Failed(80,1)!=1)throw new Exception("Explicit healthy reset");
        string fixture=Files.Data("startup-fixtures/automation-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(fixture);
        string stop=Path.Combine(fixture,"stop.json");Files.Atomic(stop,new{game_id="a"});
        if(!Automation.UserStopped(stop,"a")||Automation.UserStopped(stop,"b"))throw new Exception("Manual stop must be game-lifetime scoped");
        var resume=JsonNode.Parse("""{"game_id":"a","supervisor_session":"old","command":"resume","id":"r"}""")!;
        if(Automation.ValidRequest(resume,"a","new","")||Automation.ValidRequest(resume,"other","old",""))throw new Exception("Old resume request crossed a session boundary");
        resume["command"]="stop";if(!Automation.ValidRequest(resume,"a","new","")||Automation.ValidRequest(resume,"a","new","r"))throw new Exception("Stop intent or request deduplication");
        var inbox=new Inbox{DropInitialEvents=true};
        var state=JsonNode.Parse("""{"version":3,"session":"a","seq":1,"frame":10,"clock":1,"enabled":true,"paused":false,"ui_allowed":true,"events":[{"seq":1,"frame":10,"clock":1,"kind":"extended","id":"attack"}]}""")!;
        if(inbox.Accept(state,1)!.Events.Length!=0)throw new Exception("Recovery replayed the baseline burst");
        state["seq"]=2L;state["events"]![0]!["seq"]=2L;if(inbox.Accept(state,1.01)!.Events.Length!=1)throw new Exception("New post-baseline event lost");
        state["seq"]=3L;state["events"]![0]!["seq"]=3L;state["clock"]=2d;if(inbox.Accept(state,2)!.Events.Length!=0)throw new Exception("Old effect replayed after recovery");
        bool rejected=false;using(var current=Process.GetCurrentProcess())try{using var p=Automation.BindGame(current.Id,current.StartTime.ToUniversalTime().ToFileTimeUtc(),Configuration.Read().Game);}catch(InvalidDataException){rejected=true;}
        if(!rejected)throw new Exception("Unrelated process accepted as target game");
        var results=new List<object>();
        foreach(string mode in new[]{"clean","crash","hang"})
        {
            string name=$"Local\\OnimushaHaptics.{Environment.ProcessId}.{Guid.NewGuid():N}";
            using var lease=new WorkerHeartbeat(name,true,Environment.ProcessId);
            using var job=new OwnedJob();
            using var child=AppHost.Launch("automation-fixture","--lease",name,"--parent-pid",Environment.ProcessId.ToString(),"--mode",mode);
            job.Add(child);
            try
            {
                double deadline=Files.Now+5;
                while(!lease.IsReady&&!child.HasExited&&Files.Now<deadline){lease.ParentBeat();Thread.Sleep(20);}
                if(!lease.IsReady)throw new Exception("Fixture failed to start: "+mode);
                if(mode=="hang")
                {
                    double until=Files.Now+.25;while(Files.Now<until){lease.ParentBeat();Thread.Sleep(20);}
                    if(lease.WorkerAge<.15||!Supervisor.Hung(true,lease.WorkerAge,1,.15))throw new Exception("Hung child was not detected");
                    child.Kill();if(!child.WaitForExit(2000))throw new Exception("Owned fixture did not terminate");
                }
                else if(!child.WaitForExit(3000)||child.ExitCode!=(mode=="crash"?42:0))throw new Exception("Fixture exit classification");
                results.Add(new{mode,pid=child.Id,result="passed"});
            }
            finally{if(!child.HasExited){child.Kill();child.WaitForExit(2000);}}
        }
        using(var orphanLease=new WorkerHeartbeat($"Local\\OnimushaHaptics.{Environment.ProcessId}.{Guid.NewGuid():N}",true,Environment.ProcessId))
        using(var orphan=AppHost.Launch("automation-fixture","--lease",orphanLease.Name,"--parent-pid",Environment.ProcessId.ToString(),"--mode","hang"))
        {
            var job=new OwnedJob();job.Add(orphan);job.Dispose();
            if(!orphan.WaitForExit(2000)){orphan.Kill();throw new Exception("Closed supervisor job left an orphan worker");}
        }
        string dll=Files.At("native/OnimushaHapticsLoader.dll");nint library=NativeLibrary.Load(dll);
        try{
            if(Marshal.GetDelegateForFunctionPointer<LoaderAbi>(NativeLibrary.GetExport(library,"oh_loader_abi"))()!=1)throw new Exception("Native loader ABI");
            using var cross=new WorkerHeartbeat($"Local\\OnimushaHaptics.{Environment.ProcessId}.{Guid.NewGuid():N}",true,Environment.ProcessId);
            if(Marshal.GetDelegateForFunctionPointer<LeaseProbe>(NativeLibrary.GetExport(library,"oh_lease_probe"))(cross.Name,Environment.ProcessId)!=1||!cross.IsReady||cross.WorkerAge>.5)throw new Exception("Native/.NET heartbeat layout or clock mismatch");
        }finally{NativeLibrary.Free(library);}
        Files.Save(Files.At("automation-check.json"),new{result="passed",restart_delays=new[]{1,2,5},restart_limit=true,manual_stop_scoped=true,stale_baseline_discarded=true,wrong_game_rejected=true,fixture_processes=results,native_dll_loaded=true,orphan_worker_cleanup=true,real_REFramework_init_test="pending",controller_output="not_opened"});
        Console.WriteLine("PASS: real isolated clean/crash/hung children, lease, backoff, manual intent, stale-event rejection and native DLL load; no game or controller opened.");return 0;
    }
}
