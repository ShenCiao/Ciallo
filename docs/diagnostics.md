# 诊断日志

- **常驻日志**：Debug 和 Release 都会在用户数据目录的 `logs/ciallo-*.clef` 写入会话、设备、文档和文件操作、工具与手势、撤销历史及错误。正常退出也保留，不需要打开追踪。文件按天或约 4 MiB 滚动，保留最近 16 个。
- **还原操作**：用 `OperationId` 关联文件操作的开始、结果和耗时；用 `HistoryId` 区分文档与独立编辑历史。`GestureEnded` 表示输入结束，是否改动文档看 `HistoryChanged`。连续属性编辑先记第一条，再汇总后续更新次数 `Updates` 和最后版本；`Merged` 只表示合并撤销步骤，不代表同一个用户操作。连续相同的 Avalonia 警告或错误保留首条，后续用 `AvaloniaRepeated` 记录额外次数。
- **会话**：「帮助 → 复制错误报告」提供会话编号和摘要，不会上传。原始日志在「帮助 → 打开日志文件夹」，异常详情可能含本机路径，分享前请检查；多开时按 `Session` 区分，按 `FailureId` 关联同一异常。`--user-data-dir DIR` 可隔离桌面和导出日志。
- **卡死**：保留进程，采集线程栈。没有异常日志不代表线程仍在推进；没有 `SessionEnded` 也不能单独证明崩溃。
- **渲染追踪**：逐帧追踪和图形校验明细只在手动启用时写入 `logs/render-*.clef`，单独保留最近 4 个文件，每个约 4 MiB。「帮助 → 追踪渲染 60 秒」，或启动时使用 `--trace-render`。`--trace-viewport ID` 只追踪本次会话的指定视口。用 `Publication` 关联画布发布与提交；`Composited` 表示已交给 Avalonia，不等于已上屏。
- **Windows 桌面 DX11 校验**：`Ciallo.exe --dx11-validation` 或 VS Code 的 `Debug: DX11 validation (Windows)` 在同一个 ANGLE 设备上启用 D3D11 和 DXGI 调试层。在常驻日志中查 `Dx11ValidationEnabled`，在同一 `Session` 的渲染日志中查 `Dx11ValidationMessage`。装有 Windows 可选功能「图形工具」才可运行；管理员 PowerShell 可执行 `Add-WindowsCapability -Online -Name Tools.Graphics.DirectX~~~~0.0.1.0`。在原生或混合调试器下用 `--dx11-break-on-error`（含校验）在 Error/Corruption 的原始调用处中断；普通 C# 调试用日志配置。不要在性能基准中启用校验。独立命令行导出不使用桌面 DX11 设备。
- **Vulkan 校验**：需要时手动加 `--vulkan-validation`，同步校验另设 `VK_VALIDATION_VALIDATE_SYNC=true`。需要 `VK_LAYER_KHRONOS_validation` 和 `VK_EXT_debug_utils`。同一会话的 `VulkanValidationEnabled` 表示校验层已启用；普通 F5 不强制校验或追踪。
- **NVIDIA Aftermath（Windows，可选）**：[托盘 Monitor](https://docs.nvidia.com/nsight-aftermath/UserGuide/gpu-crash-dump-monitor.html) 支持 D3D11、D3D12 和 Vulkan 的 GPU 转储，与 F5、测试和应用启动相互独立。需要时手动执行 `pwsh -File Diagnostics/Aftermath.ps1 Start`；`Status` 只查看进程，不代表驱动已启用捕获。需要捕获时，在 NVIDIA 托盘设置里检查 `Ciallo.exe` 白名单；脚本不改驱动设置。脚本启动的实例将驱动转储放在 `%LOCALAPPDATA%/Ciallo/Aftermath/dumps`。

[Windows Vulkan 设备丢失：调查记录与后端建议（2026-12-01）](windows-vulkan-device-lost.md)
