#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <process.h>
#include <mmdeviceapi.h>
#include <audioclient.h>
#include <functiondiscoverykeys_devpkey.h>
#include <bcrypt.h>
#include <endpointvolume.h>
#include <wrl/client.h>
#include <fstream>
#include <sstream>
#include <iomanip>
#include <vector>
#include <atomic>
#include "EngineRoute.h"
#include "NativeAbi.h"
#include "SpeakerConditions.h"
#include "EngineListener.h"
#include "EngineVoiceObserver.h"
#include "ExistingSpeakerListener.h"
using Microsoft::WRL::ComPtr;
static HMODULE moduleHandle{};
static LONG started{};
static constexpr char ExpectedHash[]="69ffeadc34cf3c828d5713fb9e869aa6d187231a117c385ba6d434a711c99b26";
static std::wstring Parent(std::wstring p){return p.substr(0,p.find_last_of(L"\\/"));}
static std::string Utf8(const std::wstring& p){if(p.empty())return {};int n=WideCharToMultiByte(CP_UTF8,0,p.data(),static_cast<int>(p.size()),nullptr,0,nullptr,nullptr);std::string s(static_cast<size_t>(n),0);WideCharToMultiByte(CP_UTF8,0,p.data(),static_cast<int>(p.size()),s.data(),n,nullptr,nullptr);return s;}
static std::string Escape(const std::string& s){std::string o;for(unsigned char c:s){if(c=='"'||c=='\\'){o+='\\';o+=static_cast<char>(c);}else if(c>=32)o+=static_cast<char>(c);}return o;}
static std::string FileHash(const wchar_t* path){
 HANDLE file=CreateFileW(path,GENERIC_READ,FILE_SHARE_READ|FILE_SHARE_WRITE|FILE_SHARE_DELETE,nullptr,OPEN_EXISTING,FILE_FLAG_SEQUENTIAL_SCAN,nullptr);if(file==INVALID_HANDLE_VALUE)return {};
 BCRYPT_ALG_HANDLE alg{};BCRYPT_HASH_HANDLE hash{};unsigned char digest[32]{};std::string result;
 if(BCryptOpenAlgorithmProvider(&alg,BCRYPT_SHA256_ALGORITHM,nullptr,0)>=0&&BCryptCreateHash(alg,&hash,nullptr,0,nullptr,0,0)>=0){std::vector<unsigned char> b(1024*1024);DWORD n{};bool ok=true;while(ReadFile(file,b.data(),static_cast<DWORD>(b.size()),&n,nullptr)&&n){if(BCryptHashData(hash,b.data(),n,0)<0){ok=false;break;}}if(ok&&BCryptFinishHash(hash,digest,32,0)>=0){std::ostringstream text;for(auto v:digest)text<<std::hex<<std::setw(2)<<std::setfill('0')<<static_cast<int>(v);result=text.str();}}
 if(hash)BCryptDestroyHash(hash);if(alg)BCryptCloseAlgorithmProvider(alg,0);CloseHandle(file);return result;
}
struct alignas(8) LeaseData {uint32_t magic,version,owner,mode;volatile LONG64 beat;uint32_t audible;float volume;uint32_t token,reserved;};
static_assert(sizeof(LeaseData)==40);
struct RealApi final:EngineApi,ListenerApi {
 EngineListener listener{*this};bool spatial=false;ExistingSpeakerListener existing;const char* existingReason="unfiltered";
 // GetSpeakerConfiguration returns a non-POD C++ AkChannelConfig. The game's
 // 0x144c140e0 prologue writes [rcx] and moves rdx to the output ID: hidden sret.
 using SpatialFn=int(*)(uint64_t,bool&,float*&,uint32_t&);
 using ListenersFn=int(*)(uint64_t,uint64_t*,uint32_t&);using PoseFn=int(*)(uint64_t,void*);using SetPoseFn=int(*)(uint64_t,const void*,uint32_t);using DefaultFn=int(*)(uint64_t);
 using StateFn=int(*)(uint32_t,uint32_t&);using RtpcFn=int(*)(uint32_t,uint64_t,uint32_t,float&,int&);
 using InitFn=bool(*)();using ConfigFn=SpeakerConfigFn;using DeviceFn=uint32_t(*)(IMMDevice*);
 using LoadFn=int(*)(const void*,uint32_t,uint32_t&);using UnloadFn=int(*)(uint32_t,const void*,uint32_t);
 using AddFn=int(*)(const OutputSettings&,uint64_t*,const uint64_t*,uint32_t);using RemoveFn=int(*)(uint64_t);
 using RegisterFn=int(*)(uint64_t,const char*);using UnregisterFn=int(*)(uint64_t);using PostFn=uint32_t(*)(uint32_t,uint64_t,uint32_t,void*,void*,uint32_t,void*,uint32_t);
 using BusFn=int(*)(uint32_t,uint32_t);using VolumeFn=int(*)(uint64_t,float);
 SpatialFn getSpatial{};
 ListenersFn getListeners{};PoseFn getPose{};SetPoseFn setPose{};DefaultFn addDefault{},removeDefault{};
 StateFn state{};RtpcFn rtpc{};
 InitFn init{};ConfigFn config{};DeviceFn device{};LoadFn load{};UnloadFn unload{};AddFn add{};RemoveFn remove{};BusFn bus{};VolumeFn volume{};bool exception=false;RegisterFn registerObj{};UnregisterFn unregisterObj{};PostFn post{};bool objectOwned=false;static constexpr uint64_t ObjectId=0x4f48415053504b31ull;
 template<typename T>static T Get(const char* name){return reinterpret_cast<T>(GetProcAddress(GetModuleHandleW(nullptr),name));}
 bool Bind(){
  init=Get<InitFn>("?IsInitialized@SoundEngine@AK@@YA_NXZ");config=Get<ConfigFn>("?GetSpeakerConfiguration@SoundEngine@AK@@YA?AUAkChannelConfig@@_K@Z");device=Get<DeviceFn>("?GetDeviceID@AK@@YAIPEAUIMMDevice@@@Z");
  load=Get<LoadFn>("?LoadBankMemoryCopy@SoundEngine@AK@@YA?AW4AKRESULT@@PEBXIAEAI@Z");unload=Get<UnloadFn>("?UnloadBank@SoundEngine@AK@@YA?AW4AKRESULT@@IPEBXI@Z");
  add=Get<AddFn>("?AddOutput@SoundEngine@AK@@YA?AW4AKRESULT@@AEBUAkOutputSettings@@PEA_KPEB_KI@Z");remove=Get<RemoveFn>("?RemoveOutput@SoundEngine@AK@@YA?AW4AKRESULT@@_K@Z");bus=Get<BusFn>("?SetBusDevice@SoundEngine@AK@@YA?AW4AKRESULT@@II@Z");volume=Get<VolumeFn>("?SetOutputVolume@SoundEngine@AK@@YA?AW4AKRESULT@@_KM@Z");
  registerObj=Get<RegisterFn>("?RegisterGameObj@SoundEngine@AK@@YA?AW4AKRESULT@@_KPEBD@Z");unregisterObj=Get<UnregisterFn>("?UnregisterGameObj@SoundEngine@AK@@YA?AW4AKRESULT@@_K@Z");post=Get<PostFn>("?PostEvent@SoundEngine@AK@@YAII_KIP6AXW4AkCallbackType@@PEAUAkCallbackInfo@@@ZPEAXIPEAUAkExternalSourceInfo@@I@Z");
  state=Get<StateFn>("?GetState@Query@SoundEngine@AK@@YA?AW4AKRESULT@@IAEAI@Z");rtpc=Get<RtpcFn>("?GetRTPCValue@Query@SoundEngine@AK@@YA?AW4AKRESULT@@I_KIAEAMAEAW4RTPCValue_type@123@@Z");
  getListeners=Get<ListenersFn>("?GetListeners@Query@SoundEngine@AK@@YA?AW4AKRESULT@@_KPEA_KAEAI@Z");getPose=Get<PoseFn>("?GetListenerPosition@Query@SoundEngine@AK@@YA?AW4AKRESULT@@_KAEAVAkWorldTransform@@@Z");setPose=Get<SetPoseFn>("?SetPosition@SoundEngine@AK@@YA?AW4AKRESULT@@_KAEBVAkWorldTransform@@W4AkSetPositionFlags@@@Z");addDefault=Get<DefaultFn>("?AddDefaultListener@SoundEngine@AK@@YA?AW4AKRESULT@@_K@Z");removeDefault=Get<DefaultFn>("?RemoveDefaultListener@SoundEngine@AK@@YA?AW4AKRESULT@@_K@Z");
  getSpatial=Get<SpatialFn>("?GetListenerSpatialization@Query@SoundEngine@AK@@YA?AW4AKRESULT@@_KAEA_NAEAPEAMAEAUAkChannelConfig@@@Z");
  return getSpatial&&getListeners&&getPose&&setPose&&addDefault&&removeDefault&&state&&rtpc&&registerObj&&unregisterObj&&post&&init&&config&&device&&load&&unload&&add&&remove&&bus&&volume;
 }
 int SpatialInfo(uint64_t id,bool& spatialized,uint32_t& channelValue){float* volumes=nullptr;__try{return getSpatial(id,spatialized,volumes,channelValue);}__except(EXCEPTION_EXECUTE_HANDLER){return -1;}}
 void InspectExisting(){alignas(16) unsigned char pose[48]{};existing.mainPoseResult=ListenerPose(3,pose);existing.poseResult=ListenerPose(4,pose);existing.spatialized=true;existing.channelConfig=0;existing.spatialResult=SpatialInfo(4,existing.spatialized,existing.channelConfig);}
 int EnsureProbe(){__try{if(objectOwned)return 1;int r=registerObj(ObjectId,"Onimusha engine speaker probe");objectOwned=r==1;return r;}__except(EXCEPTION_EXECUTE_HANDLER){exception=true;return -1;}}
 int RegisterListener(uint64_t id)override{if(id!=EngineListener::Id)return -2;__try{return registerObj(id,"Onimusha dedicated USB speaker listener");}__except(EXCEPTION_EXECUTE_HANDLER){exception=true;return -1;}}
 int UnregisterListener(uint64_t id)override{if(id!=EngineListener::Id)return -2;__try{return unregisterObj(id);}__except(EXCEPTION_EXECUTE_HANDLER){exception=true;return -1;}}
 int DefaultListeners(uint64_t* ids,uint32_t& n)override{__try{return getListeners(ObjectId,ids,n);}__except(EXCEPTION_EXECUTE_HANDLER){exception=true;return -1;}}
 int ListenerPose(uint64_t id,void* p)override{__try{return getPose(id,p);}__except(EXCEPTION_EXECUTE_HANDLER){exception=true;return -1;}}
 int CopyPose(uint64_t id,const void* p)override{if(id!=EngineListener::Id)return -2;__try{return setPose(id,p,3);}__except(EXCEPTION_EXECUTE_HANDLER){exception=true;return -1;}}
 int AddDefault(uint64_t id)override{if(id!=EngineListener::Id)return -2;__try{return addDefault(id);}__except(EXCEPTION_EXECUTE_HANDLER){exception=true;return -1;}}
 int RemoveDefault(uint64_t id)override{if(id!=EngineListener::Id)return -2;__try{return removeDefault(id);}__except(EXCEPTION_EXECUTE_HANDLER){exception=true;return -1;}}
 bool Initialized(){__try{return init();}__except(EXCEPTION_EXECUTE_HANDLER){exception=true;return false;}}
 uint32_t Device(IMMDevice* p){__try{return device(p);}__except(EXCEPTION_EXECUTE_HANDLER){exception=true;return 0;}}
 int Load(uint32_t& id)override{__try{return load(SpeakerBankData,sizeof(SpeakerBankData),id);}__except(EXCEPTION_EXECUTE_HANDLER){exception=true;return -1;}}
 int Unload(uint32_t id)override{int clean=listener.Release();if(clean!=1)return clean;__try{if(objectOwned){int r=unregisterObj(ObjectId);if(r!=1)return r;objectOwned=false;}return unload(id,nullptr,0);}__except(EXCEPTION_EXECUTE_HANDLER){exception=true;return -1;}}
 int Add(const OutputSettings& s,uint64_t& id)override{InspectExisting();existingReason=existing.Validate();if(spatial){int r=EnsureProbe();if(r!=1)return r;for(int i=0;i<20;i++){r=listener.Prepare();if(r==1||apiException())break;Sleep(10);}if(r!=1)return r;}__try{uint64_t own=spatial?EngineListener::Id:existing.effective;int result=add(s,&id,own?&own:nullptr,own?1u:0u);if(result!=1&&existing.effective){existing.effective=0;existingReason="listener_output_rejected_unfiltered_fallback";result=add(s,&id,nullptr,0);}return result;}__except(EXCEPTION_EXECUTE_HANDLER){exception=true;return -1;}}
 bool apiException()const{return exception;}
 int Remove(uint64_t id)override{int clean=listener.Release();if(clean!=1)return clean;__try{int result=remove(id);if(result==1)existing.effective=0;return result;}__except(EXCEPTION_EXECUTE_HANDLER){exception=true;return -1;}}
 uint32_t Config(uint64_t id)override{return ReadSpeakerConfig(config,id,exception);}
 int Bus(uint32_t id,uint32_t target)override{if(id!=SpeakerBusId||(target!=SpeakerDeviceId&&target!=OriginalSpeakerDevice))return -2;__try{return bus(id,target);}__except(EXCEPTION_EXECUTE_HANDLER){exception=true;return -1;}}
 int State(uint32_t group,uint32_t& value){__try{return state(group,value);}__except(EXCEPTION_EXECUTE_HANDLER){exception=true;return -1;}}
 int Rtpc(uint32_t id,float& value,int& type){__try{return rtpc(id,~uint64_t(0),0,value,type);}__except(EXCEPTION_EXECUTE_HANDLER){exception=true;return -1;}}
 int SpeakerLevel(bool enable)override{int ready=EnsureProbe();if(ready!=1)return ready;if(enable&&spatial){ready=listener.Link();if(ready!=1)return ready;}if(!enable){ready=listener.Unlink();if(ready!=1)return ready;}__try{return post(enable?SpeakerEnableEvent:SpeakerRestoreEvent,ObjectId,0,nullptr,nullptr,0,nullptr,0)!=0?1:2;}__except(EXCEPTION_EXECUTE_HANDLER){exception=true;return -1;}}
 // 3.22.8: runtime SetVolume on -96 dB actor mixers had no audible effect (3.22.7 field test);
 // the mixer values are restored in the bank files instead (work/engine-speaker/bank-patch).
 int Volume(uint64_t id,float gain)override{__try{return volume(id,gain);}__except(EXCEPTION_EXECUTE_HANDLER){exception=true;return -1;}}
};
struct RealVoiceApi final:VoiceApi {
 struct Array {uint64_t* items=nullptr;uint32_t length=0,reserved=0;};static_assert(sizeof(Array)==16);
 using ActiveFn=int(*)(Array&);using PlayingFn=int(*)(uint64_t,uint32_t&,uint32_t*);using EventFn=uint32_t(*)(uint32_t);using ListFn=int(*)(uint64_t,uint64_t*,uint32_t&);
 using AllocFn=void*(*)(int,size_t);using FreeFn=void(*)(int,void*);using ThreadFn=void(*)();
 ActiveFn active{};PlayingFn playing{};EventFn event{};ListFn listeners{};AllocFn alloc{};FreeFn free{};ThreadFn initThread{},termThread{};
 Array objects;bool fault=false,threadReady=false,bound=false;uint64_t clipped=0,abandoned=0;
 bool Bind(){active=RealApi::Get<ActiveFn>("?GetActiveGameObjects@Query@SoundEngine@AK@@YA?AW4AKRESULT@@AEAV?$AkArray@_K_KU?$AkArrayAllocatorNoAlign@$0A@@@UAkGrowByPolicy_Proportional@@U?$AkAssignmentMovePolicy@_K@@@@@Z");playing=RealApi::Get<PlayingFn>("?GetPlayingIDsFromGameObject@Query@SoundEngine@AK@@YA?AW4AKRESULT@@_KAEAIPEAI@Z");event=RealApi::Get<EventFn>("?GetEventIDFromPlayingID@Query@SoundEngine@AK@@YAII@Z");listeners=RealApi::Get<ListFn>("?GetListeners@Query@SoundEngine@AK@@YA?AW4AKRESULT@@_KPEA_KAEAI@Z");alloc=RealApi::Get<AllocFn>("?Malloc@MemoryMgr@AK@@YAPEAXH_K@Z");free=RealApi::Get<FreeFn>("?Free@MemoryMgr@AK@@YAXHPEAX@Z");initThread=RealApi::Get<ThreadFn>("?InitForThread@MemoryMgr@AK@@YAXXZ");termThread=RealApi::Get<ThreadFn>("?TermForThread@MemoryMgr@AK@@YAXXZ");return bound=active&&playing&&event&&listeners&&alloc&&free&&initThread&&termThread;}
 int ReadActive(){if(!bound||fault)return -1;__try{if(!threadReady){initThread();threadReady=true;}if(!objects.items){objects.items=static_cast<uint64_t*>(alloc(0,4096*sizeof(uint64_t)));if(!objects.items)return 52;objects.reserved=4096;}objects.length=0;return active(objects);}__except(EXCEPTION_EXECUTE_HANDLER){fault=true;return -1;}}
 int Active(std::vector<uint64_t>& out)override{int r=ReadActive();if(r!=1)return r;if(objects.length>objects.reserved||objects.reserved>1000000){fault=true;return -2;}if(objects.length>4096)clipped++;out.assign(objects.items,objects.items+std::min(objects.length,4096u));return r;}
 int Playing(uint64_t object,uint32_t* ids,uint32_t& n)override{__try{return playing(object,n,ids);}__except(EXCEPTION_EXECUTE_HANDLER){fault=true;return -1;}}
 uint32_t Event(uint32_t id)override{__try{return event(id);}__except(EXCEPTION_EXECUTE_HANDLER){fault=true;return 0;}}
 int Listeners(uint64_t object,uint64_t* ids,uint32_t& n)override{__try{return listeners(object,ids,n);}__except(EXCEPTION_EXECUTE_HANDLER){fault=true;return -1;}}
 void Shutdown(bool initialized){if(!objects.items&&!threadReady)return;if(!initialized){objects={};threadReady=false;abandoned++;return;}__try{if(objects.items)free(0,objects.items);objects={};if(threadReady)termThread();threadReady=false;}__except(EXCEPTION_EXECUTE_HANDLER){fault=true;}}
};
static std::string ReadVoices(const RealVoiceApi& a,const EngineVoiceObserver& v,uint32_t token){
 std::ostringstream j;j<<"{\"token\":"<<token<<",\"bound\":"<<(a.bound?"true":"false")<<",\"fault\":"<<(a.fault?"true":"false")<<",\"polls\":"<<v.polls<<",\"active_objects\":"<<v.activeCount<<",\"active_result\":"<<v.activeResult<<",\"object_queries\":"<<v.objectQueries<<",\"errors\":"<<v.errors<<",\"truncated\":"<<v.truncated+a.clipped<<",\"budget_stops\":"<<v.budgetStops<<",\"max_poll_us\":"<<v.elapsedMaxUs<<",\"dedup_resets\":"<<v.dedupResets<<",\"last_seq\":"<<v.sequence<<",\"rows\":[";
 uint64_t first=v.sequence>64?v.sequence-63:1;bool comma=false;
 for(uint64_t seq=first;seq<=v.sequence;seq++){auto& r=v.rows[(seq-1)%64];if(comma)j<<",";comma=true;j<<"{\"seq\":"<<r.seq<<",\"tick_ms\":"<<r.tick<<",\"object\":"<<r.object<<",\"playing\":"<<r.playing<<",\"event\":"<<r.event<<",\"listener_result\":"<<r.listenerResult<<",\"listener_count\":"<<r.listenerCount<<",\"listeners\":[";for(uint32_t i=0;i<std::min(r.listenerCount,8u);i++){if(i)j<<",";j<<r.listeners[i];}j<<"]}";}
 j<<"]}";return j.str();
}

struct Endpoint {uint32_t id=0;unsigned matches=0;std::string name;ComPtr<IAudioMeterInformation> meter;};
static Endpoint FindEndpoint(RealApi& api){
 Endpoint result;ComPtr<IMMDeviceEnumerator> enumerator;
 if(FAILED(CoCreateInstance(__uuidof(MMDeviceEnumerator),nullptr,CLSCTX_ALL,IID_PPV_ARGS(&enumerator))))return result;
 ComPtr<IMMDeviceCollection> devices;if(FAILED(enumerator->EnumAudioEndpoints(eRender,DEVICE_STATE_ACTIVE,&devices)))return result;UINT count=0;devices->GetCount(&count);
 for(UINT i=0;i<count;i++){
  ComPtr<IMMDevice> d;ComPtr<IPropertyStore> props;if(FAILED(devices->Item(i,&d))||FAILED(d->OpenPropertyStore(STGM_READ,&props)))continue;PROPVARIANT v;PropVariantInit(&v);if(FAILED(props->GetValue(PKEY_Device_FriendlyName,&v)))continue;
  std::wstring name=v.vt==VT_LPWSTR?v.pwszVal:L"";PropVariantClear(&v);
  if(name.find(L"DualSense")==std::wstring::npos&&name.find(L"Wireless Controller")==std::wstring::npos)continue;
  ComPtr<IAudioClient> client;if(FAILED(d->Activate(__uuidof(IAudioClient),CLSCTX_ALL,nullptr,reinterpret_cast<void**>(client.GetAddressOf()))))continue;
  WAVEFORMATEX* format{};if(FAILED(client->GetMixFormat(&format)))continue;bool four=format->nChannels==4&&format->nSamplesPerSec==48000;CoTaskMemFree(format);if(!four)continue;
  d->Activate(__uuidof(IAudioMeterInformation),CLSCTX_ALL,nullptr,reinterpret_cast<void**>(result.meter.GetAddressOf()));
  result.matches++;result.name=Utf8(name);result.id=api.Device(d.Get());
 }
 if(result.matches!=1)result.id=0;return result;
}
static std::string ReadConditions(RealApi& api){
 std::ostringstream j;j<<"{\"rtpc\":[";bool first=true;
 for(uint32_t id:SpeakerRtpcs){float value=0;int type=1;int result=api.Rtpc(id,value,type);if(!first)j<<",";first=false;j<<"{\"id\":"<<id<<",\"result\":"<<result<<",\"value\":"<<(std::isfinite(value)?value:0)<<",\"scope\":"<<type<<"}";}
 j<<"],\"states\":[";first=true;std::vector<uint32_t> values;
 for(uint32_t group:SpeakerStateGroups){uint32_t value=0;int result=api.State(group,value);values.push_back(result==1?value:0);if(!first)j<<",";first=false;j<<"{\"group\":"<<group<<",\"result\":"<<result<<",\"state\":"<<value<<"}";}
 j<<"],\"active_mute_buses\":[";first=true;
 for(auto c:SpeakerMutes){size_t i=0;for(uint32_t group:SpeakerStateGroups){if(group==c.group&&values[i]==c.state){if(!first)j<<",";first=false;j<<"{\"bus\":"<<c.bus<<",\"group\":"<<c.group<<",\"state\":"<<c.state<<"}";}i++;}}
 j<<"]}";return j.str();
}
static void WriteStatus(const std::wstring& folder,const std::string& json){
 std::wstring path=folder+L"\\onimusha_engine_speaker_status.json",temp=path+L".tmp";
 {std::ofstream out(temp,std::ios::binary|std::ios::trunc);out<<json;}
 MoveFileExW(temp.c_str(),path.c_str(),MOVEFILE_REPLACE_EXISTING);
}
static unsigned __stdcall Run(void*){
 wchar_t filename[32768]{};GetModuleFileNameW(moduleHandle,filename,32768);std::wstring data=Parent(Parent(filename))+L"\\data";CreateDirectoryW(data.c_str(),nullptr);
 GetModuleFileNameW(nullptr,filename,32768);bool identity=FileHash(filename)==ExpectedHash;
 RealApi api;RealVoiceApi voiceApi;EngineVoiceObserver voices(voiceApi);uint32_t voiceToken=0;uint64_t nextVoice=0;bool wasObserving=false;bool exported=identity&&api.Bind();EngineRoute route(api);
 if(!exported){WriteStatus(data,"{\"version\":\"3.22.8\",\"exports_verified\":false,\"reason\":\"binary_hash_or_exports_mismatch\"}");return 0;}
 voiceApi.Bind();
 std::wstring name=L"Local\\Onimusha.EngineSpeaker."+std::to_wstring(GetCurrentProcessId());
 HANDLE map=CreateFileMappingW(INVALID_HANDLE_VALUE,nullptr,PAGE_READWRITE,0,64,name.c_str());
 auto lease=map?static_cast<LeaseData*>(MapViewOfFile(map,FILE_MAP_READ,0,0,64)):nullptr;
 if(!lease){WriteStatus(data,"{\"version\":\"3.22.8\",\"exports_verified\":true,\"reason\":\"lease_map_failed\"}");if(map)CloseHandle(map);return 0;}
 HRESULT com=CoInitializeEx(nullptr,COINIT_MULTITHREADED);LARGE_INTEGER frequency{};QueryPerformanceFrequency(&frequency);uint64_t nextDevice=0,lastStatus=0,nextConfig=0;uint32_t mainConfig=0;Endpoint endpoint;std::string previous;float endpointPeaks[4]{};uint32_t meterQueries=0,lastToken=0;uint64_t nextConditions=0;std::string conditions="{}";
 for(;;){
  uint64_t now=GetTickCount64();LARGE_INTEGER tick{};QueryPerformanceCounter(&tick);
  bool valid=lease->magic==0x4f485350u&&lease->version==1&&lease->owner!=0&&lease->beat>0&&(tick.QuadPart-lease->beat)>=0&&(tick.QuadPart-lease->beat)<frequency.QuadPart;
  bool initialized=!api.exception&&api.Initialized();
  if(!initialized)mainConfig=0;else if(now>=nextConfig||mainConfig==0){mainConfig=api.Config(0);nextConfig=now+1000;}
  if(initialized&&valid&&now>=nextDevice){endpoint=FindEndpoint(api);nextDevice=now+2000;}
  if(valid&&lease->token!=lastToken){lastToken=lease->token;for(float& p:endpointPeaks)p=0;meterQueries=0;}
  if(valid&&lease->mode==2&&endpoint.meter){UINT n=0;if(SUCCEEDED(endpoint.meter->GetMeteringChannelCount(&n))&&n==4){float peaks[4]{};if(SUCCEEDED(endpoint.meter->GetChannelsPeakValues(4,peaks))){meterQueries++;for(int i=0;i<4;i++)endpointPeaks[i]=std::max(endpointPeaks[i],peaks[i]);}}}
  if(initialized&&valid&&now>=nextConditions){conditions=ReadConditions(api);api.InspectExisting();nextConditions=now+1000;}
  bool observing=initialized&&valid&&(lease->mode==1||lease->mode==2)&&(lease->reserved&2)!=0;
  if(observing){if(voiceToken!=lease->token){voiceToken=lease->token;voices.Reset();voiceApi.fault=false;voiceApi.clipped=0;nextVoice=0;}if(now>=nextVoice){voices.Poll(now,[&](){LARGE_INTEGER q{};QueryPerformanceCounter(&q);return static_cast<uint64_t>((q.QuadPart/frequency.QuadPart)*1000000+((q.QuadPart%frequency.QuadPart)*1000000)/frequency.QuadPart);});nextVoice=now+100;}}
  if(wasObserving&&!observing)voiceApi.Shutdown(initialized);wasObserving=observing;
  bool ready=initialized&&(mainConfig&255)!=0;
  api.spatial=false;api.existing.requested=valid?*reinterpret_cast<const uint64_t*>(reinterpret_cast<const unsigned char*>(lease)+40):0;
  if(route.stage==EngineRoute::Stage::Running&&api.listener.owned&&api.listener.Sync()!=1)route.Fail(now,"speaker_listener_pose_failed");
  route.Tick(ready,valid,valid?static_cast<int>(lease->mode):0,valid&&lease->audible!=0,valid?lease->volume:0,endpoint.id,valid?lease->token:0,now);
  if(api.exception){route.fault=true;route.reason="native_api_exception_game_restart_required";}
  std::ostringstream status;status<<"{\"version\":\"3.22.8\",\"game_pid\":"<<GetCurrentProcessId()<<",\"exports_verified\":true,\"initialized\":"<<(initialized?"true":"false")<<",\"main_channels\":"<<(mainConfig&255)<<",\"lease_alive\":"<<(valid?"true":"false")<<",\"device_id\":"<<endpoint.id<<",\"endpoint_matches\":"<<endpoint.matches<<",\"endpoint\":\""<<Escape(endpoint.name)<<"\",\"bank_loaded\":"<<(route.bank?"true":"false")<<",\"output_opened\":"<<(route.output?"true":"false")<<",\"route_requested\":"<<(route.routed?"true":"false")<<",\"fault\":"<<(route.fault?"true":"false")<<",\"reason\":\""<<route.reason<<"\",\"error\":\""<<route.error<<"\",\"load_result\":"<<route.loadResult<<",\"add_result\":"<<route.addResult<<",\"bus_result\":"<<route.busResult<<",\"restore_result\":"<<route.restoreResult<<",\"remove_result\":"<<route.removeResult<<",\"unload_result\":"<<route.unloadResult<<",\"volume_result\":"<<route.volumeResult<<",\"speaker_level_result\":"<<route.levelResult<<",\"speaker_level_restore_result\":"<<route.levelRestoreResult<<",\"gain\":"<<route.gain<<",\"endpoint_meter_queries\":"<<meterQueries<<",\"endpoint_all_app_peaks\":["<<endpointPeaks[0]<<","<<endpointPeaks[1]<<","<<endpointPeaks[2]<<","<<endpointPeaks[3]<<"],\"conditions\":"<<conditions<<",\"existing_listener\":{\"requested\":"<<api.existing.requested<<",\"effective\":"<<api.existing.effective<<",\"pose_result\":"<<api.existing.poseResult<<",\"spatial_result\":"<<api.existing.spatialResult<<",\"spatialized\":"<<(api.existing.spatialized?"true":"false")<<",\"channel_config\":"<<api.existing.channelConfig<<",\"main_pose_result\":"<<api.existing.mainPoseResult<<",\"reason\":\""<<api.existingReason<<"\"},\"engine_voices\":"<<ReadVoices(voiceApi,voices,voiceToken)<<",\"spatial_requested\":"<<(api.spatial?"true":"false")<<",\"speaker_listener\":{\"owned\":"<<(api.listener.owned?"true":"false")<<",\"linked\":"<<(api.listener.linked?"true":"false")<<",\"source\":"<<api.listener.source<<",\"source_count\":"<<api.listener.sourceCount<<",\"prepare_result\":"<<api.listener.prepareResult<<",\"pose_result\":"<<api.listener.poseResult<<",\"link_result\":"<<api.listener.linkResult<<",\"unlink_result\":"<<api.listener.unlinkResult<<",\"release_result\":"<<api.listener.releaseResult<<"}}";
  std::string text=status.str();if((text!=previous&&now-lastStatus>=500)||now-lastStatus>=1000){WriteStatus(data,text);previous=text;lastStatus=now;}
  if(api.exception)break;
  Sleep(valid?100:500);
 }
 UnmapViewOfFile(lease);CloseHandle(map);if(SUCCEEDED(com))CoUninitialize();return 0;
}
struct PluginVersion {int major,minor,patch;const char* game_name;};
extern "C" __declspec(dllexport) void reframework_plugin_required_version(PluginVersion* v){if(v){v->major=1;v->minor=0;v->patch=0;v->game_name=nullptr;}}
extern "C" __declspec(dllexport) bool reframework_plugin_initialize(const void*){
 wchar_t path[32768]{};GetModuleFileNameW(nullptr,path,32768);const wchar_t* leaf=wcsrchr(path,L'\\');if(_wcsicmp(leaf?leaf+1:path,L"OnimushaWotS.exe")!=0)return false;
 if(InterlockedCompareExchange(&started,1,0)!=0)return true;
 HMODULE pinned{};GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS|GET_MODULE_HANDLE_EX_FLAG_PIN,reinterpret_cast<LPCWSTR>(&reframework_plugin_initialize),&pinned);
 uintptr_t thread=_beginthreadex(nullptr,0,Run,nullptr,0,nullptr);if(!thread)return false;CloseHandle(reinterpret_cast<HANDLE>(thread));return true;
}
BOOL APIENTRY DllMain(HMODULE m,DWORD why,LPVOID){if(why==DLL_PROCESS_ATTACH)moduleHandle=m;return TRUE;}
