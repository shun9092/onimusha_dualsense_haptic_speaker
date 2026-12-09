using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Win32;
namespace OnimushaManager;

static class Backend
{
 internal const string Version="3.26.1";
 internal static string Store=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OnimushaHaptics");
 internal static string LogPath=>Path.Combine(Store,"setup.log");
 static readonly object logLock=new();
 internal static void Log(string s){lock(logLock){Directory.CreateDirectory(Store);File.AppendAllText(LogPath,DateTimeOffset.Now.ToString("o")+" "+s+Environment.NewLine);}}
 internal static string Runtime(string game)=>Path.Combine(game,"reframework/Onimusha-Haptics-Auto");
 internal static bool IsGame(string? p)=>p!=null&&File.Exists(Path.Combine(p,"OnimushaWotS.exe"));
 internal static bool GameRunning(){foreach(var p in Process.GetProcessesByName("OnimushaWotS")){p.Dispose();return true;}return false;}
 internal static bool Installed(string? game)=>game!=null&&File.Exists(Path.Combine(Runtime(game),"automation-install.json"))&&(!Enabled(game)||File.Exists(Path.Combine(game,"reframework/plugins/OnimushaHapticsLoader.dll")));
 internal static bool Enabled(string? game){try{return game==null||Read(Path.Combine(Runtime(game),"automation-install.json"))["enabled"]?.GetValue<bool>()!=false;}catch(Exception e)when(e is IOException or System.Text.Json.JsonException or InvalidOperationException){return true;}}
 internal const string SpeakerPlugin="OnimushaEngineSpeaker.dll";
 internal static string BankDir(string game)=>Path.Combine(game,"natives/stm/sound/wwise");
 internal static string FwConfig(string game)=>Path.Combine(game,"re2_fw_config.txt");
 internal static bool NeedsSetup(string? game){if(!Installed(game))return true;if(!Enabled(game))return false;try{string runtime=Runtime(game!);var record=Read(Path.Combine(runtime,"automation-install.json"));var config=Read(Path.Combine(runtime,"config.json"));return record["version"]?.ToString()!=Version||!File.Exists(Path.Combine(runtime,"bin/OnimushaDualSense.exe"))||!File.Exists(Path.Combine(config["original_mod"]!.ToString(),"data/waves/index.json"));}catch{return true;}}
 internal static void Remember(string game)=>Atomic(Path.Combine(Store,"settings.json"),new JsonObject{["game"]=game});
 internal static string? Discover(string? supplied)
 {
  if(IsGame(supplied))return Path.GetFullPath(supplied!);
  string exeDir=Path.GetDirectoryName(Environment.ProcessPath!)!;
  if(IsGame(exeDir))return exeDir;
  for(var d=new DirectoryInfo(exeDir).Parent;d!=null;d=d.Parent)if(IsGame(d.FullName))return d.FullName;
  try{string? remembered=Read(Path.Combine(Store,"settings.json"))["game"]?.ToString();if(IsGame(remembered))return remembered;}catch(Exception e)when(e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException){}
  var libraries=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  foreach(var r in new[]{(Registry.CurrentUser,@"Software\Valve\Steam","SteamPath"),(Registry.LocalMachine,@"SOFTWARE\WOW6432Node\Valve\Steam","InstallPath")}){try{using var key=r.Item1.OpenSubKey(r.Item2);if(key?.GetValue(r.Item3) is string path)libraries.Add(path);}catch(Exception e)when(e is System.Security.SecurityException or UnauthorizedAccessException){}}
  foreach(string library in libraries.ToArray()){string vdf=Path.Combine(library,"steamapps/libraryfolders.vdf");if(File.Exists(vdf))foreach(Match m in Regex.Matches(File.ReadAllText(vdf),"\"path\"\\s+\"([^\"]+)\""))libraries.Add(m.Groups[1].Value.Replace(@"\\",@"\"));}
  var found=new List<string>();foreach(string library in libraries){string acf=Path.Combine(library,"steamapps/appmanifest_2638890.acf");if(!File.Exists(acf))continue;var m=Regex.Match(File.ReadAllText(acf),"\"installdir\"\\s+\"([^\"]+)\"");string path=Path.Combine(library,"steamapps/common",m.Groups[1].Value);if(m.Success&&IsGame(path))found.Add(path);}
  return found.Distinct(StringComparer.OrdinalIgnoreCase).Count()==1?found.First():null;
 }
 internal static JsonNode Read(string path)=>JsonNode.Parse(File.ReadAllText(path))??throw new InvalidDataException(Lang.T("빈 JSON: ","Empty JSON: ")+path);
 internal static string Hash(string p){using var stream=File.OpenRead(p);return Convert.ToHexStringLower(SHA256.HashData(stream));}
 internal static void Atomic(string p,JsonNode value){Directory.CreateDirectory(Path.GetDirectoryName(p)!);string tmp=p+"."+Guid.NewGuid().ToString("N")+".tmp";File.WriteAllText(tmp,value.ToJsonString(new(){WriteIndented=true}),new UTF8Encoding(false));File.Move(tmp,p,true);}
 internal static string Under(string root,string rel){string p=Path.GetFullPath(Path.Combine(root,rel));if(!p.StartsWith(Path.GetFullPath(root).TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException(Lang.T("잘못된 패키지 경로","Invalid package path"));return p;}
 internal static JsonNode? State(string game)
 {
  try{string p=Path.Combine(game,"reframework/data/onimusha_haptics_status.json");if((DateTime.UtcNow-File.GetLastWriteTimeUtc(p)).TotalSeconds>5)return null;var state=Read(p);if(state["game_pid"]==null||state["game_id"]==null||state["supervisor_session"]==null)return null;using var process=Process.GetProcessById(state["game_pid"]!.GetValue<int>());if(process.HasExited||state["game_id"]!.ToString()!=$"{process.Id}-{process.StartTime.ToUniversalTime().ToFileTimeUtc()}"||!string.Equals(process.MainModule!.FileName,Path.Combine(game,"OnimushaWotS.exe"),StringComparison.OrdinalIgnoreCase))return null;return state;}
  catch(Exception e) when(e is IOException or ArgumentException or System.ComponentModel.Win32Exception or InvalidOperationException or System.Text.Json.JsonException){return null;}
 }
 internal static void Control(string game,string command)
 {
  var s=State(game)??throw new InvalidOperationException(Lang.T("실행 중인 게임의 감시 프로그램을 찾지 못했습니다.","Could not find the supervisor of the running game."));
  Atomic(Path.Combine(game,"reframework/data/onimusha_haptics_request.json"),new JsonObject{["game_id"]=s["game_id"]!.ToString(),["supervisor_session"]=s["supervisor_session"]!.ToString(),["command"]=command,["id"]=Guid.NewGuid().ToString("N")});
  for(int i=0;i<80;i++){Thread.Sleep(100);var n=State(game);if(n==null)continue;if(command=="stop"&&n["manual_stop"]?.GetValue<bool>()==true&&n["worker_running"]?.GetValue<bool>()==false)return;if(command!="stop"&&n["manual_stop"]?.GetValue<bool>()==false&&n["worker_running"]?.GetValue<bool>()==true&&(command!="restart"||n["generation"]!.GetValue<int>()>s["generation"]!.GetValue<int>()))return;}
  throw new IOException(Lang.T("요청을 보냈지만 완료 응답이 없습니다. 잠시 후 상태를 확인하세요.","The request was sent but no completion reply came. Check the status again shortly."));
 }
 internal static string Payload(Action<string> report)
 {
  Directory.CreateDirectory(Store);using var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Payload.zip")??throw new InvalidDataException(Lang.T("내장 설치 자료가 없습니다.","Built-in install data is missing."));
  string hash=Convert.ToHexStringLower(SHA256.HashData(stream));stream.Position=0;string folder=Path.Combine(Store,"packages",hash);
  var zip=new ZipArchive(stream,ZipArchiveMode.Read);Directory.CreateDirectory(folder);
  foreach(var e in zip.Entries){if(e.FullName.EndsWith('/'))continue;string target=Under(folder,e.FullName);Directory.CreateDirectory(Path.GetDirectoryName(target)!);using var input=e.Open();string temp=target+".unpacking";using(var output=File.Create(temp))input.CopyTo(output);File.Move(temp,target,true);}
  VerifyPayload(folder);report(Lang.T("설치 자료 확인 완료","Install data verified"));return folder;
 }
 internal static void VerifyPayload(string folder)
 {foreach(var f in Read(Path.Combine(folder,"payload-manifest.json"))["files"]!.AsArray()){string path=Under(folder,f!["path"]!.ToString());if(Hash(path)!=f["sha256"]!.ToString())throw new InvalidDataException(Lang.T("설치 자료 무결성 오류: ","Install data integrity error: ")+f["path"]);}}
 internal static int Run(string exe,IEnumerable<string> args,Action<string> report)
 {
  var psi=new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=new UTF8Encoding(false),StandardErrorEncoding=new UTF8Encoding(false),WorkingDirectory=Path.GetDirectoryName(exe)!};foreach(string arg in args)psi.ArgumentList.Add(arg);
  using var process=Process.Start(psi)??throw new IOException(Lang.T("준비 프로그램 실행 실패","Failed to start the setup program"));
  void line(string? s){if(s==null)return;Log(s);if(s.StartsWith("STEP:"))report(Lang.Step(s[5..].Trim()));}
  process.OutputDataReceived+=(_,e)=>line(e.Data);process.ErrorDataReceived+=(_,e)=>line(e.Data);process.BeginOutputReadLine();process.BeginErrorReadLine();process.WaitForExit();return process.ExitCode;
 }
 static void Closed(){if(GameRunning())throw new InvalidOperationException(Lang.T("게임을 정상 종료한 뒤 설치·업데이트·제거하세요.","Close the game normally before installing, updating or uninstalling."));using var m=new Mutex(false,@"Local\OnimushaDualSenseBridge",out bool free);if(!free)throw new InvalidOperationException(Lang.T("기존 햅틱 출력 프로그램을 먼저 종료하세요.","Close the running haptic output program first."));}
 internal static string PrepareAssets(string game,string package,Action<string> report)
 {
  string worker=Path.Combine(package,"bin/OnimushaDualSense.exe"),runtime=Runtime(game),owned=Path.Combine(game,"reframework/Onimusha-Haptics-Assets");
  if(Run(worker,["assets-game-check","--game",game],report)!=0)throw new InvalidDataException(Lang.T("게임 자료 버전을 확인하지 못했습니다. 설치 기록에서 인터넷 연결·지원 버전을 확인하세요.","Could not verify the game data version. Check the internet connection and supported version in the setup log."));
  var candidates=new List<string>{owned};string config=Path.Combine(runtime,"config.json");
  if(File.Exists(config))try{string? old=Read(config)["original_mod"]?.ToString();if(old!=null)candidates.Add(old);}catch(System.Text.Json.JsonException){}
  string rf=Path.Combine(game,"reframework");if(Directory.Exists(rf))candidates.AddRange(Directory.GetDirectories(rf,"Onimusha-DualSense*"));
  foreach(string candidate in candidates.Distinct(StringComparer.OrdinalIgnoreCase)){
   if(!File.Exists(Path.Combine(candidate,"data/waves/index.json")))continue;
   report(Lang.T("기존 음원 캐시 검사 중…","Checking the existing sound cache…"));if(Run(worker,["assets-verify","--root",candidate],report)==0){Log("Reused verified cache: "+candidate);return candidate;}
  }
  string pending=owned+".pending-"+Guid.NewGuid().ToString("N");report(Lang.T("처음 실행에 필요한 자료를 준비합니다. 시간이 걸릴 수 있습니다.","Preparing the data needed for the first run. This can take a while."));
  if(Run(worker,["assets-prepare","--game",game,"--root",pending],report)!=0)throw new InvalidDataException(Lang.T("게임 자료 준비에 실패했습니다. 지원 게임 버전·인터넷 연결·남은 공간을 확인하세요. 다음 실행에서 다시 설치할 수 있습니다.","Preparing game data failed. Check the supported game version, internet connection and free space. You can install again next time."));
  if(Directory.Exists(owned))Directory.Move(owned,owned+".previous-"+Guid.NewGuid().ToString("N"));Directory.Move(pending,owned);return owned;
 }
 internal static void Install(string game,Action<string> report)
 {
  Closed();if(!IsGame(game))throw new InvalidDataException(Lang.T("OnimushaWotS.exe가 없습니다.","OnimushaWotS.exe was not found."));if(!File.Exists(Path.Combine(game,"dinput8.dll")))throw new InvalidDataException(Lang.T("먼저 게임에 호환되는 REFramework를 설치하세요.","Install a REFramework build compatible with the game first."));
  Directory.CreateDirectory(Path.Combine(game,"reframework"));string writeTest=Path.Combine(game,"reframework",".haptics-write-"+Guid.NewGuid().ToString("N"));File.WriteAllText(writeTest,"");File.Delete(writeTest);
  string package=Payload(report);string cache=PrepareAssets(game,package,report);
  string native=cache;
  if(!NativeReady(native)){
   native=Path.Combine(game,"reframework/Onimusha-Haptics-Assets");
   if(!NativeReady(native)&&Run(Path.Combine(package,"bin/OnimushaDualSense.exe"),["assets-native-prepare","--game",game,"--root",native],report)!=0)throw new InvalidDataException(Lang.T("추가 햅틱 자료 준비에 실패했습니다.","Preparing extra haptic data failed."));
   if(!NativeReady(native))throw new InvalidDataException(Lang.T("추가 햅틱 자료 검사에 실패했습니다.","Checking extra haptic data failed."));
  }
  string speaker=Path.Combine(game,"reframework/Onimusha-Haptics-Assets");
  if(!SpeakerReady(speaker)&&Run(Path.Combine(package,"bin/OnimushaDualSense.exe"),["assets-speaker-prepare","--game",game,"--root",speaker],report)!=0)throw new InvalidDataException(Lang.T("듀얼센스 스피커 자료 준비에 실패했습니다.","Preparing DualSense speaker data failed."));
  if(!SpeakerReady(speaker))throw new InvalidDataException(Lang.T("듀얼센스 스피커 자료 검사에 실패했습니다.","Checking DualSense speaker data failed."));
  // 3.24.0 PS5 haptic version: optional. On failure the install continues with PC mode only.
  string ps5spec=Path.Combine(package,"bin/ps5_haptics_spec.json");
  if(File.Exists(ps5spec)&&!Ps5Ready(speaker,ps5spec)){if(Run(Path.Combine(package,"bin/OnimushaDualSense.exe"),["assets-ps5-prepare","--game",game,"--root",speaker],report)!=0||!Ps5Ready(speaker,ps5spec))Log("PS5 haptic waves not prepared; PC mode only.");}
  Closed();InstallReady(game,package,cache,report,native,speaker,speaker);Remember(game);
  // Only our generated intermediates are removed. PCM playback files stay unchanged.
  string owned=Path.Combine(game,"reframework/Onimusha-Haptics-Assets");
  foreach(string rel in new[]{"data/sources","data/tools"})try{DeleteOwnedTree(owned,rel);}catch(Exception e){Log("Optional intermediate cleanup skipped: "+e.Message);}
  try{foreach(string d in Directory.GetDirectories(Path.Combine(Store,"packages")))DeleteOwnedTree(Path.Combine(Store,"packages"),Path.GetFileName(d));}catch(Exception e){Log("Optional setup cleanup skipped: "+e.Message);}
 }
 internal static bool NativeReady(string root)
 {
  try{
   var m=Read(Path.Combine(root,"data/native_haptics.json"));if(m["bank_sha256"]?.ToString()!="69e3807cba8cedeafbd8ca3773e4c3b0fa3cd70255e952bf8a28f9bbe06b59d5"||m["events"]?.AsArray().Count!=5)return false;
   foreach(var row in m["events"]!.AsArray()){
    string hash=row!["wave_hash"]!.ToString();if(hash.Length!=64||!hash.All(Uri.IsHexDigit))return false;
    using var stream=File.OpenRead(Path.Combine(root,"data/native",hash+".wav"));if(stream.Length!=56L+row["length"]!.GetValue<int>()*4L)return false;stream.Position=56;
    if(Convert.ToHexStringLower(SHA256.HashData(stream))!=hash)return false;
   }return true;
  }catch(Exception e)when(e is IOException or System.Text.Json.JsonException or InvalidOperationException){return false;}
 }
 internal static long DeleteOwnedTree(string owner,string relative)
 {
  string target=Under(owner,relative);if(!Directory.Exists(target))return 0;
  for(var p=new DirectoryInfo(target);p!=null;p=p.Parent){if((p.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("Cleanup refuses linked directories");if(p.FullName.Equals(Path.GetFullPath(owner),StringComparison.OrdinalIgnoreCase))break;}
  long removed=0;
  foreach(string entry in Directory.GetFileSystemEntries(target)){
   var attr=File.GetAttributes(entry);if((attr&FileAttributes.ReparsePoint)!=0)throw new IOException("Cleanup refuses links");
   if((attr&FileAttributes.Directory)!=0)removed+=DeleteOwnedTree(owner,Path.GetRelativePath(owner,entry));else{removed+=new FileInfo(entry).Length;File.Delete(entry);}
  }
  Directory.Delete(target);return removed;
 }
 internal static void InstallReady(string game,string package,string cache,Action<string> report,string? nativeRoot=null,string? speakerRoot=null,string? ps5Root=null)
 {
  string runtime=Runtime(game);Directory.CreateDirectory(runtime);Directory.CreateDirectory(Path.Combine(game,"reframework/data"));string recordPath=Path.Combine(runtime,"automation-install.json");var previous=File.Exists(recordPath)?Read(recordPath):null;
  var baseline=Read(Path.Combine(package,"native/installed-baselines.json"));var resources=new List<(string Source,string Target)>();
  foreach(string leaf in new[]{"onimusha_direction_probe.lua","onimusha_dualsense_bridge.lua","onimusha_haptics_automation.lua"})resources.Add((Path.Combine(package,"probe",leaf),Path.Combine(game,"reframework/autorun",leaf)));
  resources.Add((Path.Combine(package,"native/OnimushaHapticsLoader.dll"),Path.Combine(game,"reframework/plugins/OnimushaHapticsLoader.dll")));
  bool withSpeaker=speakerRoot!=null&&File.Exists(Path.Combine(package,"native",SpeakerPlugin));
  if(withSpeaker)resources.Add((Path.Combine(package,"native",SpeakerPlugin),Path.Combine(game,"reframework/plugins",SpeakerPlugin)));
  var banks=new List<(string Source,string Target,string Sha)>();
  if(withSpeaker)foreach(var b in Read(Path.Combine(speakerRoot!,"data/speaker_banks.json"))["banks"]!.AsArray()){string name=Path.GetFileName(b!["name"]!.ToString());banks.Add((Path.Combine(speakerRoot!,"data/speaker_banks",name),Under(BankDir(game),name),b["sha256"]!.ToString()));}
  foreach(var b in banks)if(File.Exists(b.Target)&&!Hash(b.Target).Equals(b.Sha,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException(Lang.T("같은 이름의 다른 사운드 파일은 덮어쓰지 않습니다: ","A different sound file with the same name is not overwritten: ")+b.Target);
  foreach(var r in resources)if(File.Exists(r.Target)){
   string actual=Hash(r.Target);var old=previous?["resources"]?.AsArray().FirstOrDefault(x=>x?["target"]?.ToString().Equals(r.Target,StringComparison.OrdinalIgnoreCase)==true);
   if(actual!=Hash(r.Source)&&!string.Equals(actual,baseline[Path.GetFileName(r.Target)]?.ToString(),StringComparison.OrdinalIgnoreCase)&&!string.Equals(actual,old?["sha256"]?.ToString(),StringComparison.OrdinalIgnoreCase))throw new InvalidDataException(Lang.T("다른 버전에서 수정된 파일은 덮어쓰지 않습니다: ","A file modified by another version is not overwritten: ")+r.Target);
  }
  string rollback=Path.Combine(runtime,"setup-rollback-"+Guid.NewGuid().ToString("N"));var changes=new List<(string Target,string? Backup)>();
  void Put(string source,string target){if(File.Exists(target)&&Hash(source)==Hash(target))return;Directory.CreateDirectory(Path.GetDirectoryName(target)!);string? backup=null;if(File.Exists(target)){Directory.CreateDirectory(rollback);backup=Path.Combine(rollback,changes.Count.ToString());File.Copy(target,backup);}changes.Add((target,backup));File.Copy(source,target,true);}
  var config=Read(Path.Combine(package,"config.json"));string cfg=Path.Combine(runtime,"config.json");if(File.Exists(cfg))foreach(var item in Read(cfg).AsObject())config[item.Key]=item.Value?.DeepClone();config["game"]=game;config["auto_launch_game"]=false;config["original_mod"]=cache;bool hadSpeaker=(previous?["speaker_banks"]?.AsArray().Count??0)>0;if(withSpeaker&&!hadSpeaker)config["engine_speaker"]=true;else config["engine_speaker"]??=withSpeaker;config["engine_speaker_volume"]??=50;if(!withSpeaker)config["engine_speaker"]=false;
  string stagedCfg=Path.Combine(package,"manager-config.tmp.json");Atomic(stagedCfg,config);
  try{
   report(Lang.T("설치 중… 기존 설정과 원본 백업을 보존합니다.","Installing… existing settings and original backups are kept."));
   foreach(var file in Read(Path.Combine(package,"payload-manifest.json"))["files"]!.AsArray()){
    string rel=file!["path"]!.ToString();if(rel.StartsWith("bin/")||rel.StartsWith("data/")||rel.StartsWith("native/")||rel.StartsWith("probe/")||rel=="LICENSE"||rel=="THIRD_PARTY_NOTICES.txt")Put(Under(package,rel),Under(runtime,rel));
   }
   Put(Path.Combine(package,"payload-manifest.json"),Path.Combine(runtime,"payload-manifest.json"));
   // Freshly extracted triggers and authored media take precedence over bundled defaults.
   Put(Path.Combine(cache,"data/trigger_profiles.json"),Path.Combine(runtime,"data/trigger_profiles.json"));
   string native=nativeRoot??cache;
   if(File.Exists(Path.Combine(native,"data/native_haptics.json"))){Put(Path.Combine(native,"data/native_haptics.json"),Path.Combine(runtime,"data/native_haptics.json"));foreach(string f in Directory.GetFiles(Path.Combine(native,"data/native"),"*.wav"))Put(f,Path.Combine(runtime,"data/native",Path.GetFileName(f)));}
   Put(stagedCfg,cfg);var rows=new JsonArray();
   foreach(var r in resources){
    var old=previous?["resources"]?.AsArray().FirstOrDefault(x=>x?["target"]?.ToString().Equals(r.Target,StringComparison.OrdinalIgnoreCase)==true);
    bool original=old?["original_existed"]?.GetValue<bool>()??(File.Exists(r.Target)&&!(Path.GetFileName(r.Target)==SpeakerPlugin&&Hash(r.Target)==Hash(r.Source)));string backup=Path.Combine(runtime,"backup",Path.GetFileName(r.Target));
    if(original&&!File.Exists(backup)){Directory.CreateDirectory(Path.GetDirectoryName(backup)!);File.Copy(r.Target,backup);}
    Put(r.Source,r.Target);rows.Add(new JsonObject{["target"]=r.Target,["backup"]=backup,["original_existed"]=original,["sha256"]=Hash(r.Target)});
   }
   if(withSpeaker)Put(Path.Combine(speakerRoot!,"data/speaker_banks.json"),Path.Combine(runtime,"data/speaker_banks.json"));
   string ps5spec=Path.Combine(package,"bin/ps5_haptics_spec.json");
   if(ps5Root!=null&&File.Exists(ps5spec)&&Ps5Ready(ps5Root,ps5spec)&&!Path.GetFullPath(ps5Root).Equals(Path.GetFullPath(runtime),StringComparison.OrdinalIgnoreCase)){
    foreach(string f in Directory.GetFiles(Path.Combine(ps5Root,"data/ps5"),"*.wav"))Put(f,Path.Combine(runtime,"data/ps5",Path.GetFileName(f)));
    Put(Path.Combine(ps5Root,"data/ps5_haptics.json"),Path.Combine(runtime,"data/ps5_haptics.json"));}
   var bankRows=new JsonArray();
   foreach(var b in banks){string keep=Under(runtime,"data/speaker_banks/"+Path.GetFileName(b.Target));Put(b.Source,keep);Put(keep,b.Target);if(!Hash(b.Target).Equals(b.Sha,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException(Lang.T("스피커 자료 복사 검사 실패","Speaker data copy check failed"));bankRows.Add(new JsonObject{["target"]=b.Target,["sha256"]=b.Sha});}
   string? loose=previous?["loose_file_loader_previous"]?.ToString();
   if(banks.Count>0){string fw=FwConfig(game);string? before=File.Exists(fw)?File.ReadAllText(fw):null;var found=before==null?null:LooseLine.Match(before);loose??=before==null?"no_file":found!.Success?found.Groups[1].Value:"missing";string after=SetLoose(before,true);if(after!=before){string staged=Path.Combine(package,"manager-fw.tmp.txt");File.WriteAllText(staged,after,new UTF8Encoding(false));Put(staged,fw);}}
   string ini=Path.Combine(game,"reframework/plugins/OnimushaHapticsLoader.ini"),stagedIni=Path.Combine(package,"manager-loader.tmp.ini");
   File.WriteAllText(stagedIni,"[OnimushaHaptics]\r\nRuntime="+runtime+"\r\nDotnet="+Path.Combine(runtime,"bin/OnimushaDualSense.exe")+"\r\nHostMode=apphost\r\nDisabled=0\r\n",Encoding.Unicode);Put(stagedIni,ini);
   string rec=Path.Combine(package,"manager-record.tmp.json");Atomic(rec,new JsonObject{["version"]=Version,["game"]=game,["runtime"]=runtime,["ini"]=ini,["resources"]=rows,["installed_at"]=DateTimeOffset.UtcNow.ToString("o"),["asset_cache"]=cache,["enabled"]=true,["speaker_banks"]=bankRows,["loose_file_loader_previous"]=loose});Put(rec,recordPath);Log("Installation committed: "+game);
  }catch{foreach(var c in changes.AsEnumerable().Reverse()){if(c.Backup!=null)File.Copy(c.Backup,c.Target,true);else if(File.Exists(c.Target))File.Delete(c.Target);}throw;}
  // Rollback files are only our own transaction backups; keep failures for diagnostics.
  if(Directory.Exists(rollback))foreach(string f in Directory.GetFiles(rollback))File.Delete(f);
  if(Directory.Exists(rollback))Directory.Delete(rollback);
 }
 internal static void Uninstall(string game)=>Remove(game,false);
 internal static void Disable(string game)=>Remove(game,true);
 internal static void Enable(string game,Action<string> report)
 {
  Closed();string runtime=Runtime(game);var record=Read(Path.Combine(runtime,"automation-install.json"));if(record["enabled"]?.GetValue<bool>()!=false)return;
  string cache=record["asset_cache"]!.ToString();bool speaker=SpeakerReady(runtime);
  InstallReady(game,runtime,cache,report,Directory.Exists(Path.Combine(runtime,"data/native"))?runtime:cache,speaker?runtime:null,runtime);foreach(string f in Directory.GetFiles(runtime,"manager-*.tmp.*"))File.Delete(f);
 }
 static readonly Regex LooseLine=new(@"(?m)^LooseFileLoader_Enabled=(true|false)[ \t]*(?=\r?$)");
 internal static string SetLoose(string? text,bool on)
 {
  string line="LooseFileLoader_Enabled="+(on?"true":"false");
  if(text==null)return line+"\n";
  var r=new Regex(@"(?m)^LooseFileLoader_Enabled=(true|false)[ \t]*(?=\r?$)");
  return r.IsMatch(text)?r.Replace(text,line,1):text+(text.Length==0||text.EndsWith('\n')?"":"\n")+line+"\n";
 }
 // PS5 waves match the bundled spec and every registered wave file has its exact size.
 internal static bool Ps5Ready(string root,string spec)
 {
  try{var m=Read(Path.Combine(root,"data/ps5_haptics.json"));if(m["spec_sha256"]?.ToString()!=Hash(spec).ToLowerInvariant())return false;var w=m["waves"]!.AsObject();if(w.Count==0)return false;
   foreach(var x in w){var f=new FileInfo(Path.Combine(root,"data/ps5",x.Value!["hash"]!.ToString()+".wav"));if(!f.Exists||f.Length!=56L+x.Value["length"]!.GetValue<int>()*4L)return false;}return true;}
  catch(Exception e)when(e is IOException or System.Text.Json.JsonException or InvalidOperationException or NullReferenceException){return false;}
 }
 // Shared (both-version) events from the installed manifest; PS5-only events are always applied and not counted as a choice.
 static (string Path,DateTime Stamp,HashSet<string> Ids) sharedCache=("",default,[]);
 internal static HashSet<string> Ps5Shared(string game)
 {
  string p=Path.Combine(Runtime(game),"data/ps5_haptics.json");DateTime t=File.GetLastWriteTimeUtc(p);
  if(sharedCache.Path!=p||sharedCache.Stamp!=t)sharedCache=(p,t,Read(p)["events"]!.AsArray().Where(e=>e!["shared"]!.GetValue<bool>()).Select(e=>e!["event"]!.ToString()).ToHashSet());
  return sharedCache.Ids;
 }
 internal static int Ps5Picked(string game,JsonNode config){var shared=Ps5Shared(game);return (config["haptic_choices"] as JsonObject)?.Count(x=>x.Value?.ToString()=="ps5"&&shared.Contains(x.Key))??0;}
 internal static bool Ps5Available(string game){string r=Runtime(game);return Ps5Ready(r,Path.Combine(r,"bin/ps5_haptics_spec.json"));}
 internal static bool SpeakerReady(string root)
 {
  try{var rows=Read(Path.Combine(root,"data/speaker_banks.json"))["banks"]!.AsArray();if(rows.Count==0)return false;foreach(var r in rows)if(Hash(Path.Combine(root,"data/speaker_banks",Path.GetFileName(r!["name"]!.ToString())))!=r["sha256"]!.ToString())return false;return true;}
  catch(Exception e)when(e is IOException or System.Text.Json.JsonException or InvalidOperationException or NullReferenceException){return false;}
 }
 // Data files written by each installed component; kept when that component's original (non-ours) file is present.
 static readonly (string Owner,string[] Files)[] DataOwners=[
  ("reframework/autorun/onimusha_direction_probe.lua",["onimusha_direction_probe.json","onimusha_direction_probe_control.json","onimusha_parry_pose.json","onimusha_parry_research.json"]),
  ("reframework/autorun/onimusha_dualsense_bridge.lua",["onimusha_dualsense_bridge.json","onimusha_dualsense_control.json","onimusha_dualsense_routes.json"]),
  ("reframework/autorun/onimusha_haptics_automation.lua",["onimusha_haptics_request.json","onimusha_haptics_status.json"]),
  ("reframework/plugins/OnimushaHapticsLoader.dll",["onimusha_haptics_loader_status.json"]),
  ("reframework/plugins/"+SpeakerPlugin,["onimusha_engine_speaker_status.json"])];
 internal static bool HasLeftovers(string? game)=>game!=null&&(Directory.Exists(Runtime(game))||Directory.Exists(Path.Combine(game,"reframework/Onimusha-Haptics-Assets"))||File.Exists(Path.Combine(game,"reframework/plugins/OnimushaHapticsLoader.ini")));
 static void Remove(string game,bool keep)
 {
  Closed();string runtime=Runtime(game),recordPath=Path.Combine(runtime,"automation-install.json");var record=File.Exists(recordPath)?Read(recordPath):null;
  if(record==null){if(keep)throw new InvalidOperationException(Lang.T("설치 기록이 없습니다.","No install record found."));Purge(game);return;}
  if(record["enabled"]?.GetValue<bool>()!=false)Restore(game,runtime,record);
  if(keep){record["enabled"]=false;Atomic(recordPath,record);Log("Turned off; files restored, runtime kept: "+game);return;}
  Purge(game);
 }
 // Full uninstall: after originals are restored, delete everything this program created and nothing else.
 static void Purge(string game)
 {
  string rf=Path.Combine(game,"reframework");
  string ini=Path.Combine(rf,"plugins/OnimushaHapticsLoader.ini");
  if(File.Exists(ini)&&File.ReadAllText(ini).TrimStart().StartsWith("[OnimushaHaptics]"))File.Delete(ini);
  string data=Path.Combine(rf,"data");
  foreach(var (owner,files) in DataOwners){
   if(File.Exists(Path.Combine(game,owner)))continue;// an original mod file was restored: its data stays
   foreach(string f in files){string p=Path.Combine(data,f);if(File.Exists(p))File.Delete(p);if(Directory.Exists(data))foreach(string t in Directory.GetFiles(data,f+".*.tmp"))File.Delete(t);}
  }
  if(Directory.Exists(Runtime(game)))DeleteOwnedTree(rf,"Onimusha-Haptics-Auto");
  if(Directory.Exists(rf))foreach(string d in Directory.GetDirectories(rf,"Onimusha-Haptics-Assets*")){string n=Path.GetFileName(d);if(n=="Onimusha-Haptics-Assets"||n.StartsWith("Onimusha-Haptics-Assets.pending-")||n.StartsWith("Onimusha-Haptics-Assets.previous-"))DeleteOwnedTree(rf,n);}
  // Speaker bank folders are removed only when nothing else is left in them.
  foreach(string rel in new[]{"natives/stm/sound/wwise","natives/stm/sound","natives/stm","natives"}){string d=Path.Combine(game,rel);if(Directory.Exists(d)&&(File.GetAttributes(d)&FileAttributes.ReparsePoint)==0&&!Directory.EnumerateFileSystemEntries(d).Any())Directory.Delete(d);}
  // Manager settings, setup log and unpacked packages go last; nothing is logged afterwards.
  if(Directory.Exists(Store))DeleteOwnedTree(Path.GetDirectoryName(Store)!,Path.GetFileName(Store));
 }
 static void Restore(string game,string runtime,JsonNode record)
 {
  var allowed=new[]{"onimusha_direction_probe.lua","onimusha_dualsense_bridge.lua","onimusha_haptics_automation.lua"}.Select(x=>Path.Combine(game,"reframework/autorun",x)).Append(Path.Combine(game,"reframework/plugins/OnimushaHapticsLoader.dll")).Append(Path.Combine(game,"reframework/plugins",SpeakerPlugin)).ToArray();
  foreach(var row in record["resources"]!.AsArray()){
   string target=row!["target"]!.ToString(),backup=row["backup"]!.ToString();
   if(!allowed.Contains(target,StringComparer.OrdinalIgnoreCase)||!backup.StartsWith(Path.Combine(runtime,"backup")+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException(Lang.T("원본 복원 대상 오류","Invalid original restore target"));
   if(File.Exists(target)&&!Hash(target).Equals(row["sha256"]!.ToString(),StringComparison.OrdinalIgnoreCase))throw new InvalidDataException(Lang.T("설치 후 변경된 파일은 보존합니다: ","Files changed after install are kept: ")+target);
   if(row["original_existed"]!.GetValue<bool>()&&!File.Exists(backup))throw new InvalidDataException(Lang.T("원본 백업이 없습니다: ","Original backup is missing: ")+backup);
  }
  var banks=record["speaker_banks"]?.AsArray()??[];
  foreach(var b in banks){string target=b!["target"]!.ToString();if(!Path.GetDirectoryName(Path.GetFullPath(target))!.Equals(Path.GetFullPath(BankDir(game)),StringComparison.OrdinalIgnoreCase))throw new InvalidDataException(Lang.T("사운드 파일 경로 오류","Invalid sound file path"));if(File.Exists(target)&&!Hash(target).Equals(b["sha256"]!.ToString(),StringComparison.OrdinalIgnoreCase))throw new InvalidDataException(Lang.T("설치 후 변경된 사운드 파일은 보존합니다: ","Sound files changed after install are kept: ")+target);}
  foreach(var row in record["resources"]!.AsArray()){string target=row!["target"]!.ToString();if(row["original_existed"]!.GetValue<bool>())File.Copy(row["backup"]!.ToString(),target,true);else if(File.Exists(target))File.Delete(target);}
  foreach(var b in banks){string target=b!["target"]!.ToString();if(File.Exists(target))File.Delete(target);}
  string? loose=record["loose_file_loader_previous"]?.ToString();string fw=FwConfig(game);
  if(banks.Count>0&&loose!="true"&&File.Exists(fw))File.WriteAllText(fw,SetLoose(File.ReadAllText(fw),false),new UTF8Encoding(false));
  File.WriteAllText(Path.Combine(game,"reframework/plugins/OnimushaHapticsLoader.ini"),"[OnimushaHaptics]\r\nDisabled=1\r\n",Encoding.Unicode);
 }
}
