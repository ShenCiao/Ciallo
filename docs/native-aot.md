# Native AOT

Desktop distributions are self-contained JIT builds. The packaging workflow disables trimming and Native AOT. See [releases](releases.md).

## Verification

On Windows x64, open the repository root in VS Code with the C/C++ extension installed. In **Run and Debug**, select **Native AOT (win-x64)** and press **Ctrl+F5**. This publishes Release and runs `artifacts/aot/win-x64/Ciallo.exe` with the same user settings, brushes and workspace as the regular desktop app. Close that executable before republishing. To publish without launching, run **Tasks: Run Task → publish: Native AOT (win-x64)**.

Run from `Ciallo/`. The desktop build checks AOT, trimming and single-file compatibility. The test host disables System.Text.Json's reflection fallback so that missing generated contracts fail in ordinary tests.

```sh
dotnet test Tests/Ciallo.Tests.csproj -c Release
dotnet publish Ciallo.csproj -c Release -r win-x64 -p:PublishAot=true -p:TrimmerSingleWarn=false --artifacts-path ../artifacts/aot --output ../artifacts/aot/win-x64
```

The second command is a local check, not a release build. Use the target platform's native toolchain (on Windows, Visual Studio's Desktop development with C++ workload). A clean application build does not verify native dependencies. Check the linked executable on each target: open a document, edit and undo a stroke, reopen a saved document, then restart with a floating panel and custom brush settings.
