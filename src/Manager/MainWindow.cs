using System.Diagnostics;
namespace OnimushaManager;
sealed class MainWindow:Form
{
 public const string Title="귀무자 햅틱";
 readonly Label status=new(){AutoSize=false,Font=new Font("맑은 고딕",16,FontStyle.Bold)},detail=new(){AutoSize=false},path=new(){AutoSize=false,AutoEllipsis=true,ForeColor=Color.DimGray};
 readonly Button install=new(){Text="설치 / 업데이트"},launch=new(){Text="게임 실행"},toggle=new(){Text="햅틱 중지"};
 readonly LinkLabel folder=new(){Text="게임 폴더 선택",AutoSize=true},remove=new(){Text="제거",AutoSize=true};
 readonly ProgressBar progress=new(){Style=ProgressBarStyle.Marquee,Visible=false};
 readonly System.Windows.Forms.Timer timer=new(){Interval=1000};
 string? game;bool busy;readonly bool preview;
 public MainWindow(string? supplied=null,bool preview=false)
 {
  this.preview=preview;Text=Title;Font=new Font("맑은 고딕",10);AutoScaleMode=AutoScaleMode.Dpi;ClientSize=new Size(540,320);MinimumSize=MaximumSize=Size;FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;BackColor=Color.White;
  status.SetBounds(24,24,492,38);detail.SetBounds(24,72,492,66);path.SetBounds(24,145,492,26);folder.Location=new Point(24,178);
  install.SetBounds(24,220,168,42);launch.SetBounds(204,220,144,42);toggle.SetBounds(360,220,156,42);progress.SetBounds(24,202,492,6);remove.Location=new Point(480,286);
  Controls.AddRange([status,detail,path,folder,install,launch,toggle,progress,remove]);
  game=Backend.Discover(supplied);timer.Tick+=(_,_)=>RefreshState();timer.Start();
  install.Click+=async(_,_)=>await Setup();
  launch.Click+=(_,_)=>{try{if(!Backend.Installed(game))throw new InvalidOperationException("먼저 설치를 완료하세요.");Process.Start(new ProcessStartInfo("steam://rungameid/2638890"){UseShellExecute=true});}catch(Exception e){Error(e);}};
  toggle.Click+=async(_,_)=>{if(game==null)return;try{toggle.Enabled=false;var s=Backend.State(game);string command=s?["fault"]?.GetValue<bool>()==true?"restart":s?["manual_stop"]?.GetValue<bool>()==true?"resume":"stop";await Task.Run(()=>Backend.Control(game,command));}catch(Exception e){Error(e);}finally{RefreshState();}};
  folder.LinkClicked+=async(_,_)=>{using var d=new FolderBrowserDialog{Description="OnimushaWotS.exe가 있는 게임 폴더를 선택하세요.",UseDescriptionForTitle=true};if(d.ShowDialog()==DialogResult.OK){if(!Backend.IsGame(d.SelectedPath)){Error(new Exception("OnimushaWotS.exe가 없습니다."));return;}game=d.SelectedPath;RefreshState();if(!Backend.Installed(game))await Setup();}};
  remove.LinkClicked+=async(_,_)=>{if(game==null||MessageBox.Show("자동 실행 모드를 제거하고 백업된 원본을 복원할까요? 음원 캐시는 보존합니다.",Title,MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;await Work(()=>Backend.Uninstall(game),"제거 완료. 원본을 복원했습니다.");};
  FormClosing+=(_,e)=>{if(busy){e.Cancel=true;detail.Text="자료 준비·설치가 끝난 뒤 창을 닫아주세요.";}};
  Shown+=async(_,_)=>{RefreshState();if(!preview&&game!=null&&Backend.NeedsSetup(game)&&!Backend.GameRunning())await Setup();};
  RefreshState();
 }
 void RefreshState()
 {
  if(busy)return;path.Text=game??"게임 폴더를 선택하세요.";var s=game==null?null:Backend.State(game);
  bool installed=Backend.Installed(game),running=s?["worker_running"]?.GetValue<bool>()==true,stopped=s?["manual_stop"]?.GetValue<bool>()==true;
  status.Text=game==null?"게임을 찾지 못했습니다":!installed?"최초 설치 준비":running?"햅틱 동작 중":stopped?"햅틱 중지됨":s?["fault"]?.GetValue<bool>()==true?"출력 확인 필요":"게임 실행 대기";
  detail.Text=!installed?"처음 한 번 필요한 게임 자료를 자동으로 준비합니다.\n정상적인 기존 음원 캐시는 재사용합니다.":running?"자동 실행과 중단 복구가 활성화되어 있습니다.\n이 창을 닫아도 게임의 햅틱은 계속 동작합니다.":stopped?"현재 게임에서는 중지 상태를 유지합니다.\n재개 버튼을 누르면 다시 동작합니다.":"Steam에서 게임을 실행하면 햅틱이 자동으로 시작됩니다.\n이 관리창을 열어둘 필요는 없습니다.";
  install.Enabled=game!=null&&!Backend.GameRunning();launch.Enabled=installed&&!Backend.GameRunning();toggle.Enabled=installed&&s!=null;toggle.Text=stopped?"햅틱 재개":s?["fault"]?.GetValue<bool>()==true?"출력 재시작":"햅틱 중지";remove.Enabled=installed&&!Backend.GameRunning();
 }
 async Task Setup(){if(game==null)return;await Work(()=>Backend.Install(game,Report),"설치 완료. 이제 게임만 실행하면 됩니다.");}
 async Task Work(Action action,string complete)
 {
  busy=true;foreach(Control c in new Control[]{install,launch,toggle,folder,remove})c.Enabled=false;progress.Visible=true;status.Text="준비 중";detail.Text="게임 자료와 설치 상태를 확인하고 있습니다.";
  try{await Task.Run(action);busy=false;RefreshState();detail.Text=complete;}
  catch(UnauthorizedAccessException){busy=false;RefreshState();if(MessageBox.Show("게임 폴더에 쓰기 권한이 필요합니다. 관리자 권한으로 다시 실행할까요?",Title,MessageBoxButtons.YesNo)==DialogResult.Yes){try{var p=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=true,Verb="runas"};if(game!=null){p.ArgumentList.Add("--game");p.ArgumentList.Add(game);}p.ArgumentList.Add("--wait-manager");p.ArgumentList.Add(Environment.ProcessId.ToString());Process.Start(p);Close();}catch(System.ComponentModel.Win32Exception e){if(e.NativeErrorCode!=1223)Error(e);}}}
  catch(Exception e){busy=false;RefreshState();Error(e);}
  finally{busy=false;progress.Visible=false;folder.Enabled=true;RefreshState();}
 }
 void Report(string text){if(IsDisposed)return;BeginInvoke(()=>{if(busy)detail.Text=text;});}
 void Error(Exception e){try{Backend.Log(e.ToString());}catch{}MessageBox.Show(e.Message+"\n\n기록: "+Backend.LogPath,Title,MessageBoxButtons.OK,MessageBoxIcon.Information);}
 protected override void Dispose(bool disposing){if(disposing)timer.Dispose();base.Dispose(disposing);}
}
