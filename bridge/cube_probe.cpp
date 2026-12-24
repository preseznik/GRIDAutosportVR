// Test only (-gasvrcubeprobe=N, every Nth submitted frame of a race scene): the reflection cube maps.
// Every cube map the game can render to is remembered when it is created; each sampled frame appends
// its six faces, point-sampled to at most 64x64, to cubes.bin in the session folder, so a face that
// goes missing (user report, 23 Dec: car reflections turning on and off in a replay) shows up.
// A desktop session (-gasvrmode=desktop) is sampled at each Present instead, with its picture, for
// comparison with the game's own rendering.
// Record: UINT32 magic 'CUBE', frame, cube, width, format, bytes per pixel, sampled size, replay; then
// the faces' rows. Magic 'BACK': the desktop picture, width, height in place of cube, width.
#include "bridge_api.h"
#include <windows.h>
#include <d3d11.h>
#include <dxgi.h>
#include <algorithm>
#include <cstdio>
#include <cstring>
#include <cwchar>
#include <mutex>
#include <share.h>
#include <vector>

namespace {
using TextureFn = HRESULT(STDMETHODCALLTYPE*)(ID3D11Device*, const D3D11_TEXTURE2D_DESC*, const D3D11_SUBRESOURCE_DATA*, ID3D11Texture2D**);
TextureFn stockCreate;
std::mutex lock;
std::vector<ID3D11Texture2D*> cubes;
unsigned every, records;
wchar_t path[MAX_PATH];

HRESULT STDMETHODCALLTYPE create(ID3D11Device* device, const D3D11_TEXTURE2D_DESC* desc, const D3D11_SUBRESOURCE_DATA* data, ID3D11Texture2D** texture) {
    const HRESULT hr = stockCreate(device, desc, data, texture);
    if (SUCCEEDED(hr) && desc && texture && *texture && (desc->MiscFlags & D3D11_RESOURCE_MISC_TEXTURECUBE) && (desc->BindFlags & D3D11_BIND_RENDER_TARGET)) {
        std::lock_guard<std::mutex> guard(lock);
        (*texture)->AddRef(); // Kept for the run: a test only build option.
        cubes.push_back(*texture);
        AutosportLog("Cube probe: cube %u %ux%u array=%u mips=%u format=%u bind=%X misc=%X", unsigned(cubes.size() - 1), desc->Width, desc->Height,
                     desc->ArraySize, desc->MipLevels, unsigned(desc->Format), desc->BindFlags, desc->MiscFlags);
    }
    return hr;
}
UINT pixelBytes(DXGI_FORMAT format) {
    if (format >= DXGI_FORMAT_R16G16B16A16_TYPELESS && format <= DXGI_FORMAT_R16G16B16A16_SINT) return 8;
    if (format >= DXGI_FORMAT_R10G10B10A2_TYPELESS && format <= DXGI_FORMAT_R8G8B8A8_SINT) return 4;
    if (format >= DXGI_FORMAT_B8G8R8A8_UNORM && format <= DXGI_FORMAT_B8G8R8X8_UNORM_SRGB) return 4;
    return 0;
}
using PresentFn = HRESULT(STDMETHODCALLTYPE*)(IDXGISwapChain*, UINT, UINT);
PresentFn stockPresent;
void recordPicture(ID3D11Device* device, ID3D11DeviceContext* context, IDXGISwapChain* chain, unsigned present) {
    ID3D11Texture2D *back = nullptr, *staging = nullptr;
    if (FAILED(chain->GetBuffer(0, IID_PPV_ARGS(&back)))) return;
    D3D11_TEXTURE2D_DESC desc{};
    back->GetDesc(&desc);
    const UINT bytes = pixelBytes(desc.Format), width = (std::min)(desc.Width, 640u), height = width * desc.Height / desc.Width;
    desc.MiscFlags = 0; desc.BindFlags = 0; desc.Usage = D3D11_USAGE_STAGING; desc.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
    if (bytes == 4 && desc.SampleDesc.Count == 1 && SUCCEEDED(stockCreate(device, &desc, nullptr, &staging))) {
        context->CopyResource(staging, back);
        D3D11_MAPPED_SUBRESOURCE data{};
        FILE* file = _wfsopen(path, L"ab", _SH_DENYWR);
        if (file && SUCCEEDED(context->Map(staging, 0, D3D11_MAP_READ, 0, &data))) {
            const UINT header[8] = {0x4B434142, present, width, height, UINT(desc.Format), bytes, 0, 0};
            fwrite(header, sizeof(header), 1, file);
            for (UINT y = 0; y < height; ++y)
                for (UINT x = 0; x < width; ++x)
                    fwrite(static_cast<const BYTE*>(data.pData) + size_t(y * desc.Height / height) * data.RowPitch + size_t(x * desc.Width / width) * 4, 4, 1, file);
            context->Unmap(staging, 0);
        }
        if (file) fclose(file);
        staging->Release();
    }
    back->Release();
}
HRESULT STDMETHODCALLTYPE present(IDXGISwapChain* chain, UINT sync, UINT flags) {
    static unsigned presents;
    ID3D11Device* device = nullptr;
    if (!(flags & DXGI_PRESENT_TEST) && SUCCEEDED(chain->GetDevice(IID_PPV_ARGS(&device)))) {
        ID3D11DeviceContext* context = nullptr;
        device->GetImmediateContext(&context);
        ++presents;
        AutosportCubeProbeFrame(device, context);
        if (presents % 20 == 0) recordPicture(device, context, chain, presents);
        context->Release();
        device->Release();
    }
    return stockPresent(chain, sync, flags);
}
void hookPresent(ID3D11Device* device) {
    // Every swap chain shares one vtable: take it from a throwaway one.
    HWND window = CreateWindowW(L"STATIC", L"", WS_POPUP, 0, 0, 16, 16, nullptr, nullptr, nullptr, nullptr);
    IDXGIDevice* dxgi = nullptr; IDXGIAdapter* adapter = nullptr; IDXGIFactory* factory = nullptr; IDXGISwapChain* chain = nullptr;
    DXGI_SWAP_CHAIN_DESC desc{};
    desc.BufferDesc.Width = desc.BufferDesc.Height = 16; desc.BufferDesc.Format = DXGI_FORMAT_R8G8B8A8_UNORM;
    desc.SampleDesc.Count = 1; desc.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT; desc.BufferCount = 1; desc.OutputWindow = window; desc.Windowed = TRUE;
    if (window && SUCCEEDED(device->QueryInterface(IID_PPV_ARGS(&dxgi))) && SUCCEEDED(dxgi->GetAdapter(&adapter)) &&
        SUCCEEDED(adapter->GetParent(IID_PPV_ARGS(&factory))) && SUCCEEDED(factory->CreateSwapChain(device, &desc, &chain))) {
        void** slot = *reinterpret_cast<void***>(chain) + 8;
        DWORD old{};
        if (VirtualProtect(slot, sizeof(void*), PAGE_EXECUTE_READWRITE, &old)) {
            stockPresent = reinterpret_cast<PresentFn>(*slot);
            *slot = reinterpret_cast<void*>(&present);
            VirtualProtect(slot, sizeof(void*), old, &old);
        }
    }
    AutosportLog("Cube probe: desktop Present hook=%d", stockPresent != nullptr);
    if (chain) chain->Release();
    if (factory) factory->Release();
    if (adapter) adapter->Release();
    if (dxgi) dxgi->Release();
    if (window) DestroyWindow(window);
}
} // namespace

void AutosportConfigureCubeProbe(ID3D11Device* device, const wchar_t* sessionFolder) {
    const wchar_t* option = wcsstr(GetCommandLineW(), L" -gasvrcubeprobe=");
    if (!option || stockCreate || !device || !sessionFolder || !*sessionFolder) return;
    every = unsigned(_wtoi(option + wcslen(L" -gasvrcubeprobe=")));
    if (!every) return;
    swprintf_s(path, L"%s\\cubes.bin", sessionFolder);
    void** slot = *reinterpret_cast<void***>(device) + 5;
    DWORD old{};
    if (!VirtualProtect(slot, sizeof(void*), PAGE_EXECUTE_READWRITE, &old)) return;
    stockCreate = reinterpret_cast<TextureFn>(*slot);
    *slot = reinterpret_cast<void*>(&create);
    VirtualProtect(slot, sizeof(void*), old, &old);
    AutosportLog("Cube probe: every %u frames to cubes.bin", every);
    if (!AutosportUseHeadset()) hookPresent(device);
}

void AutosportCubeProbeFrame(ID3D11Device* device, ID3D11DeviceContext* context) {
    static unsigned frames;
    if (!every || !AutosportRaceScene() || ++frames % every || records >= 6000) return;
    std::lock_guard<std::mutex> guard(lock);
    FILE* file = nullptr;
    for (unsigned i = 0; i < cubes.size() && i < 6; ++i) {
        D3D11_TEXTURE2D_DESC desc{};
        cubes[i]->GetDesc(&desc);
        const UINT bytes = pixelBytes(desc.Format), mips = desc.MipLevels, size = (std::min)(desc.Width, 64u);
        if (!bytes || desc.ArraySize < 6) continue;
        desc.ArraySize = 6; desc.MipLevels = 1; desc.MiscFlags = 0; desc.BindFlags = 0;
        desc.Usage = D3D11_USAGE_STAGING; desc.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
        ID3D11Texture2D* staging = nullptr;
        if (FAILED(stockCreate(device, &desc, nullptr, &staging))) continue;
        for (UINT face = 0; face < 6; ++face) context->CopySubresourceRegion(staging, face, 0, 0, 0, cubes[i], face * mips, nullptr);
        if (!file) file = _wfsopen(path, L"ab", _SH_DENYWR);
        const UINT header[8] = {0x45425543, frames, i, desc.Width, UINT(desc.Format), bytes, size, AutosportReplayShown() ? 1u : 0u};
        if (file) fwrite(header, sizeof(header), 1, file);
        std::vector<BYTE> row(size * bytes);
        for (UINT face = 0; face < 6; ++face) {
            D3D11_MAPPED_SUBRESOURCE data{};
            const bool mapped = SUCCEEDED(context->Map(staging, face, D3D11_MAP_READ, 0, &data));
            for (UINT y = 0; y < size; ++y) {
                const BYTE* line = mapped ? static_cast<const BYTE*>(data.pData) + size_t(y * desc.Height / size) * data.RowPitch : nullptr;
                for (UINT x = 0; x < size; ++x)
                    if (line) memcpy(&row[x * bytes], line + size_t(x * desc.Width / size) * bytes, bytes);
                    else memset(&row[x * bytes], 0xCC, bytes);
                if (file) fwrite(row.data(), row.size(), 1, file);
            }
            if (mapped) context->Unmap(staging, face);
        }
        staging->Release();
        ++records;
    }
    if (file) fclose(file);
}
