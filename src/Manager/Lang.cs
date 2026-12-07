using System.Globalization;
using System.Text.RegularExpressions;
namespace OnimushaManager;

// 3.24.2 UI language (Korean / English). Saved in %LOCALAPPDATA%\OnimushaHaptics\language.txt;
// first run follows the Windows display language (Korean -> Korean, anything else -> English).
static class Lang
{
 public static bool En{get;private set;}
 static string FilePath=>Path.Combine(Backend.Store,"language.txt");
 public static void Load(string? forced=null)
 {
  if(forced is "en" or "ko"){En=forced=="en";return;}
  try{if(File.Exists(FilePath)){En=File.ReadAllText(FilePath).Trim()=="en";return;}}catch(IOException){}catch(UnauthorizedAccessException){}
  En=CultureInfo.CurrentUICulture.TwoLetterISOLanguageName!="ko";
 }
 public static void Set(bool en){En=en;try{Directory.CreateDirectory(Backend.Store);File.WriteAllText(FilePath,en?"en":"ko");}catch(IOException){}catch(UnauthorizedAccessException){}}
 public static string T(string ko,string en)=>En?en:ko;

 // Progress lines printed by the worker during setup (worker output stays Korean in the log).
 static readonly (string Ko,string En)[] steps=[
  ("PS5 햅틱 자료 준비 완료","PS5 haptic data ready"),("PS5 햅틱 자료 준비 중","Preparing PS5 haptic data"),("PS5 햅틱 파형 변환","Converting PS5 haptic waves"),
  ("게임 자료 버전 확인 중","Checking game data version"),("게임 자료 추출·음원 변환 중 (처음 한 번)","Extracting game data and converting sounds (first time only)"),
  ("듀얼센스 스피커 음원 경로 준비 완료","DualSense speaker sound path ready"),("듀얼센스 스피커 음원 경로 준비 중","Preparing DualSense speaker sound path"),
  ("음원 무결성 검사","Checking sound integrity"),("음원·트리거 검사 완료","Sound and trigger check complete"),("지원 게임 자료 버전 확인 완료","Supported game data version confirmed"),
  ("추가 햅틱 자료 준비 중","Preparing extra haptic data")];
 public static string Step(string ko)
 {
  if(!En)return ko;
  foreach(var (k,e) in steps)if(ko.StartsWith(k,StringComparison.Ordinal))return e+ko[k.Length..];
  return Regex.IsMatch(ko,"[가-힣]")?"Preparing…":ko;
 }

 // Messages from the sample player (worker) shown in the version window.
 static readonly (string Ko,string En)[] worker=[
  ("게임을 종료하면 샘플을 재생할 수 있습니다.","Close the game to play samples."),("다른 햅틱 출력 프로그램이 실행 중입니다. 먼저 종료하세요.","Another haptic output program is running. Close it first."),
  ("듀얼센스 한 대를 USB로 연결하세요.","Connect one DualSense over USB."),("햅틱 출력 장치를 열지 못했습니다.","Could not open the haptic output device."),
  ("샘플을 읽지 못했습니다: ","Could not read the sample: "),("잘못된 명령","Invalid command")];
 public static string Worker(string ko)
 {
  if(!En)return ko;
  foreach(var (k,e) in worker)if(ko.StartsWith(k,StringComparison.Ordinal))return e+ko[k.Length..];
  return Regex.IsMatch(ko,"[가-힣]")?"The sample player reported an error (see the log).":ko;
 }

 static readonly Dictionary<string,string> categories=new(){
  ["패링·쳐내기"]="Parry / deflect",["베기 접촉"]="Slash contact",["전용 햅틱 파형"]="Authored haptic waves",["메뉴·UI"]="Menu / UI",
  ["메뉴·UI (PS5 전용)"]="Menu / UI (PS5 only)",["플레이어 효과 (기염·스킬)"]="Player effects (Kien / skills)",["플레이어 동작"]="Player actions",
  ["혼 흡수"]="Soul absorption",["아이템"]="Items",["적 효과"]="Enemy effects",["기타"]="Other"};
 static readonly Dictionary<string,string> names=new(){["쳐내기"]="Deflect",["패링 (칼 맞댐)"]="Parry (blade clash)",["패링 해제"]="Parry release",["패링 끝"]="Parry end"};
 public static string Category(string ko)=>En&&categories.TryGetValue(ko,out var e)?e:ko;
 public static string Name(string ko)
 {
  if(!En)return ko;if(names.TryGetValue(ko,out var n))return n;
  var m=Regex.Match(ko,@"^(.*) (\d+)$");return m.Success&&categories.TryGetValue(m.Groups[1].Value,out var c)?c+" "+m.Groups[2].Value:ko;
 }
}
