#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <process.h>
#include <string>
#include <cwchar>

// Only the stable loader entry point is used. No Lua ABI, game memory offsets,
// SDK objects, audio/device calls, or game-thread waits occur in this module.
static HMODULE module_handle{};
static LONG started{};
struct PluginVersion { int major,minor,patch; const char* game_name; };
static std::wstring Parent(const std::wstring& path){auto n=path.find_last_of(L"\\/");return path.substr(0,n);}
static bool File(const std::wstring& path){DWORD a=GetFileAttributesW(path.c_str());return a!=INVALID_FILE_ATTRIBUTES&&!(a&FILE_ATTRIBUTE_DIRECTORY);}
static std::wstring Quote(const std::wstring& value){if(value.find(L'"')!=std::wstring::npos)return L"";return L"\""+value+L"\"";}
static std::wstring Read(const std::wstring& ini,const wchar_t* key){wchar_t b[32768]{};GetPrivateProfileStringW(L"OnimushaHaptics",key,L"",b,32768,ini.c_str());return b;}
static void Status(const std::wstring& folder,const char* reason,DWORD code){
    std::string text="{\"reason\":\""+std::string(reason)+"\",\"code\":"+std::to_string(code)+"}";
    HANDLE f=CreateFileW((folder+L"\\onimusha_haptics_loader_status.json").c_str(),GENERIC_WRITE,FILE_SHARE_READ,nullptr,CREATE_ALWAYS,FILE_ATTRIBUTE_NORMAL,nullptr);
    if(f!=INVALID_HANDLE_VALUE){DWORD n{};WriteFile(f,text.data(),static_cast<DWORD>(text.size()),&n,nullptr);CloseHandle(f);}
}
struct alignas(8) Heartbeat { LONG magic,version,parent,reserved; volatile LONG64 parent_tick,worker_tick; volatile LONG ready; };
static unsigned __stdcall Watch(void*){
    wchar_t b[32768]{};GetModuleFileNameW(module_handle,b,32768);std::wstring plugin_dir=Parent(b),ini=plugin_dir+L"\\OnimushaHapticsLoader.ini";
    std::wstring runtime=Read(ini,L"Runtime"),dotnet=Read(ini,L"Dotnet");
    std::wstring data=Parent(plugin_dir)+L"\\data";
    if(runtime.empty()||dotnet.empty()||!File(runtime+L"\\bin\\OnimushaDualSense.dll")||!File(dotnet)||Quote(runtime).empty()||Quote(dotnet).empty()) {Status(data,"invalid_installation",ERROR_FILE_NOT_FOUND);return 0;}
    FILETIME created{},exit{},kernel{},user{};if(!GetProcessTimes(GetCurrentProcess(),&created,&exit,&kernel,&user)){Status(data,"process_identity_error",GetLastError());return 0;}
    ULARGE_INTEGER stamp{};stamp.LowPart=created.dwLowDateTime;stamp.HighPart=created.dwHighDateTime;
    std::wstring map_name=L"Local\\OnimushaHaptics.Loader."+std::to_wstring(GetCurrentProcessId())+L"-"+std::to_wstring(stamp.QuadPart);
    HANDLE mapping=CreateFileMappingW(INVALID_HANDLE_VALUE,nullptr,PAGE_READWRITE,0,64,map_name.c_str());
    auto heartbeat=mapping?static_cast<Heartbeat*>(MapViewOfFile(mapping,FILE_MAP_ALL_ACCESS,0,0,64)):nullptr;
    if(!heartbeat){Status(data,"loader_lease_failed",GetLastError());if(mapping)CloseHandle(mapping);return 0;}
    ZeroMemory(heartbeat,64);heartbeat->magic=0x4f483431;heartbeat->version=1;heartbeat->parent=static_cast<LONG>(GetCurrentProcessId());
    LARGE_INTEGER frequency{};QueryPerformanceFrequency(&frequency);
    bool apphost=Read(ini,L"HostMode")==L"apphost";
    std::wstring args=Quote(dotnet)+(apphost?L" ":L" "+Quote(runtime+L"\\bin\\OnimushaDualSense.dll")+L" ")+L"supervise --game-pid "+std::to_wstring(GetCurrentProcessId())+L" --game-created "+std::to_wstring(stamp.QuadPart)+L" --loader-lease "+map_name;
    unsigned retries=0;
    for(;;){
        if(GetPrivateProfileIntW(L"OnimushaHaptics",L"Disabled",0,ini.c_str())!=0){Status(data,"disabled",0);UnmapViewOfFile(heartbeat);CloseHandle(mapping);return 0;}
        InterlockedExchange64(&heartbeat->worker_tick,0);InterlockedExchange(&heartbeat->ready,0);
        LARGE_INTEGER pulse{};QueryPerformanceCounter(&pulse);InterlockedExchange64(&heartbeat->parent_tick,pulse.QuadPart);
        STARTUPINFOW si{};si.cb=sizeof(si);si.dwFlags=STARTF_USESHOWWINDOW;si.wShowWindow=SW_HIDE;PROCESS_INFORMATION pi{};
        std::wstring command=args;ULONGLONG began=GetTickCount64();DWORD code=1;bool healthy_run=false;
        if(CreateProcessW(dotnet.c_str(),command.data(),nullptr,nullptr,FALSE,CREATE_NO_WINDOW,nullptr,runtime.c_str(),&si,&pi)){
            CloseHandle(pi.hThread);Status(data,"supervisor_started",pi.dwProcessId);
            // This is our private background thread, not an engine/render callback.
            ULONGLONG previous_poll=GetTickCount64(),grace_until=previous_poll+60000;bool ready_seen=false;
            for(;;){
                QueryPerformanceCounter(&pulse);InterlockedExchange64(&heartbeat->parent_tick,pulse.QuadPart);
                DWORD waited=WaitForSingleObject(pi.hProcess,1000);if(waited==WAIT_OBJECT_0)break;
                ULONGLONG poll=GetTickCount64();if(poll-previous_poll>15000)grace_until=poll+10000;previous_poll=poll;
                LONG64 tick=InterlockedCompareExchange64(&heartbeat->worker_tick,0,0);
                double age=tick?static_cast<double>(pulse.QuadPart-tick)/static_cast<double>(frequency.QuadPart):1e9;
                if(heartbeat->ready&&age<2&&poll-began>60000)healthy_run=true;
                if((heartbeat->ready&&age>10&&poll>grace_until)||(heartbeat->ready==0&&poll-began>60000)){
                    Status(data,"supervisor_unresponsive",0);TerminateProcess(pi.hProcess,1);WaitForSingleObject(pi.hProcess,5000);break;
                }
                if(heartbeat->ready&&!ready_seen){ready_seen=true;grace_until=poll+10000;}
            }
            GetExitCodeProcess(pi.hProcess,&code);CloseHandle(pi.hProcess);
            if(healthy_run)retries=0;
        }else{code=GetLastError();Status(data,"supervisor_launch_failed",code);}
        if(code==64){UnmapViewOfFile(heartbeat);CloseHandle(mapping);return 0;}
        if(code==78||++retries>3){Status(data,"supervisor_restart_limit",code);UnmapViewOfFile(heartbeat);CloseHandle(mapping);return 0;}
        const DWORD waits[]{1000,2000,5000};Sleep(waits[retries-1]);
    }
}
extern "C" __declspec(dllexport) int oh_loader_abi(){return 1;}
extern "C" __declspec(dllexport) int oh_lease_probe(const wchar_t* name,int parent){
    HANDLE map=OpenFileMappingW(FILE_MAP_ALL_ACCESS,FALSE,name);if(!map)return 0;
    auto value=static_cast<Heartbeat*>(MapViewOfFile(map,FILE_MAP_ALL_ACCESS,0,0,64));int result=0;
    if(value&&value->magic==0x4f483431&&value->version==1&&value->parent==parent){LARGE_INTEGER tick{};QueryPerformanceCounter(&tick);InterlockedExchange64(&value->worker_tick,tick.QuadPart);InterlockedExchange(&value->ready,1);result=1;}
    if(value)UnmapViewOfFile(value);CloseHandle(map);return result;
}
extern "C" __declspec(dllexport) void reframework_plugin_required_version(PluginVersion* v){if(v){v->major=1;v->minor=0;v->patch=0;v->game_name=nullptr;}}
extern "C" __declspec(dllexport) bool reframework_plugin_initialize(const void*){
    wchar_t name[32768]{};GetModuleFileNameW(nullptr,name,32768);const wchar_t* base=wcsrchr(name,L'\\');base=base?base+1:name;
    if(_wcsicmp(base,L"OnimushaWotS.exe")!=0)return false;
    if(InterlockedCompareExchange(&started,1,0)!=0)return true;
    // Pin the module so an SDK/script reset cannot unload a live watch thread.
    HMODULE pinned{};GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS|GET_MODULE_HANDLE_EX_FLAG_PIN,reinterpret_cast<LPCWSTR>(&reframework_plugin_initialize),&pinned);
    uintptr_t thread=_beginthreadex(nullptr,0,Watch,nullptr,0,nullptr);if(!thread){InterlockedExchange(&started,0);return false;}CloseHandle(reinterpret_cast<HANDLE>(thread));return true;
}
BOOL APIENTRY DllMain(HMODULE instance,DWORD reason,LPVOID){if(reason==DLL_PROCESS_ATTACH)module_handle=instance;return TRUE;}
