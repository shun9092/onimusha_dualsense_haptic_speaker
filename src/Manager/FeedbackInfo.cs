namespace OnimushaManager;

// 3.25.0: what each feedback is, shown by the "설명" button in the version window (same text as docs/FEEDBACK-LIST.md).
static class FeedbackInfo
{
 static string T(string ko,string en)=>Lang.T(ko,en);
 static readonly Dictionary<string,(string Ko,string En)> categories=new()
 {
  ["패링·쳐내기"]=("칼끼리 부딪히는 방어 소리에 붙은 진동입니다. PC판은 이 모드의 사용자 효과(패링은 칼을 맞댄 동안 이어지는 마찰·좌우 방향 진동, 쳐내기는 짧고 단단한 충격)이고, PS5판은 PS5 원본 파형입니다.",
   "Vibration tied to blade-on-blade defense sounds. PC = this mod's own effect (parry: sustained friction with left/right direction while blades are locked; deflect: a short hard impact). PS5 = the original PS5 waveform."),
  ["베기 접촉"]=("칼이 적·물체에 닿을 때 나는 적중음에 붙은 진동입니다. 번호마다 맞는 대상·무기 상태·세기가 다른 소리입니다. 일섬·데드히트 컷, 칼 맞부딪힘, 방어 중 접촉일 때는 버전과 상관없이 사용자 효과(PC)가 납니다.",
   "Vibration tied to hit sounds when the blade meets an enemy or object. Each number is a different sound (target, weapon state, force). Issen/dead-heat cuts, blade clashes and contacts during a defense always use the user effect (PC)."),
  ["전용 햅틱 파형"]=("게임이 진동 전용으로 만들어 둔 파형(소리가 아닌 진동용)입니다. 플레이어 공통 동작에 쓰입니다.","Waveforms the game authored for vibration only (not sound), used by common player actions."),
  ["메뉴·UI"]=("메뉴 이동·결정·취소, 화면 연출 등 인터페이스 소리에 붙은 진동입니다.","Vibration tied to interface sounds: menu move, confirm, cancel and screen effects."),
  ["혼 흡수"]=("쓰러진 적의 혼을 흡수할 때의 진동입니다.","Vibration when absorbing souls from defeated enemies."),
  ["플레이어 효과 (기염·스킬)"]=("기염 발동·스킬 사용 등 플레이어 몸에서 나는 효과음에 붙은 진동입니다. 01·31번은 상태가 이어지는 동안 반복되며, 01번은 기염 발동과 함께 나는 것을 확인했습니다.",
   "Vibration tied to effect sounds from the player such as Kien activation and skills. 01 and 31 repeat while the state lasts; 01 was confirmed to fire with Kien activation."),
  ["플레이어 동작"]=("플레이어 동작음(장비·몸 움직임)에 붙은 진동입니다.","Vibration tied to player motion sounds (gear, body movement)."),
  ["아이템"]=("아이템 획득·사용 소리에 붙은 진동입니다.","Vibration tied to item pickup/use sounds."),
  ["적 효과"]=("특정 적의 효과음에 붙은 진동입니다.","Vibration tied to certain enemy effect sounds."),
  ["메뉴·UI (PS5 전용)"]=("PS5판에만 진동이 있는 메뉴·인터페이스 소리입니다.","Interface sounds that vibrate only on PS5."),
 };
 static readonly Dictionary<string,(string Ko,string En)> named=new()
 {
  ["250823922"]=("적의 공격을 쳐낼 때 나는 진동입니다. PC판은 짧고 단단한 사용자 충격, PS5판은 원본 파형입니다.","When you deflect an attack. PC: a short hard user impact; PS5: the original waveform."),
  ["2024084845"]=("칼을 맞대고 버티는 동안의 진동입니다. PC판은 칼 움직임에 따라 좌우로 옮겨 가는 마찰 진동(사용자 효과)이고, PS5판은 원본 파형입니다. 좌우 방향 진동을 느끼려면 PC로 두세요.","While blades are locked. PC: friction that moves left/right with the blade (user effect); PS5: the original waveform. Keep PC for the directional feel."),
  ["3420340655"]=("칼을 맞댄 상태가 풀릴 때의 진동입니다.","When a blade lock is released."),
  ["foot_left"]=("걸을 때 왼발 발걸음입니다. 전투 중에는 생략됩니다.","Left footstep while walking; skipped in combat."),["foot_right"]=("걸을 때 오른발 발걸음입니다. 전투 중에는 생략됩니다.","Right footstep while walking; skipped in combat."),
  ["run_left"]=("달릴 때 왼발 발걸음입니다. 전투 중에는 생략됩니다.","Left footstep while running; skipped in combat."),["run_right"]=("달릴 때 오른발 발걸음입니다. 전투 중에는 생략됩니다.","Right footstep while running; skipped in combat."),
  ["attack"]=("칼을 휘두를 때의 진동입니다.","Swinging the sword."),["hit"]=("공격이 맞았을 때의 진동입니다.","When an attack lands."),["damage"]=("공격을 받았을 때의 진동입니다.","When you are hit."),
  ["guard"]=("공격을 막았을 때의 진동입니다.","Blocking an attack."),["dodge"]=("회피할 때의 진동입니다.","Dodging."),["perfect_dodge"]=("완벽 회피에 성공했을 때의 진동입니다.","A perfect dodge."),
  ["land"]=("점프·낙하 후 착지할 때의 진동입니다.","Landing after a jump or fall."),["heal"]=("회복 아이템을 쓸 때의 진동입니다.","Using a healing item."),
  ["soul"]=("혼을 빨아들일 때의 진동입니다(트리거 진동 포함).","Absorbing souls (with trigger vibration)."),["pickup"]=("아이템을 주울 때의 진동입니다.","Picking up an item."),
  ["lock_on"]=("적을 록온할 때의 진동입니다.","Locking on to an enemy."),["power"]=("기염을 발동할 때(불꽃)의 진동입니다.","Activating Kien (sparks)."),
  ["finisher"]=("쓰러진 적에게 마무리 일격을 넣을 때의 진동입니다.","Finishing a downed enemy."),
  ["ui_select"]=("메뉴에서 항목을 옮길 때의 진동입니다.","Moving in a menu."),["ui_decide"]=("메뉴에서 결정할 때의 진동입니다.","Confirming in a menu."),["ui_cancel"]=("메뉴에서 취소할 때의 진동입니다.","Cancelling in a menu."),
  ["sheathe"]=("칼을 칼집에 넣을 때 칼이 들어가는 마찰과 끝의 딸깍입니다. 칼 움직임으로 실시간 생성하며, 걷기·달리기 중에는 동작에 맞춰 조금 늦게 끝납니다.","Sheathing: insertion friction and the final click, generated live from the motion; ends a little later while walking or running."),
 };
 // PC-only sound groups come from the PC mod's sound families.
 static readonly Dictionary<string,(string Ko,string En)> pcGroups=new()
 {
  ["베기 접촉"]=("PS5판에는 진동이 없는 적중음입니다. PC 모드만 진동합니다.","Hit sounds with no PS5 vibration; only the PC mod vibrates."),
  ["Slash contact"]=("PS5판에는 진동이 없는 적중음입니다. PC 모드만 진동합니다.","Hit sounds with no PS5 vibration; only the PC mod vibrates."),
  ["공격 휘두르기"]=("칼을 휘두르는 소리에 붙은 PC 모드 진동입니다.","PC mod vibration on sword swing sounds."),["Attack swings"]=("칼을 휘두르는 소리에 붙은 PC 모드 진동입니다.","PC mod vibration on sword swing sounds."),
  ["발소리"]=("발소리에 붙은 PC 모드 진동입니다. 전투 중에는 생략됩니다.","PC mod vibration on footsteps; skipped in combat."),["Footsteps"]=("발소리에 붙은 PC 모드 진동입니다. 전투 중에는 생략됩니다.","PC mod vibration on footsteps; skipped in combat."),
  ["특수 동작"]=("특수 공격 동작 소리에 붙은 PC 모드 진동입니다.","PC mod vibration on special move sounds."),["Special moves"]=("특수 공격 동작 소리에 붙은 PC 모드 진동입니다.","PC mod vibration on special move sounds."),
  ["메뉴·UI"]=("메뉴 소리에 붙은 PC 모드 진동입니다.","PC mod vibration on menu sounds."),["Menu / UI"]=("메뉴 소리에 붙은 PC 모드 진동입니다.","PC mod vibration on menu sounds."),
  ["가드"]=("막기 소리에 붙은 PC 모드 진동입니다.","PC mod vibration on guard sounds."),["Guard"]=("막기 소리에 붙은 PC 모드 진동입니다.","PC mod vibration on guard sounds."),
  ["패링·쳐내기"]=("방어 소리에 붙은 PC 모드 진동입니다.","PC mod vibration on defense sounds."),["Parry / deflect"]=("방어 소리에 붙은 PC 모드 진동입니다.","PC mod vibration on defense sounds."),
 };
 internal static string Describe(string key,string category,bool shared,bool ps5Only)
 {
  string body=named.TryGetValue(key,out var n)?T(n.Ko,n.En)
   :categories.TryGetValue(category,out var c)?T(c.Ko,c.En)
   :pcGroups.TryGetValue(category.StartsWith("pc:",StringComparison.Ordinal)?category[3..]:category,out var g)?T(g.Ko,g.En)
   :T("PC 모드의 진동입니다.","A PC mod vibration.");
  string version=shared?T("PC·PS5 둘 다 있음: 스위치로 버전을 선택합니다.","Both PC and PS5: pick one with the switch."):ps5Only?T("PS5에만 있음: 활성화 여부를 선택합니다.","PS5 only: on/off."):T("PC에만 있음: 활성화 여부를 선택합니다.","PC only: on/off.");
  return body+"\n\n"+version;
 }
 internal static string HowToFind=>T("어떤 장면인지 확인하려면: 게임 중 ‘피드백 카운트 초기화’를 누르고 그 동작을 몇 번 한 뒤, 숫자가 올라간 줄을 보세요.","To find the scene: press 'Reset counts' in game, do the move a few times, and look for the rows that went up.");
}
