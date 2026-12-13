param(
    [Parameter(Mandatory)] [string] $Log,
    [Parameter(Mandatory)] [string] $Rid
)

$ErrorActionPreference = 'Stop'
$lines = @(Get-Content -LiteralPath $Log)
if (!($lines -match '^\s*Generating native code\s*$')) {
    throw 'No native compilation in this log. Publish with a fresh artifacts path and English diagnostics.'
}

# Keep the full diagnostic, including the caller and target. Only the checkout path varies.
$actual = @($lines -match '\bwarning IL\d+\b' | ForEach-Object {
    $_.Trim() -replace ' \[[^\]]+\.csproj\]$', ''
})
$baseline = @(Get-Content -LiteralPath "$PSScriptRoot/aot-warnings.txt")
# A platform may omit diagnostics, but extra occurrences of an existing warning are regressions.
$changes = Compare-Object -ReferenceObject $baseline -DifferenceObject $actual -CaseSensitive
$new = @($changes | Where-Object SideIndicator -eq '=>')
$summary = "Native AOT ($Rid): $($actual.Count) IL warnings, $($new.Count) new or changed."
Write-Host $summary
if ($env:GITHUB_STEP_SUMMARY) { $summary >> $env:GITHUB_STEP_SUMMARY }
foreach ($warning in $new) { Write-Host "::error::$($warning.InputObject)" }
if ($new.Count) { throw 'Review new IL warnings before packaging. See docs/native-aot.md.' }
