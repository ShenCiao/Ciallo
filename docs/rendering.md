# 渲染设备与画布接入约束

渲染系统的设计与优化完全不考虑省电性。

Windows 每个主窗口由 Ciallo 持有一条 DXGI 交换链。Avalonia/Skia 通过 ANGLE 在共享 D3D11 设备上绘制 GUI。画布线程先等交换链有空位，再取最新视图和平移输入，用私有 deferred context 录制画布和最近完成的 GUI 纹理的合成命令。进程内只有一条提交线程：它执行 Avalonia 渲染、管理交换链，并连续执行画布的 `ExecuteCommandList` 和 `Present(0, ALLOW_TEARING)`。

画布可独立唤醒提交线程，不等下一次 GUI 刷新。每个窗口最多交出一帧，呈现调用返回后才开始下一轮。有可见画布时连续呈现；没有画布时跟随 GUI 更新，最小化时暂停。鼠标和笔输入仍由 UI 线程分发，不等待导航视口框或滑块完成重绘。弹窗和浮动工具面板仍由 Avalonia 呈现。

窗口要求支持窗口化 tearing，桌面合成器不保证显示每次提交。`--debug-info` 输出实际选中的适配器。Windows 桌面缩略图和导出复用该 D3D11 设备，独立命令行渲染仍使用 Vulkan。Linux 使用 Vulkan，macOS 使用 Metal。

中键拖动，或按住空格用左键或笔尖拖动，直接平移主画布。平移在松开鼠标按钮或抬笔时结束。滚轮以光标为中心缩放，Alt 加滚轮以光标为中心旋转。滚轮和导航器的分档缩放、旋转按钮使用短过渡；落笔或开始拖动会停在当前视图。双击中键回到文档中心和 100% 缩放。

应用侧如何组织场景、修改 View 字段、连续呈现和按需出图，见[场景与视口：渲染接口](renderer-interface-design.md)。

## 导航器

默认在右侧，图层在其下方。「窗口」菜单可重新打开面板或重置停靠布局。高亮框表示主画布的可见范围；框内拖动平移，框外单击定位。缩略图始终正向，只显示文档和纸色，不显示工具、选区或洋葱皮。

底部的百分比和角度控制主视图。`1:1` 是一个文档像素对应一个物理屏幕像素；适合画布会居中并保留旋转、镜像。视图操作不进入撤销历史；纸色是文档设置，可撤销。

导航图按预览区的物理尺寸等比渲染，长边不超过 4096 像素。提交、撤销、重做时更新；停靠尺寸变化期间缩放旧图，停稳后补足分辨率。移动相机和拖动时间头不会重新生成导航底图。面板不可见时不取图，重新显示时补上最新的命令版本。

Windows 主窗口中的导航视口框由 Avalonia 绘制。平移时只改变视口框的位置，不更新缩放和旋转控件。视口框移到新的物理像素位置会触发 GUI 纹理更新，画布合成仍可使用上一张已完成的 GUI 纹理。

## 工具绘图约定

工具轮廓直接用 `new StrokeView(StrokeMaterial.DashedWireframe)`（实线用 `StrokeMaterial.Wireframe`），圆点用 `StrokeMaterial.WireframeDots`。三种辅助材质在应用初始化时取主题的 `Canvas.Highlight`，不使用绘制对象的 `ShapeColor`。需要独立调节虚线时，用 `StrokeMaterial.DashedWireframe.Copy(out var style)` 创建工具持有的材质。`style.DashLength`、`GapLength` 以线半径计，`DashForwardSpeed` 以线半径/秒计；正值沿绘制方向移动，负值反向，零为静止。

抬笔时，在同一次编辑器回调中提交文档命令并释放位置句柄。取消时只释放句柄。工具负责释放临时 View。正式 View 由实体持有，可撤销的移除会保留同一个 View。

## 动画画布

画布在首帧准备各 cel 的几何、笔刷和图像。按不同曝光组合准备绘制顺序，延长曝光不会增加副本；笔画只在同一层内合批。增删或移动绘画元素时，合成顺序可重新计算；没有改动的图层复用已有笔画和填色几何及其设备缓冲。Vulkan 交互视口在首次播放前预录各曝光，共用背景、前景段；局部编辑后按需重录受影响的曝光。图层工作纹理跨曝光复用。更换曝光不上传绘画数据。拖动时间头时画布跟随当前帧，松手提交一次历史，Esc 或丢失指针捕获恢复拖动前的帧。

主画布把活动轨道和时间轴设置绑定到 `CanvasViewport.OnionSkin`。独立视口默认不带洋葱皮。偏移按曝光表的条目计数；空曝光参与计数但不绘制，同时命中的同一个 cel 只显示一次，当前 cel 保持原色。导出使用文档本身的呈现。

## 笔刷与编辑提示

文档笔刷通过共享材质参数控制可见性。切换只发布新的材质表快照，沿用几何页、实例范围和绘制计划。Stroke 与 Fill 在顶点阶段读取材质槽；同一批次中允许交错使用不同的笔刷。可见性不属于每个 Shape 的颜色参数，也不触发逐 Shape 的外观通知。样张和编辑辅助图形使用始终可见的默认槽。

文档、工具预览和笔刷样张支持 Vanilla、Stamp、Airbrush 及其橡皮模式。印章间距和虚线长度以局部笔刷半径为单位，沿整条笔画连续计数。印章和遮罩读取图像的线性红通道；同一张图作为彩色图层显示时按 sRGB 解释。删除仍在使用的笔刷后，笔画显示红色虚线，填色区域显示移动的斜纹。

工具用 `StrokeView.SetPaths(paths, radius)` 画互不相连的折线，用 `PointView.SetPoints(centers, radius)` 批量画独立圆点，再用 `scene.Add(view)` 挂到场景根上。单个采样的笔画仍用 `StrokeView.SetGeometry`，保留笔刷和压力。`StrokeMaterial.Wireframe` 和 `DashedWireframe` 保持屏幕线宽；`WireframeDots` 在画布缩放低于 150% 时随画布缩小。

## GPU 选择

Linux 和 Windows 独立命令行渲染均要求 Vulkan 1.4 loader；GPU 驱动必须支持 Vulkan 1.4 和 `drawIndirectFirstInstance`。

- Windows：按 DXGI `HighPerformance` 顺序，以 LUID 匹配应用使用的 GPU。
  系统排序优先于独显／集显类型；不按显存大小或品牌推测性能。
  桌面使用硬件 D3D11 和 DXGI 交换链。
  没有兼容且身份匹配的设备时启动失败，不静默改用 CPU 渲染或另一套 GPU 策略。
- macOS：仅支持 Apple Silicon M 系列的原生 ARM64 进程，复用 Avalonia 的系统默认
  Metal 设备；不支持 Intel Mac 或 Rosetta 下的 x64 进程。
- Linux：使用 X11 Vulkan（Wayland 会话需要 XWayland）。存在显式 loader／驱动
  选卡设置时，使用驱动最终顺序中的第一个兼容 GPU；否则优先第一个兼容独显，
  没有独显时使用第一个兼容 GPU。这是类型偏好，不是性能实测排名。

GPU 选择不取决于 Zafiro 或 VS Code。Windows 的系统高性能排序不是绘画负载的实测排名。

Linux 显式设置包括 `DRI_PRIME`、`VK_LOADER_DEVICE_SELECT`、
`MESA_VK_DEVICE_SELECT`（不包括仅列设备的 `list`）、`__NV_PRIME_RENDER_OFFLOAD=1`、
`__VK_LAYER_NV_optimus=NVIDIA_only/non_NVIDIA_only`、`VK_LOADER_DISABLE_SELECT=1`
和 `MESA_VK_DEVICE_SELECT_FORCE_DEFAULT_DEVICE=1`。这些值由相应 loader／驱动解释；
基础层保留其最终排序，不自行解析或重新映射设备索引。

## 设备共享和生命周期

主画布必须等待 `GraphicsBackend.Device`，复用其中的 `ID3D11Device`／`VkDevice`／`MTLDevice`。
Windows 在合成器首次创建主窗口渲染目标时发布 ANGLE 的设备；Vulkan 和 Metal 在 Skia 成功创建实际 GPU 上下文后发布设备。
不得另建画布设备来替代 GUI 设备共享。

Vulkan 和 Metal：图片导入或编辑产生最终的 `ImageTexture` 时，就应将该版本加入 GPU 上传队列。
同一版本只上传一次，笔刷参数预览和笔画渲染共用这张纹理。
Vulkan 离屏预览与 Skia 使用同一编辑器队列。若画布使用独立队列，首次使用新纹理的绘制在 GPU 上等待该纹理的上传时间线值，不等待后续无关上传。

- D3D11 的 immediate context 只由提交线程使用。后台导出独立录制，提交线程执行命令及 `Map`／`Unmap`，导出线程拷贝像素并编码。冻结预览首次生成像素时也在提交线程执行，不得持有位图锁等它返回。
- Vulkan instance 和 device 由应用创建，通过 `CustomSharedDevice` 交给 Avalonia。
- Metal device 和 GUI command queue 由 Avalonia 创建并拥有，基础层借用其句柄。
- 共享设备为进程生命周期，禁止在关闭画布、Dock 面板或浮动窗口时释放。Windows 主窗口销毁前，UI 保持消息循环运行，异步等录制线程结束；录制线程退出前由提交线程释放该窗口的交换链。
  当前没有设备热切换或设备丢失恢复；Vulkan 原生设备保留到进程终止，由操作系统回收。
  Avalonia 12.2.1 没有公开的 compositor 停止屏障，不得在 GUI 退出事件中提前销毁设备。
- Vulkan 和 Metal 使用共享 GUI queue 时必须持有 `AcquireQueue()` 返回的租约，提交后及时释放。
  Vulkan 与 Avalonia 使用同一把可重入锁，Metal 使用 Avalonia 上下文的锁。
  GPU 资源访问仍需要正确的 barrier／semaphore；队列锁不替代 GPU 同步。

基础层使用 Avalonia 的不稳定底层 API，适配代码限定在 `Rendering`。
升级 Avalonia 时必须核对 `AvaloniaGraphicsBridge`、`IDirect3D11TexturePlatformSurface2`、`IMetalDevice`、Vulkan 接口及 Skia 上下文创建行为。定制包的职责、重建及验证见[窗口呈现与销毁补丁](../Ciallo/Rendering/Vulkan/AvaloniaPatch/README.md)。

## 帧调度和原生表面

混合显卡笔记本上，渲染设备和驱动屏幕的设备可能不同。即使画布已由独显渲染，交给核显输出仍可能延长交换链等待。对比呈现性能时应同时记录渲染适配器、目标屏幕的输出适配器和刷新率。独显直连由机器的显示连接方式决定，不由交换链选择。

Windows 保留进程生命周期内的高精度计时策略，包括空闲、遮挡和最小化期间。
Windows 的 Avalonia 合成器按需唤醒，处理完界面更新后还会继续回调几次。回调不一定绘制，频率也不受屏幕刷新率限制。画布提交不主动触发 GUI 重绘。

Windows 主画布的缩放、旋转过渡由 UI 线程发布整段相机轨迹。DX11 录制线程等到交换链允许绘制后，按当前时间采样轨迹。UI 线程按最近一次绘制的采样时间同步导航器和工具；中途落笔或拖动也从该位置接手。布局调整暂停画布呈现时，过渡由 Avalonia 的动画时钟继续推进。

Windows 桌面进程请求 HighQoS 和 `AboveNormal` 进程优先级。UI／输入线程请求 MMCSS `Games`／`AVRT_PRIORITY_CRITICAL` 和 `THREAD_PRIORITY_TIME_CRITICAL`。DX11 的画布录制线程和共享提交线程都请求 `AboveNormal` 线程优先级，不注册 MMCSS。

用 `Ciallo-Dx11` 事件区分画布等待和 GUI 绘制：

- 画布按窗口句柄和帧号配对。`WaitCapacity → CapacityReady` 是采样前从开始等待交换链空位到录制线程恢复执行的时间，可能包含线程调度和 GC 暂停；`Recorded → Execute` 是录制完成后等待提交的时间。`Sample → PresentReturned` 包含录制、交接与呈现调用，不含采样前的输入等待，也不代表像素已经显示。
- 提交线程上的 `GuiBegin → GuiEnd` 覆盖整个 Avalonia 回调。统计主窗口 GUI 纹理实际写入次数时，用该窗口的 `GuiDrawBegin → GuiDrawEnd`，按时间顺序配对，不对应某一帧画布。`MapBegin → MapEnd` 是离屏回读映射。这些区间都是线程上的耗时，不是 GPU 执行时间。

Vulkan 保持设备内队列优先级 `1.0`。所选队列族报告支持全局优先级 `High` 时请求 `High`，否则使用默认 `Medium`。驱动返回 `VK_ERROR_NOT_PERMITTED`／`VK_ERROR_INITIALIZATION_FAILED`
时，在同一 GPU 上用默认优先级重试一次；其他设备创建错误直接失败。
实际创建使用的优先级和回退原因可通过 `GlobalPriority`、`PriorityReason` 及 Trace 查看。
本机 RTX 3060 当前 graphics 队列未报告 `High`，因此使用 `Medium`。
这些请求不保证 GPU 时间配额或每一帧耗时；帧率仍受实际工作量和驱动调度影响。

多边形填充只在外轮廓和孔壁生成渐变带。普通直边从完整覆盖到透明的总宽约为渲染目标的 3 个物理像素。填充内部保持材质本身的不透明度。

每个视口独立持有相机和图层合成纹理。同一文档版本的笔画几何、笔刷数据和填充三角形可供多个视口共享。图层工作纹理按绘制顺序复用，容量随同时存活的中间结果增长。

## 出图与测量

PNG 导出按最终像素尺寸分块；单图和序列使用相同的预算。导出对话框的「导出详情」显示每帧分块和预计的 GPU 工作内存，不计文档资源、编辑器或驱动本身。块工作区按 1.5 GiB 规划，CPU 按横带编码，不在内存中拼接整张图。缩放倍率没有固定上限，四舍五入后的每一边必须是 PNG 可表示的正整数（至多 2,147,483,647 像素）。

`dotnet run -c Release -- render "项目.ciallo" "输出.png" --width 4096 --height 4096 --benchmark-iterations 60` 在透明背景上按比例居中绘制已保存的当前帧。`--frame 7` 指定时间轴帧号；`--benchmark-iterations 60` 表示重复渲染同一帧 60 次用于计时；分块出图时跳过整视口计时。导出时，动态虚线的时间由帧号和帧率确定。

`render-sequence "项目.ciallo" "输出目录" --width 1024 --height 1024` 导出文档播放区间，包含起始帧、不含结束帧，从 `frame_0000.png` 开始编号。PNG 导出不会覆盖已有文件。`export-glb2dim "项目.ciallo" "画廊.glb2dim"` 将当前帧导出为网页使用的 [`.glb2dim`](helper/RenderExchangeFormatRequirements.md) 文件，支持无虚线的 Airbrush 笔画和普通填充多边形组成的绘图层、文件夹。

隐藏剪贴底层时，先在透明背景上合成可见的剪贴层，再将结果的预乘颜色和 Alpha 一起乘以底层 Alpha 和底层不透明度。底层本身不显示，整组仍按底层的混合模式合入父层。包含这种剪贴组的文件使用 `ciallo-airbrush-3`，其余文件使用 `ciallo-airbrush-2`。当前网页读取器只支持后者。

Windows 和 Linux 的 GPU 时间来自 Vulkan 时间戳，CPU 时间覆盖更新相机到队列提交，PNG 回读和编码不计时。PNG 序列在任务内复用单级输出纹理和读回缓冲，每帧等待本次导出提交，不等待整个设备空闲。macOS 使用 Metal 命令缓冲区的 GPU 时间。设置 `CIALLO_TEST_VULKAN=1` 后运行测试，可在真实设备上回读像素。macOS 构建需要 Xcode Command Line Tools 编译 Metal 桥接库。

## 接口依据

- [Windows GPU 偏好排序](https://learn.microsoft.com/en-us/windows/win32/api/dxgi1_6/nf-dxgi1_6-idxgifactory6-enumadapterbygpupreference)
- [Windows HighQoS](https://learn.microsoft.com/en-us/windows/win32/procthread/quality-of-service)
- [Godot Windows 游戏线程调度](https://github.com/godotengine/godot/blob/4.7.2-stable/platform/windows/display_server_windows.cpp#L8369)
- [Vulkan 全局优先级及权限限制](https://docs.vulkan.org/refpages/latest/refpages/source/VK_KHR_global_priority.html)
- [Vulkan loader 设备选择](https://github.com/KhronosGroup/Vulkan-Loader/blob/main/docs/LoaderInterfaceArchitecture.md)
- [Mesa 选卡环境变量](https://docs.mesa3d.org/envvars.html#envvar-DRI_PRIME)
- [NVIDIA PRIME Vulkan 选卡](https://download.nvidia.com/XFree86/Linux-x86_64/570.124.04/README/primerenderoffload.html)
- [Avalonia Vulkan 共享设备](https://github.com/AvaloniaUI/Avalonia/blob/f82550b9cd828c89a362de308cf57e433b6f147f/src/Avalonia.Vulkan/VulkanPlatformGraphics.cs)
- [Avalonia Metal 设备](https://github.com/AvaloniaUI/Avalonia/blob/f82550b9cd828c89a362de308cf57e433b6f147f/src/Avalonia.Native/Metal.cs)
- [Skia 上下文创建](https://github.com/AvaloniaUI/Avalonia/blob/f82550b9cd828c89a362de308cf57e433b6f147f/src/Skia/Avalonia.Skia/PlatformRenderInterface.cs)
