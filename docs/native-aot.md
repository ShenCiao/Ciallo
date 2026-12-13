# Native AOT

Desktop distributions are self-contained JIT builds. The packaging workflow disables trimming and Native AOT. See [releases](releases.md).

## Windows x64 status

The Release Native AOT executable passes manual checks for project open/save/reopen, drawing and undo/redo, layers and timeline, brush and workspace persistence, floating panels, Direct3D 11 painting and Vulkan PNG export. This does not cover Linux or macOS.

### Publish warnings

A full `win-x64` publish at `0c292c57` reports 16 IL warnings, all in dependencies. Review new or changed warnings by method, not just count. Use a fresh artifacts directory for the review: an incremental publish can skip native compilation and print no IL warnings.

| Dependency | Warnings | Assessment |
| --- | --- | --- |
| Frent 0.9.1-beta | IL2059 (1) | Accepted for the current component registrations; see below. |
| R3 1.3.1 | IL3050, IL2055, IL2072 (3) | Accepted. Ciallo persists `.Value`, not the reactive wrapper. Revisit if serialization starts using `ReactivePropertyJsonConverterFactory`. |
| SharpGen.Runtime | IL2067, IL2072 (2) | Open: reflection in `GetTargetVtbl` and `RegisterFromReflection`. |
| Silk.NET.Core and Microsoft.Extensions.DependencyModel | IL3000, IL3002 (6) | Open: native library search paths that assume separate assembly files. |
| Dock.Model.Avalonia | IL2075 (4) | Open: reflective title and close-permission lookups in `DockItemContainerGenerator`. |

### Frent component initialization

When assigning a component ID, [Frent's `EnsureTypeInit`](https://github.com/itsBuggingMe/Frent/blob/189532826c235fc240665204498cf5006ed3967e/Frent/Core/Component.cs#L245-L257) forces a static constructor only for `IComponentBase` types absent from its generated update map. `Component.RegisterComponent<T>()` registers a storage factory, not a map entry.

Frent registers `LayerTreeNode` in the map at module startup. Its init and destroy callbacks are both present. The Release assembly contains two groups of `IComponentBase` types outside the startup map:

- Fifteen project components implement `IDestroyable` through [ProjectComponentGenerator](../Ciallo/SourceGeneration/ProjectComponentGenerator.cs). They have no static constructor. A module initializer registers their destroy callbacks directly.
- The private [BrushPrefab.SampleAssets](../Ciallo/Prefab/BrushPrefab.cs) registers itself in a generated static constructor. `AttachSample` constructs it directly before `Entity.Add`, so registration does not depend on Frent forcing initialization.

Recheck IL2059 if the generators change or a component relies on its static constructor running before any instance is created.

## Verification

On Windows x64, open the repository root in VS Code with the C/C++ extension installed. In **Run and Debug**, select **Native AOT (win-x64)** and press **Ctrl+F5**. This publishes Release and runs `artifacts/aot/win-x64/Ciallo.exe` with the same user settings, brushes and workspace as the regular desktop app. Close that executable before republishing. To publish without launching, run **Tasks: Run Task → publish: Native AOT (win-x64)**.

Run from `Ciallo/`. The desktop build checks AOT, trimming and single-file compatibility. The test host disables System.Text.Json's reflection fallback so that missing generated contracts fail in ordinary tests.

```sh
dotnet test Tests/Ciallo.Tests.csproj -c Release
dotnet publish Ciallo.csproj -c Release -r win-x64 -p:PublishAot=true -p:TrimmerSingleWarn=false --artifacts-path ../artifacts/aot --output ../artifacts/aot/win-x64
```

The second command is a local check, not a release build. Use the target platform's native toolchain (on Windows, Visual Studio's Desktop development with C++ workload). A clean application build does not verify native dependencies. Check the linked executable on each target: open a document, edit and undo a stroke, reopen a saved document, then restart with a floating panel and custom brush settings.
