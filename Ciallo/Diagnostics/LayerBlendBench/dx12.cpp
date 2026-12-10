#include "bench.h"
#include <d3d12.h>
namespace {
constexpr auto sampled = D3D12_RESOURCE_STATE_PIXEL_SHADER_RESOURCE,
               target = D3D12_RESOURCE_STATE_RENDER_TARGET;
struct D12 final : Bench {
    Config c;
    ComPtr<ID3D12Device> dev;
    ComPtr<ID3D12CommandQueue> queue;
    ComPtr<ID3D12CommandAllocator> alloc;
    ComPtr<ID3D12GraphicsCommandList> cmd;
    ComPtr<ID3D12GraphicsCommandList4> pass;
    ComPtr<ID3D12Resource> tex[3], readback;
    ComPtr<ID3D12DescriptorHeap> rt, srv;
    ComPtr<ID3D12RootSignature> root;
    ComPtr<ID3D12PipelineState> producer, compositor;
    ComPtr<ID3D12QueryHeap> times;
    ComPtr<ID3D12Fence> fence;
    HANDLE event;
    UINT64 tick = 0, hz;
    ComPtr<ID3D12DescriptorHeap> heap(D3D12_DESCRIPTOR_HEAP_TYPE type, int n, bool visible) {
        D3D12_DESCRIPTOR_HEAP_DESC d{
            type, UINT(n),
            visible ? D3D12_DESCRIPTOR_HEAP_FLAG_SHADER_VISIBLE : D3D12_DESCRIPTOR_HEAP_FLAG_NONE, 0};
        ComPtr<ID3D12DescriptorHeap> h;
        hr(dev->CreateDescriptorHeap(&d, IID_PPV_ARGS(&h)));
        return h;
    }
    D3D12_CPU_DESCRIPTOR_HANDLE rtv(int i) {
        auto h = rt->GetCPUDescriptorHandleForHeapStart();
        h.ptr += i * dev->GetDescriptorHandleIncrementSize(D3D12_DESCRIPTOR_HEAP_TYPE_RTV);
        return h;
    }
    void transition(int i, D3D12_RESOURCE_STATES before, D3D12_RESOURCE_STATES after) {
        D3D12_RESOURCE_BARRIER b{};
        b.Transition = {tex[i].Get(), 0, before, after};
        cmd->ResourceBarrier(1, &b);
    }
    void draw(int i, ID3D12PipelineState *pipeline) {
        auto h = rtv(i);
        transition(i, sampled, target);
        if (pass) {
            D3D12_RENDER_PASS_RENDER_TARGET_DESC d{};
            d.cpuDescriptor = h;
            d.BeginningAccess.Type = D3D12_RENDER_PASS_BEGINNING_ACCESS_TYPE_CLEAR;
            d.BeginningAccess.Clear.ClearValue.Format = format;
            d.EndingAccess.Type = D3D12_RENDER_PASS_ENDING_ACCESS_TYPE_PRESERVE;
            pass->BeginRenderPass(1, &d, nullptr, D3D12_RENDER_PASS_FLAG_NONE);
        } else {
            cmd->OMSetRenderTargets(1, &h, FALSE, nullptr);
            cmd->ClearRenderTargetView(h, zero, 0, nullptr);
        }
        cmd->SetPipelineState(pipeline);
        cmd->DrawInstanced(3, 1, 0, 0);
        if (pass)
            pass->EndRenderPass();
        transition(i, target, sampled);
    }
    D12(Config config, IDXGIAdapter1 *adapter) : c(config) {
        hr(D3D12CreateDevice(adapter, D3D_FEATURE_LEVEL_11_0, IID_PPV_ARGS(&dev)));
        D3D12_COMMAND_QUEUE_DESC q{};
        hr(dev->CreateCommandQueue(&q, IID_PPV_ARGS(&queue)));
        hr(queue->GetTimestampFrequency(&hz));
        hr(dev->CreateCommandAllocator(q.Type, IID_PPV_ARGS(&alloc)));
        hr(dev->CreateCommandList(0, q.Type, alloc.Get(), nullptr, IID_PPV_ARGS(&cmd)));
        if (c.path == "dx12-pass") {
            D3D12_FEATURE_DATA_D3D12_OPTIONS5 opt{};
            hr(dev->CheckFeatureSupport(D3D12_FEATURE_D3D12_OPTIONS5, &opt, sizeof(opt)));
            std::cerr << "RenderPassesTier=" << opt.RenderPassesTier << '\n';
            hr(cmd.As(&pass));
        }
        hr(dev->CreateFence(0, D3D12_FENCE_FLAG_NONE, IID_PPV_ARGS(&fence)));
        event = CreateEvent(nullptr, FALSE, FALSE, nullptr);
        if (!event)
            throw std::runtime_error("CreateEvent failed");
        rt = heap(D3D12_DESCRIPTOR_HEAP_TYPE_RTV, 3, false);
        srv = heap(D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV, 4, true);
        D3D12_HEAP_PROPERTIES hp{};
        hp.Type = D3D12_HEAP_TYPE_DEFAULT;
        hp.CreationNodeMask = hp.VisibleNodeMask = 1;
        D3D12_RESOURCE_DESC d{};
        d.Dimension = D3D12_RESOURCE_DIMENSION_TEXTURE2D;
        d.Width = c.w;
        d.Height = c.h;
        d.DepthOrArraySize = d.MipLevels = d.SampleDesc.Count = 1;
        d.Format = format;
        d.Flags = D3D12_RESOURCE_FLAG_ALLOW_RENDER_TARGET;
        D3D12_CLEAR_VALUE clear{};
        clear.Format = format;
        for (int i = 0; i < 3; i++) {
            hr(dev->CreateCommittedResource(&hp, D3D12_HEAP_FLAG_NONE, &d, sampled, &clear,
                                            IID_PPV_ARGS(&tex[i])));
            dev->CreateRenderTargetView(tex[i].Get(), nullptr, rtv(i));
        }
        auto h = srv->GetCPUDescriptorHandleForHeapStart();
        UINT stride = dev->GetDescriptorHandleIncrementSize(D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV);
        for (int i : {0, 2, 1, 2}) {
            dev->CreateShaderResourceView(tex[i].Get(), nullptr, h);
            h.ptr += stride;
        }
        hp.Type = D3D12_HEAP_TYPE_READBACK;
        d = {};
        d.Dimension = D3D12_RESOURCE_DIMENSION_BUFFER;
        d.Width = 4096;
        d.Height = d.DepthOrArraySize = d.MipLevels = d.SampleDesc.Count = 1;
        d.Layout = D3D12_TEXTURE_LAYOUT_ROW_MAJOR;
        hr(dev->CreateCommittedResource(&hp, D3D12_HEAP_FLAG_NONE, &d, D3D12_RESOURCE_STATE_COPY_DEST,
                                        nullptr, IID_PPV_ARGS(&readback)));
        D3D12_QUERY_HEAP_DESC qd{D3D12_QUERY_HEAP_TYPE_TIMESTAMP, 2, 0};
        hr(dev->CreateQueryHeap(&qd, IID_PPV_ARGS(&times)));
        D3D12_DESCRIPTOR_RANGE range{D3D12_DESCRIPTOR_RANGE_TYPE_SRV, 2, 0, 0, 0};
        D3D12_ROOT_PARAMETER param{};
        param.ParameterType = D3D12_ROOT_PARAMETER_TYPE_DESCRIPTOR_TABLE;
        param.DescriptorTable = {1, &range};
        param.ShaderVisibility = D3D12_SHADER_VISIBILITY_PIXEL;
        D3D12_ROOT_SIGNATURE_DESC rs{1, &param, 0, nullptr, D3D12_ROOT_SIGNATURE_FLAG_NONE};
        ComPtr<ID3DBlob> blob;
        hr(D3D12SerializeRootSignature(&rs, D3D_ROOT_SIGNATURE_VERSION_1, &blob, nullptr));
        hr(dev->CreateRootSignature(0, blob->GetBufferPointer(), blob->GetBufferSize(), IID_PPV_ARGS(&root)));
        auto vs = shader("vs", "vs_5_0");
        auto pipeline = [&](const char *entry, ComPtr<ID3D12PipelineState> &out) {
            auto ps = shader(entry, "ps_5_0", c.fused());
            D3D12_GRAPHICS_PIPELINE_STATE_DESC p{};
            p.pRootSignature = root.Get();
            p.VS = {vs->GetBufferPointer(), vs->GetBufferSize()};
            p.PS = {ps->GetBufferPointer(), ps->GetBufferSize()};
            p.SampleMask = UINT_MAX;
            p.RasterizerState.FillMode = D3D12_FILL_MODE_SOLID;
            p.RasterizerState.CullMode = D3D12_CULL_MODE_NONE;
            p.RasterizerState.DepthClipEnable = TRUE;
            p.BlendState.RenderTarget[0].RenderTargetWriteMask = D3D12_COLOR_WRITE_ENABLE_ALL;
            p.PrimitiveTopologyType = D3D12_PRIMITIVE_TOPOLOGY_TYPE_TRIANGLE;
            p.NumRenderTargets = 1;
            p.RTVFormats[0] = format;
            p.SampleDesc.Count = 1;
            hr(dev->CreateGraphicsPipelineState(&p, IID_PPV_ARGS(&out)));
        };
        pipeline("produce", producer);
        pipeline("composite", compositor);
        cmd->EndQuery(times.Get(), D3D12_QUERY_TYPE_TIMESTAMP, 0);
        D3D12_VIEWPORT vp{0, 0, float(c.w), float(c.h), 0, 1};
        D3D12_RECT sc{0, 0, c.w, c.h};
        cmd->RSSetViewports(1, &vp);
        cmd->RSSetScissorRects(1, &sc);
        cmd->SetGraphicsRootSignature(root.Get());
        cmd->SetDescriptorHeaps(1, srv.GetAddressOf());
        cmd->IASetPrimitiveTopology(D3D_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        transition(0, sampled, target);
        cmd->ClearRenderTargetView(rtv(0), base, 0, nullptr);
        transition(0, target, sampled);
        for (int l = 0; l < c.layers; l++) {
            if (!c.fused())
                draw(2, producer.Get());
            auto table = srv->GetGPUDescriptorHandleForHeapStart();
            table.ptr += 2 * (l % 2) * stride;
            cmd->SetGraphicsRootDescriptorTable(0, table);
            draw(1 - l % 2, compositor.Get());
        }
        cmd->EndQuery(times.Get(), D3D12_QUERY_TYPE_TIMESTAMP, 1);
        cmd->ResolveQueryData(times.Get(), D3D12_QUERY_TYPE_TIMESTAMP, 0, 2, readback.Get(), 0);
        hr(cmd->Close());
    }
    void submit() {
        ID3D12CommandList *list[] = {cmd.Get()};
        queue->ExecuteCommandLists(1, list);
        hr(queue->Signal(fence.Get(), ++tick));
        hr(fence->SetEventOnCompletion(tick, event));
        WaitForSingleObject(event, INFINITE);
        hr(dev->GetDeviceRemovedReason());
    }
    double frame() override {
        submit();
        void *p;
        D3D12_RANGE r{0, 16}, none{};
        hr(readback->Map(0, &r, &p));
        UINT64 t[2];
        memcpy(t, p, 16);
        readback->Unmap(0, &none);
        return 1000. * (t[1] - t[0]) / hz;
    }
    Tile read() override {
        hr(alloc->Reset());
        hr(cmd->Reset(alloc.Get(), nullptr));
        int i = c.layers % 2;
        transition(i, sampled, D3D12_RESOURCE_STATE_COPY_SOURCE);
        D3D12_TEXTURE_COPY_LOCATION dest{}, src{};
        dest.pResource = readback.Get();
        dest.Type = D3D12_TEXTURE_COPY_TYPE_PLACED_FOOTPRINT;
        dest.PlacedFootprint.Footprint = {format, 8, 8, 1, 256};
        src.pResource = tex[i].Get();
        src.Type = D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX;
        D3D12_BOX box{0, 0, 0, 8, 8, 1};
        cmd->CopyTextureRegion(&dest, 0, 0, 0, &src, &box);
        hr(cmd->Close());
        submit();
        void *p;
        D3D12_RANGE r{0, 2048}, none{};
        hr(readback->Map(0, &r, &p));
        Tile t;
        for (int y = 0; y < 8; y++)
            memcpy(t.data() + 32 * y, (char *)p + 256 * y, 64);
        readback->Unmap(0, &none);
        return t;
    }
    ~D12() { CloseHandle(event); }
};
} // namespace
std::unique_ptr<Bench> dx12(const Config &c, IDXGIAdapter1 *a) { return std::make_unique<D12>(c, a); }
