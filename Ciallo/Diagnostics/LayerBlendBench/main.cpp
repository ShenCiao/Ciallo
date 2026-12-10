#include "bench.h"
static int number(const char *s, int lo, int hi) {
    char *end;
    long n = strtol(s, &end, 10);
    if (*end || n < lo || n > hi)
        throw std::runtime_error("invalid numeric argument");
    return int(n);
}
// Channels are nonnegative finite halves. Reject any other bit pattern too.
static double unhalf(uint16_t v) {
    if (v >= 0x7c00)
        throw std::runtime_error("nonfinite/negative pixel");
    int e = v >> 10, m = v & 1023;
    return e ? ldexp(1 + m / 1024., e - 15) : ldexp(double(m), -24);
}
static void verify(const Tile &t, int layers) {
    for (int y = 0; y < 8; y++)
        for (int x = 0; x < 8; x++) {
            int k = (x ^ (3 * y)) & 7;
            double s[] = {k / 32., (7 - k) / 32., y / 32., .25}, d[] = {base[0], base[1], base[2], base[3]};
            for (int i = 0; i < layers; i++) {
                for (int c = 0; c < 3; c++)
                    d[c] = s[c] * (1 - d[3]) + d[c] * (s[c] + 1 - s[3]);
                d[3] = s[3] + d[3] * (1 - s[3]);
            }
            for (int c = 0; c < 4; c++)
                if (std::abs(unhalf(t[(8 * y + x) * 4 + c]) - d[c]) > .003)
                    throw std::runtime_error("8x8 CPU reference mismatch");
        }
}
int main(int argc, char **argv) try {
    ComPtr<IDXGIFactory1> factory;
    hr(CreateDXGIFactory1(IID_PPV_ARGS(&factory)));
    if (argc == 2 && std::string(argv[1]) == "list") {
        for (UINT i = 0;; i++) {
            ComPtr<IDXGIAdapter1> a;
            auto r = factory->EnumAdapters1(i, &a);
            if (r == DXGI_ERROR_NOT_FOUND)
                break;
            hr(r);
            DXGI_ADAPTER_DESC1 d;
            hr(a->GetDesc1(&d));
            std::wcout << i << L"  " << d.Description << L"\n";
        }
        return 0;
    }
    if (argc != 8)
        throw std::runtime_error("use: blendbench list | PATH adapter width height layers warmup samples");
    Config c{argv[1],
             number(argv[3], 8, 16384),
             number(argv[4], 8, 16384),
             number(argv[5], 1, 64),
             number(argv[6], 0, 10000),
             number(argv[7], 1, 10000)};
    ComPtr<IDXGIAdapter1> a;
    hr(factory->EnumAdapters1(number(argv[2], 0, 256), &a));
    hr(a->GetDesc1(&c.gpu));
    if (c.gpu.Flags & DXGI_ADAPTER_FLAG_SOFTWARE)
        throw std::runtime_error("not a hardware adapter");
    std::cerr << "adapter LUID " << std::hex << c.gpu.AdapterLuid.HighPart << ":" << c.gpu.AdapterLuid.LowPart
              << std::dec << "\n";
    std::unique_ptr<Bench> b;
    if (c.path == "dx11" || c.path == "dx11-fused")
        b = dx11(c, a.Get());
    else if (c.path == "dx12" || c.path == "dx12-pass" || c.path == "dx12-fused")
        b = dx12(c, a.Get());
    else if (c.path == "vk" || c.path == "vk-subpass" || c.path == "vk-fused")
        b = vulkan(c);
    else
        throw std::runtime_error("unknown path");
    std::vector<double> t;
    for (int i = 0; i < c.warm + c.samples; i++) {
        double ms = b->frame();
        if (i >= c.warm)
            t.push_back(ms);
    }
    verify(b->read(), c.layers);
    for (size_t i = 0; i < t.size(); i++)
        std::cout << c.path << ',' << c.w << ',' << c.h << ',' << c.layers << ',' << i << ',' << std::fixed
                  << std::setprecision(6) << t[i] << '\n';
    return 0;
} catch (const std::exception &e) {
    std::cerr << e.what() << '\n';
    return 1;
}
