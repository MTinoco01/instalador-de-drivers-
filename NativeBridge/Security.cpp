#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#define _WIN32_WINNT 0x0A00
#include <windows.h>
#include <objbase.h>
#include <setupapi.h>
#include <newdev.h>
#include <wincrypt.h>
#include <wintrust.h>
#include <softpub.h>
#include <mssip.h>
#include <mscat.h>
#include <bcrypt.h>
#include <srrestoreptapi.h>
#include <memory>
#include <vector>
#include <string>
#include <algorithm>
#pragma comment(lib,"wintrust.lib")
#pragma comment(lib,"bcrypt.lib")
#pragma comment(lib,"setupapi.lib")
#pragma comment(lib,"newdev.lib")
#define API extern "C" __declspec(dllexport) LONG WINAPI

namespace {
struct File {
    HANDLE h;
    explicit File(PCWSTR path):h(CreateFileW(path,GENERIC_READ,FILE_SHARE_READ,nullptr,OPEN_EXISTING,FILE_ATTRIBUTE_NORMAL,nullptr)){}
    ~File(){if(h!=INVALID_HANDLE_VALUE) CloseHandle(h);}
};
struct Catalog {
    HCATADMIN h{};
    ~Catalog(){if(h) CryptCATAdminReleaseContext(h,0);}
};
struct Hash {
    BCRYPT_HASH_HANDLE h{};
    ~Hash(){if(h) BCryptDestroyHash(h);}
};
struct Set {
    HDEVINFO h=SetupDiCreateDeviceInfoList(nullptr,nullptr);
    SP_DEVINFO_DATA d{sizeof(SP_DEVINFO_DATA)};
    bool list=false;
    ~Set(){
        if(h!=INVALID_HANDLE_VALUE){
            if(list) SetupDiDestroyDriverInfoList(h,&d,SPDIT_COMPATDRIVER);
            SetupDiDestroyDeviceInfoList(h);
        }
    }
    bool open(PCWSTR id){return h!=INVALID_HANDLE_VALUE && SetupDiOpenDeviceInfoW(h,id,nullptr,0,&d);}
};
LONG trust(GUID action,WINTRUST_DATA& data){
    data.cbStruct=sizeof(data);
    data.dwUIChoice=WTD_UI_NONE;
    data.fdwRevocationChecks=WTD_REVOKE_WHOLECHAIN;
    data.dwProvFlags=WTD_REVOCATION_CHECK_CHAIN_EXCLUDE_ROOT|WTD_DISABLE_MD2_MD4;
    data.dwStateAction=WTD_STATEACTION_VERIFY;
    const HWND noWindow=static_cast<HWND>(INVALID_HANDLE_VALUE);
    auto result=WinVerifyTrust(noWindow,&action,&data);
    data.dwStateAction=WTD_STATEACTION_CLOSE;
    WinVerifyTrust(noWindow,&action,&data);
    return result;
}
}

API VerifyFile(PCWSTR path) noexcept {
    WINTRUST_FILE_INFO file{sizeof(file)};
    file.pcwszFilePath=path;
    WINTRUST_DATA data{};
    data.dwUnionChoice=WTD_CHOICE_FILE;
    data.pFile=&file;
    GUID action=WINTRUST_ACTION_GENERIC_VERIFY_V2;
    return trust(action,data);
}

API VerifyMember(PCWSTR cat,PCWSTR path) noexcept try {
    File member(path);
    if(member.h==INVALID_HANDLE_VALUE) return HRESULT_FROM_WIN32(GetLastError());
    Catalog context;
    GUID driver=DRIVER_ACTION_VERIFY;
    if(!CryptCATAdminAcquireContext2(&context.h,&driver,BCRYPT_SHA256_ALGORITHM,nullptr,0)) return TRUST_E_FAIL;
    DWORD size=0;
    if(!CryptCATAdminCalcHashFromFileHandle2(context.h,member.h,&size,nullptr,0) || size!=32) return TRUST_E_BAD_DIGEST;
    BYTE hash[32]{};
    if(!CryptCATAdminCalcHashFromFileHandle2(context.h,member.h,&size,hash,0) || size!=32) return TRUST_E_BAD_DIGEST;
    constexpr wchar_t hex[]=L"0123456789ABCDEF";
    wchar_t tag[65]{};
    for(unsigned i=0;i<32;i++){tag[2*i]=hex[hash[i]>>4];tag[2*i+1]=hex[hash[i]&15];}
    WINTRUST_CATALOG_INFO info{};
    info.cbStruct=sizeof(info);
    info.pcwszCatalogFilePath=cat;
    info.pcwszMemberTag=tag;
    info.pcwszMemberFilePath=path;
    info.hMemberFile=member.h;
    info.pbCalculatedFileHash=hash;
    info.cbCalculatedFileHash=size;
    info.hCatAdmin=context.h;
    WINTRUST_DATA data{};
    data.dwUnionChoice=WTD_CHOICE_CATALOG;
    data.pCatalog=&info;
    DRIVER_VER_INFO policy{};
    policy.cbStruct=sizeof(policy);
    data.pPolicyCallbackData=&policy;
    auto result=trust(driver,data);
    if(policy.pcSignerCertContext) CertFreeCertificateContext(policy.pcSignerCertContext);
    return result;
} catch(...) {return E_FAIL;}
#pragma comment(lib,"crypt32.lib")

API HashFile256(PCWSTR path,BYTE* output) noexcept {
    File f(path);
    if(f.h==INVALID_HANDLE_VALUE) return HRESULT_FROM_WIN32(GetLastError());
    Hash hash;
    auto status=BCryptCreateHash(BCRYPT_SHA256_ALG_HANDLE,&hash.h,nullptr,0,nullptr,0,0);
    if(status<0) return status;
    BYTE buffer[32768];
    DWORD n=0;
    for(;;){
        if(!ReadFile(f.h,buffer,sizeof(buffer),&n,nullptr)) return HRESULT_FROM_WIN32(GetLastError());
        if(!n) break;
        status=BCryptHashData(hash.h,buffer,n,0);
        if(status<0) return status;
    }
    return BCryptFinishHash(hash.h,output,32,0);
}

API RestorePoint(PCWSTR label,LONGLONG* sequence,BOOL finish) noexcept {
    auto lib=LoadLibraryExW(L"srclient.dll",nullptr,LOAD_LIBRARY_SEARCH_SYSTEM32);
    if(!lib) return GetLastError();
    auto call=reinterpret_cast<BOOL (WINAPI*)(RESTOREPOINTINFOW*,STATEMGRSTATUS*)>(GetProcAddress(lib,"SRSetRestorePointW"));
    if(!call){FreeLibrary(lib);return ERROR_PROC_NOT_FOUND;}
    RESTOREPOINTINFOW point{};
    STATEMGRSTATUS status{};
    point.dwEventType=finish?END_SYSTEM_CHANGE:BEGIN_SYSTEM_CHANGE;
    point.dwRestorePtType=DEVICE_DRIVER_INSTALL;
    point.llSequenceNumber=finish?*sequence:0;
    wcsncpy_s(point.szDescription,label,_TRUNCATE);
    BOOL ok=call(&point,&status);
    DWORD err=status.nStatus;
    if(!ok && !err) err=ERROR_GEN_FAILURE;
    if(!finish) *sequence=status.llSequenceNumber;
    FreeLibrary(lib);
    return err;
}

// Seleção dirigida. O INF publicado foi identificado por SHA-256 no diretório INF do Windows.
// Não força substituição em todos os dispositivos da mesma família.
API BindExact(PCWSTR id,PCWSTR published,PCWSTR section,BOOL recovery,BOOL* reboot) noexcept try {
    Set s;
    if(!s.open(id)) return GetLastError();
    SP_DEVINSTALL_PARAMS_W options{sizeof(options)};
    if(!SetupDiGetDeviceInstallParamsW(s.h,&s.d,&options)) return GetLastError();
    options.Flags|=DI_QUIETINSTALL;
    if(!SetupDiSetDeviceInstallParamsW(s.h,&s.d,&options)) return GetLastError();
    if(!SetupDiBuildDriverInfoList(s.h,&s.d,SPDIT_COMPATDRIVER)) return GetLastError();
    s.list=true;
    DWORD best=MAXDWORD,rank=MAXDWORD,count=0;
    SP_DRVINFO_DATA_W selected{};
    for(DWORD i=0;;i++){
        SP_DRVINFO_DATA_W item{sizeof(item)};
        if(!SetupDiEnumDriverInfoW(s.h,&s.d,SPDIT_COMPATDRIVER,i,&item)){
            DWORD e=GetLastError(); if(e!=ERROR_NO_MORE_ITEMS) return e; break;
        }
        SP_DRVINSTALL_PARAMS params{sizeof(params)};
        if(!SetupDiGetDriverInstallParamsW(s.h,&s.d,&item,&params)) return GetLastError();
        best=std::min(best,params.Rank);
        DWORD needed=0;
        SetupDiGetDriverInfoDetailW(s.h,&s.d,&item,nullptr,0,&needed);
        if(needed<sizeof(SP_DRVINFO_DETAIL_DATA_W) || needed>1048576) return ERROR_INVALID_DATA;
        std::vector<BYTE> buffer(needed);
        auto detail=reinterpret_cast<PSP_DRVINFO_DETAIL_DATA_W>(buffer.data());
        detail->cbSize=sizeof(*detail);
        if(!SetupDiGetDriverInfoDetailW(s.h,&s.d,&item,detail,needed,nullptr)) return GetLastError();
        if(_wcsicmp(detail->InfFileName,published) || _wcsicmp(detail->SectionName,section)) continue;
        selected=item;rank=params.Rank;count++;
    }
    if(count!=1 || (!recovery && rank>best)) return ERROR_NOT_FOUND;
    return DiInstallDevice(nullptr,s.h,&s.d,&selected,0,reboot)?ERROR_SUCCESS:GetLastError();
} catch(...) {return ERROR_GEN_FAILURE;}

// Disponíveis na ABI para estratégias futuras. O fluxo normal usa apenas BindExact.
API RollbackPrevious(PCWSTR id,BOOL* reboot) noexcept {
    Set s;
    if(!s.open(id)) return GetLastError();
    return DiRollbackDriver(s.h,&s.d,nullptr,0,reboot)?ERROR_SUCCESS:GetLastError();
}
API InstallPackage(PCWSTR inf,BOOL* reboot) noexcept {
    return DiInstallDriverW(nullptr,inf,0,reboot)?ERROR_SUCCESS:GetLastError();
}



