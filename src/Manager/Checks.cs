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
  foreach(string c in new[]{"speaker-bank-check","engine-speaker-check","ps5-haptics-check"})if(Backend.Run(worker,[c],_=>{})!=0)throw new Exception("worker fixture failed: "+c);
  // 3.23.0 speaker banks + on/off fixture (synthetic bank bytes, no game data)
  string spk=Path.Combine(root,"speaker");Directory.CreateDirectory(Path.Combine(spk,"data/speaker_banks"));byte[] fake=System.Text.Encoding.ASCII.GetBytes("BKHD fixture bank");File.WriteAllBytes(Path.Combine(spk,"data/speaker_banks/hit_cmn.sbnk.1.x64"),fake);
  string fakeSha=Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(fake));Backend.Atomic(Path.Combine(spk,"data/speaker_banks.json"),new JsonObject{["banks"]=new JsonArray(new JsonObject{["name"]="hit_cmn.sbnk.1.x64",["sha256"]=fakeSha})});
  string fw=Backend.FwConfig(game);File.WriteAllText(fw,"FontSize=16\nLooseFileLoader_Enabled=false\nOther=1\n");string fwBefore=File.ReadAllText(fw);
  string bank=Path.Combine(Backend.BankDir(game),"hit_cmn.sbnk.1.x64"),plugin=Path.Combine(game,"reframework/plugins",Backend.SpeakerPlugin),loader=Path.Combine(game,"reframework/plugins/OnimushaHapticsLoader.dll");
  // 3.24.0 PS5 haptic waves (synthetic wave bytes, no game audio): copied into the runtime and recognised.
  Directory.CreateDirectory(Path.Combine(spk,"data/ps5"));byte[] wave=new byte[56+8];File.WriteAllBytes(Path.Combine(spk,"data/ps5/aa.wav"),wave);
  Backend.Atomic(Path.Combine(spk,"data/ps5_haptics.json"),new JsonObject{["spec_sha256"]=Backend.Hash(Path.Combine(package,"bin/ps5_haptics_spec.json")),["waves"]=new JsonObject{["1@0"]=new JsonObject{["hash"]="aa",["length"]=2}},["events"]=new JsonArray()});
  if(!Backend.Ps5Ready(spk,Path.Combine(package,"bin/ps5_haptics_spec.json")))throw new Exception("PS5 fixture not recognised");
  Backend.InstallReady(game,package,cache,_=>{},null,spk,spk);
  if(!Backend.Ps5Available(game)||!File.Exists(Path.Combine(Backend.Runtime(game),"data/ps5/aa.wav")))throw new Exception("PS5 haptic waves not installed");
  if(Backend.Hash(bank)!=fakeSha||!File.Exists(plugin)||!File.ReadAllText(fw).Contains("LooseFileLoader_Enabled=true")||!File.ReadAllText(fw).Contains("Other=1")||Backend.Read(cfg)["engine_speaker"]?.GetValue<bool>()!=true||Backend.Read(cfg)["gain"]!.GetValue<double>()!=1.23)throw new Exception("speaker install failed");
  Backend.Disable(game);
  if(File.Exists(bank)||File.Exists(plugin)||File.Exists(loader)||File.ReadAllText(fw)!=fwBefore||!Backend.Installed(game)||Backend.Enabled(game)||Backend.NeedsSetup(game)||Backend.Hash(bridge)!=before)throw new Exception("off did not restore the game");
  File.WriteAllText(bank,"foreign");bool foreign=false;try{Backend.Enable(game,_=>{});}catch(InvalidDataException){foreign=true;}if(!foreign||File.ReadAllText(bank)!="foreign"||Backend.Enabled(game))throw new Exception("foreign sound file overwritten");File.Delete(bank);
  Backend.Enable(game,_=>{});
  if(Backend.Hash(bank)!=fakeSha||!File.Exists(plugin)||!File.Exists(loader)||!Backend.Enabled(game)||!File.ReadAllText(fw).Contains("LooseFileLoader_Enabled=true")||Directory.GetFiles(Backend.Runtime(game),"manager-*.tmp.*").Length!=0)throw new Exception("on did not restore installation");
  File.WriteAllText(bank,"changed after install");bool kept=false;try{Backend.Uninstall(game);}catch(InvalidDataException){kept=true;}if(!kept||!Backend.Installed(game))throw new Exception("changed sound file was removed");File.WriteAllBytes(bank,fake);
  // 3.23.2 full uninstall: everything we created goes, other mods/originals stay.
  string data=Path.Combine(game,"reframework/data"),assets=Path.Combine(game,"reframework/Onimusha-Haptics-Assets");
  foreach(string f in new[]{"onimusha_haptics_status.json","onimusha_engine_speaker_status.json","onimusha_haptics_loader_status.json","onimusha_direction_probe.json","onimusha_parry_pose.json","onimusha_dualsense_bridge.json","other_mod.json"})File.WriteAllText(Path.Combine(data,f),"{}");
  Directory.CreateDirectory(Path.Combine(assets,"data/waves"));File.WriteAllText(Path.Combine(assets,"data/waves/index.json"),"{}");Directory.CreateDirectory(assets+".pending-fixture");Directory.CreateDirectory(assets+".previous-fixture");
  string otherMod=Path.Combine(autorun,"other_mod.lua");File.WriteAllText(otherMod,"-- other mod");string otherNative=Path.Combine(game,"natives/other/keep.txt");Directory.CreateDirectory(Path.GetDirectoryName(otherNative)!);File.WriteAllText(otherNative,"keep");
  Backend.Uninstall(game);if(Backend.Hash(bridge)!=before||Backend.Installed(game))throw new Exception("uninstall restoration failed");
  if(File.Exists(bank)||File.Exists(plugin)||File.ReadAllText(fw)!=fwBefore)throw new Exception("speaker uninstall restoration failed");
  if(Directory.Exists(Backend.Runtime(game))||Directory.Exists(assets)||Directory.Exists(assets+".pending-fixture")||Directory.Exists(assets+".previous-fixture")||Directory.Exists(Backend.Store)||File.Exists(Path.Combine(game,"reframework/plugins/OnimushaHapticsLoader.ini"))||Directory.Exists(Backend.BankDir(game))||Directory.Exists(Path.Combine(game,"natives/stm"))||Backend.HasLeftovers(game))throw new Exception("full uninstall left program files");
  foreach(string f in new[]{"onimusha_haptics_status.json","onimusha_engine_speaker_status.json","onimusha_haptics_loader_status.json","onimusha_direction_probe.json","onimusha_parry_pose.json"})if(File.Exists(Path.Combine(data,f)))throw new Exception("full uninstall left data: "+f);
  if(!File.Exists(Path.Combine(data,"onimusha_dualsense_bridge.json"))||!File.Exists(Path.Combine(data,"other_mod.json"))||!File.Exists(otherMod)||!File.Exists(otherNative)||!File.Exists(Path.Combine(game,"OnimushaWotS.exe"))||!File.Exists(fw))throw new Exception("full uninstall removed files it does not own");
  package=Backend.Payload(_=>{});// the store (unpacked payload) was removed with everything else
  Backend.InstallReady(game,package,cache,_=>{},null,spk);if(!Backend.Installed(game)||Backend.Hash(bank)!=fakeSha)throw new Exception("clean reinstall failed");
  Backend.Disable(game);Backend.Uninstall(game);if(Backend.HasLeftovers(game)||File.Exists(bank)||File.ReadAllText(fw)!=fwBefore||Backend.Hash(bridge)!=before)throw new Exception("uninstall while off failed");
  Backend.Atomic(Path.Combine(root,"manager-check.json"),new JsonObject{["result"]="passed",["utf8_stdout_stderr_roundtrip"]=true,["payload_hashes"]=true,["local_game_discovery"]=true,["path_containment"]=true,["install_update_remove"]=true,["user_settings_preserved"]=true,["modified_lua_refused"]=true,["worker_children_and_recovery"]=true,["intermediate_cleanup_keeps_pcm"]=true,["speaker_banks_install_off_on_remove"]=true,["foreign_sound_file_refused"]=true,["loose_loader_restored"]=true,["full_uninstall_owned_only"]=true,["uninstall_while_off"]=true,["clean_reinstall"]=true,["ps5_haptic_waves_installed"]=true,["actual_game_modified"]=false,["hardware_output"]="not opened"});return 0;
 }
}
