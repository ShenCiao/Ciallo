#include "bench.h"
#include <d3d11.h>
namespace {
struct D11 final : Bench {
    Config c;
    ComPtr<ID3D11Device> dev;
    ComPtr<ID3D11DeviceContext> imm;
    ComPtr<ID3D11CommandList> commands;
    ComPtr<ID3D11Texture2D> tex[3], staging;
    ComPtr<ID3D11Query> clock, start, end;
    D11(Config config, IDXGIAdapter1 *adapter) : c(config) {
        D3D_FEATURE_LEVEL fl = D3D_FEATURE_LEVEL_11_0;
        hr(D3D11CreateDevice(adapter, D3D_DRIVER_TYPE_UNKNOWN, nullptr, 0, &fl, 1, D3D11_SDK_VERSION, &dev,
                             nullptr, &imm));
        ComPtr<ID3D11DeviceContext> rec;
        hr(dev->CreateDeferredContext(0, &rec));
        D3D11_FEATURE_DATA_THREADING threading;
        hr(dev->CheckFeatureSupport(D3D11_FEATURE_THREADING, &threading, sizeof(threading)));
        std::cerr << "DriverCommandLists=" << threading.DriverCommandLists << '\n';
        D3D11_TEXTURE2D_DESC td{};
        td.Width = c.w;
        td.Height = c.h;
        td.MipLevels = td.ArraySize = td.SampleDesc.Count = 1;
        td.Format = format;
        td.BindFlags = D3D11_BIND_RENDER_TARGET | D3D11_BIND_SHADER_RESOURCE;
        ComPtr<ID3D11RenderTargetView> rt[3];
        ComPtr<ID3D11ShaderResourceView> srv[3];
        for (int i = 0; i < 3; i++) {
            hr(dev->CreateTexture2D(&td, nullptr, &tex[i]));
            hr(dev->CreateRenderTargetView(tex[i].Get(), nullptr, &rt[i]));
            hr(dev->CreateShaderResourceView(tex[i].Get(), nullptr, &srv[i]));
        }
        td.Width = td.Height = 8;
        td.BindFlags = 0;
        td.Usage = D3D11_USAGE_STAGING;
        td.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
        hr(dev->CreateTexture2D(&td, nullptr, &staging));
        auto vs = shader("vs", "vs_5_0"), src = shader("produce", "ps_5_0"),
             mix = shader("composite", "ps_5_0", c.fused());
        ComPtr<ID3D11VertexShader> vertex;
        ComPtr<ID3D11PixelShader> producer, compositor;
        hr(dev->CreateVertexShader(vs->GetBufferPointer(), vs->GetBufferSize(), nullptr, &vertex));
        hr(dev->CreatePixelShader(src->GetBufferPointer(), src->GetBufferSize(), nullptr, &producer));
        hr(dev->CreatePixelShader(mix->GetBufferPointer(), mix->GetBufferSize(), nullptr, &compositor));
        D3D11_RASTERIZER_DESC rd{};
        rd.FillMode = D3D11_FILL_SOLID;
        rd.CullMode = D3D11_CULL_NONE;
        rd.DepthClipEnable = true;
        ComPtr<ID3D11RasterizerState> raster;
        hr(dev->CreateRasterizerState(&rd, &raster));
        rec->RSSetState(raster.Get());
        D3D11_VIEWPORT vp{0, 0, float(c.w), float(c.h), 0, 1};
        rec->RSSetViewports(1, &vp);
        rec->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        rec->VSSetShader(vertex.Get(), nullptr, 0);
        rec->ClearRenderTargetView(rt[0].Get(), base);
        for (int l = 0; l < c.layers; l++) {
            int dst = 1 - l % 2;
            ID3D11ShaderResourceView *inputs[] = {srv[l % 2].Get(), c.fused() ? nullptr : srv[2].Get()};
            if (!c.fused()) {
                rec->OMSetRenderTargets(1, rt[2].GetAddressOf(), nullptr);
                rec->ClearRenderTargetView(rt[2].Get(), zero);
                rec->PSSetShader(producer.Get(), nullptr, 0);
                rec->Draw(3, 0);
            }
            rec->OMSetRenderTargets(1, rt[dst].GetAddressOf(), nullptr);
            rec->ClearRenderTargetView(rt[dst].Get(), zero);
            rec->PSSetShaderResources(0, 2, inputs);
            rec->PSSetShader(compositor.Get(), nullptr, 0);
            rec->Draw(3, 0);
            ID3D11ShaderResourceView *unbind[2] = {};
            rec->PSSetShaderResources(0, 2, unbind);
        }
        hr(rec->FinishCommandList(FALSE, &commands));
        D3D11_QUERY_DESC q{D3D11_QUERY_TIMESTAMP_DISJOINT, 0};
        hr(dev->CreateQuery(&q, &clock));
        q.Query = D3D11_QUERY_TIMESTAMP;
        hr(dev->CreateQuery(&q, &start));
        hr(dev->CreateQuery(&q, &end));
    }
    template <class T> void result(ID3D11Query *q, T &v) {
        HRESULT r;
        while ((r = imm->GetData(q, &v, sizeof(v), D3D11_ASYNC_GETDATA_DONOTFLUSH)) == S_FALSE)
            SwitchToThread();
        hr(r);
    }
    double frame() override {
        imm->Begin(clock.Get());
        imm->End(start.Get());
        imm->ExecuteCommandList(commands.Get(), FALSE);
        imm->End(end.Get());
        imm->End(clock.Get());
        imm->Flush();
        D3D11_QUERY_DATA_TIMESTAMP_DISJOINT freq;
        UINT64 a, b;
        result(clock.Get(), freq);
        result(start.Get(), a);
        result(end.Get(), b);
        if (freq.Disjoint)
            throw std::runtime_error("disjoint GPU timestamps; rerun");
        return 1000. * (b - a) / freq.Frequency;
    }
    Tile read() override {
        D3D11_BOX box{0, 0, 0, 8, 8, 1};
        imm->CopySubresourceRegion(staging.Get(), 0, 0, 0, 0, tex[c.layers % 2].Get(), 0, &box);
        D3D11_MAPPED_SUBRESOURCE m;
        hr(imm->Map(staging.Get(), 0, D3D11_MAP_READ, 0, &m));
        Tile t;
        for (int y = 0; y < 8; y++)
            memcpy(t.data() + 32 * y, (char *)m.pData + y * m.RowPitch, 64);
        imm->Unmap(staging.Get(), 0);
        return t;
    }
};
} // namespace
std::unique_ptr<Bench> dx11(const Config &c, IDXGIAdapter1 *a) { return std::make_unique<D11>(c, a); }
