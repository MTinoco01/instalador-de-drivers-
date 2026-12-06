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
    PCWSTR name; PSID sid{};
    ~Profile(){if(sid){FreeSid(sid);DeleteAppContainerProfile(name);}}
};
struct Attributes {
    LPPROC_THREAD_ATTRIBUTE_LIST p{};
    ~Attributes(){if(p) DeleteProcThreadAttributeList(p);}
};
DWORD grant(PCWSTR root,PSID sid){
    EXPLICIT_ACCESSW entry{};
    entry.grfAccessPermissions=FILE_GENERIC_READ|FILE_GENERIC_WRITE|FILE_GENERIC_EXECUTE|DELETE;
    entry.grfAccessMode=GRANT_ACCESS;
    entry.grfInheritance=SUB_CONTAINERS_AND_OBJECTS_INHERIT;
    entry.Trustee.TrusteeForm=TRUSTEE_IS_SID;
    entry.Trustee.ptstrName=static_cast<LPWSTR>(sid);
    PACL oldAcl=nullptr,acl=nullptr;
    PSECURITY_DESCRIPTOR sd=nullptr;
    DWORD err=GetNamedSecurityInfoW(root,SE_FILE_OBJECT,DACL_SECURITY_INFORMATION,nullptr,nullptr,&oldAcl,nullptr,&sd);
    if(err) return err;
    err=SetEntriesInAclW(1,&entry,oldAcl,&acl);
    if(!err) err=SetNamedSecurityInfoW(const_cast<LPWSTR>(root),SE_FILE_OBJECT,DACL_SECURITY_INFORMATION,nullptr,nullptr,acl,nullptr);
    LocalFree(sd);LocalFree(acl);
    if(err) return err;
    if(!ConvertStringSecurityDescriptorToSecurityDescriptorW(L"S:(ML;OICI;NW;;;LW)",SDDL_REVISION_1,&sd,nullptr)) return GetLastError();
    BOOL present=FALSE,def=FALSE;PACL label=nullptr;
    if(!GetSecurityDescriptorSacl(sd,&present,&label,&def)||!present) err=ERROR_INVALID_SECURITY_DESCR;
    else err=SetNamedSecurityInfoW(const_cast<LPWSTR>(root),SE_FILE_OBJECT,LABEL_SECURITY_INFORMATION,nullptr,nullptr,nullptr,label);
    LocalFree(sd);
    return err;
}
}
extern "C" __declspec(dllexport) DWORD WINAPI IsolatedExtract(PCWSTR exe,PCWSTR dir,PCWSTR name,BOOL cab) noexcept try {
    Profile profile{name};
    HRESULT hr=CreateAppContainerProfile(name,name,name,nullptr,0,&profile.sid);
    if(FAILED(hr)) return HRESULT_CODE(hr);
    DWORD err=grant(dir,profile.sid);
    if(err) return err;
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
    if(!CreateProcessW(exe,cmd.data(),nullptr,nullptr,FALSE,EXTENDED_STARTUPINFO_PRESENT|CREATE_SUSPENDED|CREATE_NO_WINDOW,
        nullptr,dir,&start.StartupInfo,&child)) return GetLastError();
    Handle process{child.hProcess},thread{child.hThread};
    if(!AssignProcessToJobObject(job.h,process.h) || ResumeThread(thread.h)==DWORD(-1)){
        err=GetLastError();TerminateProcess(process.h,1);return err;
    }
    if(WaitForSingleObject(process.h,120000)!=WAIT_OBJECT_0) return ERROR_TIMEOUT;
    DWORD code=1;
    if(!GetExitCodeProcess(process.h,&code)) return GetLastError();
    return code?ERROR_INVALID_DATA:ERROR_SUCCESS;
} catch(...) {return ERROR_GEN_FAILURE;}
