# 文档数据加载

`DuckDbProjectSerializer.Load` 从 `.ciallo` 文件读取文档并返回 `DataWorld`。
调用者负责释放 `DataWorld`。实体引用只在所属 World 的生命周期内有效。
加载、编辑和保存期间由调用者保证文档没有并发修改。

```csharp
using Ciallo.Data;

using var data = DuckDbProjectSerializer.Load(inputPath);
var document = data.Document;
var settings = document.Get<DocumentSetting>();
var timeline = document.Get<TimelineSetting>();

DuckDbProjectSerializer.Save(data, outputPath);
```

加载会解析实体引用并验证文档树、画笔引用、时间线曝光和几何数据，然后才返回结果。
失败时释放本次加载的数据。保存只包含带 `ToSerializeTag` 的实体，并通过同目录临时
数据库替换目标文件。`Save` 不修改文档的 `FilePath`，另存后的会话路径由调用者管理。
编辑器代码通过 `Ciallo.Editor.AppDocumentManager` 管理当前文档。在编辑器线程调用 `Open(path)`
会读取临时 `DataWorld`，通过 Prefab 重建独立文档，成功后才替换 `WorkingDocument`。
`Create(name)` 创建未保存的文档；首次保存使用 `SaveAs(path)`。另存成功后，新文件
取得独立的文档 ID，`Save()` 和 `Reload()` 使用新路径。`Close()` 释放当前 World；
在切换或关闭后，不要继续使用旧实体。编辑与撤销的调用方式见[文档编辑命令](commands.md)。

## 格式边界

`.ciallo` 的 `metadata` 表用 `ciallo_version` 记录最后一次保存它的 Ciallo 产品版本，
用 `format_version` 决定如何读取文件。读取不依赖 `ciallo_version`。
支持 `ciallo-project-duckdb` 格式 1（Ciallo v0.0.4）到 5，保存时只写格式 5。格式 1、2 的画板中心位于文档原点。
需要继续用 Ciallo v0.0.4 编辑时，请另存新文件，保留原件。

- 版本 5 起，普通图层通过 `CommonLayerSetting.Mask` 独占一个可选的蒙版。旧文件从无蒙版状态打开。
- 版本 4 起，`CommonBrushSetting` 保存每支文档笔刷的可见性。版本 1–3 的笔刷默认可见。
- 版本 1 的贝塞尔参数曲线在导入时转换为折线，再拟合为最多 4 个内部节点加两个
  端点的自然三次样条；另存后加载直接读取拟合节点，不再次拟合。
- 版本 1 的图片载荷用 MessagePack 封装 PNG，版本 2 起直接存储 PNG。
- 版本 1 没有 `ColorManager` 表时，给文档补上默认颜色（不透明黑色）和空色板；
  已有表时读取保存的值。版本 2 起必须保存该组件。
- 版本 1 缺失的共享笔刷半径取 5.5，缺失的填充颜色来源标志取 0。旧 `BaseRadius`
  保留为笔刷独立半径；缺少 `ShapeSetting` 表时为形状补充该组件，非空 `OverrideColor`
  移入形状颜色，保留原画笔颜色来源标志。
- 在受支持的格式版本中，加载时只读取已知列，静默忽略多余列。打开文件不修改原件，
  保存和另存时均不保留这些列。需要保留原始数据时请另存。无持久化字段的组件只读取 `entity_id`。
- 除上述版本迁移规则外，缺失必需列、已知列类型错误、缺失或未知的组件表及未知格式版本会被拒绝。

## 图层与蒙版

普通图层的父子关系只表示堆叠和曝光。蒙版是独立的绘画树，根没有父节点，笔画和填色按树内顺序排列。载入时从所属层重建反向引用和变更订阅。完整复制、删除和文件校验要沿所有权关系进入蒙版，不能只遍历普通图层树。合并图层时，唯一的蒙版覆盖整个合并结果；存在多个蒙版时不允许合并。

选择列表直接保存实际实体，首项为主选。名称和蒙版图标分别选择原层和蒙版；Ctrl 切换成员，Shift 沿可见行在同一列选择，Alt 点蒙版图标切换单独显示。绘画、剪贴、液化和删除按实际选择操作。只有查询堆叠位置、轨道或曝光时才借用所属层。动画选区规则见 [Cel 子层原型](adr/0001-cel-child-archetypes.md)。

## 数据与渲染边界

颜色使用 `System.Numerics.Vector4`，XYZW 对应 RGBA；RGB 为 sRGB 编码，alpha
未预乘。文件使用四个 FLOAT 保存，不经过 8 位 GUI 颜色量化。进入线性渲染管线时
由调用者通过 `ColorExtensions` 转换并按需要预乘；图片像素仍是 RGBA8。

图片变换使用 `Matrix3x2`，文件中的 X、Y 基向量分别映射到 `(M11, M12)`、
`(M21, M22)`，原点映射到 `(M31, M32)`。

## 文档调色板

文档内的颜色按钮共享已保存的色板，但拾取色块只修改打开拾色器的那个字段。
色板的「+」将已有颜色移到末尾；右键按下即删除。拖动色块只改变当前视图的排列，
不会改变工程中保存的顺序。最近九种颜色属于拾色器，不随文档存盘。

「从工程导入色板…」从所选 `.ciallo` 文件复制已保存的色块，按原顺序替换当前色板；
不切换工程，不改当前画色，也不与来源保持关联。来源没有色块时保留当前色板。
「清空色板」只移除当前文档的色块。导入与清空均可一步撤销，结果随当前工程保存。

## 扩展组件

持久化组件声明为 `Ciallo.Data` 下无基类、非泛型的 `partial class`，使用
`[ToSerialize]` 标识组件。仅 `[DataMember]` 选择成员，`Name` 指定存储列名；
这里不采用 DataContractSerializer 的 `Order`、`IsRequired`、`EmitDefaultValue` 语义。
只标识实体类型的组件可以没有实例字段或属性；有实例字段或属性时，至少要标记一个 `[DataMember]`。
组件在实例字段或自动属性的声明处用 `new` 创建 `BindableReactiveProperty<T>` 时，
生成器会在组件销毁时释放它，包括未标记 `[DataMember]` 的成员。转发其他对象属性的
getter 由原对象负责释放。编译期生成器也负责字段访问和 Frent 组件注册；新增值类型需要提供
对应 codec。更改存储列名或组件名属于文件格式变更，需要同步明确的迁移规则。

使用 `dotnet test Tests/Ciallo.Tests.csproj -c Debug` 验证文档往返、
损坏文件拒绝及保存失败时的原文件保护。

## 从文件管理器拖入

- 单个 `.ciallo` 可放在主窗口任意内容区域；拖入当前工程不会重载。欢迎状态下，在同一区域放入一张图片，会按原尺寸创建透明的未保存工程。
- 编辑时，画布以松手处为图片中心；图层树以行上的插入提示决定层级，图片放在画布中心。直接放入动画轨时，目标是当前曝光格的文件夹；空白曝光或非文件夹的格不接收，不自动建格。
- 一批图片按文件管理器提供的顺序叠放，最后一张在最上面；整批导入或整批失败，一次撤销。多帧图片只取第一帧。工程与图片混拖、多个工程、文件夹都不接收。
- 笔刷纹理框只接收单张图片，替换该字段，不创建图层。

