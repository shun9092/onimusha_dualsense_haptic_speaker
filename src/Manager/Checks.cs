using System.Text.Json.Nodes;
namespace OnimushaManager;
static class Checks
{
 internal static int Run(string root)
 {
  root=Path.GetFullPath(root);Directory.CreateDirectory(root);Backend.Store=Path.Combine(root,"store");
  string? progress=null;
  string ps=Path.Combine(Environment.SystemDirectory,"WindowsPowerShell/v1.0/powershell.exe");
  string script="[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false);[Console]::WriteLine('STEP: 음원·트리거 검사 완료 (6087)');$e=[IO.StreamWriter]::new([Console]::OpenStandardError(),[Text.UTF8Encoding]::new($false));$e.WriteLine('UTF8 오류 전달 확인');$e.Flush()";
  if(Backend.Run(ps,["-NoProfile","-Command",script],s=>progress=s)!=0||progress!="음원·트리거 검사 완료 (6087)"||!File.ReadAllText(Backend.LogPath).Contains("UTF8 오류 전달 확인"))throw new Exception("UTF8 progress/error pipe roundtrip failed");
  string cleanup=Path.Combine(root,"cleanup");Directory.CreateDirectory(Path.Combine(cleanup,"data/sources/nested"));Directory.CreateDirectory(Path.Combine(cleanup,"data/waves"));File.WriteAllText(Path.Combine(cleanup,"data/sources/nested/a"),"source");File.WriteAllText(Path.Combine(cleanup,"data/waves/keep"),"PCM");
  if(Backend.DeleteOwnedTree(cleanup,"data/sources")!=6||!File.Exists(Path.Combine(cleanup,"data/waves/keep")))throw new Exception("intermediate cleanup removed playback data");
  bool cleanupEscape=false;try{Backend.DeleteOwnedTree(cleanup,"../outside");}catch(InvalidDataException){cleanupEscape=true;}if(!cleanupEscape)throw new Exception("cleanup escaped owner");
  string package=Backend.Payload(_=>{}),game=Path.Combine(root,"game");Directory.CreateDirectory(game);File.WriteAllText(Path.Combine(game,"OnimushaWotS.exe"),"fixture only");
  if(Backend.Discover(game)!=game)throw new Exception("local game discovery failed");
  bool traversal=false;try{Backend.Under(game,"../outside");}catch(InvalidDataException){traversal=true;}if(!traversal)throw new Exception("path containment failed");
  var baselines=Backend.Read(Path.Combine(package,"native/installed-baselines.json"));
  string cache=Path.Combine(root,"cache");Directory.CreateDirectory(Path.Combine(cache,"data"));File.Copy(Path.Combine(package,"data/trigger_profiles.json"),Path.Combine(cache,"data/trigger_profiles.json"),true);
  string autorun=Path.Combine(game,"reframework/autorun");Directory.CreateDirectory(autorun);
  string bridge=Path.Combine(autorun,"onimusha_dualsense_bridge.lua");File.Copy(Path.Combine(package,"probe/onimusha_dualsense_bridge.lua"),bridge,true);string before=Backend.Hash(bridge);
  Backend.InstallReady(game,package,cache,_=>{});
  string cfg=Path.Combine(Backend.Runtime(game),"config.json");var config=Backend.Read(cfg);config["gain"]=1.23;config["parry_strength"]=1.11;Backend.Atomic(cfg,config);
  Backend.InstallReady(game,package,cache,_=>{});config=Backend.Read(cfg);if(config["gain"]!.GetValue<double>()!=1.23||config["parry_strength"]!.GetValue<double>()!=1.11)throw new Exception("config lost on update");
  string ui=Path.Combine(autorun,"onimusha_haptics_automation.lua"),saved=File.ReadAllText(ui);File.AppendAllText(ui,"\n-- foreign modification fixture");
  bool refused=false;try{Backend.InstallReady(game,package,cache,_=>{});}catch(InvalidDataException){refused=true;}if(!refused||Backend.Read(cfg)["gain"]!.GetValue<double>()!=1.23)throw new Exception("modified Lua was overwritten");File.WriteAllText(ui,saved);
  string worker=Path.Combine(Backend.Runtime(game),"bin/OnimushaDualSense.exe");if(Backend.Run(worker,["automation-check"],_=>{})!=0)throw new Exception("self-contained supervisor fixture failed");
  Backend.Uninstall(game);if(Backend.Hash(bridge)!=before||Backend.Installed(game))throw new Exception("uninstall restoration failed");
  Backend.Atomic(Path.Combine(root,"manager-check.json"),new JsonObject{["result"]="passed",["utf8_stdout_stderr_roundtrip"]=true,["payload_hashes"]=true,["local_game_discovery"]=true,["path_containment"]=true,["install_update_remove"]=true,["user_settings_preserved"]=true,["modified_lua_refused"]=true,["worker_children_and_recovery"]=true,["intermediate_cleanup_keeps_pcm"]=true,["actual_game_modified"]=false,["hardware_output"]="not opened"});return 0;
 }
}
