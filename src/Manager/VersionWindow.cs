using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Text.Json.Nodes;
namespace OnimushaManager;

// Left/right toggle: left = PC, right = PS5. Single-version rows use it as Off / On (3.24.3).
sealed class ToggleSwitch:Control
{
 bool on;public event EventHandler? Toggled;
 [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)] public string OffText{get;init;}="PC";
 [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)] public string OnText{get;init;}="PS5";
 [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)] public Color Accent{get;init;}=Color.FromArgb(0,112,209);
 [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)] public bool On{get=>on;set{if(on==value)return;on=value;Invalidate();Toggled?.Invoke(this,EventArgs.Empty);}}
 public ToggleSwitch(){SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint|ControlStyles.SupportsTransparentBackColor,true);Size=new Size(150,28);Cursor=Cursors.Hand;TabStop=true;BackColor=Color.Transparent;}
 protected override void OnClick(EventArgs e){Focus();On=!On;base.OnClick(e);}
 protected override void OnKeyDown(KeyEventArgs e){if(e.KeyCode is Keys.Space or Keys.Enter){On=!On;e.Handled=true;}else if(e.KeyCode==Keys.Left)On=false;else if(e.KeyCode==Keys.Right)On=true;base.OnKeyDown(e);}
 protected override bool IsInputKey(Keys k)=>k is Keys.Left or Keys.Right||base.IsInputKey(k);
 protected override void OnGotFocus(EventArgs e){Invalidate();base.OnGotFocus(e);}protected override void OnLostFocus(EventArgs e){Invalidate();base.OnLostFocus(e);}
 protected override void OnPaint(PaintEventArgs e)
 {
  var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;int h=Height-6,w=h*2,x=(Width-w)/2,y=3;
  Color accent=Accent,idle=Color.FromArgb(150,150,150);
  using(var bold=new Font(Font,FontStyle.Bold)){
   TextRenderer.DrawText(g,OffText,on?Font:bold,new Rectangle(0,0,x-4,Height),on?idle:Color.FromArgb(40,40,40),TextFormatFlags.Right|TextFormatFlags.VerticalCenter);
   TextRenderer.DrawText(g,OnText,on?bold:Font,new Rectangle(x+w+4,0,Width-x-w-4,Height),on?accent:idle,TextFormatFlags.Left|TextFormatFlags.VerticalCenter);}
  using var track=new GraphicsPath();track.AddArc(x,y,h,h,90,180);track.AddArc(x+w-h,y,h,h,270,180);track.CloseFigure();
  using(var b=new SolidBrush(on?accent:Color.FromArgb(205,205,205)))g.FillPath(b,track);
  int k=h-6,kx=on?x+w-h+3:x+3;using(var b=new SolidBrush(Color.White))g.FillEllipse(b,kx,y+3,k,k);
  if(Focused)using(var p=new Pen(accent,1){DashStyle=DashStyle.Dot})g.DrawRectangle(p,0,0,Width-1,Height-1);
 }
}

// 3.25.0: light per-row strength bar (hundreds of rows, so no TrackBar). Drag or click to set, wheel ±5, double-click = 50%.
sealed class StrengthBar:Control
{
 int value=50;bool drag;public event EventHandler? Changed;
 [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)] public int Value{get=>value;set{value=Math.Clamp((value+2)/5*5,0,100);if(this.value==value)return;this.value=value;Invalidate();Changed?.Invoke(this,EventArgs.Empty);}}
 public StrengthBar(){SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint|ControlStyles.SupportsTransparentBackColor|ControlStyles.StandardDoubleClick,true);Size=new Size(120,28);Cursor=Cursors.Hand;TabStop=true;BackColor=Color.Transparent;}
 Rectangle Track=>new(4,Height/2-3,Width-50,6);
 void SetFrom(int x){var t=Track;Value=(int)Math.Round((x-t.Left)*100.0/Math.Max(1,t.Width));}
 protected override void OnMouseDown(MouseEventArgs e){Focus();if(e.Button==MouseButtons.Left){drag=true;Capture=true;SetFrom(e.X);}base.OnMouseDown(e);}
 protected override void OnMouseMove(MouseEventArgs e){if(drag)SetFrom(e.X);base.OnMouseMove(e);}
 protected override void OnMouseUp(MouseEventArgs e){drag=false;Capture=false;base.OnMouseUp(e);}
 protected override void OnDoubleClick(EventArgs e){Value=50;base.OnDoubleClick(e);}
 protected override void OnMouseWheel(MouseEventArgs e){if(Focused){Value+=e.Delta>0?5:-5;((HandledMouseEventArgs)e).Handled=true;}base.OnMouseWheel(e);}
 protected override void OnKeyDown(KeyEventArgs e){if(e.KeyCode is Keys.Left or Keys.Down){Value-=5;e.Handled=true;}else if(e.KeyCode is Keys.Right or Keys.Up){Value+=5;e.Handled=true;}else if(e.KeyCode==Keys.Home){Value=50;e.Handled=true;}base.OnKeyDown(e);}
 protected override bool IsInputKey(Keys k)=>k is Keys.Left or Keys.Right or Keys.Up or Keys.Down||base.IsInputKey(k);
 protected override void OnGotFocus(EventArgs e){Invalidate();base.OnGotFocus(e);}protected override void OnLostFocus(EventArgs e){Invalidate();base.OnLostFocus(e);}
 protected override void OnEnabledChanged(EventArgs e){Invalidate();base.OnEnabledChanged(e);}
 protected override void OnPaint(PaintEventArgs e)
 {
  var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;var t=Track;bool changed=value!=50;
  Color accent=!Enabled?Color.FromArgb(190,190,190):changed?Color.FromArgb(196,96,0):Color.FromArgb(0,112,209);
  using(var b=new SolidBrush(Color.FromArgb(222,222,222)))g.FillRectangle(b,t);
  int x=t.Left+t.Width*value/100;using(var b=new SolidBrush(accent))g.FillRectangle(b,t.Left,t.Top,x-t.Left,t.Height);
  int mid=t.Left+t.Width/2;using(var p=new Pen(Color.FromArgb(150,150,150)))g.DrawLine(p,mid,t.Top-4,mid,t.Bottom+3);
  using(var b=new SolidBrush(Color.White))g.FillEllipse(b,x-7,Height/2-7,14,14);using(var p=new Pen(accent,2))g.DrawEllipse(p,x-7,Height/2-7,14,14);
  using(var f=new Font(Font,changed?FontStyle.Bold:FontStyle.Regular))TextRenderer.DrawText(g,$"{value}%",f,new Rectangle(Width-44,0,44,Height),changed?accent:Color.FromArgb(90,90,90),TextFormatFlags.Right|TextFormatFlags.VerticalCenter);
  if(Focused)using(var p=new Pen(accent,1){DashStyle=DashStyle.Dot})g.DrawRectangle(p,0,0,Width-1,Height-1);
 }
}

sealed class VersionWindow:Form
{
 enum Kind{Both,Ps5Only,PcOnly}
 sealed class Item(string key,string category,string defaultName,Kind kind,Panel row,Label nameLabel,Label info,string desc,ToggleSwitch? sw,Label now,StrengthBar gain)
 {
  public string Key=>key;public string Category=>category;public string DefaultName=>defaultName;public Kind Kind=>kind;public bool Shared=>kind==Kind.Both;public Panel Row=>row;public Label NameLabel=>nameLabel;
  public Label Info=>info;public StrengthBar Gain=>gain;public string Desc=>desc;public ToggleSwitch? Switch=>sw;public Label Now=>now;public string Name=>nameLabel.Text;
  public bool Ps5=>kind==Kind.Both&&sw?.On==true;public bool Off=>kind!=Kind.Both&&sw?.On==false;public int Count,Base,Played,PlayedBase;public DateTimeOffset Last;public int Shown=>Math.Max(0,Count-Base);public int PlayedShown=>Math.Max(0,Played-PlayedBase);public JsonObject? Skips,With;public bool Loop,Empty;
 }
 readonly List<(Panel Head,string Category,Label Title)> heads=[];readonly HashSet<string> collapsed=[];readonly CheckBox seenOnly=new(){AutoSize=false};readonly Label seenInfo=new(){AutoSize=false,ForeColor=Color.DimGray,TextAlign=ContentAlignment.MiddleLeft};
 readonly System.Windows.Forms.Timer seenTimer=new(){Interval=1500};DateTime seenStamp;static readonly Color SeenColor=Color.FromArgb(196,96,0),FreshBack=Color.FromArgb(255,244,196),OnlyColor=Color.FromArgb(0,95,184),PcOnlyColor=Color.FromArgb(150,90,20);
 readonly string game,runtime;readonly List<Item> items=[];readonly ToolTip tips=new(){AutoPopDelay=15000};readonly Label summary=new(){AutoSize=false},state=new(){AutoSize=false,ForeColor=Color.DimGray};
 readonly Panel list=new(){AutoScroll=true,BorderStyle=BorderStyle.FixedSingle,BackColor=Color.White},columns=new();bool renaming;
 // Column positions inside a row of width w (name | info | ▶ | now | strength | switch).
 static (int X,int W)[] Cols(int w)=>[(16,184),(214,Math.Max(40,w-720)),(w-492,94),(w-572,66),(w-300,140),(w-145,140),(w-382,64)];
 // 3.25.0: table cells (left edges) shared by the header and every row: feedback | info | sample(+now) | about | strength | version.
 static int[] Cells(int w)=>[0,208,w-500,w-390,w-310,w-150,w];
 static readonly Color GridColor=Color.FromArgb(225,229,236);
 static void DrawCells(Graphics g,int w,int h,bool header)
 {
  using var pen=new Pen(header?Color.FromArgb(200,206,216):GridColor);var c=Cells(w);
  for(int i=1;i<c.Length-1;i++)g.DrawLine(pen,c[i],header?0:4,c[i],header?h:h-4);
  g.DrawLine(pen,0,h-1,w,h-1);if(header){g.DrawLine(pen,0,0,w,0);g.DrawLine(pen,0,0,0,h);g.DrawLine(pen,w-1,0,w-1,h);}
 }
 IEnumerable<string> ColumnTexts()=>[T("피드백","Feedback"),T("정보 · 재생 카운트","Info · play count"),T("샘플","Try"),T("설명","About"),T("피드백 강도","Strength"),T("버전 및 활성화","Version / enabled")];
 int RowWidth=>Math.Max(700,list.ClientSize.Width-2);
 void LayoutColumns()
 {
  var c=Cells(RowWidth);
  for(int n=0;n<columns.Controls.Count;n++)columns.Controls[n].SetBounds(c[n]+2,1,c[n+1]-c[n]-4,columns.Height-2);
  columns.Width=RowWidth+1;columns.Invalidate();
 }
 // Esc closes the window (but cancels a rename first).
 protected override bool ProcessCmdKey(ref Message msg,Keys keyData){if(keyData==Keys.Escape&&!renaming){Close();return true;}return base.ProcessCmdKey(ref msg,keyData);}
 Process? preview;bool previewReady;readonly System.Windows.Forms.Timer applyTimer=new(){Interval=350},liveTimer=new(){Interval=150},ackTimer=new(){Interval=250};DateTime ackSince,ackUntil;string liveId="";int liveSeen;DateTime liveUntil;readonly System.Collections.Concurrent.ConcurrentQueue<string> pending=new();bool dirty;
 static string T(string ko,string en)=>Lang.T(ko,en);
 public VersionWindow(string game)
 {
  this.game=game;runtime=Backend.Runtime(game);Text=T("햅틱 버전·강도","Haptic versions & strength");Font=new Font("맑은 고딕",10);AutoScaleMode=AutoScaleMode.Dpi;ClientSize=new Size(960,780);try{Icon=Icon.ExtractAssociatedIcon(Environment.ProcessPath!);}catch{}MinimumSize=new Size(900,560);StartPosition=FormStartPosition.CenterParent;BackColor=Color.White;ShowInTaskbar=false;
  // 3.25.0: resizable in every direction; everything right of the name column follows the window width.
  const int M=20;var top=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  var title=new Label{Text=T("피드백 버전·강도 선택","Feedback version & strength"),Font=new Font("맑은 고딕",14,FontStyle.Bold),AutoSize=false,UseMnemonic=false,Anchor=top};title.SetBounds(M,12,920,34);
  var help=new Label{AutoSize=false,ForeColor=Color.FromArgb(70,70,70),Anchor=top,Text=T(
   "• PC·PS5 둘 다 있음: 스위치로 버전을 선택합니다 (왼쪽 = PC 모드, 오른쪽 = PS5판).\n• PS5에만 / PC에만 있음: 버전이 하나뿐이라 활성화 여부를 선택합니다 (기본값: 활성화).\n• 피드백 강도: 50%가 기본값입니다. 막대를 끌거나 마우스 휠로 바꾸고, 두 번 누르면 50%로 돌아갑니다.\n• ▶ 샘플: 그 피드백을 컨트롤러로 한 번 들려줍니다 (PS5판 → PC 순서). 게임 중에도 샘플 재생이 가능합니다.\n• 분류 제목을 누르면 펼치고 접습니다. 이름을 누르면 이름을 바꿀 수 있습니다.",
   "• Both PC and PS5: pick the version with the switch (left = PC mod, right = PS5).\n• PS5 only / PC only: one version only, so just switch it on or off (on by default).\n• Strength: 50% is the default. Drag the bar or use the mouse wheel; double-click returns to 50%.\n• ▶ Try: plays that feedback once on the controller (PS5, then PC). Works while the game runs too.\n• Click a group title to expand or collapse it. Click a name to rename it.")};help.SetBounds(M,50,920,124);
  var allPc=new Button{Text=T("전부 PC","All PC")};var allPs5=new Button{Text=T("전부 PS5","All PS5")};var allGain=new Button{Text=T("피드백 강도 초기화","Reset strength")};
  const int BW=192,BG=10;allPc.SetBounds(M,184,BW,34);allPs5.SetBounds(M+BW+BG,184,BW,34);allGain.SetBounds(M+2*(BW+BG),184,BW,34);summary.SetBounds(M+3*(BW+BG)+6,190,920-3*(BW+BG)-6,26);summary.Font=new Font(Font.FontFamily,9.5f);summary.Anchor=top;summary.AutoEllipsis=true;
  tips.SetToolTip(allPc,T("PC·PS5 둘 다 있는 피드백을 모두 PC 모드로 바꿉니다.","Sets every both-version feedback to the PC mod."));tips.SetToolTip(allPs5,T("PC·PS5 둘 다 있는 피드백을 모두 PS5판으로 바꿉니다.","Sets every both-version feedback to the PS5 version."));
  tips.SetToolTip(allGain,T("피드백별 강도를 모두 50%(기본)로 되돌립니다. 메인 창의 전체 강도는 그대로입니다.","Returns every per-feedback strength to 50% (default). The overall strength in the main window stays."));
  var zero=new Button{Text=T("피드백 카운트 초기화","Reset counts")};seenOnly.Text=T("게임 중 재생된 피드백","Fired in game only");seenOnly.Appearance=Appearance.Button;seenOnly.TextAlign=ContentAlignment.MiddleCenter;seenOnly.SetBounds(M,226,BW,34);zero.SetBounds(M+BW+BG,226,BW,34);int zx=M+2*(BW+BG)-130;
  seenInfo.SetBounds(zx+136,228,960-M-zx-136,30);seenInfo.Anchor=top;seenInfo.AutoEllipsis=true;seenInfo.Font=new Font(Font.FontFamily,9f);
  tips.SetToolTip(zero,T("지금까지 센 재생 카운트를 0으로 초기화하고 다시 셉니다. 같은 기술을 몇 번 쓴 뒤 숫자가 올라간 줄을 찾으면 됩니다.","Treats the counts so far as zero. Use the same move a few times, then look for the rows that went up."));
  tips.SetToolTip(seenOnly,T("누르면 게임 중에 실제로 재생된 피드백만 보여줍니다. 다시 누르면 전체를 보여줍니다.","Shows only the feedback that actually fired in the game."));
  columns.SetBounds(M,268,920,30);columns.BackColor=Color.FromArgb(238,241,246);columns.Paint+=(_,e)=>DrawCells(e.Graphics,columns.Width-1,columns.Height,true);
  foreach(var text in ColumnTexts())columns.Controls.Add(new Label{Text=text,AutoSize=false,AutoEllipsis=true,UseMnemonic=false,BackColor=Color.Transparent,ForeColor=Color.FromArgb(45,55,72),Font=new Font(Font.FontFamily,9.5f,FontStyle.Bold),TextAlign=ContentAlignment.MiddleCenter});
  list.SetBounds(M,297,920,385);list.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
  state.SetBounds(M,692,600,76);state.Anchor=AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
  var save=new Button{Text=T("저장","Save")};var close=new Button{Text=T("닫기","Close")};save.SetBounds(960-M-240,712,116,44);close.SetBounds(960-M-116,712,116,44);save.Anchor=close.Anchor=AnchorStyles.Bottom|AnchorStyles.Right;
  Controls.AddRange([title,help,allPc,allPs5,allGain,summary,seenOnly,zero,seenInfo,columns,list,state,save,close]);
  seenOnly.CheckedChanged+=(_,_)=>{seenOnly.Text=seenOnly.Checked?T("전체 피드백 보기","Show all feedback"):T("게임 중 재생된 피드백","Fired in game only");Arrange();};zero.Click+=(_,_)=>{foreach(var i in items){i.Base=i.Count;i.PlayedBase=i.Played;i.Row.BackColor=Color.White;}RefreshSeen(true);seenInfo.Text=T("피드백 카운트를 초기화했습니다. 이제 게임에서 기술을 써 보세요.","Counts reset. Now use a move in the game.");};
  seenTimer.Tick+=(_,_)=>RefreshSeen(false);
  applyTimer.Tick+=(_,_)=>{applyTimer.Stop();ApplyLive();};liveTimer.Tick+=(_,_)=>PollLive();ackTimer.Tick+=(_,_)=>PollAck();
  allPc.Click+=(_,_)=>SetAll(null,false);allPs5.Click+=(_,_)=>SetAll(null,true);allGain.Click+=(_,_)=>{foreach(var i in items)i.Gain.Value=50;};
  save.Click+=async(_,_)=>await Save();close.Click+=(_,_)=>Close();
  list.HorizontalScroll.Maximum=0;list.AutoScroll=false;list.HorizontalScroll.Visible=false;list.HorizontalScroll.Enabled=false;list.AutoScroll=true;list.Resize+=(_,_)=>Arrange();Resize+=(_,_)=>LayoutColumns();
  FormClosing+=(_,e)=>{if(applyTimer.Enabled){applyTimer.Stop();ApplyLive();}if(dirty&&MessageBox.Show(T("저장하지 않은 옵션이 있습니다.\n종료하시겠습니까?","There are unsaved options.\nClose anyway?"),Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)e.Cancel=true;};
  FormClosed+=(_,_)=>{seenTimer.Dispose();applyTimer.Dispose();liveTimer.Dispose();StopPreview();};
  Build();UpdateSummary();RefreshSeen(true);Arrange();seenTimer.Start();dirty=false;LayoutColumns();state.Text=Live()?T("게임 실행 중: 바꾸면 바로 게임에 적용됩니다.","Game running: changes apply to the game at once."):"";
 }
 void Build()
 {
  var manifest=Backend.Read(Path.Combine(runtime,"data/ps5_haptics.json"));var waves=manifest["waves"]!.AsObject();
  var config=Backend.Read(Path.Combine(runtime,"config.json"));var chosen=config["haptic_choices"] as JsonObject;var labels=config["haptic_labels"] as JsonObject;var off=(config["haptic_off"] as JsonArray)?.Select(x=>x?.ToString()??"").ToHashSet()??[];var gains=config["haptic_gains"] as JsonObject;
  list.SuspendLayout();
  var rows=new List<(string Key,string Category,string Name,Kind Kind,string Desc,bool Ps5)>();
  foreach(var e in manifest["events"]!.AsArray())
  {
   bool shared=e!["shared"]!.GetValue<bool>();string key=e["event"]!.ToString();var keys=e["waves"]!.AsArray().Select(k=>k!.ToString()).ToList();double sec=keys.Max(k=>waves[k]!["length"]!.GetValue<int>())/96000.0;
   bool loop=key is "3368859482" or "3119196566",empty=keys.All(k=>EmptyWave(waves[k]!));
   string desc=(shared?T("PC·PS5","PC+PS5"):T("PS5만","PS5 only"))+(empty?T(" · 진동 없음"," · no vibration"):loop?T(" · 지속 반복"," · loops"):$" · {sec:0.0}"+T("초"," s"))+(keys.Count>1?T($" · {keys.Count}종",$" · ×{keys.Count}"):"");
   if(loop)loops.Add(key);if(empty)empties.Add(key);
   rows.Add((key,e["category"]!.ToString(),Lang.Name(e["name"]!.ToString()),shared?Kind.Both:Kind.Ps5Only,desc,chosen?[key]?.ToString()=="ps5"));
  }
  rows.AddRange(PcOnly(config,rows.Select(r=>r.Key).ToHashSet()));
  foreach(var group in rows.GroupBy(r=>(r.Kind,r.Category)).OrderBy(g=>(int)g.Key.Kind))
  {
   var kind=group.Key.Kind;string cat=(kind==Kind.PcOnly?"pc:":"")+group.Key.Category;
   if(kind!=Kind.Both)collapsed.Add(cat);
   var head=new Panel{BackColor=kind==Kind.Both?Color.FromArgb(238,243,250):kind==Kind.Ps5Only?Color.FromArgb(236,246,240):Color.FromArgb(250,243,232),Cursor=Cursors.Hand};head.SetBounds(0,0,656,36);
   string label=(kind==Kind.PcOnly?group.Key.Category:Lang.Category(group.Key.Category))+$"  ({group.Count()})"+(kind==Kind.Ps5Only?T("  · PS5에만 있음","  · PS5 only"):kind==Kind.PcOnly?T("  · PC에만 있음","  · PC only"):"");
   var title=new Label{Text=label,Tag=label,Font=new Font(Font,FontStyle.Bold),AutoSize=false,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,Cursor=Cursors.Hand};
   head.Controls.Add(title);
   if(kind==Kind.Both){title.SetBounds(8,0,380,36);var gPc=new Button{Text=T("분류 전체 PC","Group: PC"),FlatStyle=FlatStyle.System};var gPs5=new Button{Text=T("분류 전체 PS5","Group: PS5"),FlatStyle=FlatStyle.System};
    gPc.SetBounds(392,4,130,28);gPs5.SetBounds(528,4,130,28);head.Controls.AddRange([gPc,gPs5]);gPc.Click+=(_,_)=>SetAll(cat,false);gPs5.Click+=(_,_)=>SetAll(cat,true);}
   else{title.SetBounds(8,0,380,36);var gOn=new Button{Text=T("분류 전체 켬","Group: on"),FlatStyle=FlatStyle.System};var gOff=new Button{Text=T("분류 전체 끔","Group: off"),FlatStyle=FlatStyle.System};
    gOff.SetBounds(392,4,130,28);gOn.SetBounds(528,4,130,28);head.Controls.AddRange([gOff,gOn]);gOn.Click+=(_,_)=>SetAll(cat,true);gOff.Click+=(_,_)=>SetAll(cat,false);}
   void Toggle(){if(!collapsed.Remove(cat))collapsed.Add(cat);Arrange();}
   head.Click+=(_,_)=>Toggle();title.Click+=(_,_)=>Toggle();
   list.Controls.Add(head);heads.Add((head,cat,title));
   foreach(var r in group)
   {
    var panel=new Panel{BackColor=Color.White,Visible=false};panel.SetBounds(0,0,656,34);panel.Paint+=(_,e)=>DrawCells(e.Graphics,panel.Width,panel.Height,false);
    string? custom=labels?[r.Key]?.ToString();
    var name=new Label{Text=string.IsNullOrWhiteSpace(custom)?r.Name:custom,AutoSize=false,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,Cursor=Cursors.IBeam};name.SetBounds(16,2,190,30);
    var info=new Label{Text=r.Desc,AutoEllipsis=true,AutoSize=false,ForeColor=r.Kind==Kind.Both?Color.Gray:r.Kind==Kind.Ps5Only?OnlyColor:PcOnlyColor,TextAlign=ContentAlignment.MiddleLeft,Font=new Font(Font.FontFamily,9f)};info.SetBounds(210,2,150,30);
    var play=new Button{Text=T("▶ 샘플","▶ Try"),FlatStyle=FlatStyle.System};play.SetBounds(352,2,80,30);
    tips.SetToolTip(play,r.Kind==Kind.Both?T("PS5판 → PC 모드 순서로 한 번씩 재생 (USB 연결, 게임 중이면 게임 쪽 출력으로)","Plays PS5, then PC (USB; through the game's output while it runs)"):r.Kind==Kind.Ps5Only?T("PS5판을 재생 (PC 모드에는 없음)","Plays the PS5 version (the PC mod has none)"):T("PC 모드를 재생 (PS5판에는 없음)","Plays the PC mod (the PS5 version has none)"));
    var now=new Label{AutoSize=false,TextAlign=ContentAlignment.MiddleCenter,Font=new Font(Font.FontFamily,9f,FontStyle.Bold)};now.Visible=false;now.BackColor=Color.White;now.TextChanged+=(_,_)=>{now.Visible=now.Text.Length>0;now.BackColor=panel.BackColor;if(now.Visible)now.BringToFront();};now.SetBounds(432,2,70,30);
    var gain=new StrengthBar{Font=new Font(Font.FontFamily,9f)};gain.SetBounds(0,3,150,28);gain.Value=(int)Math.Clamp(gains?[r.Key]?.GetValue<double>()??50,0,100);gain.Changed+=(_,_)=>Changed();
    tips.SetToolTip(gain,T("이 피드백의 강도 (50% = 기본). 끌기·휠로 조절, 두 번 누르면 50%. 전체 강도는 메인 창에서 조절합니다.","Strength of this feedback (50% = default). Drag or wheel; double-click = 50%. The overall strength is in the main window."));
    ToggleSwitch? sw=null;Control right;
    if(r.Kind==Kind.Both){sw=new ToggleSwitch{OffText="PC",Font=Font};sw.SetBounds(512,3,140,28);sw.On=r.Ps5;sw.Toggled+=(_,_)=>Changed();right=sw;}
    else{bool ps5=r.Kind==Kind.Ps5Only;sw=new ToggleSwitch{OffText=T("끔","Off"),OnText=T("켬","On"),Accent=ps5?OnlyColor:PcOnlyColor,Font=Font};sw.SetBounds(512,3,140,28);sw.On=!off.Contains(r.Key);
     sw.Toggled+=(_,_)=>Changed();right=sw;
     tips.SetToolTip(sw,ps5?T("PS5에만 있는 피드백입니다. 켜면 PS5판이 PC 모드 위에 더해지고, 끄면 나지 않습니다.","PS5-only feedback. On: the PS5 version is added on top of the PC mod. Off: it does not play."):T("PC 모드에만 있는 피드백입니다. 켜면 PC 모드로 나고, 끄면 나지 않습니다.","PC-only feedback. On: the PC mod plays it. Off: it does not play."));}
    string key=r.Key;Kind k=r.Kind;play.Click+=(_,_)=>Play(key,k);
    if(key=="sheathe"){play.Enabled=false;gain.Enabled=false;tips.SetToolTip(gain,T("납도는 칼 움직임으로 실시간 생성되어 전체 강도만 적용됩니다.","Sheathing is generated live; only the overall strength applies."));tips.SetToolTip(play,T("납도는 칼집 동작에 맞춰 실시간으로 만들어지는 진동이라 샘플이 없습니다.","Sheathing is generated live from the sword motion, so there is no sample."));}
    var about=new Button{Text=T("설명","About"),FlatStyle=FlatStyle.System};about.SetBounds(0,2,62,30);tips.SetToolTip(about,T("이 피드백이 무엇인지 설명을 봅니다.","Shows what this feedback is."));
    panel.Controls.AddRange([name,info,play,now,gain,right,about]);list.Controls.Add(panel);
    var item=new Item(r.Key,cat,r.Name,r.Kind,panel,name,info,r.Desc,sw,now,gain){Loop=loops.Contains(r.Key),Empty=empties.Contains(r.Key)};items.Add(item);
    name.Click+=(_,_)=>Rename(item);about.Click+=(_,_)=>ShowAbout(item);UpdateTips(item);
   }
  }
  list.ResumeLayout();
 }
 // PC-mod feedback with no PS5 version: sound events of the installed index that the PS5 data does not send to haptics, plus the mod's own effects.
 IEnumerable<(string Key,string Category,string Name,Kind Kind,string Desc,bool Ps5)> PcOnly(JsonNode config,HashSet<string> ps5)
 {
  string? cache=config["original_mod"]?.ToString();string path=cache==null?"":Path.Combine(cache,"data/waves/index.json");
  if(cache==null||!File.Exists(path))yield break;
  JsonNode index;try{index=Backend.Read(path);}catch(Exception e)when(e is IOException or System.Text.Json.JsonException){Backend.Log(e.ToString());yield break;}
  var family=new Dictionary<string,(string Ko,string En)>{["contact"]=("베기 접촉","Slash contact"),["ui"]=("메뉴·UI","Menu / UI"),["attack"]=("공격 휘두르기","Attack swings"),["footsteps"]=("발소리","Footsteps"),
   ["special_motion"]=("특수 동작","Special moves"),["parry"]=("패링·쳐내기","Parry / deflect"),["parry_stop"]=("패링·쳐내기","Parry / deflect"),["parry_release"]=("패링·쳐내기","Parry / deflect"),["deflect"]=("패링·쳐내기","Parry / deflect"),["guard"]=("가드","Guard")};
  var numbers=new Dictionary<string,int>();
  foreach(var (ev,v) in index["Events"]!.AsObject().OrderBy(x=>x.Value?["family"]?.ToString()).ThenBy(x=>uint.Parse(x.Key)))
  {
   if(ps5.Contains(ev)||v==null)continue;string f=v["family"]?.ToString()??"";var c=family.TryGetValue(f,out var n)?n:(Ko:"기타",En:"Other");string cat=T(c.Ko,c.En);
   int no=numbers[cat]=numbers.GetValueOrDefault(cat)+1;string route=v["id"]?.ToString()??"";
   yield return (ev,cat,cat+$" P{no:00}",Kind.PcOnly,T("PC만","PC only")+Length(index,route),false);
  }
  var effects=new (string Id,string Ko,string En)[]{("foot_left","걷기 왼발","Walk, left foot"),("foot_right","걷기 오른발","Walk, right foot"),("run_left","달리기 왼발","Run, left foot"),("run_right","달리기 오른발","Run, right foot"),
   ("attack","공격","Attack"),("hit","적중","Hit"),("damage","피격","Taking damage"),("guard","가드","Guard"),("dodge","회피","Dodge"),("perfect_dodge","완벽 회피","Perfect dodge"),("land","착지","Landing"),
   ("heal","회복","Heal"),("soul","혼 흡수","Soul absorption"),("pickup","아이템 줍기","Item pickup"),("lock_on","록온","Lock-on"),("power","기염 발동 (불꽃)","Kien (sparks)"),("finisher","마무리 일격","Finisher"),
   ("ui_select","메뉴 이동","Menu move"),("ui_decide","메뉴 결정","Menu confirm"),("ui_cancel","메뉴 취소","Menu cancel")};
  string basic=T("PC 모드 기본 동작","PC mod basic actions");
  foreach(var e in effects)if(index["Available"]?[e.Id]!=null)yield return (e.Id,basic,T(e.Ko,e.En),Kind.PcOnly,T("PC만","PC only")+Length(index,e.Id),false);
  if(File.Exists(Path.Combine(runtime,"data/sheathe_routes.json")))yield return ("sheathe",basic,T("납도","Sheathing"),Kind.PcOnly,T("PC만 · 실시간 생성","PC only · live"),false);
 }
 static string Length(JsonNode index,string route)
 {
  string? sample=index["Variants"]?[route]?.AsArray() is {Count:>0} v?v[0]!.ToString():index["Available"]?[route]?["SampleId"]?.ToString();
  int? len=sample==null?null:index["Waves"]?[sample]?["Length"]?.GetValue<int>();int kinds=index["Variants"]?[route]?.AsArray().Count??1;
  return (len is int l?$" · {l/96000.0:0.0}"+T("초"," s"):"")+(kinds>1?T($" · {kinds}종",$" · ×{kinds}"):"");
 }
 readonly HashSet<string> loops=[],empties=[];
 // A PS5 wave whose source is silent (two tiny Kien sounds): PS5 itself gives no vibration there.
 bool EmptyWave(JsonNode w)
 {
  int length=w["length"]!.GetValue<int>();if(length>9600)return false;
  try{var bytes=File.ReadAllBytes(Path.Combine(runtime,"data/ps5",w["hash"]+".wav"));for(int o=56;o+4<=bytes.Length;o+=4)if(Math.Abs(BitConverter.ToSingle(bytes,o))>1e-4f)return false;return true;}
  catch(IOException){return false;}
 }
 internal void ExpandAll(){collapsed.Clear();Arrange();}
 internal void ScrollToEnd(){list.AutoScrollPosition=new Point(0,list.DisplayRectangle.Height);}
 void UpdateTips(Item i)
 {
  tips.SetToolTip(i.NameLabel,(i.Name!=i.DefaultName?T("원래 이름: ","Original name: ")+i.DefaultName+"\n":"")+T("이름을 누르면 바꿀 수 있습니다. 비우면 원래 이름으로 돌아갑니다.","Click the name to rename it. Leave it empty to restore the original name."));
  tips.SetToolTip(i.Info,Details(i));
 }
 string Details(Item i)
 {
  return (i.Desc+"\n"+(i.Kind==Kind.Both?T("PC·PS5: 두 버전이 있는 피드백입니다. 스위치로 선택합니다.","PC+PS5: this feedback has both versions; pick one with the switch."):i.Kind==Kind.Ps5Only?T("PS5만: PC 모드에는 없는 피드백입니다. 스위치로 켜고 끕니다.","PS5 only: the PC mod has no version of this. Switch it on or off."):T("PC만: PS5판에는 없는 피드백입니다. 스위치로 켜고 끕니다.","PC only: the PS5 version has none. Switch it on or off."))
   +T("\n길이: 진동 길이 · N종: 상황에 따라 다르게 나오는 진동 수","\nLength: vibration length · N kinds: vibrations that vary with the situation")
   +(i.Loop?T("\n지속 반복: PS5에서 상태가 이어지는 동안 반복되는 진동입니다. 게임이 멈춤 신호를 보낼 때까지 반복합니다(일시정지 중엔 쉼, 최대 5분).","\nLoops: on PS5 this repeats while the state lasts. It repeats until the game sends its stop signal (silent while paused, 5 min limit)."):"")
   +(i.Empty?T("\n진동 없음: PS5판 원본도 빈 소리라 진동이 나지 않습니다.","\nNo vibration: the PS5 source itself is silent."):"")
   +(i.Shown>0?T($"\n이번 게임에서 {i.Shown}회 발생 · 실제 진동 {i.PlayedShown}회 · 마지막 ",$"\nFired {i.Shown} times this run · vibrated {i.PlayedShown} · last ")+i.Last.ToLocalTime().ToString("HH:mm:ss"):"")
   +(i.Skips is {Count:>0} sk?T("\n진동하지 않은 이유: ","\nWhy it did not vibrate: ")+string.Join(", ",sk.Take(4).Select(x=>Reason(x.Key)+" "+x.Value)):"")
   +(i.With is {Count:>0} w?T("\n같은 순간 함께 난 피드백: ","\nFired together with: ")+string.Join(", ",w.Take(4).Select(x=>NameOf(x.Key)+" "+x.Value)):""));
 }
 void ShowAbout(Item i)
 {
  string text=FeedbackInfo.Describe(i.Key,i.Category,i.Shared,i.Kind==Kind.Ps5Only)+"\n\n"+Details(i)+(i.Gain.Value!=50?T($"\n피드백 강도: {i.Gain.Value}%",$"\nStrength: {i.Gain.Value}%"):"")
   +(i.Name!=i.DefaultName?T("\n원래 이름: ","\nOriginal name: ")+i.DefaultName:"")+(i.Key.All(char.IsDigit)?"\n\n"+FeedbackInfo.HowToFind:"");
  MessageBox.Show(this,text,i.Name,MessageBoxButtons.OK,MessageBoxIcon.Information);
 }
 string NameOf(string key){var i=items.FirstOrDefault(x=>x.Key==key);return i==null?key:i.Name+(i.Kind==Kind.Ps5Only?" (PS5)":i.Kind==Kind.PcOnly?" (PC)":"");}
 void Arrange()
 {
  list.SuspendLayout();int y=4+list.AutoScrollPosition.Y;int w=RowWidth;var c=Cols(w);
  foreach(var (head,cat,title) in heads)
  {
   head.Width=w;title.Width=w-320;if(head.Controls.Count>=3){head.Controls[1].Left=w-230-65;head.Controls[2].Left=w-75-65;}
   var rows=items.Where(i=>i.Category==cat).ToList();bool open=!collapsed.Contains(cat)||seenOnly.Checked;bool any=false;int hy=y;y+=40;
   foreach(var i in rows){bool show=open&&(!seenOnly.Checked||i.Shown>0);i.Row.Visible=show;if(show){i.Row.Top=y;y+=34;any=true;if(i.Row.Width!=w)LayoutRow(i,w,c);}}
   bool visible=!seenOnly.Checked||any;head.Visible=visible;head.Top=hy;title.Text=(open?"▼ ":"▶ ")+title.Tag;
   if(!visible)y=hy;else if(any)y+=6;else y=hy+40;
  }
  list.ResumeLayout();if(RowWidth!=w){Arrange();return;}LayoutColumns();
 }
 static void LayoutRow(Item i,int w,(int X,int W)[] c)
 {
  if(i.Row.Width!=w){i.Row.Width=w;i.Row.Invalidate();}var r=i.Row.Controls;
  r[0].SetBounds(c[0].X,2,c[0].W,30);r[1].SetBounds(c[1].X,2,c[1].W,30);r[2].SetBounds(c[2].X,3,c[2].W,28);r[3].SetBounds(c[3].X,2,c[3].W,30);r[4].SetBounds(c[4].X,3,c[4].W,28);r[5].SetBounds(c[5].X,3,c[5].W,28);r[6].SetBounds(c[6].X,3,c[6].W,28);
 }
 void RefreshSeen(bool force)
 {
  string path=Path.Combine(runtime,"data/feedback_seen.json");bool running=Backend.GameRunning();
  DateTime stamp=File.Exists(path)?File.GetLastWriteTimeUtc(path):DateTime.MinValue;
  if(!force&&stamp==seenStamp)return;seenStamp=stamp;
  JsonObject? events=null;string updated="";
  try{if(stamp!=DateTime.MinValue){var doc=Backend.Read(path);events=doc["events"] as JsonObject;if(DateTimeOffset.TryParse(doc["updated"]?.ToString(),out var u))updated=u.ToLocalTime().ToString("HH:mm:ss");}}catch(IOException){return;}catch(System.Text.Json.JsonException){return;}
  var fresh=new List<Item>();
  foreach(var i in items)
  {
   var e=events?[i.Key];int count=e?["count"]?.GetValue<int>()??0;
   if(count<i.Count){i.Base=0;i.PlayedBase=0;} // a new game run started
   if(count>i.Count&&!force)fresh.Add(i);
   i.Count=count;i.Played=e?["played"]?.GetValue<int>()??0;i.Skips=e?["skips"] as JsonObject;i.With=e?["with"] as JsonObject;if(e!=null&&DateTimeOffset.TryParse(e["last"]?.ToString(),out var last))i.Last=last;
   bool hit=i.Shown>0;bool silentHit=hit&&i.PlayedShown==0&&e?["played"]!=null&&i.Key!="sheathe";
   i.Info.Text=hit?$"{i.Shown}"+T("회"," times")+(e?["played"]!=null&&i.Key!="sheathe"?T($" → 진동 {i.PlayedShown}",$" → {i.PlayedShown} felt"):"")+$" · {i.Last.ToLocalTime():HH:mm}":i.Desc;
   i.Info.ForeColor=silentHit?Color.FromArgb(200,30,30):hit?SeenColor:i.Kind==Kind.Both?Color.Gray:i.Kind==Kind.Ps5Only?OnlyColor:PcOnlyColor;i.Info.Font=new Font(Font.FontFamily,8.5f,hit?FontStyle.Bold:FontStyle.Regular);UpdateTips(i);
  }
  if(fresh.Count>0){foreach(var i in items)i.Row.BackColor=fresh.Contains(i)?FreshBack:Color.White;}
  int total=items.Count(i=>i.Shown>0);
  seenInfo.Text=events==null?T("게임 중에 난 횟수가 표시됩니다 · 이름을 누르면 변경","Counts from the game appear here · click a name to rename")
   :T($"게임에서 난 피드백 {total}종",$"{total} feedbacks fired")+(updated.Length>0?$" · {updated}":"")+(running?T(" · 게임 중"," · in game"):T(" · 지난 게임"," · last run"));
  if(seenOnly.Checked||fresh.Count>0)Arrange();
 }
 void Rename(Item i)
 {
  var box=new TextBox{Text=i.Name,Font=Font};box.SetBounds(i.NameLabel.Left,i.NameLabel.Top+3,i.NameLabel.Width,26);i.Row.Controls.Add(box);box.BringToFront();box.Focus();box.SelectAll();
  bool done=false;renaming=true;
  void Finish(bool keep)
  {
   if(done)return;done=true;renaming=false;string text=box.Text.Trim();i.Row.Controls.Remove(box);box.Dispose();if(!keep)return;
   string label=text.Length==0?i.DefaultName:text;if(label==i.Name)return;
   try{string cfg=Path.Combine(runtime,"config.json");var c=Backend.Read(cfg);var map=c["haptic_labels"] as JsonObject??new JsonObject();
    if(label==i.DefaultName)map.Remove(i.Key);else map[i.Key]=label;c["haptic_labels"]=map;Backend.Atomic(cfg,c);
    i.NameLabel.Text=label;UpdateTips(i);state.ForeColor=Color.DimGray;state.Text=T("이름을 저장했습니다: ","Name saved: ")+label;}
   catch(Exception e){Backend.Log(e.ToString());state.Text=T("이름을 저장하지 못했습니다: ","Could not save the name: ")+e.Message;}
  }
  box.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;Finish(true);}else if(e.KeyCode==Keys.Escape){e.SuppressKeyPress=true;Finish(false);}};
  box.LostFocus+=(_,_)=>Finish(true);
 }
 void SetAll(string? category,bool on){foreach(var i in items)if(i.Switch!=null&&(category==null?i.Shared:i.Category==category))i.Switch.On=on;}
 void UpdateSummary(){int both=items.Count(i=>i.Shared),p=items.Count(i=>i.Ps5);int o=items.Count(i=>i.Off);summary.Text=T($"PS5 선택 {p}/{both}",$"PS5 {p}/{both}")+(o>0?T($" · 비활성화 {o}개",$" · {o} off"):T(" · 모두 활성화"," · all on"))+(items.Count(i=>i.Gain.Value!=50) is int g&&g>0?T($" · 강도 조절 {g}개",$" · {g} adjusted"):"");}
 async Task Save()
 {
  await Task.Yield();
  try{
   applyTimer.Stop();
   if(Live()){ApplyLive();return;}
   WriteConfig();state.Text=T("저장했습니다. 다음 게임 실행부터 적용됩니다.","Saved. It applies from the next game launch.");
  }catch(Exception e){Backend.Log(e.ToString());MessageBox.Show(e.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Information);}
 }
 // 3.24.4 live mode: while the game runs, every switch change is written within 0.35 s and the worker applies it without a restart.
 bool Live(){var s=Backend.State(game);return Backend.GameRunning()&&s?["worker_running"]?.GetValue<bool>()==true;}
 void Changed(){dirty=true;UpdateSummary();if(Live()){applyTimer.Stop();applyTimer.Start();}}
 void WriteConfig()
 {
  string cfg=Path.Combine(runtime,"config.json");var c=Backend.Read(cfg);var map=new JsonObject();foreach(var i in items)if(i.Shared)map[i.Key]=i.Ps5?"ps5":"pc";
  c["haptic_choices"]=map;c.AsObject().Remove("haptic_mode");
  var offList=new JsonArray();foreach(var i in items)if(i.Off)offList.Add(i.Key);if(offList.Count>0)c["haptic_off"]=offList;else c.AsObject().Remove("haptic_off");
  var gainMap=new JsonObject();foreach(var i in items)if(i.Gain.Value!=50)gainMap[i.Key]=i.Gain.Value;if(gainMap.Count>0)c["haptic_gains"]=gainMap;else c.AsObject().Remove("haptic_gains");
  Backend.Atomic(cfg,c);dirty=false;
 }
 void ApplyLive()
 {
  try{ackSince=DateTime.Now.AddSeconds(-1);WriteConfig();ackUntil=DateTime.UtcNow.AddSeconds(5);ackTimer.Start();state.ForeColor=Color.DimGray;state.Text=T("게임에 보내는 중…","Sending to the game…");}
  catch(Exception e){Backend.Log(e.ToString());state.ForeColor=Color.DimGray;state.Text=T("적용하지 못했습니다: ","Could not apply: ")+e.Message;}
 }
 // 3.24.5: the worker writes data/live_applied.json after it reloads the config, so the window can show the game really took it.
 void PollAck()
 {
  try
  {
   string path=Path.Combine(runtime,"data/live_applied.json");
   if(File.Exists(path)&&Backend.Read(path) is JsonNode doc&&DateTimeOffset.TryParse(doc["applied"]?.ToString(),out var at)&&at.LocalDateTime>=ackSince)
   {ackTimer.Stop();state.ForeColor=Color.FromArgb(0,128,64);state.Text=T($"게임이 적용했습니다 ({at.LocalDateTime:HH:mm:ss}) · PS5 {doc["ps5_shared"]} · 꺼짐 {doc["off"]}",$"Applied in the game ({at.LocalDateTime:HH:mm:ss}) · PS5 {doc["ps5_shared"]} · off {doc["off"]}");return;}
  }
  catch(IOException){}catch(System.Text.Json.JsonException){}
  if(DateTime.UtcNow>ackUntil){ackTimer.Stop();state.ForeColor=Color.DimGray;state.Text=T("저장했지만 게임 쪽 확인이 없습니다. 다음 실행부터 적용됩니다.","Saved, but the game did not confirm. It applies from the next launch.");}
 }
 // In-game preview: the running worker owns the controller, so the request goes through a small file it watches.
 void PlayInGame(string cmd)
 {
  liveId=Guid.NewGuid().ToString("N");liveSeen=0;liveUntil=DateTime.UtcNow.AddSeconds(10);
  try{Backend.Atomic(Path.Combine(runtime,"data/preview_request.json"),new JsonObject{["id"]=liveId,["cmd"]=cmd});liveTimer.Start();state.ForeColor=Color.DimGray;state.Text=T("게임에서 샘플을 재생합니다…","Playing the sample in the game…");}
  catch(Exception e){Backend.Log(e.ToString());state.Text=T("샘플 요청을 보내지 못했습니다: ","Could not send the sample request: ")+e.Message;}
 }
 void PollLive()
 {
  if(DateTime.UtcNow>liveUntil){liveTimer.Stop();if(liveSeen==0)state.Text=T("게임 쪽 응답이 없습니다. 햅틱 출력이 켜져 있는지 확인하세요.","No reply from the game side. Check that haptic output is running.");return;}
  try
  {
   string path=Path.Combine(runtime,"data/preview_status.json");if(!File.Exists(path))return;var doc=Backend.Read(path);
   if(doc["id"]?.ToString()!=liveId||doc["lines"] is not JsonArray lines)return;
   for(;liveSeen<lines.Count;liveSeen++){string line=lines[liveSeen]!.ToString();OnPreview(line);if(line.StartsWith("DONE",StringComparison.Ordinal)||line.StartsWith("ERROR",StringComparison.Ordinal)){liveTimer.Stop();break;}}
  }
  catch(IOException){}catch(System.Text.Json.JsonException){}
 }
 static string Reason(string r)=>r switch{
  "cooldown"=>T("너무 빨리 반복됨","repeated too fast"),"higher_priority_active_or_pending"=>T("더 중요한 진동이 재생 중","a more important vibration was playing"),
  "replaced_pending"=>T("같은 순간 다른 진동으로 바뀜","replaced by another vibration at the same moment"),"contact_masks_attack"=>T("적중 진동이 휘두름을 덮음","hit covered the swing"),
  "combat_masks_step"=>T("전투 중 발소리 생략","footstep skipped during combat"),"switch_mismatch"=>T("상황 조건이 다름","situation did not match"),
  "not_parry"=>T("패링 상태가 아님","not in a parry"),"not_deflect"=>T("쳐내기 상태가 아님","not in a deflect"),"ps5_gap_pc_fill"=>T("PS5판에 없는 경우 → PC로 채움","PS5 had none → filled with PC"),
  "mixer_rejected"=>T("같은 진동이 이미 재생 중","the same vibration was already playing"),"expired_waiting_ack" or "expired_loading_sample"=>T("늦게 도착해 버림","arrived too late"),
  "native_bow"=>T("활 사용 중","bow in use"),"not_special_attack"=>T("특수 공격이 아님","not a special attack"),"cut_layer_limit"=>T("겹침 한도","overlap limit"),
  "stagger_wait_for_actual_hit"=>T("실제 적중을 기다림","waiting for the actual hit"),"native_observe_or_defense_owned"=>T("방어 효과가 담당","handled by the defense effect"),
  "finisher_retired_defense"=>T("마무리 일격이 담당","handled by the finisher"),"off"=>T("꺼 둠","switched off"),"ps5_mode_off"=>T("PS5 자료 없음","no PS5 data"),"focus_change"=>T("창 전환(Alt+Tab) 직후라 건너뜀","skipped right after a window switch (Alt+Tab)"),_=>r};
 void Play(string key,Kind kind)
 {
  string cmd=kind==Kind.Both?$"pair {key}":kind==Kind.Ps5Only?$"play {key} ps5":$"play {key} pc";
  // Play at the strength being set: x = this row (50% = 1.0), m = the overall strength (used when the game is closed).
  var row=items.FirstOrDefault(i=>i.Key==key);double master=50;try{master=Backend.Read(Path.Combine(runtime,"config.json"))["haptic_strength"]?.GetValue<double>()??50;}catch(Exception e)when(e is IOException or System.Text.Json.JsonException){}
  cmd+=string.Create(System.Globalization.CultureInfo.InvariantCulture,$" x{(row?.Gain.Value??50)/50.0:0.00} m{master/50.0:0.00}");foreach(var i in items)i.Now.Text="";
  if(Backend.GameRunning())
  {
   if(Live())PlayInGame(cmd);
   else state.Text=T("게임은 실행 중인데 햅틱 출력이 꺼져 있어 샘플을 재생할 수 없습니다.","The game is running but haptic output is off, so samples cannot play.");
   return;
  }
  if(preview==null||preview.HasExited){StartPreview();pending.Enqueue(cmd);state.Text=T("듀얼센스 출력을 여는 중…","Opening the DualSense output…");}
  else if(!previewReady)pending.Enqueue(cmd);
  else Send(cmd);
 }
 static readonly Color Ps5Color=Color.FromArgb(0,112,209),PcColor=Color.FromArgb(214,110,0);
 void StartPreview()
 {
  previewReady=false;pending.Clear();
  var psi=new ProcessStartInfo(Path.Combine(runtime,"bin/OnimushaDualSense.exe"),"haptic-choice-preview"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=System.Text.Encoding.UTF8,WorkingDirectory=Path.Combine(runtime,"bin")};
  try{preview=Process.Start(psi);}catch(Exception e){state.Text=T("샘플 재생 프로그램을 시작하지 못했습니다: ","Could not start the sample player: ")+e.Message;return;}
  preview!.OutputDataReceived+=(_,e)=>{if(e.Data!=null&&!IsDisposed)BeginInvoke(()=>OnPreview(e.Data));};preview.ErrorDataReceived+=(_,_)=>{};
  preview.BeginOutputReadLine();preview.BeginErrorReadLine();
 }
 void OnPreview(string line)
 {
  if(line=="READY"){previewReady=true;while(pending.TryDequeue(out var c))Send(c);return;}
  var p=line.Split(' ',3);if(p[0]=="ERROR"){state.Text=Lang.Worker(line[6..]);return;}
  var item=p.Length>1?items.FirstOrDefault(i=>i.Key==p[1]):null;if(item==null)return;
  bool ps5=p.Length>2&&p[2]=="ps5";string which=ps5?T("PS5판","PS5"):T("PC 모드","PC mod");
  if(p[0]=="PLAY"){item.Now.Text="▶ "+which;item.Now.ForeColor=ps5?Ps5Color:PcColor;state.ForeColor=item.Now.ForeColor;state.Text=$"{item.Name} · {which} "+T("재생 중","playing");}
  else if(p[0]=="NONE"){item.Now.Text=ps5?T("PS5 없음","No PS5"):T("PC판 없음","No PC");item.Now.ForeColor=Color.Gray;}
  else if(p[0]=="DONE"){if(item.Now.Text.StartsWith('▶'))item.Now.Text="";state.ForeColor=Color.DimGray;state.Text=$"{item.Name} · "+T("재생 끝","done");}
 }
 void Send(string cmd){try{preview!.StandardInput.WriteLine(cmd);preview.StandardInput.Flush();}catch(Exception e)when(e is IOException or InvalidOperationException){state.Text=T("샘플 재생 프로그램이 종료되었습니다. 다시 눌러주세요.","The sample player stopped. Press again.");preview=null;}}
 void StopPreview()
 {
  if(preview==null)return;
  try{if(!preview.HasExited){preview.StandardInput.WriteLine("quit");preview.StandardInput.Close();if(!preview.WaitForExit(2000))preview.Kill();}}catch(Exception e)when(e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception){}
  preview.Dispose();preview=null;
 }
}
