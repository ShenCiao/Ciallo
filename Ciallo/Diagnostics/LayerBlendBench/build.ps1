param([string]$Zig, [string]$OutDir = "$PSScriptRoot/../../artifacts/blend")
# In a Visual Studio x64 developer shell, omit -Zig. Otherwise use Zig's bundled Windows SDK headers.
$ErrorActionPreference = 'Stop'
if (!$env:VULKAN_SDK) { throw 'Set VULKAN_SDK to the Windows Vulkan SDK installation.' }
if ($Zig) { $Zig = (Get-Command $Zig).Source }
$out = (New-Item -ItemType Directory -Force $OutDir).FullName
Copy-Item "$PSScriptRoot/blend.hlsl" $out -Force
Push-Location $out
try {
    foreach ($s in 'vs vs_6_0 vs','produce ps_6_0 produce','composite ps_6_0 composite','composite ps_6_0 fused FUSED','composite ps_6_0 local LOCAL_READ') {
        $entry,$profile,$name,$define = $s.Split(' ')
        $defs = @(); if ($define) { $defs = @('-D',$define) }
        & "$env:VULKAN_SDK/Bin/dxc.exe" -spirv '-fspv-target-env=vulkan1.1' -T $profile -E $entry @defs -Fo "$name.spv" blend.hlsl
        if ($LASTEXITCODE) { throw "DXC failed: $name" }
    }
    $sources = 'main','dx11','dx12','vulkan' | ForEach-Object { "$PSScriptRoot/$_.cpp" }
    if ($Zig) {
        & $Zig c++ -std=c++17 -O2 "-I$env:VULKAN_SDK/Include" @sources -o blendbench.exe -ld3d11 -ld3d12 -ldxgi -ld3dcompiler_47 "$env:VULKAN_SDK/Lib/vulkan-1.lib"
    } else {
        & cl /nologo /std:c++17 /EHsc /O2 "/I$env:VULKAN_SDK/Include" @sources /Fe:blendbench.exe /link d3d11.lib d3d12.lib dxgi.lib d3dcompiler.lib "$env:VULKAN_SDK/Lib/vulkan-1.lib"
    }
    if ($LASTEXITCODE) { throw 'C++ build failed' }
} finally { Pop-Location }
