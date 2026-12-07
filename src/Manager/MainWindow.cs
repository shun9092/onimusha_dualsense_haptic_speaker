using System.Diagnostics;
namespace OnimushaManager;
sealed class MainWindow:Form
{
 public const string Title="귀무자 햅틱·스피커";
 readonly Label status=new(){AutoSize=false,Font=new Font("맑은 고딕",16,FontStyle.Bold)},detail=new(){AutoSize=false},path=new(){AutoSize=false,AutoEllipsis=true,ForeColor=Color.DimGray};
 readonly Button install=new(){Text="설치 / 업데이트"},launch=new(){Text="게임 실행"},toggle=new(){Text="햅틱 중지"},power=new(){Text="자동 실행 끄기"};
 readonly CheckBox speaker=new(){Text="듀얼센스 스피커 출력",AutoSize=true};readonly Label speakerLevel=new(){AutoSize=false,TextAlign=ContentAlignment.MiddleRight};readonly TrackBar speakerVolume=new(){Minimum=0,Maximum=100,TickFrequency=25,SmallChange=5,LargeChange=10};bool loading;
 readonly LinkLabel folder=new(){Text="게임 폴더 선택",AutoSize=true};readonly Button remove=new(){Text="제거"};
 readonly ProgressBar progress=new(){Style=ProgressBarStyle.Marquee,Visible=false};
 readonly System.Windows.Forms.Timer timer=new(){Interval=1000};
 string? game;bool busy;readonly bool preview;
 public MainWindow(string? supplied=null,bool preview=false)
 {
  this.preview=preview;Text=Title;Font=new Font("맑은 고딕",10);AutoScaleMode=AutoScaleMode.Dpi;ClientSize=new Size(540,388);MinimumSize=MaximumSize=Size;FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;BackColor=Color.White;
  status.SetBounds(24,24,492,38);detail.SetBounds(24,72,492,66);path.SetBounds(24,145,492,26);folder.Location=new Point(24,178);
  speaker.Location=new Point(24,214);speakerLevel.SetBounds(214,212,90,26);speakerVolume.SetBounds(306,206,210,40);
  install.SetBounds(24,264,156,44);launch.SetBounds(192,264,156,44);toggle.SetBounds(360,264,156,44);progress.SetBounds(24,252,492,6);power.SetBounds(24,320,240,44);remove.SetBounds(276,320,240,44);
  Controls.AddRange([status,detail,path,folder,speaker,speakerLevel,speakerVolume,install,launch,toggle,progress,power,remove]);
  game=Backend.Discover(supplied);timer.Tick+=(_,_)=>RefreshState();timer.Start();
  install.Click+=async(_,_)=>await Setup();
  launch.Click+=(_,_)=>{try{if(!Backend.Installed(game))throw new InvalidOperationException("먼저 설치를 완료하세요.");Process.Start(new ProcessStartInfo("steam://rungameid/2638890"){UseShellExecute=true});}catch(Exception e){Error(e);}};
  toggle.Click+=async(_,_)=>{if(game==null)return;try{toggle.Enabled=false;var s=Backend.State(game);string command=s?["fault"]?.GetValue<bool>()==true?"restart":s?["manual_stop"]?.GetValue<bool>()==true?"resume":"stop";await Task.Run(()=>Backend.Control(game,command));}catch(Exception e){Error(e);}finally{RefreshState();}};
  folder.LinkClicked+=async(_,_)=>{using var d=new FolderBrowserDialog{Description="OnimushaWotS.exe가 있는 게임 폴더를 선택하세요.",UseDescriptionForTitle=true};if(d.ShowDialog()==DialogResult.OK){if(!Backend.IsGame(d.SelectedPath)){Error(new Exception("OnimushaWotS.exe가 없습니다."));return;}game=d.SelectedPath;RefreshState();if(!Backend.Installed(game))await Setup();}};
  power.Click+=async(_,_)=>{if(game==null)return;if(Backend.Enabled(game)){if(MessageBox.Show("자동 실행을 끌까요?\n게임에 추가한 파일을 빼고 설정을 원래대로 돌립니다. 켜기를 누르면 바로 복구됩니다.",Title,MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;await Work(()=>Backend.Disable(game),"꺼짐. 게임은 원래 상태로 실행됩니다.");}else await Work(()=>Backend.Enable(game,Report),"켜짐. 게임을 실행하면 햅틱과 스피커가 자동으로 시작됩니다.");};
  speaker.CheckedChanged+=(_,_)=>SaveSpeaker();speakerVolume.ValueChanged+=(_,_)=>speakerLevel.Text=$"음량 {speakerVolume.Value}%";speakerVolume.MouseUp+=(_,_)=>SaveSpeaker();speakerVolume.KeyUp+=(_,_)=>SaveSpeaker();
  remove.Click+=async(_,_)=>{if(game==null||MessageBox.Show("자동 실행 모드를 제거하고 백업된 원본을 복원할까요? 음원 캐시는 보존합니다.",Title,MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;await Work(()=>Backend.Uninstall(game),"제거 완료. 원본을 복원했습니다.");};
  FormClosing+=(_,e)=>{if(busy){e.Cancel=true;detail.Text="자료 준비·설치가 끝난 뒤 창을 닫아주세요.";}};
  Shown+=async(_,_)=>{RefreshState();if(!preview&&game!=null&&Backend.NeedsSetup(game)&&!Backend.GameRunning())await Setup();};
  RefreshState();
 }
 void RefreshState()
 {
  if(busy)return;path.Text=game??"게임 폴더를 선택하세요.";var s=game==null?null:Backend.State(game);
  bool installed=Backend.Installed(game),running=s?["worker_running"]?.GetValue<bool>()==true,stopped=s?["manual_stop"]?.GetValue<bool>()==true;
  status.Text=game==null?"게임을 찾지 못했습니다":!installed?"최초 설치 준비":running?"햅틱 동작 중":stopped?"햅틱 중지됨":s?["fault"]?.GetValue<bool>()==true?"출력 확인 필요":"게임 실행 대기";
  detail.Text=!installed?"처음 한 번 필요한 게임 자료를 자동으로 준비합니다.\n정상적인 기존 음원 캐시는 재사용합니다.":running?"햅틱·스피커 자동 실행과 중단 복구가 활성화되어 있습니다.\n이 창을 닫아도 게임의 햅틱은 계속 동작합니다.":stopped?"현재 게임에서는 중지 상태를 유지합니다.\n재개 버튼을 누르면 다시 동작합니다.":"Steam에서 게임을 실행하면 햅틱과 스피커가 자동으로 시작됩니다.\n이 관리창을 열어둘 필요는 없습니다.";
  bool on=Backend.Enabled(game);if(installed&&!on){status.Text="자동 실행 꺼짐";detail.Text="게임에 추가한 파일을 모두 뺀 상태입니다. 게임은 원래대로 실행됩니다.\n‘자동 실행 켜기’를 누르면 바로 다시 사용할 수 있습니다.";}
  power.Text=on?"자동 실행 끄기":"자동 실행 켜기";power.Enabled=installed&&!Backend.GameRunning();LoadSpeaker(installed);
  install.Enabled=game!=null&&!Backend.GameRunning();launch.Enabled=installed&&!Backend.GameRunning();toggle.Enabled=installed&&s!=null;toggle.Text=stopped?"햅틱 재개":s?["fault"]?.GetValue<bool>()==true?"출력 재시작":"햅틱 중지";remove.Enabled=installed&&!Backend.GameRunning();
 }
 void LoadSpeaker(bool installed)
 {
  if(speakerVolume.Capture||speakerVolume.Focused&&speakerVolume.Value!=0&&loading)return;
  try{loading=true;var c=game==null||!installed?null:Backend.Read(Path.Combine(Backend.Runtime(game),"config.json"));bool available=c!=null&&Backend.SpeakerReady(Backend.Runtime(game!));
   speaker.Enabled=speakerVolume.Enabled=available;speaker.Checked=available&&c!["engine_speaker"]?.GetValue<bool>()==true;
   if(!speakerVolume.Focused)speakerVolume.Value=Math.Clamp(c?["engine_speaker_volume"]?.GetValue<int>()??50,0,100);speakerLevel.Text=$"음량 {speakerVolume.Value}%";}
  catch(Exception e)when(e is IOException or System.Text.Json.JsonException or InvalidOperationException){speaker.Enabled=speakerVolume.Enabled=false;}
  finally{loading=false;}
 }
 async void SaveSpeaker()
 {
  if(loading||game==null||busy)return;
  try{string cfg=Path.Combine(Backend.Runtime(game),"config.json");var c=Backend.Read(cfg);bool on=speaker.Checked;int v=speakerVolume.Value;
   if(c["engine_speaker"]?.GetValue<bool>()==on&&c["engine_speaker_volume"]?.GetValue<int>()==v)return;
   c["engine_speaker"]=on;c["engine_speaker_volume"]=v;Backend.Atomic(cfg,c);
   var s=Backend.State(game);if(s?["worker_running"]?.GetValue<bool>()==true){detail.Text="설정을 적용하려고 출력을 다시 시작합니다.";await Task.Run(()=>Backend.Control(game,"restart"));detail.Text="스피커 설정을 적용했습니다.";}
   else detail.Text="스피커 설정을 저장했습니다. 다음 게임 실행부터 적용됩니다.";}
  catch(Exception e){Error(e);}
 }
 async Task Setup(){if(game==null)return;await Work(()=>Backend.Install(game,Report),"설치 완료. 이제 게임만 실행하면 됩니다.");}
 async Task Work(Action action,string complete)
 {
  busy=true;foreach(Control c in new Control[]{install,launch,toggle,folder,remove,power,speaker,speakerVolume})c.Enabled=false;progress.Visible=true;status.Text="준비 중";detail.Text="게임 자료와 설치 상태를 확인하고 있습니다.";
  try{await Task.Run(action);busy=false;RefreshState();detail.Text=complete;}
  catch(UnauthorizedAccessException){busy=false;RefreshState();if(MessageBox.Show("게임 폴더에 쓰기 권한이 필요합니다. 관리자 권한으로 다시 실행할까요?",Title,MessageBoxButtons.YesNo)==DialogResult.Yes){try{var p=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=true,Verb="runas"};if(game!=null){p.ArgumentList.Add("--game");p.ArgumentList.Add(game);}p.ArgumentList.Add("--wait-manager");p.ArgumentList.Add(Environment.ProcessId.ToString());Process.Start(p);Close();}catch(System.ComponentModel.Win32Exception e){if(e.NativeErrorCode!=1223)Error(e);}}}
  catch(Exception e){busy=false;RefreshState();Error(e);}
  finally{busy=false;progress.Visible=false;folder.Enabled=true;RefreshState();}
 }
 void Report(string text){if(IsDisposed)return;BeginInvoke(()=>{if(busy)detail.Text=text;});}
 void Error(Exception e){try{Backend.Log(e.ToString());}catch{}MessageBox.Show(e.Message+"\n\n기록: "+Backend.LogPath,Title,MessageBoxButtons.OK,MessageBoxIcon.Information);}
 protected override void Dispose(bool disposing){if(disposing)timer.Dispose();base.Dispose(disposing);}
}
