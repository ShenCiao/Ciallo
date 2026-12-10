param([Parameter(Mandatory)][string]$Stage, [Parameter(Mandatory)][string]$Output)
$ErrorActionPreference = 'Stop'
$stageDir = (Resolve-Path -LiteralPath $Stage).Path
$source = (Get-Item -LiteralPath "$PSScriptRoot/..").FullName
$src = New-Item -ItemType Directory -Force "$stageDir/source"
Copy-Item "$source/*.cpp", "$source/*.h", "$source/*.cmake", "$source/CMakeLists.txt" $src
Copy-Item "$source/tests", "$source/cmake" $src -Recurse -Force
Copy-Item -LiteralPath "$PSScriptRoot/../../../../LICENSE" -Destination "$stageDir/Ciallo-LICENSE.txt"
Copy-Item -LiteralPath "$PSScriptRoot/Geometry.nuspec" -Destination "$stageDir/Geometry.nuspec"
dotnet pack "$stageDir/Geometry.nuspec" --nologo -o $Output
exit $LASTEXITCODE
