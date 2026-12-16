# 编辑器皮肤

## 改颜色

默认调色表是 `Widget/Skins/CialloDark.axaml`。窗口使用固定深灰色，不跟随系统亮暗。窗口内的停靠面板透出底色；菜单、工具提示、浮窗和拖动预览用不透明的底，不透出后面的内容。作品本身的颜色、文档色样和颜色滑条的渐变不参与换肤。

| 要调整的部分 | 调色表中的键 |
| --- | --- |
| 窗口底色（含弹出菜单）、最上方的窗口标题栏 | `UI.SurfaceColor`、`UI.TitleBarColor`（不透明色） |
| 普通按钮、输入框、滑条轨道、面板分隔条、时间轴拖块的静止底色 | `UI.InteractionColor`（可用 `#AARRGGBB` 调整透明度） |
| 鼠标或笔尖悬停、按住时的反馈 | `UI.HoverColor` 是叠在原底色上的颜色；普通按钮保留底色，纯图标按钮未选中时只画这一层。按下色是 `UI.PressedColor`。 |
| 工具、普通页签、列表项与切换按钮的选中底色 | `UI.InteractionColor`；悬停或按住时在这层底色上叠加对应的反馈色，未选中时无底色。 |
| 文本选区和强调按钮 | `UI.SelectedColor`、`UI.SelectedPressedColor`；强调按钮的悬停沿用 `UI.HoverColor`。 |
| 强调标记、文字、禁用文字、网格与辅助线 | `UI.AccentColor`、`UI.TextColor`、`UI.DisabledTextColor`、`UI.EdgeColor` |
| 图层条和轨道头的图标、名称；时间线的 cel 名称和无标记延伸线 | `UI.SecondaryTextColor`。图层标记色显示在眼睛和选择按钮上；cel 的标记色显示在 cel 按钮和延伸线上。悬停、按下只在按钮底色上叠加反馈色。 |
| 菜单、悬停提示、下拉列表和取色器弹层的外描边 | 宽度改 [`UIMetrics.axaml`](../Ciallo/Widget/Skins/UIMetrics.axaml) 的 `PopupOutlineThickness`：`1` 为默认，`2` 加粗，`0` 关闭。颜色跟随 `UI.InteractionColor`；只想改弹层时，在 [`UISkin.axaml`](../Ciallo/Widget/Skins/UISkin.axaml) 的 `UI.PopupOutlineBrush` 中，将第二层的 `Brush` 改成别的画刷或颜色，例如 `#80000000`。保留第一层不透明底色。 |
| 图层与轨道头的右键目标框、图层和笔刷的拖放位置 | `UI.Highlight` |
| 时间线上的右键目标帧、cel 拖放位置、面板停靠区域 | `UI.Highlight`，以 40% 不透明度叠加。 |
| 画布工具辅助线和吸附点 | `Canvas.Highlight`。画布辅助材质在启动时取色。 |
| 主图层和主轨道的上下线、时间线播放头、色样和笔刷缩略图的选中外圈 | `UI.Highlight`；色样和笔刷外圈的线宽用 `ImageChoiceBorderThickness`，不改变图像颜色。 |
| 停靠工具和文档页签 | 选中时透明，未选中时用 `UI.InteractionColor`；悬停和按下反馈叠在各自的底色上。 |
| 停靠面板右侧标题操作区（普通、激活） | `Dock.HeaderColor`、`Dock.ActiveHeaderColor` |
| 时间标尺和轨道网格 | 标尺的播放区间底色用 `UI.InteractionColor`；区间外的文字和刻度用禁用文字色。轨道主刻度用 `Timeline.TickColor`，次刻度在同色上降低不透明度；行分隔线用 `Timeline.GridColor`。 |
| 播放起止标记、笔刷缩略图的叠字 | `Timeline.StartColor`、`Timeline.EndColor`、`BrushTile.Caption*Color` |

Windows 11 原生标题栏使用 `UI.TitleBarColor`，由系统保留拖动、贴靠和窗口按钮。独立面板窗口也使用原生标题栏：拖标题栏移动整窗，拖面板页签才显示停靠提示。系统自行绘制的文件选择器以及不支持原生标题栏调色的平台不受这个设置控制。

普通复选框用对勾表示开启，勾选不会改变方框的底色。普通动作按钮默认有底色，无论里面是图标还是文字。需要工具栏的无底外观时，在具体按钮上显式加 `Classes="iconOnly"`；例如导航器的 `1:1`、`0°` 和颜色按钮也使用它。单击执行命令的按钮不会保持选中；`ToggleButton` 则显示开关状态，无论内容是图标还是文字。界面不画键盘焦点框。`UISkin.axaml` 与 `DockSkin.axaml` 负责把颜色接到框架资源或控件的 `Background`，不用调用 C# 来逐个改面板。停靠工具面板始终在顶部显示页签，即使组里只有一个面板。点击页签切换面板。页菜单、图钉和关闭按钮与页签保持同一行；停靠区太窄时，从右端裁切，不换行。

**换整套皮肤**：提供键名、值类型相同的 `ResourceDictionary`，替换 `App.axaml` 中指向 `CialloDark.axaml` 的 `ResourceInclude`。要临时试一个颜色，在 UI 线程覆盖应用资源即可；已打开的窗口不必重建。例如：

```csharp
var resources = Application.Current!.Resources;
resources["Dock.ActiveHeaderColor"] = Color.Parse("#62566E");
resources.Remove("Dock.ActiveHeaderColor"); // 恢复调色表中的值
```

## 调字号和密度

全局尺寸在 [`UIMetrics.axaml`](../Ciallo/Widget/Skins/UIMetrics.axaml)，颜色在调色表。数字是逻辑像素（DIP）；`Padding` 写 `4,2` 表示左右各 4、上下各 2，写四个值时依次为左、上、右、下。

| 你看到什么 | 去改哪个值 |
| --- | --- |
| 调整图标大小 | `IconSize`：操作图标和色板色样的边长。图形在点击区域内居中，剩余空间就是留白；文字按钮仍用 `ButtonPadding`。 |
| 笔刷预览与点击区域 | `ScalingTileGrid.ColumnWidthAtWrapEms` 指新增一列时每个按钮的宽度（以字号为单位，含内边距，不含列间距）。在使用网格的 AXAML 上设置 `w:ScalingTileGrid.ColumnWidthAtWrapEms`，子网格继承该值。各工具在自己的 `*.ToolProperties.axaml` 调整，右键弹窗在 `ToolPopupPresenter.axaml` 调整，笔刷库两栏共用 `BrushLibraryView.axaml` 的设置。`BrushTileGrid.axaml` 定义共享模板和间距。各列均分行宽，末行保留空位，极窄时单列继续缩小。`UI.Inset` 调按钮到选中框的留白，`UI.CompactPadding` 调框到图像的留白。`SampleFrame` 定义预览的取景范围和比例；纹理按单列换成两列前的最大按钮宽度和显示缩放等比渲染，同一笔刷复用已请求的最高分辨率。 |
| 图层条、时间线轨道行之间的上下空隙 | `LayerRowSpacing`：只调相邻行之间的距离。眼睛、选中、类型和蒙版图标使用 `IconSize`。 |
| 图层树、轨道树的横向缩进 | `LayerIndentWidth` 调一级缩进的宽度，`LayerIndentLineWidth` 调竖虚线的线宽（`0` 隐藏线但保留缩进）。折叠按钮占满这一列的宽和所在行的高；`LayerFoldIconSize` 单独调箭头大小，不超过列宽。收起和展开只改变方向。叶子行在祖先缩进后只加半级，不留折叠按钮。 |
| 调整图标按钮的标准边长 | `IconOnlyButtonMinSize`：图标按钮可点击区域的最小边长。容器仍可拉伸按钮；色板中的加号和色样保持同一格的最小尺寸。 |
| 工具面板的按钮间距 | 在 [`ToolPanel.axaml`](../Ciallo/GuiControl/Tool/ToolPanel.axaml) 的本地资源中改 `ColumnSpacing`（左右相邻按钮）、`RowSpacing`（上下两行）；不影响其他工具栏。 |
| 文本框、带单位的数字框 | `TextControlThemePadding` 从前缀或单位的外侧量到框边；`TextControlThemeMinHeight` 是最小高度。单行文字框与数字框中的文字均垂直居中。 |
| 下拉框和列表 | `ComboBoxPadding`、`ComboBoxMinHeight` 调收起的框，`ComboBoxItemThemePadding` 调弹出的选项，`ListBoxItemPadding` 调普通列表项。 |
| 菜单栏与菜单项 | `MenuBarItemPadding` 调应用绘制的顶层菜单项，`MenuFlyoutItemThemePaddingNarrow` 调普通弹出菜单项；不影响系统绘制的菜单。 |
| 滚动、拖动、圆角 | `ScrollBarSize` 调标准滚动条占位。`TimelineScrollHitHeight` 调时间线横条可拖动区域的最小高度，条身居中，占实际行高的一半。横条单独绘制圆头，填充跟随滚动条主题；两条 `UI.InteractionColor` 分割线区分中间的无界平移区与两端的缩放区。`DockSplitterThickness` 调可拖动的 Dock 面板分隔条。除时间线横条外，控件与弹层均为直角。Win32 低延迟交换链下，原生弹层必须一直不透明到外缘；不要给它加透明边框或圆角。 |
| 主窗口工作区四周的留白 | `MainWindowWorkspacePadding` 调菜单栏下方整个工作区的左、上、右、下留白，默认 `0`；不改变菜单栏、浮动窗口或各面板内部的间距。 |
| 停靠区 | `DockToolTabItemPadding` / `DockToolTabItemSelectedPadding` 调工具页签普通 / 选中态；`DockDocumentTabItemPadding` / `DockDocumentTabItemMinHeight` 调文档页签；`DockChromeButtonPadding` 调面板标题操作按钮。 |
| 字号、面板和属性行 | `ControlContentThemeFontSize`、`DockFontSizeNormal`、`UI.TitleSize`、`UI.CaptionSize`、`ChartAxisTitleSize`；`DialogContentPadding` 调普通对话框留白，`PropertyRowSpacing` / `PropertyGroupSpacing` 调属性行和组间距。 |

`Icon/` 中的操作图标使用 24 × 24 的方形 SVG。画板内保留同组符号的视觉比例和重心，不按单个图形的边缘裁切。按钮和工具格按 `IconSize` 等比显示图标；要让独立图标和旁边文字一样高，给 `AppIcon` 加 `Classes="inline"`。欢迎页的横排字标不是按钮图标。

数字框上下箭头不属于工具栏。独立数字框和 `NumberSlider` 共用 [`NumberEdit.axaml`](../Ciallo/Widget/NumberEdit.axaml)：`NumberEditArrowSize` 调图形大小，`NumberEditArrowSpacing` 调箭头区到文本框的距离。数字与单位（`×`、`%`、`°`、`fps`）之间的距离单独在 `UIMetrics.axaml` 中调：`NumberUnitSpacing` 的第一个值是单位左侧的留白，无单位时不留。

### 调面板内容到边缘的距离

在 `UIMetrics.axaml` 修改对应的 `Thickness`：`ToolPanelPadding`、`ToolPropertyPanelPadding`、`ColorPanelPadding`、`LayerPanelPadding`、`NavigatorPanelPadding`、`TimelinePanelPadding`、`WelcomePanelPadding`、`PenPressurePanelPadding`。例如 `LayerPanelPadding` 写 `6,2,6,4` 表示左 6、上 2、右 6、下 4。它们只调整内容，不改变停靠标题、主画布或其他面板。`ColorPanelPadding` 不影响弹出的选色器。

其他工具栏在各自的 AXAML 设置间距。横向 `WrapPanel` 使用 `ItemSpacing`（列间距）和 `LineSpacing`（行间距）；`Grid` 直接使用 `ColumnSpacing` 和 `RowSpacing`。

## 看改动

- 打开 `Widget/Skins/UIMetrics.axaml`，可以直接看字号和间距对整个编辑器的影响。预览使用主窗口的默认停靠布局和示例文档，中央画布留空；新增面板不需要另配预览布局。
- 打开 `Widget/Skins/CialloDark.axaml` 预览调色表，或打开 `GuiControl/MainWindow.axaml` 看包含主菜单的工作区。`App.axaml` 是应用入口，不是可视控件。
- `GuiControl/Docking/ScaledHostWindow.axaml` 预览浮动图层窗口。图层、时间轴、颜色、导航器、笔刷库和各 `*.ToolProperties.axaml` 可以单独打开；预览有示例文档或工具数据，不需要打开真实文件。
- 导航器纸张和笔刷缩略图在设计器中是静态示意；实际绘制、浮动和激活状态请在运行中的应用检查。
