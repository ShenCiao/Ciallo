# Build and exercise the working C++ source without modifying the package or the NuGet cache.
[CmdletBinding()]
param([string]$HeaderCache, [int]$Jobs = 2)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../..").Path
$build = "$root/artifacts/geometry-build"
if (!$HeaderCache) { $HeaderCache = "$root/artifacts/geometry-deps/cache" }
$cmake = Get-Command cmake -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty Source
if (!$cmake -and $IsWindows) { $cmake = "$env:ProgramFiles/CMake/bin/cmake.exe" }
if (!$cmake -or !(Test-Path -LiteralPath $cmake)) { throw 'Install CMake 3.21+ or put cmake on PATH.' }
$ctest = Join-Path (Split-Path $cmake) ('ctest' + [IO.Path]::GetExtension($cmake))
$generator = @()
$previousPath = $env:PATH
try {
    if ($IsWindows) {
        $ucrt = if ($env:MSYS2_ROOT) { "$env:MSYS2_ROOT/ucrt64/bin" } else { 'C:/msys64/ucrt64/bin' }
        if (Test-Path -LiteralPath "$ucrt/g++.exe") {
            $env:PATH = "$ucrt;$env:PATH"
            $generator = @('-G', 'MinGW Makefiles', "-DCMAKE_CXX_COMPILER=$ucrt/g++.exe")
        }
    }
    & $cmake -S $PSScriptRoot -B $build @generator '-DCMAKE_BUILD_TYPE=Release' "-DCIALLO_HEADER_CACHE=$HeaderCache"
    if ($LASTEXITCODE) { throw 'CMake configure failed.' }
    & $cmake --build $build --config Release --parallel $Jobs
    if ($LASTEXITCODE) { throw 'Native build failed.' }
    & $ctest --test-dir $build -C Release --output-on-failure
    if ($LASTEXITCODE) { throw 'Native tests failed.' }
    & $cmake --install $build --config Release --prefix "$build/install"
    if ($LASTEXITCODE) { throw 'Native install failed.' }
} finally { $env:PATH = $previousPath }
$name = if ($IsWindows) { 'CialloGeometry.dll' } elseif ($IsMacOS) { 'libCialloGeometry.dylib' } else { 'libCialloGeometry.so' }
dotnet run --project "$PSScriptRoot/pack/smoke/Smoke.csproj" -c Release --artifacts-path "$build/smoke" "--property:GeometryDevLibrary=$build/install/native/$name"
exit $LASTEXITCODE
