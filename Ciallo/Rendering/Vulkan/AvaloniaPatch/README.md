# Avalonia 12.1.5：窗口呈现与销毁补丁

上游固定为 `12.1.5`（`5825bf8c66fba0c11e67c980d8ece6444576bffa`）。日常构建直接还原仓库 `packages/` 里的 Git LFS 包，不需要编译 Avalonia 或修改全局 NuGet 缓存。补丁均保留程序集身份 `12.1.5.0`，Vulkan 后端文件版本为 `12.1.5.4`，Win32 后端为 `12.1.5.6`，其余修补的运行库为 `12.1.5.1`。

- **`Ciallo.Avalonia.Vulkan`**（`presentation.patch`）：修正 Skia 窗口图像到交换链的 blit 屏障；首次使用交换链图像的是复制阶段。呈现完成信号量按交换链图像持有，不能在显示系统用完前复用。获取图像返回 `SUBOPTIMAL` 时仍需消费这次获取，再重建交换链。Windows 上首次绘制时，`first-frame.patch` 让驱动创建窗口交换链与 Skia 绘制首帧并行，到取交换链图像时才汇合。窗口关闭仍等待合成器；在 UI 线程绘制时、已有交换链的窗口缩放或重建时，仍同步创建。`begin-draw-lease.patch` 保证 `BeginDraw()` 在交出渲染会话前失败时也释放共享队列锁，并原样抛出异常。实现 `IVulkanFrameSink : INativePlatformHandleSurface` 的主窗口改走 `frame-sink.patch`：后端保留完整 UI 图像（支持增量重绘），不为此目标创建 WSI 交换链。`OnFrameRendered(VulkanImageInfo image)` 在 Skia 提交后、仍持有设备主队列锁时调用，不表示 GPU 已执行完成。图像为顶端向下的 BGRA8 UNORM；消费方只能在回调期间向同一队列提交读取，并将布局恢复为 `image.Layout`。不得保存该句柄供后续帧使用。需要跨队列或跨帧读取时，由消费方复制到自己持有的纹理并同步其生存期。
- **`Ciallo.Avalonia.Win32Composition`**（`Win32Composition/`）：只在 Windows 替换运行时的 `Avalonia.Base.dll`。关闭菜单、工具提示等原生窗口时，UI 线程必须等合成器释放该窗口的渲染资源；此时另一个窗口的 Vulkan 呈现可能同步发消息给同一个 UI 线程。只在这个销毁等待中服务 Win32 **发送**的消息，不取出排队的输入、定时器或 Dispatcher 任务。合成器确认销毁之前，关闭操作不会返回。正常绘制与窗口缩放的等待方式不变。
- **`Ciallo.Avalonia.WindowBackground`**（`WindowBackground/`）：`dx11-immediate.patch` 让 ANGLE 上下文共享设备；低延迟 DXGI 路径以可唤醒的不限速时钟和允许 tearing 的 Present 提交帧。`dxgi-resize.patch` 让原生窗口在下一帧到达前按原像素尺寸显示旧画面；Ciallo 自有的主窗口交换链也采用 `DXGI_SCALING_NONE`。DXGI 原生窗口关闭时，`dxgi-window-retirement.patch` 在 HWND 仍有效时同步注销该窗口的合成目标；打开和正常绘制不等待这个屏障。在 Windows 上，不透明纯色 Vulkan 窗口照常显示和布局，但桌面合成器只在本次打开的首批内容渲染后呈现窗口。原生背景画刷仅在同步显示期间有效；之后的 `WM_PAINT` 不再用底色覆盖内容。Linux/X11 在映射 24 位 TrueColor 窗口前设置外窗和渲染子窗的背景像素。macOS 仍使用上游 AppKit 后端。

维护时运行 `pwsh -File Rendering/Vulkan/AvaloniaPatch/Rebuild.ps1 -Component Win32Composition`（或 `Vulkan`、`WindowBackground`）。需要项目指定的 .NET SDK、Git、tar；`-Archive` 可指定已下载的官方源码包。补丁变更应分配新的包版本，不覆盖已分发的同版本包。

升级 Avalonia 时独立检查各补丁，上游解决后移除相应的本地引用。开启 Vulkan 同步校验，在有原生画布的窗口反复开关菜单、工具提示、改变窗口大小、拖动画布，最后关闭主窗。针对销毁等待的回归验证：让合成线程在弹窗销毁时向主窗口 `SendMessage`；它应在销毁返回前得到答复，而同时用 `PostMessage` 投递的消息应在销毁返回后才处理。
