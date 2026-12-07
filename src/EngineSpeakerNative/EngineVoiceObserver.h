#pragma once
#include <cstdint>
#include <array>
#include <vector>
#include <unordered_set>
#include <algorithm>
struct VoiceApi {
 virtual ~VoiceApi()=default;
 virtual int Active(std::vector<uint64_t>&)=0;
 virtual int Playing(uint64_t,uint32_t*,uint32_t&)=0;
 virtual uint32_t Event(uint32_t)=0;
 virtual int Listeners(uint64_t,uint64_t*,uint32_t&)=0;
};
struct VoiceObservation {uint64_t seq=0,tick=0,object=0;uint32_t playing=0,event=0,listenerCount=0;int listenerResult=0;std::array<uint64_t,8> listeners{};};
struct EngineVoiceObserver {
 VoiceApi& api;std::vector<uint64_t> objects;std::unordered_set<uint32_t> seen;
 std::array<VoiceObservation,64> rows{};uint64_t sequence=0,polls=0,objectQueries=0,errors=0,truncated=0,budgetStops=0,dedupResets=0,elapsedMaxUs=0;size_t cursor=0;uint32_t activeCount=0;int activeResult=0;
 explicit EngineVoiceObserver(VoiceApi& a):api(a){objects.reserve(256);seen.reserve(4096);}
 void Reset(){sequence=polls=objectQueries=errors=truncated=budgetStops=dedupResets=elapsedMaxUs=0;cursor=0;activeCount=0;activeResult=0;seen.clear();objects.clear();rows={};}
 template<class Clock>void Poll(uint64_t tick,Clock micros){
  const uint64_t began=micros();polls++;objects.clear();activeResult=api.Active(objects);activeCount=static_cast<uint32_t>(objects.size());
  if(activeResult!=1){errors++;return;}if(objects.empty())return;cursor%=objects.size();size_t scanned=0;
  while(scanned<std::min<size_t>(32,objects.size())){
   if(micros()-began>=2000){budgetStops++;break;}
   uint64_t object=objects[cursor];cursor=(cursor+1)%objects.size();scanned++;objectQueries++;
   uint32_t ids[32]{},count=32;int result=api.Playing(object,ids,count);
   if(count>32)truncated++;if(result!=1){errors++;continue;}
   for(uint32_t i=0;i<std::min(count,32u);i++){
    uint32_t id=ids[i];if(!id||seen.count(id))continue;
    if(micros()-began>=2000){budgetStops++;break;}
    uint32_t event=api.Event(id);if(!event)continue;
    VoiceObservation row;row.seq=++sequence;row.tick=tick;row.object=object;row.playing=id;row.event=event;row.listenerCount=8;row.listenerResult=api.Listeners(object,row.listeners.data(),row.listenerCount);
    if(row.listenerCount>8)truncated++;
    rows[(sequence-1)%rows.size()]=row;seen.insert(id);
    if(seen.size()>8192){seen.clear();dedupResets++;}
   }
  }
  elapsedMaxUs=std::max(elapsedMaxUs,micros()-began);
 }
};
