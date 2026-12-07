#include "EngineRoute.h"
#include <vector>
#include <iostream>
#include <stdexcept>
struct Fake final:EngineApi {
 std::vector<std::string> calls;bool opened=false;int levelCode=1,levelRestoreCode=1;int loadCode=1,addCode=1,busCode=1,restoreCode=1;uint64_t id=0;
 int Load(uint32_t& bank)override{calls.push_back("load");bank=SpeakerBankId;return loadCode;}
 int Unload(uint32_t bank)override{if(bank!=SpeakerBankId)throw std::runtime_error("foreign bank");calls.push_back("unload");return 1;}
 int Add(const OutputSettings& s,uint64_t& out)override{if(s.shareset!=SpeakerDeviceId||s.channels!=0x3102||s.device!=42||s.panning!=0)throw std::runtime_error("settings");calls.push_back("add");id=out=(static_cast<uint64_t>(s.device)<<32)|s.shareset;opened=addCode==1;return addCode;}
 int Remove(uint64_t out)override{if(out!=id)throw std::runtime_error("foreign output");calls.push_back("remove");opened=false;return 1;}
 uint32_t Config(uint64_t out)override{return opened&&out==id?0x3102u:0u;}
 int Bus(uint32_t bus,uint32_t device)override{if(bus!=SpeakerBusId)throw std::runtime_error("main bus modified");calls.push_back(device==SpeakerDeviceId?"route":"restore");return device==SpeakerDeviceId?busCode:restoreCode;}
 int SpeakerLevel(bool enable)override{calls.push_back(enable?"level_enable":"level_restore");return enable?levelCode:levelRestoreCode;}
 int Volume(uint64_t out,float v)override{if(out!=id||v<0||v>1)throw std::runtime_error("volume");calls.push_back(v==0?"mute":"volume");return 1;}
};
int main(){int n=0;auto check=[&](bool ok,const char* text){if(!ok)throw std::runtime_error(text);n++;};
 {Fake a;EngineRoute r(a);r.Tick(false,true,2,true,1,42,1,0);check(a.calls.empty(),"no calls before initialized");r.Tick(true,true,1,true,1,42,1,0);check(a.calls.empty()&&r.reason=="diagnostic_ready","diagnostic does not mutate");r.Tick(true,true,2,true,1,0,1,0);check(a.calls.empty(),"device required");}
 {Fake a;EngineRoute r(a);r.Tick(true,true,2,true,.5f,42,1,0);check(r.bank&&r.output&&!r.routed,"create before reroute");r.Tick(true,true,2,true,.5f,42,1,100);check(r.routed&&r.gain==.5f,"active route");check(a.calls==std::vector<std::string>{"load","add","mute","route","level_enable","volume"},"ordered setup");r.Tick(true,true,2,false,1,42,1,110);check(r.gain==0,"focus mute");r.Tick(true,false,2,true,1,42,1,120);check(!r.routed&&r.stage==EngineRoute::Stage::Restoring,"lease expiry restores");check(a.calls.back()=="restore","restore before removing");r.Tick(true,false,0,false,0,42,1,500);check(!r.bank&&!r.output&&r.stage==EngineRoute::Stage::Idle,"cleanup complete");check(a.calls[a.calls.size()-2]=="remove"&&a.calls.back()=="unload","remove before unload");}
 {Fake a;a.loadCode=15;EngineRoute r(a);r.Tick(true,true,2,true,1,42,1,0);check(r.fault&&!r.output&&a.calls==std::vector<std::string>{"load"},"load failure blocks mutations");}
 {Fake a;a.addCode=2;EngineRoute r(a);r.Tick(true,true,2,true,1,42,1,0);check(r.fault&&!r.routed,"create failure blocks bus");r.Tick(true,false,0,false,0,42,1,500);check(!r.bank,"bank rollback");}
 {Fake a;a.busCode=15;EngineRoute r(a);r.Tick(true,true,2,true,1,42,1,0);r.Tick(true,true,2,true,1,42,1,100);check(r.fault&&!r.routed&&r.gain==0,"route failure muted");r.Tick(true,false,0,false,0,42,1,500);check(!r.output&&!r.bank,"failed route cleanup");}
 {Fake a;EngineRoute r(a);r.Tick(true,true,2,true,1,42,1,0);r.Tick(true,true,2,true,1,42,1,100);a.restoreCode=2;r.Tick(true,false,0,false,0,42,1,110);check(r.routed&&r.bank&&r.output&&r.gain==0&&r.fault,"failed restore retains silent owned objects");size_t before=a.calls.size();r.Tick(true,false,0,false,0,42,1,200);check(a.calls.size()<=before+1,"restore retry throttled");a.restoreCode=1;r.Tick(true,false,0,false,0,42,1,1200);r.Tick(true,false,0,false,0,42,1,1600);check(!r.routed&&!r.output&&!r.bank,"restore retry recovers");}
 {Fake a;a.levelCode=2;EngineRoute r(a);r.Tick(true,true,2,true,1,42,1,0);r.Tick(true,true,2,true,1,42,1,100);check(r.fault&&!r.level&&!r.routed&&r.gain==0,"level failure rolls back muted");}
 {Fake a;EngineRoute r(a);r.Tick(true,true,2,true,1,42,1,0);r.Tick(true,true,2,true,1,42,1,100);a.levelRestoreCode=2;r.Tick(true,false,0,false,0,42,1,110);check(r.level&&r.routed&&r.gain==0&&r.fault,"failed level reset holds silent route");a.levelRestoreCode=1;r.Tick(true,false,0,false,0,42,1,1200);r.Tick(true,false,0,false,0,42,1,1600);check(!r.level&&!r.bank&&!r.output,"level reset retry cleanup");}
 std::cout<<"Engine route checks passed: "<<n<<"; no game/device opened\n";return 0;
}
