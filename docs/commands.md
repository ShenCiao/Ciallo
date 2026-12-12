# 文档编辑命令

在编辑器线程用 `CommandBuffer.Begin("操作名")` 开始编辑。`Begin` 绑定当时的工作文档。已有文档或历史时，可以用 `Begin(document, name)` 或 `Begin(history, name)` 显式指定。`Commit()` 提交到已绑定的历史。无文档的 `CommandManager` 可用于属性和集合编辑。

```csharp
using var buffer = CommandBuffer.Begin(document, "添加并选用画笔");
buffer.AddStrokeBrush(out Entity brush, "墨线", at: 0)
    .Set(document.Get<SelectionManager>().WorkingStrokeBrush, brush)
    .Commit();
```

调用 `Add…` 或 `Create…` 时立即创建实体和数据组件，省略 `out` 也是如此。`buffer.Set`、挂树、加入画笔列表和创建运行时组件都在提交时执行。提交前，新实体和它的组件只供创建它的命令树使用。用 `using var buffer = CommandBuffer.Begin(…)` 持有 buffer，放弃录制或构造中途抛错时可回收整批实体。

图层省略 `parent` 时放在文档根下。图层已知时可直接调用 `buffer.AddStroke(out var stroke, layer, brush).SetSamples(stroke, positions, radii)`。图层稍后才确定时，先录制笔画，最后按顺序放置。用 `Create…` 创建的图形或图层须在同一次提交中挂入图层树。

```csharp
using var buffer = CommandBuffer.Begin(history, "导入笔画");
var strokes = new List<Entity>();
foreach (var line in lines)
{
    buffer.CreateStroke(out var stroke, brush)
        .SetSamples(stroke, line.Positions, line.Radii);
    strokes.Add(stroke);
}
buffer.AddShapeLayer(out var layer)
    .Set(layer.Get<CommonLayerSetting>().Name, "线稿")
    .Place(layer, strokes)
    .Commit();
```

`Then(child)` 接管已录制的子树及它创建的实体。`Then(child => …)` 在首次执行时提供绑定同一历史的子 buffer。用 `CommandBuffer.Group()` 独立构造不绑定历史的子树；需要为历史面板提供名称时，写成 `CommandBuffer.Group("重命名图层")`。调用方直接组合它，例如 `buffer.Then(LayerEdits.RenameLayers(selected, prefix))`。在未绑定文档的子树里创建实体，用 `Then(child => child.AddShapeLayer())` 在执行时取得绑定文档的 buffer。重做复用相同的实体并重放已记录的修改。

`Place(parent, children)` 按传入顺序追加到末尾。`PlaceBefore(sibling, children)` 和 `PlaceAfter(sibling, children)` 以文档子节点顺序为准，执行到该步时再确定兄弟节点所在的父节点。参照节点必须已经挂树，且位于待移动子树之外。`PlaceAt(parent, children, remainingIndex)` 的下标基于移走这批节点后剩余的子项，`0` 表示开头，`-1` 表示末尾。四种调用都接受单个节点或一批节点。选区同时含有父子节点时，整棵子树随最外层节点移动。

`Delete(brush, layer, shape)` 可以混合删除笔刷、图层和形状，也可把选区直接传给 `Delete(selected)`。图层的后代随图层一起删除，重复目标只处理一次。删除目标必须是提交文档中的活动实体，文档根不可删除。

叶子在首次执行时捕获旧值。`copy` 读取调用当时的源数据。若需先执行本次编辑中的修改再复制，写作 `buffer.Then(child => child.AddShapeLayer(copy: source))`。复制图层只复制单层设置，文件夹曝光和填充层引用需要在目标节点就绪后重建。

## 提交与保存

| 提交方式 | 用途 |
| --- | --- |
| `cmd.Commit()` | 新建独立撤销步。 |
| `cmd.Commit(CommitPolicy.Latest)` | 选层等附带操作追加到最近可追加的动作，无合适动作时新建。 |
| `cmd.Commit(CommitPolicy.Group(kind))` | 同类的相邻操作共享一个撤销步，例如连续切换多个图层的可见性。 |
| `cmd.Commit(CommitPolicy.Coalesce(editKey))` | 为同一次连续属性编辑提供稳定的键。只有全部属性实例、顺序和前后值都衔接时才压缩。 |

保存、撤销和重做会隔开相邻编辑。`AppDocumentManager.Save` 与 `SaveAs` 成功后更新保存点。`Count` 包含当前可导航的所有条目，`Cursor` 表示已执行条目数，`history[index]` 给出名称。名称取提交树中离根最近的命名节点，同层按声明顺序。项目文件只存当前文档状态，重载从新历史开始。

需要把拖动预览写进文档时，按下时取得 `history.Preview(property, name)`，移动时调用 `Update(value)`，松手调用 `Commit()`。`Cancel()` 或释放未完成的会话会恢复起点。在完成或取消预览后再保存或导航历史。仅在工具内绘制预览的交互，可以在手势结束时提交最终几何。

## 可撤销字段绑定

表单在根控件上设置 `EditScope.History`，子控件继承同一个历史。`{Undoable ...}` 的内层是编译绑定，路径指向当前 `DataContext` 上的 `BindableReactiveProperty<T>` **对象**，不加 `.Value`。例如：

```xml
<w:NumberSlider Value="{Undoable {Binding DashLength}}" />
```

只编辑字段的一部分时，在外层指定 `Part`，例如 `Color="{Undoable {Binding FillColor}, Part={x:Static local:BrushParts.Rgb}}"`。写回时保留未编辑的通道；连续编辑只在同一字段的同一部分内合并。

首次给一种新的 `T` 绑定整个字段时，在 `UndoableExtension.WholeField` 中添加对应的强类型分支。整字段写入默认使用属性实例作为 `Coalesce` 的键。枚举选择等需要逐次撤销的编辑可指定 `Policy={x:Static cmd:CommitPolicy.Separate}`（`xmlns:cmd="using:Ciallo.Command"`）。`Label='Dash length'` 可覆盖默认的路径名称。换编辑对象不改变已有历史项的目标；代码直接修改模型也会回显，但不会因为控件绑定而新增历史项。在 C# 构建的表单中用 `UndoField.Bind`，可显式指定提交策略、单位换算或 `UpdateSourceTrigger.Explicit`。多对象命令和可取消预览仍由交互发起者划定提交边界。
