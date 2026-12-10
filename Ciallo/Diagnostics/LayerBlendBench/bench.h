#pragma once
#define NOMINMAX
#include <algorithm>
#include <array>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <d3dcompiler.h>
#include <dxgi1_2.h>
#include <fstream>
#include <iomanip>
#include <iostream>
#include <memory>
#include <stdexcept>
#include <string>
#include <vector>
#include <windows.h>
#include <wrl/client.h>
using Microsoft::WRL::ComPtr;
inline void hr(HRESULT h) {
    if (FAILED(h)) {
        char s[32];
        snprintf(s, sizeof(s), "HRESULT 0x%08lx", (unsigned long)h);
        throw std::runtime_error(s);
    }
}
constexpr float base[4] = {.1875f, .3125f, .4375f, .5f}, zero[4] = {};
constexpr DXGI_FORMAT format = DXGI_FORMAT_R16G16B16A16_FLOAT;
struct Config {
    std::string path;
    int w, h, layers, warm, samples;
    DXGI_ADAPTER_DESC1 gpu;
    bool fused() const { return path.find("fused") != std::string::npos; }
};
// Readback covers every pixel of the repeating 8x8 source pattern.
using Tile = std::array<uint16_t, 8 * 8 * 4>;
struct Bench {
    virtual double frame() = 0;
    virtual Tile read() = 0;
    virtual ~Bench() = default;
};
std::unique_ptr<Bench> dx11(const Config &, IDXGIAdapter1 *);
std::unique_ptr<Bench> dx12(const Config &, IDXGIAdapter1 *);
std::unique_ptr<Bench> vulkan(const Config &);
inline ComPtr<ID3DBlob> shader(const char *entry, const char *target, bool fused = false) {
    D3D_SHADER_MACRO defs[] = {{"FUSED", "1"}, {nullptr, nullptr}};
    ComPtr<ID3DBlob> code, errors;
    auto r = D3DCompileFromFile(L"blend.hlsl", fused ? defs : nullptr, nullptr, entry, target,
                                D3DCOMPILE_OPTIMIZATION_LEVEL3, 0, &code, &errors);
    if (FAILED(r) && errors)
        std::cerr << (char *)errors->GetBufferPointer();
    hr(r);
    return code;
}
