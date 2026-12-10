# Windows 图层合成 GPU 基准

独立的离屏程序，不启动 Ciallo，也不改主渲染器。它测的是**未剪贴、半透明图层的正片叠底（Multiply）**。在 Ciallo 的 `PaintPlayback` 中，这是需要同时读源层和底图、把结果写到另一张纹理的模式。普通、相加和剪贴混合的目标选择不同，不能拿这组数代表它们。

## 跑一次对比

在仓库根目录运行。需要 Windows x64、PowerShell 7、Windows Vulkan SDK（含 DXC），以及 x64 VS 开发者环境（近期 Windows SDK）或 Zig C++（实测 0.14.1）。

```powershell
./Diagnostics/LayerBlendBench/build.ps1              # 或加 -Zig '.../zig.exe'
./artifacts/blend/blendbench.exe list                # 查本机 DXGI 编号，不要假设 0 是独显
./Diagnostics/LayerBlendBench/run.ps1 -Adapter 1 -Width 1920 -Height 1080 -Layers 8 -Warmup 100 -Samples 100
```

在同一电源模式下逐机运行；不要同时开 GPU 捕获、验证层或其他 GPU 负载。每一轮以指定种子打乱路径顺序。输出目录有逐帧 CSV、运行顺序、适配器 LUID、驱动版本、DX12 render pass tier 和 DX11 驱动命令列表支持信息。终端汇总所有轮次的中位数与 P95。不同 API 按 **LUID** 对齐设备，不回退到别的 GPU。`vk` 和 `vk-fused` 要求 Vulkan 1.3 dynamic rendering；不满足时用 `-Paths dx11,dx12,dx12-pass,dx11-fused,dx12-fused,vk-subpass` 跑支持的子集。失败的运行不能作为完整结果。

## 每个数测的是什么

每帧从同一个半透明底色开始。每层都覆盖整个测试区域，写一个随像素位置变化的预乘色图案，用 Ciallo 的 Multiply 公式合成；所有图像均为线性 RGBA16F、单采样。底图和结果在两张纹理间轮换，临时源层在各层间复用。两端使用同一份 HLSL；DX11/12 使用相同的 SM5 字节码，Vulkan 用 DXC 编译到 SPIR-V。

| 路径 | 临时层和合成之间发生什么 |
|---|---|
| `dx11` | 临时层先作渲染目标，再绑定为着色器输入。预录 deferred command list 后重放。 |
| `dx12` | 普通 RTV 绑定，显式转换渲染目标与着色器输入状态。 |
| `dx12-pass` | 相同资源、屏障、绘制和着色器；用两个 `BeginRenderPass`/`EndRenderPass` 表达清除与保留。临时层必须保留给下一次读取。 |
| `vk` | 对应当前 Ciallo 的数据路径：分开的 dynamic rendering 段，先 store 临时图层，再作为 sampled image 读取。不是整套应用回放。 |
| `vk-subpass` | 一层一个 render pass，内含两个 subpass。临时层是 transient input attachment，有区域依赖、无需最终保存；有 lazily allocated 显存时优先使用。底图仍然作为普通纹理读取。 |
| `dx11-fused` / `dx12-fused` / `vk-fused` | 输出相同；合成时直接算源颜色，移除一次清除、一次绘制以及临时层的写入和读取。仍然轮换底图。用于估算这个合成负载中**生成临时层的整段成本**，不是把复杂笔画凭空融合的方案。 |

每帧用 GPU 时间戳包住清底和全部图层命令。初始化、编译、资源分配、CPU 录制、等待和读回不作为计时项目；一次只提交一帧，不测吞吐流水线、界面互操作或呈现。DX11 检查 disjoint。计时结束后读回覆盖完整重复图案的 8×8 像素，与 CPU 公式比较所有通道（FP16 绝对容差 0.003）；校验失败不输出样本。不能把两个数相减就归因为一次 RT 切换，或者据此证明发生了片上合并：后者还需要硬件带宽/片外访存计数器。

## 本机测量（2026-12-01）

Windows 11 build 26300。下列为 8 层的 GPU 毫秒数，**中位数 / P95**。每项 3 轮；RTX 1080p 每轮预热 100 帧、采 100 帧，512² 预热 200 帧、采 150 帧；AMD 每轮预热 60 帧、采 60 帧。两张卡的 `RenderPassesTier` 均为 0；NVIDIA `DriverCommandLists=1`，AMD 为 0。频率未锁定。

| 路径 | RTX 3060 Laptop，1920×1080 | RTX 3060 Laptop，512×512 | AMD Radeon(TM) Graphics，1920×1080 |
|---|---:|---:|---:|
| DX11 | 1.656 / 1.660 | 0.188 / 0.191 | 10.536 / 13.392 |
| DX12 | 1.925 / 1.930 | 0.241 / 0.253 | 10.854 / 12.403 |
| DX12 render pass | 1.925 / 1.931 | 0.232 / 0.236 | 10.223 / 11.178 |
| Vulkan，当前数据路径 | 1.659 / 1.788 | 0.211 / 0.213 | — |
| Vulkan，两个 subpass | 1.659 / 1.664 | 0.202 / 0.204 | 11.565 / 12.197 |
| DX11 fused 对照 | 0.820 / 0.823 | 0.080 / 0.081 | 6.618 / 7.063 |
| DX12 fused 对照 | 0.953 / 0.957 | 0.115 / 0.121 | 6.648 / 7.501 |
| Vulkan fused 对照 | 0.810 / 0.813 | 0.089 / 0.096 | — |

NVIDIA 驱动 32.0.16.2140；AMD 驱动 30.0.13036.2，其 Vulkan 版本为 1.2，故没有当前 1.3 路径的 AMD 数字。512² 是较小的完整渲染目标，不是在 1080p 画布中局部重绘。

在 RTX 的 1080p 用例里，省掉临时源层节省约 0.84–0.97 ms，而改用显式 pass/subpass 并没有降低中位数。在 AMD 上 DX12 pass 的中位数和 P95 都优于 DX11，但中位数只差约 0.31 ms，远小于尾部波动。两台适配器都不能验证原生 Tier 1/2 的收益。决定 Windows 后端之前，要在目标硬件上复跑，并用有代表性的文档单独测从笔画更新到窗口呈现的时间。
