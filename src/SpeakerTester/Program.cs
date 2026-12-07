using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
namespace OnimushaSpeakerTester;
static class Program
{
 [STAThread] static void Main(string[] args){Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);using var form=new Window();if(args.FirstOrDefault()=="--render-preview"){form.Opacity=0;form.Show();Application.DoEvents();using var bitmap=new Bitmap(form.Width,form.Height);form.DrawToBitmap(bitmap,new Rectangle(0,0,form.Width,form.Height));bitmap.Save(args[1]);form.Hide();return;}Application.Run(form);}
}
sealed class Window:Form
{
 readonly string root=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,".."));
 readonly ComboBox events=new(){DropDownStyle=ComboBoxStyle.DropDownList};
 readonly Button listen=new(){Text="스피커 들어보기"},game=new(){Text="인게임 테스트"},stop=new(){Text="중지"};
 readonly Label status=new(){AutoSize=false},info=new(){AutoSize=false};
 readonly Label volumeLabel=new(){AutoSize=false};
 readonly TrackBar volume=new(){Minimum=0,Maximum=50,Value=50,TickFrequency=10,SmallChange=1,LargeChange=5};
 Process? child;bool closing,stopRequested;
 readonly System.Windows.Forms.Timer stopTimer=new(){Interval=150};
 public Window()
 {
  Text="귀무자 스피커 테스트 3.21.2";Font=new Font("맑은 고딕",10);AutoScaleMode=AutoScaleMode.Dpi;ClientSize=new Size(600,334);FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;
  info.Text="USB로 연결하고, 다른 햅틱 프로그램은 중지하세요.\n1배 = 처음 작았던 출력 · 스피커 증폭 범위 0~5배";info.SetBounds(20,16,560,54);
  events.DrawMode=DrawMode.OwnerDrawFixed;events.DrawItem+=(_,e)=>{e.DrawBackground();if(e.Index>=0)TextRenderer.DrawText(e.Graphics,events.Items[e.Index]!.ToString(),events.Font,e.Bounds,e.ForeColor,TextFormatFlags.Left|TextFormatFlags.VerticalCenter);e.DrawFocusRectangle();};
  events.SetBounds(20,82,560,30);volumeLabel.SetBounds(20,124,150,28);volume.SetBounds(170,115,410,45);
  listen.SetBounds(20,174,176,40);game.SetBounds(208,174,176,40);stop.SetBounds(396,174,184,40);status.SetBounds(20,229,560,88);
  Controls.AddRange([info,events,volumeLabel,volume,listen,game,stop,status]);
  try{string saved=Path.Combine(root,"data/speaker-volume.json");if(File.Exists(saved)){var pref=JsonNode.Parse(File.ReadAllText(saved));double multiplier=pref?["multiplier"]?.GetValue<double>()??(pref?["percent"]?.GetValue<int>()??70)/50d/.35;volume.Value=Math.Clamp((int)Math.Round(multiplier*10),0,50);}}catch(Exception e)when(e is IOException or System.Text.Json.JsonException or InvalidOperationException){}
  volumeLabel.Text=$"스피커 증폭 {volume.Value/10d:0.0}배";volume.ValueChanged+=(_,_)=>volumeLabel.Text=$"스피커 증폭 {volume.Value/10d:0.0}배";
  stopTimer.Tick+=(_,_)=>{if(stopRequested)RequestStop();};stopTimer.Start();
  try{
   var manifest=JsonNode.Parse(File.ReadAllText(Path.Combine(root,"data/speaker/routes.json")))!;
   foreach(var pair in manifest["events"]!.AsObject())
   {
    bool Clear(JsonNode node)=>node["blocked"]!.AsArray().Count==0&&(node["children"]?.AsArray().All(x=>Clear(x!))??true);
    bool enabled=pair.Value!["roots"]!.AsArray().All(x=>x!["inherited"]!.AsArray().All(a=>a!["blocked"]!.AsArray().Count==0)&&Clear(x!["tree"]!));
    if(enabled)events.Items.Add(new Item(pair.Key,pair.Value["bank"]!.ToString()+" · 이벤트 "+pair.Key));
   }
   if(events.Items.Count>0){events.SelectedIndex=0;for(int i=0;i<events.Items.Count;i++)if(events.Items[i] is Item {Id:"250823922"})events.SelectedIndex=i;}
   status.Text=$"준비됨 · {events.Items.Count}개 이벤트 · 선택: {events.SelectedItem}\n먼저 ‘스피커 들어보기’로 패드 본체의 소리를 확인하세요.\n인게임 테스트는 게임을 실행하고 로딩한 뒤 누르세요.";
  }catch(Exception e){status.Text="스피커 자료를 확인하세요: "+e.Message;listen.Enabled=game.Enabled=false;}
  listen.Click+=async(_,_)=>await Run(false);game.Click+=async(_,_)=>await Run(true);stop.Click+=(_,_)=>RequestStop();
  FormClosing+=async(_,e)=>{if(child is {HasExited:false}&&!closing){e.Cancel=true;closing=true;RequestStop();await child.WaitForExitAsync();Close();}};
 }
 sealed record Item(string Id,string Label){public override string ToString()=>Label;}
 void RequestStop(){if(child is {HasExited:false}){stopRequested=true;File.WriteAllText(Path.Combine(root,"data/stop.request"),"speaker test stop");status.Text="종료 및 기록 저장을 요청했습니다. 게임은 종료하지 않습니다.";}}
 async Task Run(bool inGame)
 {
  if(child is {HasExited:false})return;
  try
  {
   using(var probe=new Mutex(false,@"Local\OnimushaDualSenseBridge",out bool free)){if(!free)throw new InvalidOperationException("다른 햅틱 출력이 실행 중입니다. 기존 프로그램에서 햅틱 중지를 누른 뒤 다시 실행하세요.");}
   stopRequested=false;
   var start=new ProcessStartInfo("dotnet"){WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
   start.ArgumentList.Add(Path.Combine(root,"bin/OnimushaDualSense.dll"));
   if(inGame)
   {
    var config=JsonNode.Parse(File.ReadAllText(Path.Combine(root,"config.json")))!;string gamePath=config["game"]!.ToString();
    foreach(string file in new[]{"onimusha_dualsense_bridge.lua","onimusha_direction_probe.lua"})
    {string target=Path.Combine(gamePath,"reframework/autorun",file);if(!File.Exists(target))throw new InvalidOperationException("REFramework와 기존 햅틱 모드를 먼저 설치하세요. 필요한 Lua가 없습니다: "+file);string expected=Path.Combine(root,"probe",file);if(!System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(target)).AsSpan().SequenceEqual(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(expected))))throw new InvalidOperationException("설치된 Lua 버전이 다릅니다. 게임 종료 후 기존 관리 프로그램으로 설치 / 업데이트하세요: "+file);}
    start.ArgumentList.Add("prototype");start.ArgumentList.Add("--speaker");start.ArgumentList.Add("--play");
    string original=Path.Combine(config["original_mod"]!.ToString(),"data/waves");
    string local=Path.GetFullPath(Path.Combine(root,"../../work/Manager/fresh-assets/data/waves"));
    if(!File.Exists(Path.Combine(original,"index.json"))&&File.Exists(Path.Combine(local,"index.json"))){start.ArgumentList.Add("--wave-cache");start.ArgumentList.Add(local);}
   }
   else{start.ArgumentList.Add("speaker-preview");start.ArgumentList.Add("--event");start.ArgumentList.Add(((Item)events.SelectedItem!).Id);}
   start.ArgumentList.Add("--speaker-volume");start.ArgumentList.Add((volume.Value*2).ToString(System.Globalization.CultureInfo.InvariantCulture));
   File.WriteAllText(Path.Combine(root,"data/speaker-volume.json"),new JsonObject{["format"]=2,["multiplier"]=volume.Value/10d}.ToJsonString());
   listen.Enabled=game.Enabled=events.Enabled=volume.Enabled=false;status.Text=inGame?"인게임 테스트 시작 중. 평소대로 플레이하세요. 중지 버튼으로 저장·종료합니다.":$"패드 스피커에서 {volume.Value/10d:0.0}배로 재생합니다. 진동은 재생하지 않습니다.";
   child=Process.Start(start)??throw new InvalidOperationException("출력 프로그램을 시작하지 못했습니다.");
   var output=child.StandardOutput.ReadToEndAsync();var error=child.StandardError.ReadToEndAsync();await child.WaitForExitAsync();
   string text=await output+await error;
   status.Text=child.ExitCode==0?"종료 및 기록 저장 완료. 게임은 계속 실행할 수 있습니다.":string.Join(Environment.NewLine,text.Split('\n').Where(x=>!string.IsNullOrWhiteSpace(x)).TakeLast(3));
   if(child.ExitCode!=0)MessageBox.Show(text,"실행 확인",MessageBoxButtons.OK,MessageBoxIcon.Information);
  }
  catch(Exception e){status.Text=e.Message;}
  finally{child?.Dispose();child=null;stopRequested=false;listen.Enabled=game.Enabled=events.Enabled=volume.Enabled=true;}
 }
 protected override void Dispose(bool disposing){if(disposing)stopTimer.Dispose();base.Dispose(disposing);}
}
