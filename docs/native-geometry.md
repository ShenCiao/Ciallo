# CGAL 原生几何包

## 开发应用

以下命令从 `Ciallo/` 运行。`packages/` 是仓库内的 NuGet 源。使用 Git LFS 拉取工作副本后，直接 `dotnet restore`；不需要私有包凭据、CMake 或 C++ 编译器。包包含 `win-x64`、`linux-x64`、`osx-arm64` 三个运行库。macOS 的 Metal 桥仍按[渲染说明](rendering.md)构建。

## 修改几何内核

本机需要 CMake 3.21+ 和 C++20 编译器。Windows 下，VS Code 任务 **native geometry: build and test** 或下列命令会找到标准位置的 CMake 和 MSYS2 UCRT64，不用改系统 PATH。MSYS2 安装在其他目录时设置 `MSYS2_ROOT`。没有 UCRT64 时使用 CMake 的默认生成器。

```powershell
pwsh -File Geometry/Native/Build.ps1
```

脚本构建 Release 动态库，运行 CTest，不修改 NuGet 缓存或仓库的包。首次配置会校验并缓存锁定的 CGAL 和 Boost 头文件；用 `-HeaderCache` 指定共享缓存，或在内存紧张的机器上用 `-Jobs 1`。

## 更新预编译包

1. 为新内容分配新包版本，同时更新 `Geometry.nuspec`；推广该包时才更新应用的 `CialloGeometryVersion` 默认值；不要替换同版本的包。
2. **Native geometry** 在三个原生 runner 上构建，先运行 CTest，再合并为 `native-package-candidate`；三个 `consume` 作业从本次运行的候选包还原指定版本，通过正式应用程序集运行 `Ciallo.Tests` 的 `NativeGeometryTests`。
3. 测试通过后，把候选 `.nupkg` 放入 `packages/`，和源代码及引用版本一起提交。**Geometry package runtime** 另外校验实际提交的 LFS 包，全程不编译 C++。这两个工作流都不发布到远程包服务器。
