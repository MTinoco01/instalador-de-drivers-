#define WIN32_LEAN_AND_MEAN
#define _WIN32_WINNT 0x0A00
#include <windows.h>
#include <cfgmgr32.h>
#include <atomic>
#include <cstdint>
#include <new>
#include <cwchar>

// O callback só incrementa o contador. CM_Unregister_Notification espera
// callbacks em curso, por isso a liberação ocorre fora do callback.
struct Watch final {
    HCMNOTIFICATION registration{};
    std::atomic<std::uint64_t> revision{0};
};
static DWORD CALLBACK changed(HCMNOTIFICATION, void* context, CM_NOTIFY_ACTION,
                              PCM_NOTIFY_EVENT_DATA, DWORD) noexcept {
    static_cast<Watch*>(context)->revision.fetch_add(1, std::memory_order_relaxed);
    return ERROR_SUCCESS;
}

extern "C" __declspec(dllexport) CONFIGRET WINAPI
WatchOpen(const wchar_t* instance, Watch** result) noexcept {
    if (!result) return CR_INVALID_POINTER;
    *result = nullptr;
    CM_NOTIFY_FILTER f{};
    f.cbSize = sizeof(f);
    if (instance) {
        f.FilterType = CM_NOTIFY_FILTER_TYPE_DEVICEINSTANCE;
        if (!*instance || wcsnlen_s(instance, MAX_DEVICE_ID_LEN) >= MAX_DEVICE_ID_LEN)
            return CR_INVALID_DATA;
        wcscpy_s(f.u.DeviceInstance.InstanceId, MAX_DEVICE_ID_LEN, instance);
    } else {
        f.FilterType = CM_NOTIFY_FILTER_TYPE_DEVICEINTERFACE;
        f.Flags = CM_NOTIFY_FILTER_FLAG_ALL_INTERFACE_CLASSES;
    }
    auto* w = new(std::nothrow) Watch;
    if (!w) return CR_OUT_OF_MEMORY;
    const auto cr = CM_Register_Notification(&f, w, changed, &w->registration);
    if (cr != CR_SUCCESS) { delete w; return cr; }
    *result = w;
    return CR_SUCCESS;
}

extern "C" __declspec(dllexport) std::uint64_t WINAPI WatchRevision(Watch* w) noexcept {
    return w->revision.load(std::memory_order_relaxed);
}

extern "C" __declspec(dllexport) CONFIGRET WINAPI WatchClose(Watch* w) noexcept {
    if (!w) return CR_INVALID_POINTER;
    const auto cr = CM_Unregister_Notification(w->registration);
    // Se o Windows ainda puder chamar o callback, manter o contexto vivo.
    if (cr == CR_SUCCESS) delete w;
    return cr;
}
