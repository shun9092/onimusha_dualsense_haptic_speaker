using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
namespace OnimushaDualSense;

// Read-only USB input handle. Pico exposes a USB DualSense endpoint even when
// the controller-to-dongle connection is wireless. No output report is sent here.
sealed class LeftTriggerInput : IDisposable
{
    readonly CancellationTokenSource stop=new();readonly Task worker;
    FileStream? stream;double updated=double.NegativeInfinity;int analog=-1,held;
    public string Status="starting";
    public bool Known(double now)=>now-Volatile.Read(ref updated)<=.20;
    public int Analog=>Volatile.Read(ref analog);
    public bool Held(double now)=>Known(now)&&Volatile.Read(ref held)!=0;
    public static bool NextHeld(bool previous,int value)=>previous?value>16:value>=32;
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string path,uint access,uint share,nint security,uint disposition,uint flags,nint template);
    public static bool Decode(ReadOnlySpan<byte> report,out int left)
    {
        left=-1;if(report.Length!=64||report[0]!=0x01)return false;
        // USB ReportID followed by X/Y/RX/RY/L2/R2; Edge uses the same layout.
        left=report[5];return true;
    }
    public LeftTriggerInput()
    {
        worker=Task.Run(async()=>
        {
            while(!stop.IsCancellationRequested)
            {
                try
                {
                    var devices=Hid.Find();
                    if(devices.Count!=1||devices[0].Transport!=HidTransport.Usb)throw new IOException("one USB/Pico controller input required");
                    using var handle=CreateFileW(devices[0].Path,0x80000000,3,0,3,0x40000000,0);
                    if(handle.IsInvalid)throw new IOException("USB input open failed: "+Marshal.GetLastWin32Error());
                    using var input=new FileStream(handle,FileAccess.Read,64,true);Volatile.Write(ref stream,input);
                    var report=new byte[64];Status="reading USB input";
                    while(!stop.IsCancellationRequested)
                    {
                        int count=await input.ReadAsync(report.AsMemory(),stop.Token).ConfigureAwait(false);
                        if(count==0)throw new IOException("USB input ended");
                        if(!Decode(report.AsSpan(0,count),out int value)){Status="unrecognized input report";continue;}
                        Volatile.Write(ref analog,value);Volatile.Write(ref held,NextHeld(Volatile.Read(ref held)!=0,value)?1:0);Volatile.Write(ref updated,Files.Now);Status="USB L2 input available";
                    }
                }
                catch(OperationCanceledException){break;}
                catch(Exception e) when(e is IOException or UnauthorizedAccessException or ObjectDisposedException or System.ComponentModel.Win32Exception)
                {Status=e.Message;Volatile.Write(ref updated,double.NegativeInfinity);}
                finally{Volatile.Write(ref stream,null);}
                try{await Task.Delay(500,stop.Token).ConfigureAwait(false);}catch(OperationCanceledException){break;}
            }
        });
    }
    public void Dispose()
    {
        stop.Cancel();Volatile.Read(ref stream)?.Dispose();worker.Wait(1500);
        // Don't dispose the token source before a pending native read exits.
        if(worker.IsCompleted)stop.Dispose();
    }
}
