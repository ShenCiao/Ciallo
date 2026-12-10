param([string]$SpirvCross = 'spirv-cross')
$ErrorActionPreference = 'Stop'
foreach ($shader in 'stroke', 'fill', 'composite', 'present', 'image', 'editor') {
    $base = Join-Path $PSScriptRoot $shader
    # The WASI CLI only exposes its current working directory.
    Push-Location $PSScriptRoot
    try { npx --yes --package=naga-wasi-cli@0.1.0 naga "$shader.wgsl" "$shader.spv"; if ($LASTEXITCODE) { throw "naga: $shader" } }
    finally { Pop-Location }
    if ($shader -eq 'editor') { continue } # Windows Vulkan window compositor
    if ($shader -eq 'composite') {
        & $SpirvCross "$base.spv" --entry sourceMain --stage frag --msl --msl-version 20400 --msl-decoration-binding --flip-vert-y --output "$base.source.metal"
        if ($LASTEXITCODE) { throw "spirv-cross: composite source" }
    }
    foreach ($stage in 'vert','frag') {
        $entry = if ($stage -eq 'vert') { 'vertexMain' } else { 'fragmentMain' }
        & $SpirvCross "$base.spv" --entry $entry --stage $stage --msl --msl-version 20400 --msl-decoration-binding --flip-vert-y --output "$base.$stage.metal"
        if ($LASTEXITCODE) { throw "spirv-cross: $shader $stage" }
    }
}
