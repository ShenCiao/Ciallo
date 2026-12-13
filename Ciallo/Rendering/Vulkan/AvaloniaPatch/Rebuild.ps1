#Requires -Version 7.3
param([string] $Archive, [ValidateSet('Vulkan','Win32Composition','WindowBackground','All')] [string] $Component = 'All')
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$work = Join-Path $repo 'artifacts/avalonia-vulkan-12.2.1'
$source = (New-Item -ItemType Directory -Path "$work/src" -Force).FullName

# Official 12.2.1 tag, commit f82550b9cd828c89a362de308cf57e433b6f147f.
if ($Archive) { $Archive = (Resolve-Path -LiteralPath $Archive).Path }
else {
    $Archive = "$work/12.2.1.tar.gz"
    if (!(Test-Path -LiteralPath $Archive)) {
        Invoke-WebRequest 'https://codeload.github.com/AvaloniaUI/Avalonia/tar.gz/refs/tags/12.2.1' -OutFile $Archive
    }
}
if ((Get-FileHash -LiteralPath $Archive).Hash -ne 'CBA0DE524A57057D179FBAFAA07F917CB4EBF00495AE38CD4BB3E4D6D77699B4') {
    throw 'Archive does not match the pinned Avalonia 12.2.1 source.'
}
$inputs = @('licence.md')
if ($Component -in 'Vulkan','All') { $inputs += 'src/Avalonia.Vulkan' }
if ($Component -ne 'Vulkan') {
    $inputs += 'src/tools/DevGenerators','src/Shared','src/tools/Avalonia.Generators/Avalonia.Generators.props',
        'src/Directory.Build.props','src/tools/Directory.Build.props','build','Directory.Build.props','Directory.Build.targets','Directory.Packages.props'
} else {
    $inputs += 'src/tools/DevGenerators/GetProcAddressInitialization.cs','src/tools/DevGenerators/Helpers.cs','build/avalonia.snk','build/TrimmingEnable.props'
}
if ($Component -in 'Win32Composition','All') { $inputs += 'src/Avalonia.Base' }
if ($Component -in 'WindowBackground','All') { $inputs += 'src/Windows/Avalonia.Win32','src/Avalonia.X11' }
$entries = $inputs | ForEach-Object { "Avalonia-12.2.1/$_" }
tar -xzf $Archive -C $source --strip-components=1 @entries
# Isolate git apply from the enclosing Ciallo checkout.
git -C $source init --quiet
if ($Component -in 'Vulkan','All') {
    git -C $source -c core.autocrlf=false apply "$PSScriptRoot/presentation.patch"
    git -C $source -c core.autocrlf=false apply "$PSScriptRoot/first-frame.patch"
    dotnet pack "$PSScriptRoot/Avalonia.Vulkan.csproj" -c Release "-p:Upstream=$source" -o "$repo/packages"
}
if ($Component -in 'Win32Composition','All') {
    $win = "$PSScriptRoot/Win32Composition"
    git -C $source -c core.autocrlf=false apply "$win/window-disposal.patch"
    Copy-Item -LiteralPath "$win/Win32CompositionWait.cs" -Destination "$source/src/Avalonia.Base/Media/Win32CompositionWait.cs"
    dotnet build "$source/src/Avalonia.Base/Avalonia.Base.csproj" -c Release -p:AvsSkipBuildingLegacyTargetFrameworks=true `
        -p:DisableSourceLink=true -p:FileVersion=12.2.1.1 "-p:CustomAfterMicrosoftCommonTargets=$win/BasePackaging.targets"
    dotnet pack "$win/Win32Composition.nuspec" "-p:upstream=$source" -o "$repo/packages"
}
if ($Component -in 'WindowBackground','All') {
    $background = "$PSScriptRoot/WindowBackground"
    git -C $source -c core.autocrlf=false apply "$background/native-background.patch"
    git -C $source -c core.autocrlf=false apply "$background/dx11-immediate.patch"
    git -C $source -c core.autocrlf=false apply "$background/dxgi-window-retirement.patch"
    git -C $source -c core.autocrlf=false apply "$background/dx11-validation.patch"
    git -C $source -c core.autocrlf=false apply "$background/dxgi-resize.patch"
    git -C $source -c core.autocrlf=false apply "$background/dx11-submission.patch"
    foreach ($backend in 'Windows/Avalonia.Win32','Avalonia.X11') {
        $name = Split-Path $backend -Leaf
        dotnet build "$source/src/$backend/$name.csproj" -c Release "-p:PackageId=Ciallo.Build.$name" -p:AvsSkipBuildingLegacyTargetFrameworks=true `
            -p:DisableSourceLink=true "-p:FileVersion=12.2.1.1" "-p:Upstream=$source" "-p:CustomAfterMicrosoftCommonTargets=$background/BackendPackaging.targets"
    }
    dotnet pack "$background/WindowBackground.nuspec" "-p:upstream=$source" -o "$repo/packages"
}
