using System.Diagnostics;
using System.Runtime.InteropServices;
namespace OnimushaDualSense;

// 3.23.1: Steam Input (UseSteamControllerConfig) hides the physical DualSense HID from the game
// process tree; the 3.23.0 worker started from the in-game loader saw 0 HID devices (no triggers,
// no speaker enable). The worker is therefore started by the desktop shell (explorer) so it is not
// a descendant of the game. The worker still exits by itself when the supervisor heartbeat stops.
static class OutsideLaunch
{
    [ComImport,Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"),InterfaceType(ComInterfaceType.InterfaceIsDual)]
    interface IShellWindows
    {
        int Count{get;}
        [return:MarshalAs(UnmanagedType.IDispatch)]object Item(object index);
        [return:MarshalAs(UnmanagedType.IUnknown)]object _NewEnum();
        int Register([MarshalAs(UnmanagedType.IDispatch)]object pid,int hwnd,int swClass);
        int RegisterPending(int threadId,ref object loc,ref object locRoot,int swClass);
        void Revoke(int cookie);
        void OnNavigate(int cookie,ref object loc);
        void OnActivated(int cookie,[MarshalAs(UnmanagedType.VariantBool)]bool active);
        [return:MarshalAs(UnmanagedType.IDispatch)]object FindWindowSW(ref object loc,ref object locRoot,int swClass,out int hwnd,int options);
    }
    [ComImport,Guid("6D5140C1-7436-11CE-8034-00AA006009FA"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IServiceProvider{[PreserveSig]int QueryService(ref Guid service,ref Guid riid,[MarshalAs(UnmanagedType.IUnknown)]out object obj);}
    [ComImport,Guid("000214E2-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellBrowser
    {
        void GetWindow(out nint hwnd);void ContextSensitiveHelp(int enter);void InsertMenusSB(nint a,nint b);void SetMenuSB(nint a,nint b,nint c);void RemoveMenusSB(nint a);
        void SetStatusTextSB(nint a);void EnableModelessSB(int a);void TranslateAcceleratorSB(nint a,short b);void BrowseObject(nint a,uint b);void GetViewStateStream(uint a,out nint b);
        void GetControlWindow(uint a,out nint b);void SendControlMsg(uint a,uint b,nint c,nint d,out nint e);
        [return:MarshalAs(UnmanagedType.Interface)]IShellView QueryActiveShellView();
    }
    [ComImport,Guid("000214E3-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellView
    {
        void GetWindow(out nint hwnd);void ContextSensitiveHelp(int enter);[PreserveSig]int TranslateAccelerator(nint msg);void EnableModeless(int enable);void UIActivate(uint state);void Refresh();
        void CreateViewWindow(nint a,nint b,nint c,nint d,out nint e);void DestroyViewWindow();void GetCurrentInfo(nint a);void AddPropertySheetPages(uint a,nint b,nint c);void SaveViewState();void SelectItem(nint a,uint b);
        [return:MarshalAs(UnmanagedType.IUnknown)]object GetItemObject(uint item,ref Guid riid);
    }
    /// Starts exe with arguments through explorer. Returns false when no desktop shell is available.
    public static bool TryStart(string exe,string arguments,string directory,out string error)
    {
        string? failure=null;bool ok=false;
        var thread=new Thread(()=>
        {
            try
            {
                var type=Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"),true)!;
                var windows=(IShellWindows)Activator.CreateInstance(type)!;
                object loc=0x0000;object root=null!;// CSIDL_DESKTOP, VT_EMPTY root
                object desktop=windows.FindWindowSW(ref loc,ref root,8,out _,1);// SWC_DESKTOP, SWFO_NEEDDISPATCH
                var sp=(IServiceProvider)desktop;Guid top=new("4C96BE40-915C-11CF-99D3-00AA004AE837"),iid=typeof(IShellBrowser).GUID;
                int hr=sp.QueryService(ref top,ref iid,out object browserObject);if(hr!=0)Marshal.ThrowExceptionForHR(hr);
                var view=((IShellBrowser)browserObject).QueryActiveShellView();Guid dispatch=new("00020400-0000-0000-C000-000000000046");
                dynamic folderView=view.GetItemObject(0,ref dispatch);// SVGIO_BACKGROUND
                dynamic shell=folderView.Application;
                shell.ShellExecute(exe,arguments,directory,"open",0);// SW_HIDE
                ok=true;
            }
            catch(Exception e){failure=e.GetType().Name+": "+e.Message;}
        });
        thread.SetApartmentState(ApartmentState.STA);thread.IsBackground=true;thread.Start();
        if(!thread.Join(10000))failure="explorer launch timed out";
        error=failure??"";return ok;
    }
    internal static string Quote(IEnumerable<string> args)=>string.Join(' ',args.Select(a=>
    {
        if(a.Length>0&&!a.Any(c=>char.IsWhiteSpace(c)||c=='"'))return a;
        if(a.Contains('"'))throw new InvalidDataException("Unsupported argument");
        return "\""+a+(a.EndsWith('\\')?"\\":"")+"\"";
    }));
    /// Supervisor helper: start the worker outside the game tree and bind its Process by the PID it
    /// publishes in the lease. Falls back to a normal child launch when the shell route fails.
    public static Process StartWorker(string[] args,WorkerHeartbeat lease,Action<string> log)
    {
        var start=AppHost.StartInfo(args);
        if(Environment.GetEnvironmentVariable("ONIMUSHA_CHILD_LAUNCH")!="1")
        {
            string all=Quote(start.ArgumentList);
            if(TryStart(start.FileName,all,start.WorkingDirectory,out string error))
            {
                var deadline=Stopwatch.StartNew();
                while(deadline.Elapsed.TotalSeconds<20)
                {
                    int pid=lease.WorkerPid;
                    if(pid>0)
                    {
                        var p=Process.GetProcessById(pid);
                        try{if(string.Equals(Path.GetFullPath(p.MainModule!.FileName),Path.GetFullPath(start.FileName),StringComparison.OrdinalIgnoreCase)){log("Worker started outside the game process tree (pid "+pid+").");return p;}}
                        catch(Exception e)when(e is System.ComponentModel.Win32Exception or InvalidOperationException){}
                        p.Dispose();throw new InvalidDataException("Lease PID is not our worker");
                    }
                    Thread.Sleep(50);
                }
                throw new IOException("Worker did not report its PID");
            }
            log("Explorer launch unavailable, using child launch: "+error);
        }
        return Process.Start(start)??throw new IOException("Cannot start the MOD");
    }
    // Fixture: real explorer launch of a tiny child that only touches the lease. No game/controller.
    public static int Fixture(string[] args)
    {
        string name=Automation.Arg(args,"--lease")!;int parent=int.Parse(Automation.Arg(args,"--parent-pid")!);
        using var lease=new WorkerHeartbeat(name,false,parent);lease.PublishWorkerPid();lease.Ready();
        while(lease.ParentAge<1.5){lease.WorkerBeat();Thread.Sleep(50);}
        return 0;
    }
    public static int Check()
    {
        if(Quote(["a","b c"])!="a \"b c\"")throw new Exception("quote");
        string name=$"Local\\OnimushaHaptics.{Environment.ProcessId}.{Guid.NewGuid():N}";
        using var lease=new WorkerHeartbeat(name,true,Environment.ProcessId);var logs=new List<string>();
        using var child=StartWorker(["outside-launch-fixture","--lease",name,"--parent-pid",Environment.ProcessId.ToString()],lease,logs.Add);
        bool outside=logs.Any(l=>l.StartsWith("Worker started outside"));
        var sw=Stopwatch.StartNew();while(!lease.IsReady&&sw.Elapsed.TotalSeconds<10){lease.ParentBeat();Thread.Sleep(20);}
        if(!lease.IsReady)throw new Exception("outside child not ready");
        var stop=Stopwatch.StartNew();if(!child.WaitForExit(6000))throw new Exception("outside child ignored heartbeat stop");
        Files.Save(Files.At("outside-launch-check.json"),new{passed=true,outside,exit_after_parent_silence_s=stop.Elapsed.TotalSeconds,logs});
        Console.WriteLine($"PASS: worker launch {(outside?"outside game tree via explorer":"child fallback")}; exits {stop.Elapsed.TotalSeconds:F1}s after supervisor silence.");return 0;
    }
}
