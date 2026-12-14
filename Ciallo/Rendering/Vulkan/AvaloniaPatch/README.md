# Avalonia 12.2.1：窗口呈现与销毁补丁

上游固定为 `12.2.1`（`f82550b9cd828c89a362de308cf57e433b6f147f`）。日常构建从仓库 `Ciallo/packages/` 还原 Git LFS 包，无需编译 Avalonia 或修改全局 NuGet 缓存。补丁保持程序集身份 `12.2.1.0`。

| 包 | 包版本 | 运行时文件 | 文件版本 |
|---|---|---|---|
| `Ciallo.Avalonia.Vulkan` | `12.2.1-ciallo.2` | `Avalonia.Vulkan.dll` | `12.2.1.2` |
| `Ciallo.Avalonia.WindowBackground` | `12.2.1-ciallo.2` | Windows 的 `Avalonia.Win32.dll`、Linux 的 `Avalonia.X11.dll` | `12.2.1.2` |
| `Ciallo.Avalonia.Win32Composition` | `12.2.1-ciallo.1` | Windows 的 `Avalonia.Base.dll` | `12.2.1.1` |

## Windows：共享设备与提交线程

- `dx11-device.patch`：一个 ANGLE Display 持有进程共享的 D3D11 设备。Display 丢失时从原设备读取移除原因；EGL 创建上下文失败时保留原始异常。不得单独为 GUI 重建设备，画布仍持有这个设备上的纹理和命令。
- `dx11-presentation.patch`：Ciallo 在初始化 Win32 前注册 `IRenderTimer`。`Win32GlManager` 为低延迟 DXGI 模式选用该时钟，复用上游 `DxgiConnection` 创建原生窗口表面，不启动其 VBlank 线程。`CheckedTimer` 在 Avalonia 渲染回调返回后检查设备，确保丢失或创建失败不会被渲染循环吞掉，即使本轮已停止计时器。弹窗和浮动窗口使用允许 tearing 的 `Present`；主窗口交换链由 [Ciallo 自己管理](../../../../docs/rendering.md)。
- `dx11-validation.patch`：`--dx11-validation` 在同一设备和 DXGI 工厂上开启调试层。显式要求校验时，初始化失败不能回退到未校验的后端。
- `dxgi-resize.patch`：原生窗口使用 `DXGI_SCALING_NONE`，尺寸变化后、下一帧到达前保持旧画面的像素尺寸。
- `dxgi-window-retirement.patch`：关闭原生窗口时在 HWND 仍有效期间同步注销合成目标，避免首帧呈现与窗口销毁竞争。打开和正常绘制不等待这个屏障。
- `Win32Composition/window-disposal.patch`：UI 线程同步等待合成器绘制、缩放或销毁窗口时，DXGI 可能同步向窗口发送消息。等待期间只处理 Win32 **发送**的消息，不取出排队的输入、定时器或 Dispatcher 任务。绘制等待 `Rendered`，销毁等待 `Processed`。Ciallo 在 UI 线程同步等待 D3D11 提交时也使用 `Win32CompositionWait.cs`。

## Linux：Vulkan 与 X11

- `presentation.patch` 修正 Skia 窗口图像到交换链的 blit 屏障，首次使用交换链图像的是复制阶段。呈现完成信号量按交换链图像持有，不能在显示系统用完前复用。获取图像返回 `SUBOPTIMAL` 时仍需消费这次获取，再重建交换链。
- `x11-background.patch` 在映射 24 位 TrueColor 窗口前设置外窗和渲染子窗的背景像素。

## 维护与验证

在 `Ciallo/` 运行 `pwsh -File Rendering/Vulkan/AvaloniaPatch/Rebuild.ps1 -Component WindowBackground`（或 `Vulkan`、`Win32Composition`）。需要项目指定的 .NET SDK、Git、tar；`-Archive` 可指定已下载的官方源码包。补丁变更应分配新的包版本，同步更新项目引用和文件版本，不覆盖已分发的同版本包。核对实际加载的 DLL，不能只看输出目录根部的文件。

升级时逐项核对补丁，上游解决后移除对应补丁。Windows 上打开文档后静置、拖动画布、分割 Dock、调整窗口大小、导出、快速开关弹窗并退出，覆盖 Steam Overlay 开关两种情况。用 `Ciallo-Dx11` 确认 GUI 绘制、命令执行和 `Present` 在同一线程。验证同步等待时，合成线程向主窗口 `SendMessage` 应在等待结束前得到答复，`PostMessage` 投递的消息应在等待结束后才处理。Linux 上开启 Vulkan 同步校验，覆盖菜单、工具提示、窗口缩放、画布拖动和关闭。
