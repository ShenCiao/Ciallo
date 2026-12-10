param([Parameter(Mandatory)][int]$Adapter, [int]$Width=1920, [int]$Height=1080, [int]$Layers=8,
      [int]$Warmup=80, [int]$Samples=80, [int]$Rounds=3, [int]$Seed=719,
      [string[]]$Paths=@('dx11','dx12','dx12-pass','vk','vk-subpass','dx11-fused','dx12-fused','vk-fused'),
      [string]$BinDir="$PSScriptRoot/../../artifacts/blend")
$ErrorActionPreference='Stop'
Push-Location $BinDir
try {
    $id=Get-Date -Format 'yyyyMMdd-HHmmss-fff'
    $csv="samples-$id.csv"; $meta="environment-$id.txt"
    Get-CimInstance Win32_VideoController | Format-List Name,DriverVersion | Out-File $meta
    Get-CimInstance Win32_OperatingSystem | Format-List Caption,BuildNumber | Out-File $meta -Append
    "adapter=$Adapter seed=$Seed warmup=$Warmup samples=$Samples rounds=$Rounds" | Out-File $meta -Append
    & ./blendbench.exe list | Out-File $meta -Append
    'round,path,width,height,layers,sample,gpu_ms' | Set-Content $csv
    $rng=[Random]::new($Seed)
    for ($r=1; $r -le $Rounds; $r++) {
        $order = $Paths | Sort-Object { $rng.NextDouble() }
        foreach ($p in $order) {
            Write-Host "Round $r/$Rounds $p"; "round=$r path=$p" | Out-File $meta -Append
            $rows = & ./blendbench.exe $p $Adapter $Width $Height $Layers $Warmup $Samples 2>>$meta
            if ($LASTEXITCODE) { throw "$p failed; see $((Get-Item $meta).FullName). CSV is incomplete." }
            $rows | ForEach-Object { "$r,$_" } | Add-Content $csv
        }
    }
    Write-Host "Raw samples: $((Get-Item $csv).FullName)"
    Import-Csv $csv | Group-Object path | ForEach-Object {
        $ms=@($_.Group | ForEach-Object { [double]::Parse($_.gpu_ms,[cultureinfo]::InvariantCulture) } | Sort-Object)
        [pscustomobject]@{ Path=$_.Name; N=$ms.Count; Median_ms=$ms[[int][math]::Ceiling(.5*$ms.Count)-1]; P95_ms=$ms[[int][math]::Ceiling(.95*$ms.Count)-1] }
    } | Format-Table
} finally { Pop-Location }
