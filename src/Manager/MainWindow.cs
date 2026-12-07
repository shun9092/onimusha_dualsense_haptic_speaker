using System.Diagnostics;
namespace OnimushaManager;
sealed class MainWindow:Form
{
 public const string TitleKo="귀무자 햅틱·스피커",TitleEn="Onimusha Haptics & Speaker";public static string Title=>Lang.T(TitleKo,TitleEn);
 readonly Label status=new(){AutoSize=false,Font=new Font("맑은 고딕",16,FontStyle.Bold)},detail=new(){AutoSize=false,Font=new Font("맑은 고딕",9.5f)},path=new(){AutoSize=false,AutoEllipsis=true,ForeColor=Color.DimGray};
 readonly Button install=new(),launch=new(),toggle=new(),power=new();
 readonly CheckBox speaker=new(){AutoSize=true};readonly Label speakerLevel=new(){AutoSize=false,TextAlign=ContentAlignment.MiddleRight};readonly TrackBar speakerVolume=new(){Minimum=0,Maximum=100,TickFrequency=25,SmallChange=5,LargeChange=10};bool loading;
 readonly Button versions=new();readonly Label versionInfo=new(){AutoSize=false,ForeColor=Color.DimGray,TextAlign=ContentAlignment.MiddleLeft};
 readonly LinkLabel folder=new(){AutoSize=true},language=new(){AutoSize=true};readonly Button remove=new();
 readonly ProgressBar progress=new(){Style=ProgressBarStyle.Marquee,Visible=false};
 readonly System.Windows.Forms.Timer timer=new(){Interval=1000};
 string? game;bool busy;readonly bool preview;
 public MainWindow(string? supplied=null,bool preview=false)
 {
  this.preview=preview;Font=new Font("맑은 고딕",10);AutoScaleMode=AutoScaleMode.Dpi;ClientSize=new Size(540,428);MinimumSize=MaximumSize=Size;FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;BackColor=Color.White;
  status.SetBounds(24,24,492,38);detail.SetBounds(24,70,492,72);path.SetBounds(24,145,492,26);folder.Location=new Point(24,178);language.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  speaker.Location=new Point(24,214);speakerLevel.SetBounds(214,212,90,26);speakerVolume.SetBounds(306,206,210,40);
  versions.SetBounds(24,248,170,36);versionInfo.SetBounds(204,248,312,36);
  install.SetBounds(24,304,156,44);launch.SetBounds(192,304,156,44);toggle.SetBounds(360,304,156,44);progress.SetBounds(24,292,492,6);power.SetBounds(24,360,240,44);remove.SetBounds(276,360,240,44);
  Controls.AddRange([status,detail,path,folder,language,speaker,speakerLevel,speakerVolume,versions,versionInfo,install,launch,toggle,progress,power,remove]);
  ApplyTexts();language.LinkClicked+=(_,_)=>{if(busy)return;Lang.Set(!Lang.En);ApplyTexts();RefreshState();};
  game=Backend.Discover(supplied);timer.Tick+=(_,_)=>RefreshState();timer.Start();
  install.Click+=async(_,_)=>await Setup();
  launch.Click+=(_,_)=>{try{if(!Backend.Installed(game))throw new InvalidOperationException(Lang.T("먼저 설치를 완료하세요.","Finish the installation first."));Process.Start(new ProcessStartInfo("steam://rungameid/2638890"){UseShellExecute=true});}catch(Exception e){Error(e);}};
  toggle.Click+=async(_,_)=>{if(game==null)return;try{toggle.Enabled=false;var s=Backend.State(game);string command=s?["fault"]?.GetValue<bool>()==true?"restart":s?["manual_stop"]?.GetValue<bool>()==true?"resume":"stop";await Task.Run(()=>Backend.Control(game,command));}catch(Exception e){Error(e);}finally{RefreshState();}};
  folder.LinkClicked+=async(_,_)=>{using var d=new FolderBrowserDialog{Description=Lang.T("OnimushaWotS.exe가 있는 게임 폴더를 선택하세요.","Select the game folder that contains OnimushaWotS.exe."),UseDescriptionForTitle=true};if(d.ShowDialog()==DialogResult.OK){if(!Backend.IsGame(d.SelectedPath)){Error(new Exception(Lang.T("OnimushaWotS.exe가 없습니다.","OnimushaWotS.exe was not found.")));return;}game=d.SelectedPath;RefreshState();if(!Backend.Installed(game))await Setup();}};
  power.Click+=async(_,_)=>{if(game==null)return;if(Backend.Enabled(game)){if(MessageBox.Show(Lang.T("자동 실행을 끌까요?\n게임에 추가한 파일을 빼고 설정을 원래대로 돌립니다. 켜기를 누르면 바로 복구됩니다.","Turn auto-start off?\nThe files added to the game are removed and the settings restored. Turning it on again restores everything immediately."),Title,MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;await Work(()=>Backend.Disable(game),Lang.T("꺼짐. 게임은 원래 상태로 실행됩니다.","Off. The game runs in its original state."));}else await Work(()=>Backend.Enable(game,Report),Lang.T("켜짐. 게임을 실행하면 햅틱과 스피커가 자동으로 시작됩니다.","On. Haptics and the speaker start automatically with the game."));};
  speaker.CheckedChanged+=(_,_)=>SaveSpeaker();speakerVolume.ValueChanged+=(_,_)=>speakerLevel.Text=Lang.T("음량 ","Vol. ")+$"{speakerVolume.Value}%";speakerVolume.MouseUp+=(_,_)=>SaveSpeaker();speakerVolume.KeyUp+=(_,_)=>SaveSpeaker();
  versions.Click+=(_,_)=>{if(game==null)return;try{using var w=new VersionWindow(game);w.ShowDialog(this);}catch(Exception e){Error(e);}RefreshState();};
  remove.Click+=async(_,_)=>{if(game==null||MessageBox.Show(Lang.T("햅틱·스피커 모드를 완전히 제거할까요?\n\n이 프로그램이 설치한 스크립트·플러그인·스피커 사운드 파일, 음원 캐시, 설정, 기록을 모두 삭제하고 원래 파일과 설정을 복원합니다.\n다른 모드나 게임 원본 파일은 건드리지 않습니다.\n다시 사용하려면 설치를 누르면 처음부터 새로 설치합니다.","Completely uninstall the haptics & speaker mod?\n\nThe scripts, plugin, speaker sound files, sound cache, settings and logs installed by this program are deleted and the original files and settings are restored.\nOther mods and the game's own files are not touched.\nTo use it again, Install sets everything up from scratch."),Title,MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;await Work(()=>Backend.Uninstall(game),Lang.T("제거 완료. 설치한 자료를 모두 삭제하고 원래 상태로 복원했습니다.","Uninstalled. Everything installed was deleted and the original state restored."));};
  FormClosing+=(_,e)=>{if(busy){e.Cancel=true;detail.Text=Lang.T("자료 준비·설치가 끝난 뒤 창을 닫아주세요.","Close the window after preparation and installation finish.");}};
  Shown+=async(_,_)=>{RefreshState();if(!preview&&game!=null&&Backend.NeedsSetup(game)&&!Backend.GameRunning())await Setup();};
  RefreshState();
 }
 internal void ShowPath(string text){timer.Stop();path.Text=text;}
 void ApplyTexts()
 {
  Text=Title;install.Text=Lang.T("설치 / 업데이트","Install / Update");launch.Text=Lang.T("게임 실행","Launch game");speaker.Text=Lang.T("듀얼센스 스피커 출력","DualSense speaker");
  versions.Text=Lang.T("햅틱 버전 선택…","Haptic versions…");folder.Text=Lang.T("게임 폴더 선택","Select game folder");remove.Text=Lang.T("제거","Uninstall");
  language.Text=Lang.En?"한국어":"English";language.Location=new Point(516-language.PreferredWidth,178);speakerLevel.Text=Lang.T("음량 ","Vol. ")+$"{speakerVolume.Value}%";
 }
 void RefreshState()
 {
  if(busy)return;path.Text=game??Lang.T("게임 폴더를 선택하세요.","Select the game folder.");var s=game==null?null:Backend.State(game);
  bool installed=Backend.Installed(game),running=s?["worker_running"]?.GetValue<bool>()==true,stopped=s?["manual_stop"]?.GetValue<bool>()==true,fault=s?["fault"]?.GetValue<bool>()==true;
  status.Text=game==null?Lang.T("게임을 찾지 못했습니다","Game not found"):!installed?Lang.T("최초 설치 준비","Ready for first install"):running?Lang.T("햅틱 동작 중","Haptics running"):stopped?Lang.T("햅틱 중지됨","Haptics stopped"):fault?Lang.T("출력 확인 필요","Check the output"):Lang.T("게임 실행 대기","Waiting for the game");
  detail.Text=!installed?Lang.T("처음 한 번 필요한 게임 자료를 자동으로 준비합니다.\n정상적인 기존 음원 캐시는 재사용합니다.","The game data needed once is prepared automatically.\nA valid existing sound cache is reused.")
   :running?Lang.T("햅틱·스피커 자동 실행과 중단 복구가 활성화되어 있습니다.\n이 창을 닫아도 게임의 햅틱은 계속 동작합니다.","Auto-start and crash recovery for haptics and the speaker are active.\nHaptics keep running even if you close this window.")
   :stopped?Lang.T("현재 게임에서는 중지 상태를 유지합니다.\n재개 버튼을 누르면 다시 동작합니다.","Haptics stay stopped for this game session.\nPress Resume to start them again.")
   :Lang.T("Steam에서 게임을 실행하면 햅틱과 스피커가 자동 시작됩니다.\n이 관리창을 열어둘 필요는 없습니다.","Launch the game from Steam and haptics and the speaker start automatically.\nThis window does not need to stay open.");
  bool on=Backend.Enabled(game);if(installed&&!on){status.Text=Lang.T("자동 실행 꺼짐","Auto-start off");detail.Text=Lang.T("게임에 추가한 파일을 모두 뺀 상태입니다. 게임은 원래대로 실행됩니다.\n‘자동 실행 켜기’를 누르면 바로 다시 사용할 수 있습니다.","All files added to the game are removed and the game runs as original.\nPress 'Turn auto-start on' to use it again right away.");}
  power.Text=on?Lang.T("자동 실행 끄기","Turn auto-start off"):Lang.T("자동 실행 켜기","Turn auto-start on");power.Enabled=installed&&!Backend.GameRunning();LoadSpeaker(installed);
  install.Enabled=game!=null&&!Backend.GameRunning();launch.Enabled=installed&&!Backend.GameRunning();toggle.Enabled=installed&&s!=null;toggle.Text=stopped?Lang.T("햅틱 재개","Resume haptics"):fault?Lang.T("출력 재시작","Restart output"):Lang.T("햅틱 중지","Stop haptics");remove.Enabled=(installed||Backend.HasLeftovers(game))&&!Backend.GameRunning();
 }
 void LoadSpeaker(bool installed)
 {
  if(speakerVolume.Capture||speakerVolume.Focused&&speakerVolume.Value!=0&&loading)return;
  try{loading=true;var c=game==null||!installed?null:Backend.Read(Path.Combine(Backend.Runtime(game),"config.json"));bool available=c!=null&&Backend.SpeakerReady(Backend.Runtime(game!));
   speaker.Enabled=speakerVolume.Enabled=available;speaker.Checked=available&&c!["engine_speaker"]?.GetValue<bool>()==true;
   bool ps5=c!=null&&Backend.Ps5Available(game!);versions.Enabled=ps5;
   int picked=ps5?Backend.Ps5Picked(game!,c!):0;
   versionInfo.Text=!installed?"":!ps5?Lang.T("PS5판 자료 없음 · 설치/업데이트로 준비","No PS5 data · run Install / Update"):picked==0?Lang.T("두 버전 피드백: 모두 PC","Both-version feedback: all PC"):Lang.T($"두 버전 피드백: PS5판 {picked}개",$"Both-version feedback: {picked} set to PS5");
   if(!speakerVolume.Focused)speakerVolume.Value=Math.Clamp(c?["engine_speaker_volume"]?.GetValue<int>()??50,0,100);speakerLevel.Text=Lang.T("음량 ","Vol. ")+$"{speakerVolume.Value}%";}
  catch(Exception e)when(e is IOException or System.Text.Json.JsonException or InvalidOperationException){speaker.Enabled=speakerVolume.Enabled=versions.Enabled=false;}
  finally{loading=false;}
 }
 async void SaveSpeaker()
 {
  if(loading||game==null||busy)return;
  try{string cfg=Path.Combine(Backend.Runtime(game),"config.json");var c=Backend.Read(cfg);bool on=speaker.Checked;int v=speakerVolume.Value;
   if(c["engine_speaker"]?.GetValue<bool>()==on&&c["engine_speaker_volume"]?.GetValue<int>()==v)return;
   c["engine_speaker"]=on;c["engine_speaker_volume"]=v;Backend.Atomic(cfg,c);
   var s=Backend.State(game);if(s?["worker_running"]?.GetValue<bool>()==true){detail.Text=Lang.T("설정을 적용하려고 출력을 다시 시작합니다.","Restarting the output to apply the setting.");await Task.Run(()=>Backend.Control(game,"restart"));detail.Text=Lang.T("스피커 설정을 적용했습니다.","Speaker setting applied.");}
   else detail.Text=Lang.T("스피커 설정을 저장했습니다. 다음 게임 실행부터 적용됩니다.","Speaker setting saved. It applies from the next game launch.");}
  catch(Exception e){Error(e);}
 }
 async Task Setup(){if(game==null)return;await Work(()=>Backend.Install(game,Report),Lang.T("설치 완료. 이제 게임만 실행하면 됩니다.","Installed. Now just launch the game."));}
 async Task Work(Action action,string complete)
 {
  busy=true;foreach(Control c in new Control[]{install,launch,toggle,folder,language,remove,power,speaker,speakerVolume,versions})c.Enabled=false;progress.Visible=true;status.Text=Lang.T("준비 중","Preparing");detail.Text=Lang.T("게임 자료와 설치 상태를 확인하고 있습니다.","Checking game data and the install state.");
  try{await Task.Run(action);busy=false;RefreshState();detail.Text=complete;}
  catch(UnauthorizedAccessException){busy=false;RefreshState();if(MessageBox.Show(Lang.T("게임 폴더에 쓰기 권한이 필요합니다. 관리자 권한으로 다시 실행할까요?","Write access to the game folder is required. Restart as administrator?"),Title,MessageBoxButtons.YesNo)==DialogResult.Yes){try{var p=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=true,Verb="runas"};if(game!=null){p.ArgumentList.Add("--game");p.ArgumentList.Add(game);}p.ArgumentList.Add("--wait-manager");p.ArgumentList.Add(Environment.ProcessId.ToString());Process.Start(p);Close();}catch(System.ComponentModel.Win32Exception e){if(e.NativeErrorCode!=1223)Error(e);}}}
  catch(Exception e){busy=false;RefreshState();Error(e);}
  finally{busy=false;progress.Visible=false;folder.Enabled=language.Enabled=true;RefreshState();}
 }
 void Report(string text){if(IsDisposed)return;BeginInvoke(()=>{if(busy)detail.Text=text;});}
 void Error(Exception e){try{Backend.Log(e.ToString());}catch{}MessageBox.Show(e.Message+Lang.T("\n\n기록: ","\n\nLog: ")+Backend.LogPath,Title,MessageBoxButtons.OK,MessageBoxIcon.Information);}
 protected override void Dispose(bool disposing){if(disposing)timer.Dispose();base.Dispose(disposing);}
}
