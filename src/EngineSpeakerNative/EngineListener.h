#pragma once
#include <cstdint>
struct ListenerApi {
 virtual ~ListenerApi()=default;
 virtual int RegisterListener(uint64_t)=0;virtual int UnregisterListener(uint64_t)=0;
 virtual int DefaultListeners(uint64_t*,uint32_t&)=0;
 virtual int ListenerPose(uint64_t,void*)=0;virtual int CopyPose(uint64_t,const void*)=0;
 virtual int AddDefault(uint64_t)=0;virtual int RemoveDefault(uint64_t)=0;
};
struct EngineListener {
 ListenerApi& api;bool owned=false,linked=false;uint64_t source=0;
 static constexpr uint64_t Id=0x4f48415053504b32ull;
 int prepareResult=0,poseResult=0,linkResult=0,unlinkResult=0,releaseResult=0;uint32_t sourceCount=0;
 explicit EngineListener(ListenerApi& a):api(a){}
 int Prepare(){
  uint64_t ids[16]{};uint32_t n=16;prepareResult=api.DefaultListeners(ids,n);sourceCount=n;
  if(prepareResult!=1||n==0||n>16)return prepareResult=2;
  source=0;for(uint32_t i=0;i<n;i++)if(ids[i]!=Id){source=ids[i];break;}if(!source)return prepareResult=2;
  alignas(16) unsigned char pose[48]{};poseResult=api.ListenerPose(source,pose);if(poseResult!=1)return prepareResult=poseResult;
  if(!owned){prepareResult=api.RegisterListener(Id);if(prepareResult!=1)return prepareResult;owned=true;}
  poseResult=api.CopyPose(Id,pose);return prepareResult=poseResult;
 }
 int Sync(){if(!owned)return 1;alignas(16) unsigned char pose[48]{};poseResult=api.ListenerPose(source,pose);if(poseResult==1)poseResult=api.CopyPose(Id,pose);return poseResult;}
 int Link(){if(!owned)return 2;if(linked)return 1;linkResult=api.AddDefault(Id);linked=linkResult==1;return linkResult;}
 int Unlink(){if(!linked)return 1;unlinkResult=api.RemoveDefault(Id);if(unlinkResult==1)linked=false;return unlinkResult;}
 int Release(){int r=Unlink();if(r!=1)return r;if(owned){releaseResult=api.UnregisterListener(Id);if(releaseResult!=1)return releaseResult;owned=false;}source=0;return 1;}
};
