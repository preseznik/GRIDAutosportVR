// Texture filtering in VR (launcher Graphics -> VR rendering -> Texture filtering):
// ID3D11Device::CreateSamplerState (vtable slot 23) is watched in VR sessions. The game creates
// most world-surface samplers anisotropic at only 4x (hardware_settings_config.xml
// <anisotropic min="4" max="16" />), and one with a -1 mip LOD bias, so building walls and the
// road, seen at steep angles, crawl and shimmer as the view moves. -gasvrtexturefilter=1 raises
// every surface material's sampler (surfaceSampler) to 16x anisotropic and clears a negative bias;
// -gasvrtexturefilter=2 also adds +0.5 mip LOD bias (slightly softer, steadier distant textures).
// The engine's own samplers (full-screen passes, lookup tables, shadows) are left alone. With diagnostic logging
// (-gasvrdiagnostics=1) each distinct sampler the game creates is logged once.
#include "bridge_api.h"
#include <windows.h>
#include <d3d11.h>
#include <algorithm>
#include <cstring>
#include <mutex>
#include <vector>

namespace {
using SamplerFn = HRESULT(STDMETHODCALLTYPE*)(ID3D11Device*, const D3D11_SAMPLER_DESC*, ID3D11SamplerState**);
SamplerFn stockCreateSampler;
bool logSamplers, sharpen;
float extraBias; // -gasvrtexturefilter=2: also +0.5 mip LOD bias (softer, steadier distant textures)
std::mutex seenLock;
std::vector<D3D11_SAMPLER_DESC> seen;

// The samplers the game makes for its surface materials: trilinear or anisotropic, over a texture's
// mips (MaxLOD the material's mip count, above 0 and finite). Not its engine samplers, made at
// startup with MaxLOD 0 or unlimited for full-screen passes and lookup tables, one of them point
// sampled (MIN_MAG_POINT_MIP_LINEAR, MaxLOD 0). Raised to 16x anisotropic as well (0.2.1 to 0.2.9),
// they changed the game's colour grading: bright yellow turned green and brake lights darkened, on
// yellow cars, road lines and banners and on sunlit yellow seats (xr-sim, Washington, VW Golf,
// 1 Dec 2026; with surface samplers only the colours are the game's). Comparison and minimum /
// maximum reduction (filter 0x80 and above) are never surfaces.
bool surfaceSampler(const D3D11_SAMPLER_DESC& desc) {
    const unsigned filter = unsigned(desc.Filter);
    if (filter != D3D11_FILTER_MIN_MAG_MIP_LINEAR && filter != D3D11_FILTER_ANISOTROPIC) return false;
    return desc.MaxLOD > 0 && desc.MaxLOD < D3D11_FLOAT32_MAX;
}

HRESULT STDMETHODCALLTYPE createSampler(ID3D11Device* device, const D3D11_SAMPLER_DESC* desc, ID3D11SamplerState** state) {
    if (!desc) return stockCreateSampler(device, desc, state);
    D3D11_SAMPLER_DESC changed = *desc;
    if (sharpen && surfaceSampler(*desc)) {
        changed.Filter = D3D11_FILTER_ANISOTROPIC;
        changed.MaxAnisotropy = 16;
        if (changed.MipLODBias < 0) changed.MipLODBias = 0;
        changed.MipLODBias += extraBias;
    }
    if (logSamplers) {
        std::lock_guard<std::mutex> lock(seenLock);
        const bool known = std::any_of(seen.begin(), seen.end(), [&](const D3D11_SAMPLER_DESC& s) { return !memcmp(&s, desc, sizeof(s)); });
        if (!known && seen.size() < 128) {
            seen.push_back(*desc);
            AutosportLog("Sampler %zu filter=0x%x aniso=%u bias=%.3f lod=%.1f..%.1f address=%u,%u,%u%s", seen.size(), unsigned(desc->Filter),
                         desc->MaxAnisotropy, desc->MipLODBias, desc->MinLOD, desc->MaxLOD, unsigned(desc->AddressU), unsigned(desc->AddressV),
                         unsigned(desc->AddressW), memcmp(&changed, desc, sizeof(changed)) ? " -> anisotropic 16x, bias >= 0" : "");
        }
    }
    return stockCreateSampler(device, &changed, state);
}
}

void AutosportConfigureTextureFiltering(ID3D11Device* device) {
    if (!device || stockCreateSampler) return;
    logSamplers = AutosportDiagnosticLogging();
    sharpen = wcsstr(GetCommandLineW(), L" -gasvrtexturefilter=1") || wcsstr(GetCommandLineW(), L" -gasvrtexturefilter=2");
    extraBias = wcsstr(GetCommandLineW(), L" -gasvrtexturefilter=2") ? .5f : 0.f;
    if (!logSamplers && !sharpen) return;
    void** table = *reinterpret_cast<void***>(device);
    DWORD old{};
    if (!VirtualProtect(table + 23, sizeof(void*), PAGE_EXECUTE_READWRITE, &old)) return;
    stockCreateSampler = reinterpret_cast<SamplerFn>(table[23]);
    table[23] = reinterpret_cast<void*>(&createSampler);
    VirtualProtect(table + 23, sizeof(void*), old, &old);
    AutosportLog("Texture filtering: samplers %s%s", logSamplers ? "logged" : "", sharpen ? (logSamplers ? ", anisotropic 16x" : "anisotropic 16x") : "");
}
