# Windows Vulkan `DeviceLost`：我们查到了哪里，为什么在这里停下

> We can’t wait around for NVIDIA to fix this. I remember Dota 2 already having a Vulkan renderer on Windows back in 2015. More than ten years later, we’re still running into bugs like this. Look at how many game engines use DirectX on Windows, even ones like Godot that started out with Vulkan. Ask Google Gemini about the pitfalls and it’ll give you a whole list. I was stubborn enough to think we could work around them ourselves. It turns out they’re more than a small project like Ciallo can take on.
>
> — Ciallo maintainer, December 1, 2026 (translated from Chinese)

时间注：上面保留了作者的回忆。Valve [公开发布 Dota 2 的 Windows Vulkan Beta](https://store.steampowered.com/oldnews/22000) 是 **2016 年 5 月 23 日**。[Godot 支持多个图形后端](https://docs.godotengine.org/en/stable/tutorials/rendering/renderers.html)，并没有放弃 Vulkan。下面的判断来自 Ciallo 自己的故障，不依赖这两段历史。

## 结论

**在同一台 RTX 3060 Laptop 上，我们确认了跨驱动版本重现的 GPU 页错误，并排除了一个明确的 Ciallo 错误复用假设。没有定位到故障指令，也没有得到稳定的最小复现。** 按“疑似 NVIDIA Windows Vulkan 驱动问题”归档，不写成“已证实的驱动缺陷”。Nsight Graphics、Aftermath 和 Vulkan 同步校验都没有把这次故障定位到 Ciallo 的同步或资源寿命错误。建议更换 Windows 后端，是因为升级驱动后同一故障仍然出现，而现有工具没有给出可操作的根因。

**本机调查已尽力，可以结案。** 难处不是抓不到崩溃，而是抓到了真实崩溃，仍然无法从现场倒推出是哪条指令引起的。Nsight Graphics、Aftermath 和 Khronos 校验层不仅已安装，也实际用于抓帧、解码转储和检查提交。两个驱动版本都留下了相同的硬件故障签名，但 Nsight 给出的故障阶段仍是 `Unknown`。我们也反过来优先查 Ciallo：反复审查代码，把最可疑的绑定复用写成逐次核对，在真正崩溃的那次会话里没有一次命中。离屏对照又不能稳定复现同一故障。这就是此次定位的极限：能认出是同一类崩溃，也能排除具体猜想，却找不到可以据此修复的根因。

## 最后一次崩溃：能确定什么

以下为 2026 年 12 月 1 日北京时间；两份转储都按进程和故障时间与 Ciallo 会话对应。

| 时间 | NVIDIA 驱动 | Aftermath 记录 |
| --- | --- | --- |
| 12:23:13 | 621.01 | GPU crash dump；当时启用了资源跟踪和 shader 调试信息。 |
| 14:10:29 | 621.40 | GPU crash dump；创建标志允许转储，但当前标志为 `DISABLED`，没有标记启用上述两项增强信息。 |

- **驱动报了什么。** 两份转储都是 `Error_DMA_PageFault`，发生重置的是 3D 通道，不是整个适配器。五个 PGRAPH 寄存器值一致，Vulkan 设备故障报告也都给出无效写地址 `0x0`、精度 4096 字节。这足以把它们归入同一类故障，但不能还原成“某个 shader 的某行向空指针写入”。最新一例同时有 Windows `nvlddmkm` 事件 153。
- **窗口命令是否拿了旧绑定。** 在最后一次会话，窗口每次尝试提交时都核对了两套绑定：画布输出，以及界面与画布的最终合成。**364,521 次全部覆盖，0 次版本不符。** 最后两次提交 `#364858` 和 `#364859` 用的是同一份命令录制 `#619`；两套绑定版本在录制与提交时都是 `716`、`516`。因此，**“这两套绑定已改写，旧窗口命令却仍被提交”在这次崩溃里没有发生**。这个结论不覆盖其他资源的寿命或每一种同步错误。
- **最后看见 GPU 在做什么。** `#364858` 提交成功，等待它的 fence 也成功。`#364859` 的 `vkQueueSubmit` 在约 1,789 ms 后返回 `ErrorDeviceLost`。GPU 标记显示界面发布结束已完成、窗口合成 `#619` 的起始标记已完成、结束标记为 `Executing`。这是 GPU 进度及 CPU *发现*丢失的位置，不是故障指令。Nsight 把故障阶段报为 `Unknown`；没有点名 shader、资源、fence 或信号量。
- **校验确实启用。** 同一进程有 Khronos 校验层启用记录，环境中 `VK_VALIDATION_VALIDATE_SYNC=true`。回调只有六条加载器启动消息，没有 VUID 或 `SYNC-HAZARD`。所以不是“忘开校验”，也不是校验层证明了每条命令都合法。

## 两次调查用过什么方法

| 方法 | 得到的答案，以及它的边界 |
| --- | --- |
| 打开真实文档后不操作；查看 Windows 事件、应用日志和 CPU 飞行记录 | 静置时可发生；可见窗口仍在持续渲染。串起取交换链图像、提交、等待 fence 和呈现后，区分了第一次设备丢失和清理时的连锁异常。旧样本有 Windows `0x141` 引擎超时记录；无转储的整机死机没有并入这个结论。 |
| 审查 Vulkan 特性、命令与同步，复查故障签名 | 找到并修了一个真实错误：编辑后的间接绘制使用非零 `firstInstance`，设备却未请求 `drawIndirectFirstInstance`。相同故障也出现在不含间接绘制的 354 步静态绘制计划，不能把两件事合并结案。 |
| Nsight Graphics 抓帧、Aftermath 解码、Vulkan 故障地址与 GPU 检查点 | 正常帧捕获能检查合成输入和呈现；它不是崩溃帧。归档构建与 SPIR-V，比较多次转储的硬件寄存器和 GPU 进度，确认了重复故障签名，但无法归到具体指令。 |
| 在真实故障上检验两个复用假设 | 隔离构建记录“新视口首次内容提交与已完成旧命令复用”的组合；一次同签名故障中匹配 0 次。最终会话另行审计两套窗口绑定，得到上一节的全会话结论。这是两个不同的实验。 |
| 替换最终窗口合成，再做短时离屏对照 | 同文档同构建，正常合成约 286 秒丢失；只清屏一组约 421 秒未丢失。它同时去掉了管线、绑定和绘制，一次不崩不能选出原因。另在 621.40 上以实际窗口合成 shader 做约 12 秒离屏对照：复用命令 5,490 帧、每帧重录 3,915 帧；逐像素核对 38,522,880 个像素，全部正确，无校验错误。该实验没有真实窗口、交换链或双队列 UI 交接，不能代替原现场。 |

**为什么停止：** 针对现有故障线索，本机上能给出明确判据、成本与项目规模相称的排查手段已经用尽。缺的不是再装一个监视器，也不是再等一次相同的崩溃，而是能区分根因的新证据，例如能稳定触发同一页错误的最小用例，或能把这份转储定位到具体指令的驱动侧分析。在此之前，不再要求开发者重复静置等待、增设日志或根据猜测修改渲染代码。

## 原始证据在哪里

两次调查分别是归档对话「渲染bug」和本次 Nsight/Aftermath 调查。原始转储、应用日志和 shader 构建产物保留在调查机器上，不随仓库分发：

- `%LOCALAPPDATA%/Ciallo/Aftermath/cases/7fb5d053a9c3406e8dce4021b71b889c`：621.01。`218300b94ca34f17ab14df3aafbcb7e0` 是同目录下的 621.40 会话。
- 最后一次优先看 `incident-summary.zh.md`、`signature.json`、`ciallo-markers.json` 和 `validation-process.json`；提交计数在 `*-device-lost.json` 的 `Report.WindowTail`，驱动标志和解码结果分别在 `nsight-raw.txt` 和 `nsight-decoded.json`。
- 调查工作区的 `artifacts/nsight-aftermath-20261130/register-comparison.csv`、`artifacts/window-tail-short-20261201-133427/result.json` 保存跨样本比较及离屏对照；相邻实验工程的 `observation/window-pair-20261130-223728/{normal,clear}/outcome.json` 保存窗口对照结果。

## Windows 后端建议（尚未实施）

**先验证 D3D11；保留现有画布接口，不先写通用 RHI，也不直接移植到 D3D12。** 对比同一件事：用户正在画一笔，Ciallo 必须令预览、提交、撤销后的画面及时进入同一个可见窗口。

- **现有 Vulkan：** 能画、能导出，代价是 Windows 快路径由 Ciallo 自管交换链，并在两条队列间交接界面纹理。保留它作对照。更便宜的对照是把现有 Vulkan 画布交由 Avalonia 呈现，绕开自管窗口合成；这仍是 Vulkan，须实测笔迹延迟，不能当作故障已修好。
- **D3D11：** 先让 Ciallo 画到 GPU 纹理，Avalonia 独自负责窗口呈现，不把每帧像素读回 CPU。[本项目所用 Avalonia 12.1.5 的官方样例](https://github.com/AvaloniaUI/Avalonia/tree/12.1.5/samples/GpuInterop/D3DDemo) 给出了 D3D11 共享纹理入口，并非只改一个后端选项。当前 Windows 初始化显式选择 Vulkan，还把 Skia 上下文按 Vulkan 读取。原型必须验证替换这条路径，尤其是混合显卡时使用同一适配器、纹理何时交给谁和何时可以复用。
- **D3D12 / 通用 RHI：** [D3D12 让应用自己管理更多同步与资源寿命](https://learn.microsoft.com/en-us/windows/win32/direct3d12/important-changes-from-directx-11-to-directx-12)。这是新后端的维护成本，不是对旧故障的归因。D3D11 的主要代价是多维护一个后端、shader 变体和平台互操作。只有实际画布测出 D3D11 的提交瓶颈，再考虑 D3D12；若目标是合并 Windows、Linux/Vulkan 和 macOS/Metal 三套实现，再用同一段真实画布评估成熟 RHI。换底层库本身并不能解决谁负责呈现。

**切换门槛：** 用同一份文档在真实停靠画布画一笔，看预览、提交、撤销；拖动调整窗口大小，核对半透明笔迹的混合、颜色与 PNG 输出，并和现有路径比较输入到呈现的延迟。确认窗口合成只有一个所有者、交接不经过 CPU 像素拷贝，再扩大移植。通过这项验收说明这条路线能用，不反过来证明旧问题一定是驱动造成的。
