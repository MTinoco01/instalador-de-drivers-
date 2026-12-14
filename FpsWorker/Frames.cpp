#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <shellapi.h>
#include <evntrace.h>
#include <evntcons.h>
#include <string>
#include <thread>
#include <atomic>
#include <algorithm>
#include <cwctype>
#include <cstring>

namespace {
constexpr GUID dxgi={0xca11c036,0x0102,0x4a2d,{0xa6,0xad,0xf0,0x3c,0xfe,0xd5,0xd3,0xc9}};
constexpr GUID d3d9={0x783aca0a,0x790e,0x4d7f,{0x84,0x51,0xaa,0x85,0x05,0x11,0xc6,0xb9}};
struct Session {
    DWORD pid{};
    HANDLE pipe{};
    LONGLONG frequency{},previous{};
    UINT64 chain{};
    std::atomic_bool disconnected{};
    bool send(DWORD micros) {
        DWORD size=0;
        if(!WriteFile(pipe,&micros,sizeof micros,&size,nullptr)||size!=sizeof micros)disconnected=true;
        return !disconnected;
    }
};
void WINAPI Event(PEVENT_RECORD rec) {
    auto& s=*static_cast<Session*>(rec->UserContext);
    const auto& header=rec->EventHeader;
    if(header.ProcessId!=s.pid || s.disconnected)return;
    const auto id=header.EventDescriptor.Id;
    const bool modern=IsEqualGUID(header.ProviderId,dxgi);
    if(modern ? (id!=42 && id!=55) : (!IsEqualGUID(header.ProviderId,d3d9)||id!=1))return;
    unsigned width=(header.Flags&EVENT_HEADER_FLAG_32_BIT_HEADER)?4:8;
    if(rec->UserDataLength<width+4)return;
    UINT64 chain=0;
    DWORD flags=0;
    memcpy(&chain,rec->UserData,width);
    memcpy(&flags,static_cast<BYTE*>(rec->UserData)+width,4);
    if(modern && (flags&1))return; // DXGI_PRESENT_TEST
    auto now=header.TimeStamp.QuadPart;
    if(s.previous && now<=s.previous)return;
    if(!s.previous || now-s.previous>s.frequency*2){
        s.chain=chain;s.previous=now;return;
    }
    if(chain!=s.chain)return;
    auto interval=(now-s.previous)*1000000/s.frequency;
    s.previous=now;
    if(interval>0)s.send(static_cast<DWORD>(interval));
}
struct Trace {
    EVENT_TRACE_PROPERTIES properties{};
    wchar_t name[128]{};
    TRACEHANDLE handle{};
    ~Trace(){if(handle)ControlTraceW(handle,nullptr,&properties,EVENT_TRACE_CONTROL_STOP);}
};
DWORD capture(Session& s,HANDLE game,std::wstring name) {
    LARGE_INTEGER frequency{};
    QueryPerformanceFrequency(&frequency);
    s.frequency=frequency.QuadPart;
    Trace trace;
    auto& p=trace.properties;
    p.Wnode.BufferSize=sizeof(p)+sizeof(trace.name);
    p.Wnode.Flags=WNODE_FLAG_TRACED_GUID;
    p.Wnode.ClientContext=1;
    p.LoggerNameOffset=sizeof(p);
    p.LogFileMode=EVENT_TRACE_REAL_TIME_MODE;
    p.FlushTimer=1;
    p.BufferSize=64;
    p.MinimumBuffers=4;
    p.MaximumBuffers=32;
    auto rc=StartTraceW(&trace.handle,name.c_str(),&p);
    if(rc!=ERROR_SUCCESS){trace.handle=0;return rc;}
    EVENT_FILTER_DESCRIPTOR filter{reinterpret_cast<ULONGLONG>(&s.pid),sizeof(DWORD),EVENT_FILTER_TYPE_PID};
    ENABLE_TRACE_PARAMETERS opts{};
    opts.Version=ENABLE_TRACE_PARAMETERS_VERSION_2;
    opts.EnableFilterDesc=&filter;opts.FilterDescCount=1;
    for(const auto& provider:{dxgi,d3d9}){
        rc=EnableTraceEx2(trace.handle,&provider,EVENT_CONTROL_CODE_ENABLE_PROVIDER,TRACE_LEVEL_VERBOSE,0,0,2000,&opts);
        if(rc!=ERROR_SUCCESS)return rc;
    }
    EVENT_TRACE_LOGFILEW log{};
    log.LoggerName=name.data();
    log.ProcessTraceMode=PROCESS_TRACE_MODE_EVENT_RECORD|PROCESS_TRACE_MODE_REAL_TIME|PROCESS_TRACE_MODE_RAW_TIMESTAMP;
    log.EventRecordCallback=Event;log.Context=&s;
    auto reader=OpenTraceW(&log);
    if(reader==INVALID_PROCESSTRACE_HANDLE)return GetLastError();
    s.send(0); // ready
    std::thread consumer([&](){ProcessTrace(&reader,1,nullptr,nullptr);s.disconnected=true;});
    while(!s.disconnected && WaitForSingleObject(game,250)==WAIT_TIMEOUT){
        DWORD available=0;
        if(!PeekNamedPipe(s.pipe,nullptr,0,nullptr,&available,nullptr)||available)break;
    }
    s.disconnected=true;
    CloseTrace(reader);
    CancelSynchronousIo(consumer.native_handle());
    consumer.join();
    return 0;
}
bool number(const std::wstring& value){
    return !value.empty() && value.size()<=10 && std::all_of(value.begin(),value.end(),[](wchar_t c){return c>=L'0'&&c<=L'9';});
}
}
int WINAPI wWinMain(HINSTANCE,HINSTANCE,PWSTR,int) {
    SetDefaultDllDirectories(LOAD_LIBRARY_SEARCH_SYSTEM32);
    int argc=0;
    auto argv=CommandLineToArgvW(GetCommandLineW(),&argc);
    if(!argv||argc!=5)return ERROR_INVALID_PARAMETER;
    std::wstring token=argv[1],ui=argv[2],target=argv[3],ticks=argv[4];
    LocalFree(argv);
    if(token.size()!=32||token.find_first_not_of(L"0123456789abcdef")!=std::wstring::npos||
        !number(ui)||!number(target)||ticks.size()!=18||ticks.find_first_not_of(L"0123456789")!=std::wstring::npos)return ERROR_INVALID_PARAMETER;
    DWORD parent=wcstoul(ui.c_str(),nullptr,10);
    Session s;
    s.pid=wcstoul(target.c_str(),nullptr,10);
    DWORD session=0,other=0;
    if(!ProcessIdToSessionId(GetCurrentProcessId(),&session)||!ProcessIdToSessionId(s.pid,&other)||session!=other||
       !ProcessIdToSessionId(parent,&other)||session!=other||!session)return ERROR_INVALID_PARAMETER;
    auto game=OpenProcess(SYNCHRONIZE|PROCESS_QUERY_LIMITED_INFORMATION,FALSE,s.pid);
    if(!game)return ERROR_NOT_FOUND;
    FILETIME start{},exit{},kernel{},user{};
    if(!GetProcessTimes(game,&start,&exit,&kernel,&user)||
        ((UINT64(start.dwHighDateTime)<<32)|start.dwLowDateTime)!=_wcstoui64(ticks.c_str(),nullptr,10))return ERROR_NOT_FOUND;
    std::wstring name=L"MTinocoFrames"+token;
    s.pipe=CreateFileW((L"\\\\.\\pipe\\"+name).c_str(),GENERIC_READ|GENERIC_WRITE,0,nullptr,OPEN_EXISTING,
        SECURITY_SQOS_PRESENT|SECURITY_IDENTIFICATION,nullptr);
    if(s.pipe==INVALID_HANDLE_VALUE)return ERROR_PIPE_NOT_CONNECTED;
    ULONG server=0;
    if(!GetNamedPipeServerProcessId(s.pipe,&server)||server!=parent)return ERROR_PIPE_NOT_CONNECTED;
    auto result=capture(s,game,name);
    CloseHandle(s.pipe);CloseHandle(game);
    return static_cast<int>(result);
}
