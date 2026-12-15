#define WIN32_LEAN_AND_MEAN
#define _WIN32_WINNT 0x0A00
#include <windows.h>
#include <userenv.h>
#include <aclapi.h>
#include <sddl.h>
#include <string>
#include <vector>
#pragma comment(lib,"userenv.lib")
#pragma comment(lib,"advapi32.lib")
namespace {
struct Handle { HANDLE h{}; ~Handle(){if(h) CloseHandle(h);} };
struct Profile {
    PCWSTR name; PSID sid{}; bool registered=false;
    ~Profile(){if(sid)FreeSid(sid);if(registered)DeleteAppContainerProfile(name);}
};
struct Attributes {
    LPPROC_THREAD_ATTRIBUTE_LIST p{};
    ~Attributes(){if(p) DeleteProcThreadAttributeList(p);}
};
DWORD grant(PCWSTR root,PSID sid,bool readOnly,DWORD* stage){
    EXPLICIT_ACCESSW entry{};
    entry.grfAccessPermissions=FILE_GENERIC_READ|FILE_GENERIC_EXECUTE|(readOnly?0:(FILE_GENERIC_WRITE|DELETE));
    entry.grfAccessMode=GRANT_ACCESS;
    entry.grfInheritance=SUB_CONTAINERS_AND_OBJECTS_INHERIT;
    entry.Trustee.TrusteeForm=TRUSTEE_IS_SID;
    entry.Trustee.ptstrName=static_cast<LPWSTR>(sid);
    PACL oldAcl=nullptr,acl=nullptr;
    PSECURITY_DESCRIPTOR sd=nullptr;
    DWORD err=GetNamedSecurityInfoW(root,SE_FILE_OBJECT,DACL_SECURITY_INFORMATION,nullptr,nullptr,&oldAcl,nullptr,&sd);
    if(err) return err;
    err=SetEntriesInAclW(1,&entry,oldAcl,&acl);
    *stage+=10;
    if(!err) err=SetNamedSecurityInfoW(const_cast<LPWSTR>(root),SE_FILE_OBJECT,DACL_SECURITY_INFORMATION,nullptr,nullptr,acl,nullptr);
    LocalFree(sd);LocalFree(acl);
    return err;
}
}
extern "C" __declspec(dllexport) DWORD WINAPI IsolatedExtractEx(PCWSTR exe,PCWSTR dir,PCWSTR name,BOOL cab,PCWSTR runtime,DWORD* stage) noexcept try {
    *stage=1;
    Profile profile{name};
    HRESULT hr=CreateAppContainerProfile(name,name,name,nullptr,0,&profile.sid);
    profile.registered=SUCCEEDED(hr);
    if(hr==HRESULT_FROM_WIN32(ERROR_FILE_NOT_FOUND))
        hr=DeriveAppContainerSidFromAppContainerName(name,&profile.sid);
    if(FAILED(hr)) return HRESULT_CODE(hr);
    *stage=2;
    const std::wstring base(dir);
    std::wstring work=base+L"\\work";
    PSECURITY_DESCRIPTOR label=nullptr;
    if(!ConvertStringSecurityDescriptorToSecurityDescriptorW(L"S:(ML;OICI;NW;;;LW)",SDDL_REVISION_1,&label,nullptr)) return GetLastError();
    SECURITY_ATTRIBUTES security{sizeof(SECURITY_ATTRIBUTES),label,FALSE};
    DWORD err=CreateDirectoryW(work.c_str(),&security)?0:GetLastError();
    LocalFree(label);
    if(err) return err;
    *stage=8;
    const auto source=cab?L"\\source.cab":L"\\source.zip";
    const auto input=base+source, target=work+source;
    // The extended caller supplies a disposable staging copy. Preserve input for the legacy export.
    if(!(runtime?MoveFileW(input.c_str(),target.c_str()):CopyFileW(input.c_str(),target.c_str(),TRUE)))return GetLastError();
    dir=work.c_str();
    err=grant(dir,profile.sid,false,stage);
    if(err) return err;
    *stage=3;
    if(runtime) err=grant(runtime,profile.sid,true,stage);
    if(err) return err;
    *stage=4;
    Handle job{CreateJobObjectW(nullptr,nullptr)};
    if(!job.h) return GetLastError();
    JOBOBJECT_EXTENDED_LIMIT_INFORMATION limits{};
    limits.BasicLimitInformation.LimitFlags=JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE|JOB_OBJECT_LIMIT_ACTIVE_PROCESS|JOB_OBJECT_LIMIT_JOB_MEMORY;
    limits.BasicLimitInformation.ActiveProcessLimit=1;
    limits.JobMemoryLimit=512ull*1024*1024;
    if(!SetInformationJobObject(job.h,JobObjectExtendedLimitInformation,&limits,sizeof(limits))) return GetLastError();
    SIZE_T size=0;
    InitializeProcThreadAttributeList(nullptr,1,0,&size);
    std::vector<BYTE> buffer(size);
    auto p=reinterpret_cast<LPPROC_THREAD_ATTRIBUTE_LIST>(buffer.data());
    if(!InitializeProcThreadAttributeList(p,1,0,&size)) return GetLastError();
    Attributes attributes{p};
    SECURITY_CAPABILITIES caps{};caps.AppContainerSid=profile.sid;
    if(!UpdateProcThreadAttribute(p,0,PROC_THREAD_ATTRIBUTE_SECURITY_CAPABILITIES,&caps,sizeof(caps),nullptr,nullptr)) return GetLastError();
    STARTUPINFOEXW start{};start.StartupInfo.cb=sizeof(start);start.lpAttributeList=p;
    PROCESS_INFORMATION child{};
    std::wstring cmd=std::wstring(L"\"")+exe+L"\" "+(cab?L"cab":L"zip");
    *stage=5;
    if(!CreateProcessW(exe,cmd.data(),nullptr,nullptr,FALSE,EXTENDED_STARTUPINFO_PRESENT|CREATE_SUSPENDED|CREATE_NO_WINDOW,
        nullptr,dir,&start.StartupInfo,&child)) return GetLastError();
    *stage=6;
    Handle process{child.hProcess},thread{child.hThread};
    if(!AssignProcessToJobObject(job.h,process.h) || ResumeThread(thread.h)==DWORD(-1)){
        err=GetLastError();TerminateProcess(process.h,1);return err;
    }
    *stage=7;
    if(WaitForSingleObject(process.h,120000)!=WAIT_OBJECT_0) return ERROR_TIMEOUT;
    DWORD code=1;
    if(!GetExitCodeProcess(process.h,&code)) return GetLastError();
    if(code)return ERROR_INVALID_DATA;
    *stage=9;
    const auto result=work+L"\\expanded";
    return MoveFileW(result.c_str(),(base+L"\\expanded").c_str())?ERROR_SUCCESS:GetLastError();
} catch(...) {return ERROR_GEN_FAILURE;}
extern "C" __declspec(dllexport) DWORD WINAPI IsolatedExtract(PCWSTR exe,PCWSTR dir,PCWSTR name,BOOL cab) noexcept {
    DWORD stage=0;
    return IsolatedExtractEx(exe,dir,name,cab,nullptr,&stage);
}
