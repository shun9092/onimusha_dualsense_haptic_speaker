using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
namespace OnimushaEngineSpeakerTester;
static class Program
{
 [STAThread]static void Main(string[] args){Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);using var form=new Window();if(args.FirstOrDefault()=="--render-preview"){form.Opacity=0;form.Show();Application.DoEvents();using var b=new Bitmap(form.Width,form.Height);form.DrawToBitmap(b,new Rectangle(0,0,form.Width,form.Height));b.Save(args[1]);form.Hide();return;}Application.Run(form);}
}
sealed class Window:Form
{
 const string ExpectedGame="69ffeadc34cf3c828d5713fb9e869aa6d187231a117c385ba6d434a711c99b26";
 readonly string root=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,".."));
 readonly Button install=new(){Text="① 플러그인 설치"},diagnose=new(){Text="② 연결 진단"},start=new(){Text="③ 엔진 출력 시작"},stop=new(){Text="중지 / 저장"};
 readonly Label description=new(){AutoSize=false},status=new(){AutoSize=false},level=new(){AutoSize=false};
 readonly TrackBar volume=new(){Minimum=0,Maximum=100,Value=50,TickFrequency=25};
 readonly CheckBox haptics=new(){Text="기존 햅틱도 함께 테스트",AutoSize=true};
 readonly CheckBox existing=new(){Text="기존 리스너 4 연결 시험 (3.22.6 실패, 기본 끔)",AutoSize=true,Checked=false};
 readonly System.Windows.Forms.Timer timer=new(){Interval=500};Process? child;bool stopping,closing,busy;
 string Game=>JsonNode.Parse(File.ReadAllText(Path.Combine(root,"config.json")))!["game"]!.ToString();
 public Window()
 {
  Text="귀무자 엔진 스피커 검증 3.22.8";Font=new Font("맑은 고딕",10);AutoScaleMode=AutoScaleMode.Dpi;ClientSize=new Size(660,420);FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;
  description.SetBounds(20,16,620,60);description.Text="게임 엔진의 스피커 전용 버스를 USB 출력에 연결하는 시험입니다.\n최초 설치는 게임 종료 후 진행하세요. 연결 진단은 읽기 전용입니다.";
  install.SetBounds(20,91,190,40);diagnose.SetBounds(226,91,190,40);start.SetBounds(432,91,208,40);
  level.SetBounds(20,149,150,28);volume.SetBounds(170,140,470,45);haptics.Location=new Point(20,195);stop.SetBounds(432,188,208,40);existing.Location=new Point(20,225);status.SetBounds(20,276,620,126);
  Controls.AddRange([description,install,diagnose,start,level,volume,haptics,existing,stop,status]);level.Text="엔진 음량 50%";volume.ValueChanged+=(_,_)=>level.Text=$"엔진 음량 {volume.Value}%";
  status.Text="3.22.8: 스피커 믹서 음량은 은행 파일 패치(LooseFileLoader)로 PS5 값을 적용합니다.\n플러그인은 스피커 버스만 USB로 연결합니다. 게임을 켜고 엔진 출력 시작.\n패링·가드·파괴와 혼흡수·베기 소리를 함께 확인한 뒤 중지하세요.";
  install.Click+=async(_,_)=>await Install();diagnose.Click+=async(_,_)=>await Run(true);start.Click+=async(_,_)=>await Run(false);stop.Click+=(_,_)=>Stop();
  timer.Tick+=(_,_)=>{if(stopping)Stop();if(child is {HasExited:false})ShowStatus();};timer.Start();
  FormClosing+=async(_,e)=>{if(busy){e.Cancel=true;return;}if(child is {HasExited:false}&&!closing){e.Cancel=true;closing=true;Stop();await child.WaitForExitAsync();Close();}};
 }
 static string Hash(string p){using var f=File.OpenRead(p);return Convert.ToHexStringLower(SHA256.HashData(f));}
 void Enable(bool value){install.Enabled=diagnose.Enabled=start.Enabled=volume.Enabled=haptics.Enabled=existing.Enabled=value;}
 async Task Install()
 {
  if(child is {HasExited:false})return;busy=true;Enable(false);
  try
  {
   if(Process.GetProcessesByName("OnimushaWotS").Any())throw new InvalidOperationException("플러그인 설치 전 게임을 정상 종료하세요.");
   string game=Game,source=Path.Combine(root,"native/OnimushaEngineSpeaker.dll"),target=Path.Combine(game,"reframework/plugins/OnimushaEngineSpeaker.dll"),record=Path.Combine(root,"data/engine-speaker-install.json");
   if(!File.Exists(Path.Combine(game,"dinput8.dll")))throw new InvalidOperationException("REFramework가 필요합니다.");
   status.Text="게임 실행 파일과 설치 파일을 확인하고 있습니다.";
   if(await Task.Run(()=>Hash(Path.Combine(game,"OnimushaWotS.exe")))!=ExpectedGame)throw new InvalidOperationException("검증한 게임 실행 파일 버전과 다릅니다. 설치하지 않았습니다.");
   string sourceHash=Hash(source);
   if(File.Exists(target)&&Hash(target)!=sourceHash)
   {
    var old=File.Exists(record)?JsonNode.Parse(File.ReadAllText(record)):null;
    if(old?["target"]?.ToString()!=target||old?["sha256"]?.ToString()!=Hash(target))throw new InvalidOperationException("같은 이름의 다른 플러그인은 덮어쓰지 않습니다.");
   }
   Directory.CreateDirectory(Path.GetDirectoryName(target)!);Directory.CreateDirectory(Path.Combine(game,"reframework/data"));File.Copy(source,target,true);
   File.WriteAllText(record,new JsonObject{["version"]="3.22.8",["target"]=target,["sha256"]=sourceHash}.ToJsonString());
   status.Text="설치 완료. 게임을 실행하고 로딩한 뒤 ‘연결 진단’을 누르세요.\n기존 게임 파일과 PAK는 변경하지 않았습니다.";
  }
  catch(Exception e){status.Text=e.Message;MessageBox.Show(e.Message,"설치 확인",MessageBoxButtons.OK,MessageBoxIcon.Information);}
  finally{busy=false;Enable(true);}
 }
 void Stop(){if(child is {HasExited:false}){stopping=true;File.WriteAllText(Path.Combine(root,"data/stop.request"),"stop");status.Text="출력 중지·원래 버스 복원·기록 저장을 요청했습니다.";}}
 void ShowStatus()
 {
  try
  {
   string file=Path.Combine(Game,"reframework/data/onimusha_engine_speaker_status.json");if(!File.Exists(file))return;var s=JsonNode.Parse(File.ReadAllText(file))!;
   string reason=s["reason"]?.ToString()??"응답 대기";
   string text=reason switch{"diagnostic_ready"=>"엔진 함수와 USB 출력 장치 확인 완료", "engine_speaker_route_active"=>"엔진 출력 경로 설정 요청 완료 · 실제 소리를 확인하세요", "engine_speaker_route_muted"=>"출력 경로 연결됨 · 게임 화면으로 돌아가세요", "opening_secondary_output"=>"전용 USB 출력을 준비 중입니다", "waiting_for_sound_engine"=>"게임 사운드 엔진 초기화 대기", "stopped_and_restored"=>"원래 출력 경로로 복원 완료","native_api_exception_game_restart_required"=>"엔진 호출 예외가 기록됐습니다. 게임 재실행이 필요합니다.","waiting_for_single_usb_audio_device"=>"USB 듀얼센스 오디오 장치 1개를 확인하세요.",_=>reason};
   if(!stopping)status.Text=text+"\n은행 로드: "+s["load_result"]+" · 출력 생성: "+s["add_result"]+" · 버스 연결: "+s["bus_result"]+" · 감쇠 해제: "+s["speaker_level_result"]+"\nUSB 신호 최대치: "+s["endpoint_all_app_peaks"]+" · 오류: "+s["error"];
  }catch(IOException){}catch(System.Text.Json.JsonException){}
 }
 async Task Run(bool diagnostic)
 {
  if(child is {HasExited:false}||busy)return;
  try
  {
   stopping=false;var info=new ProcessStartInfo("dotnet"){WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
   info.ArgumentList.Add(Path.Combine(root,"bin/OnimushaDualSense.dll"));
   if(!diagnostic&&haptics.Checked)
   {
    var cfg=JsonNode.Parse(File.ReadAllText(Path.Combine(root,"config.json")))!;
    foreach(string lua in new[]{"onimusha_dualsense_bridge.lua","onimusha_direction_probe.lua"})if(!File.Exists(Path.Combine(Game,"reframework/autorun",lua))||Hash(Path.Combine(Game,"reframework/autorun",lua))!=Hash(Path.Combine(root,"probe",lua)))throw new InvalidOperationException("햅틱 통합 테스트 전 기존 관리 프로그램에서 설치 / 업데이트하세요.");
    info.ArgumentList.Add("prototype");info.ArgumentList.Add("--engine-speaker");info.ArgumentList.Add("--play");
    string old=Path.Combine(cfg["original_mod"]!.ToString(),"data/waves/index.json"),local=Path.GetFullPath(Path.Combine(root,"../../work/Manager/fresh-assets/data/waves"));
    if(!File.Exists(old)&&File.Exists(Path.Combine(local,"index.json"))){info.ArgumentList.Add("--wave-cache");info.ArgumentList.Add(local);}
   }
   else info.ArgumentList.Add(diagnostic?"engine-speaker-diagnose":"engine-speaker-test");
   if(existing.Checked)info.ArgumentList.Add("--engine-existing-listener");
   info.ArgumentList.Add("--engine-observe");
   info.ArgumentList.Add("--engine-volume");info.ArgumentList.Add(volume.Value.ToString());Enable(false);status.Text="시험을 시작합니다. 게임 화면으로 돌아가세요.";
   child=Process.Start(info)??throw new InvalidOperationException("시험을 시작하지 못했습니다.");var output=child.StandardOutput.ReadToEndAsync();var error=child.StandardError.ReadToEndAsync();await child.WaitForExitAsync();
   string log=await output+await error;ShowStatus();
   if(child.ExitCode!=0){status.Text="시험 중 오류가 기록됐습니다. 로그를 분석해야 합니다.";MessageBox.Show(log,"진단 결과",MessageBoxButtons.OK,MessageBoxIcon.Information);}else if(diagnostic)status.Text="연결 진단 완료. 기록을 저장했습니다.\n이어서 ‘엔진 출력 시작’을 누르면 실제 출력 경로를 시험합니다.";else status.Text="시험 중지 및 기록 저장 완료. 게임은 계속 실행할 수 있습니다.";
  }
  catch(Exception e){status.Text=e.Message;}
  finally{child?.Dispose();child=null;stopping=false;Enable(true);}
 }
 protected override void Dispose(bool disposing){if(disposing)timer.Dispose();base.Dispose(disposing);}
}
