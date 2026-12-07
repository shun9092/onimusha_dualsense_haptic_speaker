using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Text.Json.Nodes;
namespace OnimushaManager;

// Left/right toggle: left = PC (or "끔" when PC has no version), right = PS5.
sealed class ToggleSwitch:Control
{
 bool on;public event EventHandler? Toggled;
 [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)] public string OffText{get;init;}="PC";
 [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)] public bool On{get=>on;set{if(on==value)return;on=value;Invalidate();Toggled?.Invoke(this,EventArgs.Empty);}}
 public ToggleSwitch(){SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint|ControlStyles.SupportsTransparentBackColor,true);Size=new Size(150,28);Cursor=Cursors.Hand;TabStop=true;BackColor=Color.Transparent;}
 protected override void OnClick(EventArgs e){Focus();On=!On;base.OnClick(e);}
 protected override void OnKeyDown(KeyEventArgs e){if(e.KeyCode is Keys.Space or Keys.Enter){On=!On;e.Handled=true;}else if(e.KeyCode==Keys.Left)On=false;else if(e.KeyCode==Keys.Right)On=true;base.OnKeyDown(e);}
 protected override bool IsInputKey(Keys k)=>k is Keys.Left or Keys.Right||base.IsInputKey(k);
 protected override void OnGotFocus(EventArgs e){Invalidate();base.OnGotFocus(e);}protected override void OnLostFocus(EventArgs e){Invalidate();base.OnLostFocus(e);}
 protected override void OnPaint(PaintEventArgs e)
 {
  var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;int h=Height-6,w=h*2,x=(Width-w)/2,y=3;
  Color accent=Color.FromArgb(0,112,209),idle=Color.FromArgb(150,150,150);
  using(var bold=new Font(Font,FontStyle.Bold)){
   TextRenderer.DrawText(g,OffText,on?Font:bold,new Rectangle(0,0,x-4,Height),on?idle:Color.FromArgb(40,40,40),TextFormatFlags.Right|TextFormatFlags.VerticalCenter);
   TextRenderer.DrawText(g,"PS5",on?bold:Font,new Rectangle(x+w+4,0,Width-x-w-4,Height),on?accent:idle,TextFormatFlags.Left|TextFormatFlags.VerticalCenter);}
  using var track=new GraphicsPath();track.AddArc(x,y,h,h,90,180);track.AddArc(x+w-h,y,h,h,270,180);track.CloseFigure();
  using(var b=new SolidBrush(on?accent:Color.FromArgb(205,205,205)))g.FillPath(b,track);
  int k=h-6,kx=on?x+w-h+3:x+3;using(var b=new SolidBrush(Color.White))g.FillEllipse(b,kx,y+3,k,k);
  if(Focused)using(var p=new Pen(accent,1){DashStyle=DashStyle.Dot})g.DrawRectangle(p,0,0,Width-1,Height-1);
 }
}

sealed class VersionWindow:Form
{
 enum Kind{Both,Ps5Only,PcOnly}
 sealed class Item(string key,string category,string defaultName,Kind kind,Panel row,Label nameLabel,Label info,string desc,ToggleSwitch? sw,Label now)
 {
  public string Key=>key;public string Category=>category;public string DefaultName=>defaultName;public Kind Kind=>kind;public bool Shared=>kind==Kind.Both;public Panel Row=>row;public Label NameLabel=>nameLabel;
  public Label Info=>info;public string Desc=>desc;public ToggleSwitch? Switch=>sw;public Label Now=>now;public string Name=>nameLabel.Text;
  public bool Ps5=>sw?.On==true;public int Count,Base;public DateTimeOffset Last;public int Shown=>Math.Max(0,Count-Base);
 }
 readonly List<(Panel Head,string Category,Label Title)> heads=[];readonly HashSet<string> collapsed=[];readonly CheckBox seenOnly=new(){AutoSize=true};readonly Label seenInfo=new(){AutoSize=false,ForeColor=Color.DimGray,TextAlign=ContentAlignment.MiddleLeft};
 readonly System.Windows.Forms.Timer seenTimer=new(){Interval=1500};DateTime seenStamp;static readonly Color SeenColor=Color.FromArgb(196,96,0),FreshBack=Color.FromArgb(255,244,196),OnlyColor=Color.FromArgb(0,95,184),PcOnlyColor=Color.FromArgb(150,90,20);
 readonly string game,runtime;readonly List<Item> items=[];readonly ToolTip tips=new(){AutoPopDelay=15000};readonly Label summary=new(){AutoSize=false},state=new(){AutoSize=false,ForeColor=Color.DimGray};
 readonly Panel list=new(){AutoScroll=true,BorderStyle=BorderStyle.FixedSingle,BackColor=Color.White};
 Process? preview;bool previewReady;readonly System.Collections.Concurrent.ConcurrentQueue<string> pending=new();bool dirty;
 static string T(string ko,string en)=>Lang.T(ko,en);
 public VersionWindow(string game)
 {
  this.game=game;runtime=Backend.Runtime(game);Text=T("햅틱 버전 선택","Haptic versions");Font=new Font("맑은 고딕",10);AutoScaleMode=AutoScaleMode.Dpi;ClientSize=new Size(720,720);MinimumSize=new Size(640,520);StartPosition=FormStartPosition.CenterParent;BackColor=Color.White;ShowInTaskbar=false;
  var title=new Label{Text=T("피드백 버전 선택","Choose the feedback version"),Font=new Font("맑은 고딕",14,FontStyle.Bold),AutoSize=false};title.SetBounds(16,12,688,32);
  var help=new Label{AutoSize=false,ForeColor=Color.FromArgb(70,70,70),Text=T(
   "• PC·PS5 둘 다 있음: 스위치로 선택합니다 (왼쪽 = PC 모드, 오른쪽 = PS5판).\n• PS5에만 / PC에만 있음: 그 버전으로 고정, 항상 적용 (어댑티브 트리거 포함).\n• 분류 제목을 누르면 펼치고 접습니다. 이름을 누르면 이름을 바꿀 수 있습니다.\n▶ 샘플: 두 버전이면 PS5판 → PC 모드 순서로 재생 (게임 종료, USB 연결).",
   "• Both PC and PS5: choose with the switch (left = PC mod, right = PS5).\n• PS5 only / PC only: fixed to that version and always applied (adaptive triggers too).\n• Click a group title to expand or collapse it. Click a name to rename it.\n▶ Try: both-version rows play PS5, then PC (game closed, USB).")};help.SetBounds(16,48,688,100);
  var allPc=new Button{Text=T("전부 PC","All PC")};var allPs5=new Button{Text=T("전부 PS5","All PS5")};allPc.SetBounds(16,154,110,34);allPs5.SetBounds(132,154,110,34);summary.SetBounds(256,160,448,26);
  tips.SetToolTip(allPc,T("PC·PS5 둘 다 있는 피드백을 모두 PC 모드로 바꿉니다.","Sets every both-version feedback to the PC mod."));tips.SetToolTip(allPs5,T("PC·PS5 둘 다 있는 피드백을 모두 PS5판으로 바꿉니다.","Sets every both-version feedback to the PS5 version."));
  var zero=new Button{Text=T("횟수 0으로","Reset counts")};seenOnly.Text=T("게임에서 난 것만 보기","Show only what fired");seenOnly.Location=new Point(18,200);int zx=18+TextRenderer.MeasureText(seenOnly.Text,Font).Width+34;zero.SetBounds(zx,195,114,32);seenInfo.SetBounds(zx+122,196,704-zx-122,30);seenInfo.Font=new Font(Font.FontFamily,9f);
  tips.SetToolTip(zero,T("지금까지 센 횟수를 0으로 보고 다시 셉니다. 같은 기술을 몇 번 쓴 뒤 숫자가 올라간 줄을 찾으면 됩니다.","Treats the counts so far as zero. Use the same move a few times, then look for the rows that went up."));
  tips.SetToolTip(seenOnly,T("게임 중에 실제로 난 피드백만 보여줍니다.","Shows only the feedback that actually fired in the game."));
  list.SetBounds(16,234,688,390);list.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
  state.SetBounds(16,632,430,76);state.Anchor=AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
  var save=new Button{Text=T("저장","Save")};var close=new Button{Text=T("닫기","Close")};save.SetBounds(474,656,110,40);close.SetBounds(594,656,110,40);save.Anchor=close.Anchor=AnchorStyles.Bottom|AnchorStyles.Right;
  Controls.AddRange([title,help,allPc,allPs5,summary,seenOnly,zero,seenInfo,list,state,save,close]);
  seenOnly.CheckedChanged+=(_,_)=>Arrange();zero.Click+=(_,_)=>{foreach(var i in items){i.Base=i.Count;i.Row.BackColor=Color.White;}RefreshSeen(true);seenInfo.Text=T("횟수를 0으로 했습니다. 이제 게임에서 기술을 써 보세요.","Counts reset. Now use a move in the game.");};
  seenTimer.Tick+=(_,_)=>RefreshSeen(false);
  allPc.Click+=(_,_)=>SetAll(null,false);allPs5.Click+=(_,_)=>SetAll(null,true);
  save.Click+=async(_,_)=>await Save();close.Click+=(_,_)=>Close();
  FormClosing+=(_,e)=>{if(dirty&&MessageBox.Show(T("저장하지 않은 선택이 있습니다. 닫을까요?","There are unsaved choices. Close anyway?"),Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)e.Cancel=true;};
  FormClosed+=(_,_)=>{seenTimer.Dispose();StopPreview();};
  Build();UpdateSummary();RefreshSeen(true);Arrange();seenTimer.Start();dirty=false;state.Text=Backend.GameRunning()?T("게임 실행 중에는 샘플 재생을 할 수 없습니다. 선택·저장은 할 수 있습니다.","Samples cannot play while the game is running. You can still choose and save."):"";
 }
 void Build()
 {
  var manifest=Backend.Read(Path.Combine(runtime,"data/ps5_haptics.json"));var waves=manifest["waves"]!.AsObject();
  var config=Backend.Read(Path.Combine(runtime,"config.json"));var chosen=config["haptic_choices"] as JsonObject;var labels=config["haptic_labels"] as JsonObject;
  list.SuspendLayout();
  var rows=new List<(string Key,string Category,string Name,Kind Kind,string Desc,bool Ps5)>();
  foreach(var e in manifest["events"]!.AsArray())
  {
   bool shared=e!["shared"]!.GetValue<bool>();string key=e["event"]!.ToString();var keys=e["waves"]!.AsArray().Select(k=>k!.ToString()).ToList();double sec=keys.Max(k=>waves[k]!["length"]!.GetValue<int>())/96000.0;
   string desc=(shared?T("PC·PS5","PC+PS5"):T("PS5만","PS5 only"))+$" · {sec:0.0}"+T("초"," s")+(keys.Count>1?T($" · {keys.Count}종",$" · ×{keys.Count}"):"");
   rows.Add((key,e["category"]!.ToString(),Lang.Name(e["name"]!.ToString()),shared?Kind.Both:Kind.Ps5Only,desc,chosen?[key]?.ToString()=="ps5"));
  }
  rows.AddRange(PcOnly(config,rows.Select(r=>r.Key).ToHashSet()));
  foreach(var group in rows.GroupBy(r=>(r.Kind,r.Category)).OrderBy(g=>(int)g.Key.Kind))
  {
   var kind=group.Key.Kind;string cat=(kind==Kind.PcOnly?"pc:":"")+group.Key.Category;
   if(kind!=Kind.Both)collapsed.Add(cat);
   var head=new Panel{BackColor=kind==Kind.Both?Color.FromArgb(238,243,250):kind==Kind.Ps5Only?Color.FromArgb(236,246,240):Color.FromArgb(250,243,232),Cursor=Cursors.Hand};head.SetBounds(0,0,656,34);
   string label=(kind==Kind.PcOnly?group.Key.Category:Lang.Category(group.Key.Category))+$"  ({group.Count()})"+(kind==Kind.Ps5Only?T("  · PS5에만 있음 · 항상 적용","  · PS5 only · always on"):kind==Kind.PcOnly?T("  · PC에만 있음 · 항상 적용","  · PC only · always on"):"");
   var title=new Label{Text=label,Tag=label,Font=new Font(Font,FontStyle.Bold),AutoSize=false,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,Cursor=Cursors.Hand};
   head.Controls.Add(title);
   if(kind==Kind.Both){title.SetBounds(8,0,380,34);var gPc=new Button{Text=T("분류 전체 PC","Group: PC"),FlatStyle=FlatStyle.System};var gPs5=new Button{Text=T("분류 전체 PS5","Group: PS5"),FlatStyle=FlatStyle.System};
    gPc.SetBounds(392,3,124,28);gPs5.SetBounds(522,3,124,28);head.Controls.AddRange([gPc,gPs5]);gPc.Click+=(_,_)=>SetAll(cat,false);gPs5.Click+=(_,_)=>SetAll(cat,true);}
   else title.SetBounds(8,0,640,34);
   void Toggle(){if(!collapsed.Remove(cat))collapsed.Add(cat);Arrange();}
   head.Click+=(_,_)=>Toggle();title.Click+=(_,_)=>Toggle();
   list.Controls.Add(head);heads.Add((head,cat,title));
   foreach(var r in group)
   {
    var panel=new Panel{BackColor=Color.White,Visible=false};panel.SetBounds(0,0,656,32);
    string? custom=labels?[r.Key]?.ToString();
    var name=new Label{Text=string.IsNullOrWhiteSpace(custom)?r.Name:custom,AutoSize=false,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,Cursor=Cursors.IBeam};name.SetBounds(16,1,184,30);
    var info=new Label{Text=r.Desc,AutoEllipsis=true,AutoSize=false,ForeColor=r.Kind==Kind.Both?Color.Gray:r.Kind==Kind.Ps5Only?OnlyColor:PcOnlyColor,TextAlign=ContentAlignment.MiddleLeft,Font=new Font(Font.FontFamily,8.5f)};info.SetBounds(200,1,150,30);
    var play=new Button{Text=T("▶ 샘플","▶ Try"),FlatStyle=FlatStyle.System};play.SetBounds(352,2,78,28);
    tips.SetToolTip(play,r.Kind==Kind.Both?T("PS5판 → PC 모드 순서로 한 번씩 재생 (게임 종료, USB 연결)","Plays PS5, then PC (game closed, USB)"):r.Kind==Kind.Ps5Only?T("PS5판을 재생 (PC 모드에는 없음)","Plays the PS5 version (the PC mod has none)"):T("PC 모드를 재생 (PS5판에는 없음)","Plays the PC mod (the PS5 version has none)"));
    var now=new Label{AutoSize=false,TextAlign=ContentAlignment.MiddleCenter,Font=new Font(Font.FontFamily,8.5f,FontStyle.Bold)};now.SetBounds(432,1,84,30);
    ToggleSwitch? sw=null;Control right;
    if(r.Kind==Kind.Both){sw=new ToggleSwitch{OffText="PC",Font=Font};sw.SetBounds(512,2,140,28);sw.On=r.Ps5;sw.Toggled+=(_,_)=>{dirty=true;UpdateSummary();};right=sw;}
    else{bool ps5=r.Kind==Kind.Ps5Only;right=new Label{Text=ps5?T("PS5 · 항상 적용","PS5 · always on"):T("PC · 항상 적용","PC · always on"),AutoSize=false,TextAlign=ContentAlignment.MiddleCenter,ForeColor=ps5?OnlyColor:PcOnlyColor,Font=new Font(Font,FontStyle.Bold)};right.SetBounds(512,1,140,30);
     tips.SetToolTip(right,ps5?T("PS5에만 있는 피드백이라 PS5판으로 고정, 항상 적용됩니다.","PS5-only feedback: fixed to the PS5 version and always applied."):T("PC 모드에만 있는 피드백이라 PC 모드로 고정, 항상 적용됩니다.","PC-only feedback: fixed to the PC mod and always applied."));}
    string key=r.Key;Kind k=r.Kind;play.Click+=(_,_)=>Play(key,k);
    panel.Controls.AddRange([name,info,play,now,right]);list.Controls.Add(panel);
    var item=new Item(r.Key,cat,r.Name,r.Kind,panel,name,info,r.Desc,sw,now);items.Add(item);
    name.Click+=(_,_)=>Rename(item);UpdateTips(item);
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
   ("heal","회복","Heal"),("soul","혼 흡수","Soul absorption"),("pickup","아이템 줍기","Item pickup"),("lock_on","록온","Lock-on"),("power","특수 능력 발동","Power activation"),("finisher","마무리 일격","Finisher"),
   ("ui_select","메뉴 이동","Menu move"),("ui_decide","메뉴 결정","Menu confirm"),("ui_cancel","메뉴 취소","Menu cancel")};
  string basic=T("PC 모드 기본 동작","PC mod basic actions");
  foreach(var e in effects)if(index["Available"]?[e.Id]!=null)yield return (e.Id,basic,T(e.Ko,e.En),Kind.PcOnly,T("PC만","PC only")+Length(index,e.Id),false);
 }
 static string Length(JsonNode index,string route)
 {
  string? sample=index["Variants"]?[route]?.AsArray() is {Count:>0} v?v[0]!.ToString():index["Available"]?[route]?["SampleId"]?.ToString();
  int? len=sample==null?null:index["Waves"]?[sample]?["Length"]?.GetValue<int>();int kinds=index["Variants"]?[route]?.AsArray().Count??1;
  return (len is int l?$" · {l/96000.0:0.0}"+T("초"," s"):"")+(kinds>1?T($" · {kinds}종",$" · ×{kinds}"):"");
 }
 internal void ScrollToEnd(){list.AutoScrollPosition=new Point(0,list.DisplayRectangle.Height);}
 void UpdateTips(Item i)
 {
  tips.SetToolTip(i.NameLabel,(i.Name!=i.DefaultName?T("원래 이름: ","Original name: ")+i.DefaultName+"\n":"")+T("이름을 누르면 바꿀 수 있습니다. 비우면 원래 이름으로 돌아갑니다.","Click the name to rename it. Leave it empty to restore the original name."));
  tips.SetToolTip(i.Info,i.Desc+"\n"+(i.Kind==Kind.Both?T("PC·PS5: 두 버전이 있는 피드백입니다. 스위치로 고릅니다.","PC+PS5: this feedback has both versions; pick one with the switch."):i.Kind==Kind.Ps5Only?T("PS5만: PC 모드에는 없는 피드백이라 PS5판으로 항상 적용됩니다.","PS5 only: the PC mod has no version of this, so the PS5 version is always applied."):T("PC만: PS5판에는 없는 피드백이라 PC 모드로 항상 적용됩니다.","PC only: the PS5 version has none, so the PC mod is always applied."))
   +T("\n길이: 진동 길이 · N종: 상황에 따라 다르게 나오는 진동 수","\nLength: vibration length · N kinds: vibrations that vary with the situation")
   +(i.Shown>0?T($"\n이번 게임에서 {i.Shown}회 발생 · 마지막 ",$"\nFired {i.Shown} times this run · last ")+i.Last.ToLocalTime().ToString("HH:mm:ss"):""));
 }
 void Arrange()
 {
  list.SuspendLayout();int y=4+list.AutoScrollPosition.Y;
  foreach(var (head,cat,title) in heads)
  {
   var rows=items.Where(i=>i.Category==cat).ToList();bool open=!collapsed.Contains(cat)||seenOnly.Checked;bool any=false;int hy=y;y+=38;
   foreach(var i in rows){bool show=open&&(!seenOnly.Checked||i.Shown>0);i.Row.Visible=show;if(show){i.Row.Top=y;y+=32;any=true;}}
   bool visible=!seenOnly.Checked||any;head.Visible=visible;head.Top=hy;title.Text=(open?"▼ ":"▶ ")+title.Tag;
   if(!visible)y=hy;else if(any)y+=6;else y=hy+38;
  }
  list.ResumeLayout();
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
   if(count<i.Count)i.Base=0; // a new game run started
   if(count>i.Count&&!force)fresh.Add(i);
   i.Count=count;if(e!=null&&DateTimeOffset.TryParse(e["last"]?.ToString(),out var last))i.Last=last;
   bool hit=i.Shown>0;i.Info.Text=hit?$"{i.Shown}"+T("회"," times")+$" · {i.Last.ToLocalTime():HH:mm:ss}":i.Desc;
   i.Info.ForeColor=hit?SeenColor:i.Kind==Kind.Both?Color.Gray:i.Kind==Kind.Ps5Only?OnlyColor:PcOnlyColor;i.Info.Font=new Font(Font.FontFamily,8.5f,hit?FontStyle.Bold:FontStyle.Regular);UpdateTips(i);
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
  bool done=false;
  void Finish(bool keep)
  {
   if(done)return;done=true;string text=box.Text.Trim();i.Row.Controls.Remove(box);box.Dispose();if(!keep)return;
   string label=text.Length==0?i.DefaultName:text;if(label==i.Name)return;
   try{string cfg=Path.Combine(runtime,"config.json");var c=Backend.Read(cfg);var map=c["haptic_labels"] as JsonObject??new JsonObject();
    if(label==i.DefaultName)map.Remove(i.Key);else map[i.Key]=label;c["haptic_labels"]=map;Backend.Atomic(cfg,c);
    i.NameLabel.Text=label;UpdateTips(i);state.ForeColor=Color.DimGray;state.Text=T("이름을 저장했습니다: ","Name saved: ")+label;}
   catch(Exception e){Backend.Log(e.ToString());state.Text=T("이름을 저장하지 못했습니다: ","Could not save the name: ")+e.Message;}
  }
  box.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;Finish(true);}else if(e.KeyCode==Keys.Escape){e.SuppressKeyPress=true;Finish(false);}};
  box.LostFocus+=(_,_)=>Finish(true);
 }
 void SetAll(string? category,bool ps5){foreach(var i in items)if(i.Switch!=null&&(category==null||i.Category==category))i.Switch.On=ps5;}
 void UpdateSummary(){int both=items.Count(i=>i.Shared),p=items.Count(i=>i.Ps5);summary.Text=T($"두 버전 {both}개 중 PS5판 {p}개 · 나머지는 PC 모드",$"PS5 for {p} of {both} both-version · rest PC");}
 async Task Save()
 {
  try{
   string cfg=Path.Combine(runtime,"config.json");var c=Backend.Read(cfg);var map=new JsonObject();foreach(var i in items)if(i.Shared)map[i.Key]=i.Ps5?"ps5":"pc";
   c["haptic_choices"]=map;c.AsObject().Remove("haptic_mode");Backend.Atomic(cfg,c);dirty=false;
   var s=Backend.State(game);if(s?["worker_running"]?.GetValue<bool>()==true){state.Text=T("저장했습니다. 적용하려고 햅틱 출력을 다시 시작합니다.","Saved. Restarting the haptic output to apply it.");await Task.Run(()=>Backend.Control(game,"restart"));state.Text=T("저장하고 게임에 적용했습니다.","Saved and applied to the game.");}
   else state.Text=T("저장했습니다. 다음 게임 실행부터 적용됩니다.","Saved. It applies from the next game launch.");
  }catch(Exception e){Backend.Log(e.ToString());MessageBox.Show(e.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Information);}
 }
 void Play(string key,Kind kind)
 {
  if(Backend.GameRunning()){state.Text=T("게임 실행 중에는 샘플 재생을 할 수 없습니다. 게임을 종료한 뒤 눌러주세요.","Samples cannot play while the game is running. Close the game first.");return;}
  string cmd=kind==Kind.Both?$"pair {key}":kind==Kind.Ps5Only?$"play {key} ps5":$"play {key} pc";foreach(var i in items)i.Now.Text="";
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
