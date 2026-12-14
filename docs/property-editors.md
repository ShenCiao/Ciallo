# 属性编辑器

用 `PropertyRow` 编辑通常能以标准单行高度呈现的属性，例如数字、单选项或颜色按钮。常显列表、多值集合和大型编辑器使用专用布局。一个属性组用 `StackPanel Classes="properties"`，组与组之间用 `PropertyGroupSpacing`。编辑器占右列；窄到放不下标签和可操作的编辑器时，该行改为上下排列。

属性行标签默认右对齐。工具属性面板内的标签统一左对齐。同组编辑器对齐，长标签在自己的列内换行，不改变其他输入框的位置。色块等只需自身宽度的编辑器，在 `PropertyRow` 上设 `HorizontalContentAlignment="Left"`，包括用容器组合的色块。

普通行设置本地化 `Header` 和可选的 `Description`（标签悬停提示）。一个开关控制一个值时，把原生 `CheckBox` 放进 `PropertyRow.Header`；不要另外绑定编辑器的 `IsVisible`。开关只影响编辑器，行不保存数据。模式决定属性是否适用时，用 `IsVisible` 控制整行。开关控制多个属性时，由组控制它们的显隐。

单行输入框按回车或点击空白处时提交有效输入。`NumberSlider` 离开时若无法解析数字，恢复原值；只进出字段不产生撤销记录。数字校验不通过时，回车留在原处。图层和时间线重命名时，Esc 取消而不提交。

只需要数字框时用 `NumericUpDown`；需要拖动时用 `NumberSlider`，它的右侧就是同一个数字框。独立数字框用 `InnerRightContent="fps"` 指定单位；单位不属于可编辑文本，也不写入绑定值。

独立数字框默认靠左，按内容取宽。用 `w:NumberEdit.MinWidthSample="23.976"` 给数字区预留一个代表值的显示宽度；`w` 指向 `using:Ciallo.Widget`。样例不带单位，不设置或限制实际值。单位和箭头由模板另行量宽；放不下时属性行换行。需要整个控件的最小宽度时仍可设 `MinWidth`，需要填满所在列时用 `Classes="expand"`。`NumberSlider` 按自己的轨道范围和显示格式预留数字区。

`NumberSlider` 的 `Increment` 控制拖动时的取值步长和键盘步进。滑块跟随指针，松开时留在原处；数字框和绑定值按最近的步长更新。离开数字框时默认按步长推断显示位数（步长为零时显示两位），可用 `FormatString` 覆盖：`F0` 显示整数，`G7` 最多显示七位有效数字。进入数字框时编辑实际值；例如缩放可手输 `100.45678`，提交后显示 `100%`，再次编辑仍保留小数。显示格式和拖动步长都不限制普通字段的手输精度。

`InputMinimum` 和 `InputMaximum` 分别设置输入下限和上限。未设置时跟随滑轨的 `Minimum` 和 `Maximum`。例如 `Maximum="3" InputMaximum="10000"` 让滑轨停在 3，但允许手输到 10000。用 `InputMinimum="-Infinity"` 取消下限，用 `InputMaximum="Infinity"` 取消上限。

用 `IsInteger="True"` 限制为整数；用 `SnapInputToIncrement="True"` 让手输和箭头也按步长取值，以轨道最小值为起点。需要让数字框的箭头使用不同步长时设 `SpinIncrement`。`Unit="%"` 在数字后显示不可编辑的单位，不改变数值的尺度；`TrackBrush` 只替换轨道底色，命中区域和编辑操作不变。

- **独立布尔值**：勾选状态双向绑定 `Enabled.Value`，编辑器绑定数值字段；关闭不修改数值。
- **可空值类型字段**：独立半径关闭表示跟随文档，开启时取当前文档半径；没有文档时取默认半径。滑条只编辑已启用的值，开关单独撤销。
- **可空颜色**：使用 `OptionalColorRow`，设置本地化的 `Label`，把 `Value` 绑定到可空颜色。只有 `null` 表示关闭，全透明颜色仍然是已选颜色；重新勾选时从不透明白色开始。
- **枚举**：仅用于显隐时，单向比较当前模式。可点击的二选一开关用 `ToggleValue.Choice(开启值, 关闭值)` 明确写回哪一个枚举值。
- **笔刷位标志**：使用 `BrushFlag` 的 `UndoPart`（可反向），只改指定的位，不把整个字段覆盖成掩码。

文档字段的开关和数值编辑都使用[可撤销绑定](commands.md)，开关使用 `CommitPolicy.Separate`。工具偏好直接绑定 `.Value`。
