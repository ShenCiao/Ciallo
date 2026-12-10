#Requires -Version 7.2
[CmdletBinding()]
param([Parameter(Mandatory, Position=0)][ValidateSet('Start','Status')][string]$Action)
$ErrorActionPreference = 'Stop'

# Manual tray utility, independent of Ciallo, F5 and the graphics API in use.
$root = Join-Path $env:LOCALAPPDATA 'Ciallo/Aftermath'
$monitor = @(Get-CimInstance Win32_Process -Filter "Name='nv-aftermath-monitor.exe'" |
    Where-Object SessionId -eq (Get-Process -Id $PID).SessionId)
if ($Action -eq 'Status' -or $monitor.Count) {
    if (!$monitor.Count) { 'Aftermath Monitor is not running.' }
    else { $monitor | Select-Object ProcessId, ExecutablePath, CommandLine }
    return
}

$exe = Get-ChildItem "$env:ProgramFiles/NVIDIA Corporation/Nsight Graphics */host/windows-desktop-nomad-x64/nv-aftermath-monitor.exe" |
    Sort-Object { $_.VersionInfo.FileVersionRaw } -Descending | Select-Object -First 1
if (!$exe) { throw 'Install NVIDIA Nsight Graphics with the Aftermath GPU Crash Dump Monitor.' }
$dumps = Join-Path $root 'dumps'
$symbols = Join-Path $root 'nvdbg'
$null = New-Item -ItemType Directory -Force -Path $dumps, $symbols
$p = Start-Process -FilePath $exe.FullName -ArgumentList "--crashdump-dir `"$dumps`" --debuginfo-dir `"$symbols`"" -WindowStyle Hidden -PassThru
if ($p.WaitForExit(1000)) { throw "Aftermath Monitor exited ($($p.ExitCode))." }
"Aftermath Monitor started (PID $($p.Id)). Configure capture in the NVIDIA tray settings."
