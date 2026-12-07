#pragma once
#include <cstdint>
#include <string>
#include <algorithm>
#include <cmath>
#include "SpeakerBank.h"
inline constexpr uint32_t SpeakerBusId=1334442663u,OriginalSpeakerDevice=2317455096u;
struct OutputSettings {uint32_t shareset,device,panning,channels;};
static_assert(sizeof(OutputSettings)==16,"Observed AddOutput copies exactly 16 bytes");
struct EngineApi {
 virtual ~EngineApi()=default;
 virtual int Load(uint32_t& id)=0;virtual int Unload(uint32_t id)=0;
 virtual int Add(const OutputSettings& settings,uint64_t& id)=0;virtual int Remove(uint64_t id)=0;
 virtual uint32_t Config(uint64_t id)=0;virtual int Bus(uint32_t bus,uint32_t device)=0;virtual int Volume(uint64_t id,float gain)=0;
 virtual int SpeakerLevel(bool enable)=0;
};
struct EngineRoute {
 EngineApi& api;bool bank=false,output=false,routed=false,fault=false,quarantine=false;uint64_t outputId=0,deadline=0,nextRestore=0;uint32_t generation=0;
 int loadResult=0,addResult=0,busResult=0,restoreResult=0,removeResult=0,unloadResult=0,volumeResult=0,levelResult=0,levelRestoreResult=0;bool level=false;
 enum class Stage {Idle,Opening,Running,Restoring};Stage stage=Stage::Idle;
 std::string reason="waiting_for_request",error;float gain=-1;
 explicit EngineRoute(EngineApi& a):api(a){}
 void BeginStop(uint64_t now,const std::string& why) {
  if(stage==Stage::Restoring)return;
  reason=why;
  if(output){volumeResult=api.Volume(outputId,0);gain=0;}
  if(level){levelRestoreResult=api.SpeakerLevel(false);if(levelRestoreResult!=1){fault=true;error=reason="speaker_level_restore_failed";return;}level=false;}
  if(routed){if(now<nextRestore)return;nextRestore=now+1000;restoreResult=api.Bus(SpeakerBusId,OriginalSpeakerDevice);if(restoreResult!=1){fault=true;error="restore_failed_output_held_silent";reason=error;return;}routed=false;}
  stage=Stage::Restoring;deadline=now+300;
 }
 void Fail(uint64_t now,const std::string& why){fault=true;error=why;BeginStop(now,why);}
 void Tick(bool initialized,bool lease,int mode,bool audible,float requested,uint32_t device,uint32_t token,uint64_t now) {
  if(!initialized){bank=output=routed=false;outputId=0;stage=Stage::Idle;reason="waiting_for_sound_engine";return;}
  if(quarantine){reason=error;return;}
  if(stage==Stage::Restoring) {
   if(now<deadline)return;
   if(output){removeResult=api.Remove(outputId);if(removeResult!=1){fault=true;error="remove_failed_output_held_silent";reason=error;deadline=now+1000;return;}output=false;}
   if(bank){unloadResult=api.Unload(SpeakerBankId);if(unloadResult!=1){fault=true;error="bank_unload_failed";reason=error;deadline=now+1000;return;}bank=false;}
   outputId=0;stage=Stage::Idle;reason=fault?error:"stopped_and_restored";return;
  }
  if(!lease||mode!=2){if(bank||output||routed)BeginStop(now,"stopping_and_restoring");else reason=mode==1&&lease?"diagnostic_ready":"waiting_for_request";return;}
  if(token!=generation&&stage==Stage::Idle&&!bank&&!output){generation=token;fault=false;error.clear();}
  if(fault){if(bank||output||routed)BeginStop(now,error);return;}
  if(stage==Stage::Idle) {
   if(!device){reason="waiting_for_single_usb_audio_device";return;}
   uint64_t expected=(static_cast<uint64_t>(device)<<32)|SpeakerDeviceId;
   if(api.Config(expected)!=0){fault=true;error="output_already_owned";reason=error;return;}
   uint32_t bankId=0;loadResult=api.Load(bankId);
   if(loadResult!=1){fault=true;error="device_bank_load_failed";reason=error;return;}
   bank=true;
   if(bankId!=SpeakerBankId){fault=quarantine=true;error=reason="unexpected_bank_id_game_restart_required";return;}
   OutputSettings settings{SpeakerDeviceId,device,0,0x3102};
   addResult=api.Add(settings,outputId);
   if(addResult!=1){Fail(now,"output_create_failed");return;}
   if(outputId!=expected){fault=quarantine=true;error=reason="unexpected_output_id_game_restart_required";return;}
   output=true;stage=Stage::Opening;deadline=now+5000;reason="opening_secondary_output";return;
  }
  if(stage==Stage::Opening) {
   uint32_t config=api.Config(outputId);
   if(!config){if(now>deadline)Fail(now,"secondary_output_not_ready");return;}
   if((config&255)!=2){Fail(now,"secondary_output_not_stereo");return;}
   volumeResult=api.Volume(outputId,0);gain=0;if(volumeResult!=1){Fail(now,"initial_mute_failed");return;}
   busResult=api.Bus(SpeakerBusId,SpeakerDeviceId);
   if(busResult!=1){Fail(now,"speaker_bus_retarget_failed");return;}
   routed=true;stage=Stage::Running;reason="engine_speaker_route_requested";
   levelResult=api.SpeakerLevel(true);if(levelResult!=1){Fail(now,"speaker_level_enable_failed");return;}level=true;
  }
  if(stage==Stage::Running) {
   if(!device||(outputId>>32)!=device){Fail(now,"usb_device_changed_restart_test");return;}
   float next=audible&&std::isfinite(requested)?std::clamp(requested,0.f,1.f):0;
   if(next!=gain){volumeResult=api.Volume(outputId,next);gain=next;if(volumeResult!=1){Fail(now,"volume_update_failed");return;}}
   reason=next>0?"engine_speaker_route_active":"engine_speaker_route_muted";
  }
 }
};
