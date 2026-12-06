using System.Diagnostics;
using System.Runtime.InteropServices;
namespace OnimushaManager;
static class Program
{
 [STAThread] static int Main(string[] args)
 {
  Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
  try{
   if(args.FirstOrDefault()=="--selftest")return Checks.Run(args[1]);
   string? supplied=Option(args,"--game");
   if(int.TryParse(Option(args,"--wait-manager"),out int parentPid)&&parentPid!=Environment.ProcessId){try{using var parent=Process.GetProcessById(parentPid);if(string.Equals(parent.MainModule?.FileName,Environment.ProcessPath,StringComparison.OrdinalIgnoreCase))parent.WaitForExit(5000);}catch(ArgumentException){}}
   if(args.FirstOrDefault()=="--render-preview"){
    using var preview=new MainWindow(supplied,true);preview.CreateControl();preview.Show();Application.DoEvents();using var bitmap=new Bitmap(preview.Width,preview.Height);preview.DrawToBitmap(bitmap,preview.ClientRectangle with {Width=preview.Width,Height=preview.Height});bitmap.Save(args[1]);preview.Hide();return 0;
   }
   using var mutex=new Mutex(false,"Local\\OnimushaHapticsManager",out bool unique);
   if(!unique){nint window=FindWindow(null,MainWindow.Title);if(window!=0){ShowWindow(window,9);SetForegroundWindow(window);}return 0;}
   Application.Run(new MainWindow(supplied));return 0;
  }catch(Exception e){if(args.FirstOrDefault()=="--selftest"){Directory.CreateDirectory(args[1]);File.WriteAllText(Path.Combine(args[1],"error.txt"),e.ToString());return 1;}if(args.FirstOrDefault()=="--render-preview"){File.WriteAllText(args[1]+".error.txt",e.ToString());return 1;}MessageBox.Show(e.Message,"귀무자 햅틱",MessageBoxButtons.OK,MessageBoxIcon.Error);return 1;}
 }
 static string? Option(string[] a,string key){int i=Array.IndexOf(a,key);return i>=0&&i+1<a.Length?a[i+1]:null;}
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern nint FindWindow(string? c,string? n);
 [DllImport("user32.dll")]static extern bool ShowWindow(nint w,int c);
 [DllImport("user32.dll")]static extern bool SetForegroundWindow(nint w);
}
