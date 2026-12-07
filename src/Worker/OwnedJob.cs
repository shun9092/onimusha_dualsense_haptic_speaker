using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
namespace OnimushaDualSense;

// Closing the supervisor (including a crash/End Task) closes this non-inherited
// handle and lets Windows terminate only the children assigned by this owner.
sealed class OwnedJob:IDisposable
{
    [StructLayout(LayoutKind.Sequential)]struct Basic {public long ProcessTime,JobTime;public uint Flags;public nuint MinWorking,MaxWorking;public uint ActiveLimit;public nuint Affinity;public uint Priority,Scheduling;}
    [StructLayout(LayoutKind.Sequential)]struct Io {public ulong Reads,Writes,Other,ReadBytes,WriteBytes,OtherBytes;}
    [StructLayout(LayoutKind.Sequential)]struct Limits {public Basic Basic;public Io Io;public nuint ProcessMemory,JobMemory,PeakProcess,PeakJob;}
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern SafeFileHandle CreateJobObjectW(nint attributes,string? name);
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool SetInformationJobObject(SafeFileHandle job,int info,ref Limits limits,uint size);
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool AssignProcessToJobObject(SafeFileHandle job,nint process);
    readonly SafeFileHandle handle;
    public OwnedJob()
    {
        handle=CreateJobObjectW(0,null);if(handle.IsInvalid)throw new Win32Exception(Marshal.GetLastWin32Error());
        var limits=new Limits{Basic=new Basic{Flags=0x2000}};
        if(!SetInformationJobObject(handle,9,ref limits,(uint)Marshal.SizeOf<Limits>())){int error=Marshal.GetLastWin32Error();handle.Dispose();throw new Win32Exception(error,"Cannot establish owned-child cleanup");}
    }
    public void Add(Process child)
    {
        if(AssignProcessToJobObject(handle,child.Handle))return;
        int error=Marshal.GetLastWin32Error();if(!child.HasExited){child.Kill();child.WaitForExit(2000);}throw new Win32Exception(error,"Cannot contain owned worker");
    }
    // 3.23.1: an explorer-started worker may already be in a job; keep it running (heartbeat still bounds its life).
    public bool TryAdd(Process child)=>AssignProcessToJobObject(handle,child.Handle);
    public void Dispose()=>handle.Dispose();
}
