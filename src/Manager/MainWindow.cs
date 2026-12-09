using System.Diagnostics;
namespace OnimushaManager;
sealed class MainWindow:Form
{
 public const string TitleKo="귀무자 햅틱·스피커",TitleEn="Onimusha Haptics & Speaker";public static string Title=>Lang.T(TitleKo,TitleEn);
 readonly Label status=new(){AutoSize=false,Font=new Font("맑은 고딕",16,FontStyle.Bold)},detail=new(){AutoSize=false,Font=new Font("맑은 고딕",9.5f)},path=new(){AutoSize=false,AutoEllipsis=true,ForeColor=Color.DimGray};
 readonly Button install=new(),launch=new(),toggle=new(),power=new();
 readonly Label speaker=new(){AutoSize=false,TextAlign=ContentAlignment.MiddleLeft};readonly Label speakerLevel=new(){AutoSize=false,TextAlign=ContentAlignment.MiddleRight};readonly StrengthBar speakerVolume=new(){Value=50};bool loading;
 readonly Button versions=new();readonly Label versionInfo=new(){AutoSize=false,AutoEllipsis=true,ForeColor=Color.FromArgb(90,90,90),TextAlign=ContentAlignment.MiddleLeft};
 // 3.25.0: overall vibration strength (config haptic_strength, 50% = the approved level), applied live.
 readonly Label strengthName=new(){AutoSize=false,TextAlign=ContentAlignment.MiddleLeft},strengthLevel=new(){AutoSize=false,TextAlign=ContentAlignment.MiddleRight};readonly StrengthBar strength=new(){Value=50};
 readonly Label line1=new(){BackColor=Color.FromArgb(226,226,226)},line2=new(){BackColor=Color.FromArgb(226,226,226)};readonly ToolTip tips=new(){AutoPopDelay=15000};
 readonly LinkLabel folder=new(){AutoSize=true},language=new(){AutoSize=true};readonly Button remove=new();
 readonly ProgressBar progress=new(){Style=ProgressBarStyle.Marquee,Visible=false};
 readonly System.Windows.Forms.Timer timer=new(){Interval=1000};
 string? game;bool busy;readonly bool preview;
 public MainWindow(string? supplied=null,bool preview=false)
 {
  this.preview=preview;Font=new Font("맑은 고딕",10);AutoScaleMode=AutoScaleMode.Dpi;ClientSize=new Size(540,440);MinimumSize=MaximumSize=Size;FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;BackColor=Color.White;try{Icon=Icon.ExtractAssociatedIcon(Environment.ProcessPath!);}catch{}
  // 3.25.0 layout: header, a settings block (speaker, vibration strength, version summary) and a 3 x 2 grid of equal buttons.
  status.SetBounds(24,20,492,38);detail.SetBounds(24,62,492,44);path.SetBounds(24,110,492,24);folder.Location=new Point(24,138);language.Anchor=AnchorStyles.Top|AnchorStyles.Right;
  line1.SetBounds(24,168,492,1);
  speaker.SetBounds(24,182,240,30);speakerVolume.SetBounds(276,182,240,30);speakerLevel.Visible=strengthLevel.Visible=false;
  strengthName.SetBounds(24,220,240,30);strength.SetBounds(276,220,240,30);foreach(Control l in new Control[]{speaker,strengthName,speakerVolume,strength})l.Font=Font;
  versionInfo.SetBounds(24,258,492,26);
  line2.SetBounds(24,294,492,1);progress.SetBounds(24,300,492,6);
  install.SetBounds(24,314,156,44);launch.SetBounds(192,314,156,44);toggle.SetBounds(360,314,156,44);
  versions.SetBounds(24,370,156,44);power.SetBounds(192,370,156,44);remove.SetBounds(360,370,156,44);
  Controls.AddRange([status,detail,path,folder,language,line1,speaker,speakerLevel,speakerVolume,strengthName,strengthLevel,strength,versionInfo,line2,install,launch,toggle,progress,versions,power,remove]);
  ApplyTexts();language.LinkClicked+=(_,_)=>{if(busy)return;Lang.Set(!Lang.En);ApplyTexts();RefreshState();};
  game=Backend.Discover(supplied);timer.Tick+=(_,_)=>RefreshState();timer.Start();
  install.Click+=async(_,_)=>await Setup();
  launch.Click+=(_,_)=>{try{if(!Backend.Installed(game))throw new InvalidOperationException(Lang.T("먼저 설치를 완료하세요.","Finish the installation first."));Process.Start(new ProcessStartInfo("steam://rungameid/2638890"){UseShellExecute=true});}catch(Exception e){Error(e);}};
  toggle.Click+=async(_,_)=>{if(game==null)return;try{toggle.Enabled=false;var s=Backend.State(game);string command=s?["fault"]?.GetValue<bool>()==true?"restart":s?["manual_stop"]?.GetValue<bool>()==true?"resume":"stop";await Task.Run(()=>Backend.Control(game,command));}catch(Exception e){Error(e);}finally{RefreshState();}};
  folder.LinkClicked+=async(_,_)=>{using var d=new FolderBrowserDialog{Description=Lang.T("OnimushaWotS.exe가 있는 게임 폴더를 선택하세요.","Select the game folder that contains OnimushaWotS.exe."),UseDescriptionForTitle=true};if(d.ShowDialog()==DialogResult.OK){if(!Backend.IsGame(d.SelectedPath)){Error(new Exception(Lang.T("OnimushaWotS.exe가 없습니다.","OnimushaWotS.exe was not found.")));return;}game=d.SelectedPath;RefreshState();if(!Backend.Installed(game))await Setup();}};
  power.Click+=async(_,_)=>{if(game==null)return;if(Backend.Enabled(game)){if(MessageBox.Show(Lang.T("자동 실행을 끌까요?\n게임에 추가한 파일을 빼고 설정을 원래대로 돌립니다. 켜기를 누르면 바로 복구됩니다.","Turn auto-start off?\nThe files added to the game are removed and the settings restored. Turning it on again restores everything immediately."),Title,MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;await Work(()=>Backend.Disable(game),Lang.T("꺼짐. 게임은 원래 상태로 실행됩니다.","Off. The game runs in its original state."));}else await Work(()=>Backend.Enable(game,Report),Lang.T("켜짐. 게임을 실행하면 햅틱과 스피커가 자동으로 시작됩니다.","On. Haptics and the speaker start automatically with the game."));};
  speakerVolume.MouseUp+=(_,_)=>SaveSpeaker();speakerVolume.KeyUp+=(_,_)=>SaveSpeaker();speakerVolume.DoubleClick+=(_,_)=>SaveSpeaker();
  strength.MouseUp+=(_,_)=>SaveStrength();strength.KeyUp+=(_,_)=>SaveStrength();strength.DoubleClick+=(_,_)=>SaveStrength();
  versions.Click+=(_,_)=>{if(game==null)return;try{using var w=new VersionWindow(game);w.ShowDialog(this);}catch(Exception e){Error(e);}RefreshState();};
  remove.Click+=async(_,_)=>{if(game==null||MessageBox.Show(Lang.T("햅틱·스피커 모드를 완전히 제거할까요?\n\n이 프로그램이 설치한 스크립트·플러그인·스피커 사운드 파일, 음원 캐시, 설정, 기록을 모두 삭제하고 원래 파일과 설정을 복원합니다.\n다른 모드나 게임 원본 파일은 건드리지 않습니다.\n다시 사용하려면 설치를 누르면 처음부터 새로 설치합니다.","Completely uninstall the haptics & speaker mod?\n\nThe scripts, plugin, speaker sound files, sound cache, settings and logs installed by this program are deleted and the original files and settings are restored.\nOther mods and the game's own files are not touched.\nTo use it again, Install sets everything up from scratch."),Title,MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;await Work(()=>Backend.Uninstall(game),Lang.T("제거 완료. 설치한 자료를 모두 삭제하고 원래 상태로 복원했습니다.","Uninstalled. Everything installed was deleted and the original state restored."));};
  FormClosing+=(_,e)=>{if(busy){e.Cancel=true;detail.Text=Lang.T("자료 준비·설치가 끝난 뒤 창을 닫아주세요.","Close the window after preparation and installation finish.");}};
  Shown+=async(_,_)=>{RefreshState();if(!preview&&game!=null&&Backend.NeedsSetup(game)&&!Backend.GameRunning())await Setup();};
  RefreshState();
 }
 internal void ShowPath(string text){timer.Stop();path.Text=text;}
 void ApplyTexts()
 {
  Text=Title;install.Text=Lang.T("설치 / 업데이트","Install / Update");launch.Text=Lang.T("게임 실행","Launch game");speaker.Text=Lang.T("듀얼센스 스피커 출력","DualSense speaker");tips.SetToolTip(speakerVolume,Lang.T("0%로 두면 스피커 소리가 꺼집니다. 기본 50%. 두 번 누르면 50%로 돌아갑니다.","0% turns the speaker off. Default 50%."));
  versions.Text=Lang.T("햅틱 버전·강도","Haptic versions");strengthName.Text=Lang.T("진동 피드백 강도","Vibration strength");strengthLevel.Text=Lang.T("강도 ","Level ")+$"{strength.Value}%";
  tips.SetToolTip(strength,Lang.T("모든 진동 피드백의 강도를 한 번에 조절합니다. 50%가 기본값이고 두 번 누르면 50%로 돌아갑니다.\n게임 중에도 바로 적용됩니다. 최대 출력 한계는 그대로라 100%에서 강한 진동은 더 커지지 않을 수 있습니다.\n피드백별 세기는 '햅틱 버전·세기'에서 조절합니다.","Scales every vibration at once. 50% is the default strength used so far.\nApplies at once, even in game. The output ceiling stays, so at 100% strong vibrations may not get stronger.\nPer-feedback strength is in 'Haptic versions'."));
  tips.SetToolTip(versions,Lang.T("피드백마다 PC/PS5 버전, 활성화 여부, 피드백 강도를 선택합니다.","Choose the PC/PS5 version, on/off and strength of each feedback."));folder.Text=Lang.T("게임 폴더 선택","Select game folder");remove.Text=Lang.T("제거","Uninstall");
  language.Text=Lang.En?"한국어":"English";language.Location=new Point(516-language.PreferredWidth,138);speakerLevel.Text=Lang.T("음량 ","Vol. ")+$"{speakerVolume.Value}%";
 }
 void RefreshState()
 {
  if(busy)return;path.Text=game??Lang.T("게임 폴더를 선택하세요.","Select the game folder.");var s=game==null?null:Backend.State(game);
  bool installed=Backend.Installed(game),running=s?["worker_running"]?.GetValue<bool>()==true,stopped=s?["manual_stop"]?.GetValue<bool>()==true,fault=s?["fault"]?.GetValue<bool>()==true;
  status.Text=game==null?Lang.T("게임을 찾지 못했습니다","Game not found"):!installed?Lang.T("최초 설치 준비","Ready for first install"):running?Lang.T("햅틱 동작 중","Haptics running"):stopped?Lang.T("햅틱 중지됨","Haptics stopped"):fault?Lang.T("출력 확인 필요","Check the output"):Lang.T("게임 실행 대기","Waiting for the game");
  detail.Text=!installed?Lang.T("처음 한 번 필요한 게임 자료를 자동으로 준비합니다.\n정상적인 기존 음원 캐시는 재사용합니다.","The game data needed once is prepared automatically.\nA valid existing sound cache is reused.")
   :running?Lang.T("햅틱·스피커 자동 실행과 중단 복구가 활성화되어 있습니다.\n이 창을 닫아도 게임의 햅틱은 계속 동작합니다.","Haptics and speaker auto-start and recover from crashes.\nHaptics keep running after you close this window.")
   :stopped?Lang.T("현재 게임에서는 중지 상태를 유지합니다.\n재개 버튼을 누르면 다시 동작합니다.","Haptics stay stopped for this game session.\nPress Resume to start them again.")
   :Lang.T("Steam에서 게임을 실행하면 햅틱과 스피커가 자동 시작됩니다.\n이 관리창을 열어둘 필요는 없습니다.","Launch the game from Steam; haptics start automatically.\nThis window does not need to stay open.");
  bool on=Backend.Enabled(game);if(installed&&!on){status.Text=Lang.T("자동 실행 꺼짐","Auto-start off");detail.Text=Lang.T("게임에 추가한 파일을 뺀 상태라 게임은 원래대로 실행됩니다.\n‘자동 실행 켜기’를 누르면 바로 다시 사용할 수 있습니다.","Mod files are removed; the game runs as original.\nPress 'Auto-start on' to use it again right away.");}
  power.Text=on?Lang.T("자동 실행 끄기","Auto-start off"):Lang.T("자동 실행 켜기","Auto-start on");power.Enabled=installed&&!Backend.GameRunning();LoadSpeaker(installed);
  install.Enabled=game!=null&&!Backend.GameRunning();launch.Enabled=installed&&!Backend.GameRunning();toggle.Enabled=installed&&s!=null;toggle.Text=stopped?Lang.T("햅틱 재개","Resume haptics"):fault?Lang.T("출력 재시작","Restart output"):Lang.T("햅틱 중지","Stop haptics");remove.Enabled=(installed||Backend.HasLeftovers(game))&&!Backend.GameRunning();
 }
 void LoadSpeaker(bool installed)
 {
  if(speakerVolume.Capture||strength.Capture||speakerVolume.Focused&&speakerVolume.Value!=0&&loading)return;
  try{loading=true;var c=game==null||!installed?null:Backend.Read(Path.Combine(Backend.Runtime(game),"config.json"));bool available=c!=null&&Backend.SpeakerReady(Backend.Runtime(game!));
   if(speakerVolume.Enabled!=available)speaker.Enabled=speakerVolume.Enabled=available;if(strength.Enabled!=(c!=null))strength.Enabled=strengthName.Enabled=c!=null;
   if(!strength.Focused&&c!=null){int sv=(int)Math.Clamp(c["haptic_strength"]?.GetValue<double>()??50,0,100);if(strength.Value!=sv)strength.Value=sv;}strengthLevel.Text=Lang.T("강도 ","Level ")+$"{strength.Value}%";
   bool ps5=c!=null&&Backend.Ps5Available(game!);versions.Enabled=ps5;
   int picked=ps5?Backend.Ps5Picked(game!,c!):0;
   int adjusted=(c?["haptic_gains"] as System.Text.Json.Nodes.JsonObject)?.Count??0;
   versionInfo.Text=!installed?"":!ps5?Lang.T("PS5판 자료 없음 · 설치/업데이트로 준비","No PS5 data · run Install / Update"):(Backend.Ps5Shared(game!).Count is int total?Lang.T($"피드백 버전: 전체 {total}개 중 PS5판 {picked}개 / PC판 {total-picked}개",$"Feedback versions: {picked} PS5 / {total-picked} PC of {total}"):"")+((c?["haptic_off"] as System.Text.Json.Nodes.JsonArray)?.Count is int off&&off>0?Lang.T($" · 꺼짐 {off}개",$" · {off} off"):"")+(adjusted>0?Lang.T($" · 강도 조절 {adjusted}개",$" · {adjusted} adjusted"):"");
   if(!speakerVolume.Focused){int vol=available&&c!["engine_speaker"]?.GetValue<bool>()==true?Math.Clamp(c["engine_speaker_volume"]?.GetValue<int>()??50,0,100):0;if(speakerVolume.Value!=vol)speakerVolume.Value=vol;}speakerLevel.Text=Lang.T("음량 ","Vol. ")+$"{speakerVolume.Value}%";}
  catch(Exception e)when(e is IOException or System.Text.Json.JsonException or InvalidOperationException){speaker.Enabled=speakerVolume.Enabled=versions.Enabled=strength.Enabled=false;}
  finally{loading=false;}
 }
 async void SaveSpeaker()
 {
  if(loading||game==null||busy)return;
  try{string cfg=Path.Combine(Backend.Runtime(game),"config.json");var c=Backend.Read(cfg);int v=speakerVolume.Value;bool on=v>0;
   if(c["engine_speaker"]?.GetValue<bool>()==on&&(!on||c["engine_speaker_volume"]?.GetValue<int>()==v))return;
   c["engine_speaker"]=on;if(on)c["engine_speaker_volume"]=v;Backend.Atomic(cfg,c);
   var s=Backend.State(game);if(s?["worker_running"]?.GetValue<bool>()==true){detail.Text=Lang.T("설정을 적용하려고 출력을 다시 시작합니다.","Restarting the output to apply the setting.");await Task.Run(()=>Backend.Control(game,"restart"));detail.Text=(on?Lang.T($"스피커 음량 {v}%를 적용했습니다.",$"Speaker volume {v}% applied."):Lang.T("스피커 소리를 껐습니다.","Speaker turned off."));}
   else detail.Text=Lang.T("스피커 설정을 저장했습니다. 다음 게임 실행부터 적용됩니다.","Speaker setting saved. It applies from the next game launch.");}
  catch(Exception e){Error(e);}
 }
 void SaveStrength()
 {
  if(loading||game==null||busy)return;
  try{string cfg=Path.Combine(Backend.Runtime(game),"config.json");var c=Backend.Read(cfg);int v=strength.Value;
   if((c["haptic_strength"]?.GetValue<double>()??50)==v)return;
   if(v==50)c.AsObject().Remove("haptic_strength");else c["haptic_strength"]=v;Backend.Atomic(cfg,c);
   detail.Text=Backend.State(game)?["worker_running"]?.GetValue<bool>()==true?Lang.T($"진동 피드백 강도 {v}%를 게임에 바로 적용했습니다.",$"Vibration strength {v}% applied to the game."):Lang.T($"진동 피드백 강도 {v}%를 저장했습니다. 다음 게임부터 적용됩니다.",$"Vibration strength {v}% saved. It applies from the next game.");}
  catch(Exception e){Error(e);}
 }
 async Task Setup(){if(game==null)return;await Work(()=>Backend.Install(game,Report),Lang.T("설치 완료. 이제 게임만 실행하면 됩니다.","Installed. Now just launch the game."));}
 async Task Work(Action action,string complete)
 {
  busy=true;foreach(Control c in new Control[]{install,launch,toggle,folder,language,remove,power,speaker,speakerVolume,versions,strength})c.Enabled=false;progress.Visible=true;status.Text=Lang.T("준비 중","Preparing");detail.Text=Lang.T("게임 자료와 설치 상태를 확인하고 있습니다.","Checking game data and the install state.");
  try{await Task.Run(action);busy=false;RefreshState();detail.Text=complete;}
  catch(UnauthorizedAccessException){busy=false;RefreshState();if(MessageBox.Show(Lang.T("게임 폴더에 쓰기 권한이 필요합니다. 관리자 권한으로 다시 실행할까요?","Write access to the game folder is required. Restart as administrator?"),Title,MessageBoxButtons.YesNo)==DialogResult.Yes){try{var p=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=true,Verb="runas"};if(game!=null){p.ArgumentList.Add("--game");p.ArgumentList.Add(game);}p.ArgumentList.Add("--wait-manager");p.ArgumentList.Add(Environment.ProcessId.ToString());Process.Start(p);Close();}catch(System.ComponentModel.Win32Exception e){if(e.NativeErrorCode!=1223)Error(e);}}}
  catch(Exception e){busy=false;RefreshState();Error(e);}
  finally{busy=false;progress.Visible=false;folder.Enabled=language.Enabled=true;RefreshState();}
 }
 void Report(string text){if(IsDisposed)return;BeginInvoke(()=>{if(busy)detail.Text=text;});}
 void Error(Exception e){try{Backend.Log(e.ToString());}catch{}MessageBox.Show(e.Message+Lang.T("\n\n기록: ","\n\nLog: ")+Backend.LogPath,Title,MessageBoxButtons.OK,MessageBoxIcon.Information);}
 protected override void Dispose(bool disposing){if(disposing){timer.Dispose();tips.Dispose();}base.Dispose(disposing);}
}
