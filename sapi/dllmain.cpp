#ifdef _WIN32
#include "clsid.h"
#include "sapi_engine.h"

#include <windows.h>
#include <string>

namespace neuvoice {
std::atomic<long> g_dll_ref_count{0};
HMODULE g_hmodule = nullptr;
} // namespace neuvoice

namespace {

HRESULT set_reg_sz(HKEY root, const wchar_t* subkey, const wchar_t* name, const wchar_t* value) {
    HKEY hKey = nullptr;
    LONG rc = RegCreateKeyExW(root, subkey, 0, nullptr, REG_OPTION_NON_VOLATILE,
                              KEY_WRITE, nullptr, &hKey, nullptr);
    if (rc != ERROR_SUCCESS) return HRESULT_FROM_WIN32(rc);
    DWORD bytes = static_cast<DWORD>((wcslen(value) + 1) * sizeof(wchar_t));
    rc = RegSetValueExW(hKey, name, 0, REG_SZ, reinterpret_cast<const BYTE*>(value), bytes);
    RegCloseKey(hKey);
    return HRESULT_FROM_WIN32(rc);
}

} // namespace

BOOL WINAPI DllMain(HINSTANCE hinstDLL, DWORD fdwReason, LPVOID /*lpvReserved*/) {
    if (fdwReason == DLL_PROCESS_ATTACH) {
        neuvoice::g_hmodule = hinstDLL;
        DisableThreadLibraryCalls(hinstDLL);
    }
    return TRUE;
}

STDAPI DllCanUnloadNow(void) {
    return (neuvoice::g_dll_ref_count.load() == 0) ? S_OK : S_FALSE;
}

STDAPI DllGetClassObject(REFCLSID rclsid, REFIID riid, LPVOID* ppv) {
    if (!ppv) return E_POINTER;
    *ppv = nullptr;
    if (!IsEqualCLSID(rclsid, CLSID_NeuVoiceSapiEngine)) {
        return CLASS_E_CLASSNOTAVAILABLE;
    }
    auto* factory = new (std::nothrow) neuvoice::NeuVoiceClassFactory();
    if (!factory) return E_OUTOFMEMORY;
    HRESULT hr = factory->QueryInterface(riid, ppv);
    factory->Release();
    return hr;
}

STDAPI DllRegisterServer(void) {
    wchar_t dll_path[MAX_PATH * 4]{};
    DWORD n = GetModuleFileNameW(neuvoice::g_hmodule, dll_path, static_cast<DWORD>(std::size(dll_path)));
    if (n == 0) return HRESULT_FROM_WIN32(GetLastError());

    std::wstring clsid_key = std::wstring(L"SOFTWARE\\Classes\\CLSID\\") + kClsidString;
    std::wstring inproc_key = clsid_key + L"\\InprocServer32";

    HRESULT hr = set_reg_sz(HKEY_LOCAL_MACHINE, clsid_key.c_str(), nullptr, L"NeuVoice SAPI 5 TTS Engine");
    if (FAILED(hr)) return hr;
    hr = set_reg_sz(HKEY_LOCAL_MACHINE, inproc_key.c_str(), nullptr, dll_path);
    if (FAILED(hr)) return hr;
    hr = set_reg_sz(HKEY_LOCAL_MACHINE, inproc_key.c_str(), L"ThreadingModel", L"Both");
    if (FAILED(hr)) return hr;

    std::wstring token_key = std::wstring(L"SOFTWARE\\Microsoft\\Speech\\Voices\\Tokens\\") + kVoiceTokenName;
    std::wstring attr_key = token_key + L"\\Attributes";

    hr = set_reg_sz(HKEY_LOCAL_MACHINE, token_key.c_str(), nullptr, L"NeuVoice");
    if (FAILED(hr)) return hr;
    hr = set_reg_sz(HKEY_LOCAL_MACHINE, token_key.c_str(), L"409", L"NeuVoice");
    if (FAILED(hr)) return hr;
    hr = set_reg_sz(HKEY_LOCAL_MACHINE, token_key.c_str(), L"CLSID", kClsidString);
    if (FAILED(hr)) return hr;

    hr = set_reg_sz(HKEY_LOCAL_MACHINE, attr_key.c_str(), L"Name", L"NeuVoice");
    if (FAILED(hr)) return hr;
    hr = set_reg_sz(HKEY_LOCAL_MACHINE, attr_key.c_str(), L"Vendor", L"NeuVoice");
    if (FAILED(hr)) return hr;
    hr = set_reg_sz(HKEY_LOCAL_MACHINE, attr_key.c_str(), L"Language", L"409");
    if (FAILED(hr)) return hr;
    hr = set_reg_sz(HKEY_LOCAL_MACHINE, attr_key.c_str(), L"Gender", L"Neutral");
    if (FAILED(hr)) return hr;
    hr = set_reg_sz(HKEY_LOCAL_MACHINE, attr_key.c_str(), L"Age", L"Adult");
    return hr;
}

STDAPI DllUnregisterServer(void) {
    std::wstring clsid_key = std::wstring(L"SOFTWARE\\Classes\\CLSID\\") + kClsidString;
    std::wstring token_key = std::wstring(L"SOFTWARE\\Microsoft\\Speech\\Voices\\Tokens\\") + kVoiceTokenName;
    RegDeleteTreeW(HKEY_LOCAL_MACHINE, token_key.c_str());
    RegDeleteTreeW(HKEY_LOCAL_MACHINE, clsid_key.c_str());
    return S_OK;
}
#endif
