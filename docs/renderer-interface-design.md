# 场景与视口：渲染接口

## 放东西与改东西是两件事

`CanvasScene` 决定画什么，`CanvasViewport` 决定从哪里看、看哪一帧、画多大。多个视口可看同一场景；需要隔离工具预览时，创建不同的场景，挂同一个 `doc.Get<DocumentView>()`。每个场景允许零或一个 `DocumentView`。文档实体拥有这个 View；场景只借用它，共享已经准备好的文档几何和绘制顺序。

- **增加绘制对象**：`scene.Add(view)` 放在根上，`scene.Add(view, layer, at)` 放进该文档图层。`ScenePosition.Top` / `Bottom` 表示当前列表最上面 / 最下面。返回的句柄只负责移除这个位置，不释放 View。
- **修改已有对象**：改原 View 的字段或调用其几何 setter。位置、取样、颜色、网格和图像变换可以增量更新。改变对象数量、树的顺序或绘制方式是结构变化，不能和移动一幅图混为一谈。
- **修改合成规则**：图层可见性、透明度、混合模式、剪贴、蒙版启用与反转、已有 Cel 的曝光变化只重排回放。常规播放按显示根子树的曝光边界预编译，切帧直接选用计划。没有时间依赖的根只生成一份计划。
- **在图层中预览**：临时对象独立持有绘制资源和编辑帧，与文档共用同一份合成计划。计划按视口当前帧和洋葱皮取样，在目标层内按指定位置切换输入。移除最后一个临时对象后恢复常规播放。合成计划按图层引用连续的绘制区间，不跨图层合批。只改变插入位置或合成规则时，复用文档已有的绘制区间。
- **合并更新**：同一批次内的几何、材质和合成变化同时生效；结构变化（包括挂载或移除蒙版）重建绘制索引和回放。视口按绘制资源身份复用设备缓冲区，按回放身份更新指令。旧的导出快照保留原计划和绘制帧。
- **只在一个场景中试改已有对象**：用原 View 的字段取得场景内的临时值。一场手势持有一次，移动时只写 `Value`。释放时重新使用文档的**当前**值，不写回手势开始时的旧副本。整个过程保持 View、绘制位置和文档编译结果的身份，不通过替换 View 来触发刷新。

例如，选择工具拖动图像层（以下为同一手势的三个阶段）：

```csharp
// 按下：这是文档实体已经持有的 View。
var image = (ImageLayerView)layer.Get<LayerView>();
var transform = image.Transform.In(scene);

// 移动：其他场景仍看到文档里的变换。
transform.Value = nextMatrix;

// 抬起：保存最终值，释放临时值，再用现有命令提交。取消只释放。
var final = transform.Value;
transform.Dispose();
```

笔画使用 `stroke.Geometry.In(scene)`；多边形使用 `polygon.Geometry.In(scene)`，仿射移动复用原网格。新画笔画、桶填充和辅助线则有真正的新内容：开始时 `Add`，移动时改同一 View，结束时释放位置句柄和工具拥有的 View。用 `CanvasUpdates.DeferScenePublication()` 包住应一起呈现的修改。实时窗口在最外层批次结束时收到完整画面；批次不推迟显式取图，也不限制谁能修改 View。

## 合成输入和局部显示

图层蒙版使用普通绘画输入，颜色和橡皮遵循相同的画笔规则。先合成所属层的完整内容，再用输入的 Alpha 做 `DestinationIn`（保留 A）或 `DestinationOut`（保留 1 − A），最后参与剪贴和父层混合。空输入在正常模式下隐藏整层，反转时保留整层。禁用时跳过这次合成。线框独立于这个结果。

`CanvasScene.ContentRoot` 指定本场景从哪个容器开始回放，包含该容器内的临时绘制。单独查看蒙版时显示其原始颜色，不套用所属层的合成规则。导航器和导出使用各自的场景，仍以完整文档为根。

## 出图与呈现

```csharp
using var scene = new CanvasScene();
scene.Add(doc.Get<DocumentView>());
var bounds = doc.Get<DocumentSetting>().ArtboardBounds.Value;
using var viewport = new CanvasViewport(scene)
{
    Size = new(4096, 3072),
    Camera = CanvasCamera.Fit(bounds.Size, new(4096, 3072)) with { Center = bounds.Center },
    Frame = frame,
    Seconds = frame / frameRate,
};
ImageTexture image = viewport.Render();
byte[] png = image.EncodePng();
```

`Render()` 固定这次的相机、像素尺寸、曝光、动画时间和调用时场景中各 View 的绘制数据，返回不可变的 `ImageTexture`，同时发布到 `viewport.Texture`。即使尚未通知实时窗口，也能在命令的 `VersionChanged` 回调里直接取图；取图本身不会让窗口提前显示中间帧。图像首次显示、采样或读取时才实际绘制。旧图在场景修改或关闭后仍可使用。`ImageTexture` 可直接用于 Avalonia、图像层和印章；同设备的 GUI 和渲染器不经 CPU 转存。读取像素或编码 PNG 时才需要读回。

- **编辑画布**：把 `Always` 视口交给 `CanvasHost`，尺寸跟随控件。主画布自行添加工作区灰底、固定屏幕像素的棋盘格和纸张颜色。笔画、图像和辅助线可显示在纸张以外。橡皮只作用于文档组。Windows 原生交换链不必每帧生成一张可持有的纹理。
- **暂时停止窗口出帧**：UI 线程调用 `CanvasHost.SuspendPresentation()`，用完释放返回的凭证。最后一个凭证释放后，按最新状态恢复；不影响其他视口和显式 `Render()`。画布在窗口内的显示区域变化时也使用这个接口，停稳约 100 毫秒后恢复。暂停不拆除表面、不为中间尺寸出图；已经开始的帧可以结束。
- **笔刷缩略图**：prefab 组装不含文档的场景，并在笔刷实体上挂一个 `Manual` 视口。初次装配立即 `Render()`，之后由 `scene.Changed` 驱动。列表绑定 `brush.Get<CanvasViewport>().Texture`；滚动不生成新图。设置弹窗使用同一场景、另一视口，平移或缩放不会改变缩略图。
- **导航器**：独立 `Manual` 视口借用文档 View，按命令版本显式取图。主画布的相机、可见范围和镜像不属于这个视口。
- **导出**：新建只含共享 `DocumentView` 的场景。要背景就把 `ColorRectView` 加在 `ScenePosition.Bottom`；颜色为未预乘的 sRGB。这个场景不带编辑器的棋盘、工具或洋葱皮。调整 `Size` 和适配相机就能直接在目标分辨率绘制，不先截屏。帧序列显式设置 `Frame`、`Seconds`，不改编辑器播放头。无窗口命令行在独立设备上使用相同的视口和 `ImageTexture`。

`Frame == null` 时跟随文档当前帧；`Seconds == null` 时使用时钟。洋葱皮是视口的设置，不是文档几何的一部分。`Manual` 视口不会因为场景变化自行出图；持有者决定监听场景变化还是命令版本。视口不拥有场景，销毁任一视口不影响其他使用者。
