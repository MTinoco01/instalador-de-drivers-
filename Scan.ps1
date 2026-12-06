#requires -Version 7.6
[CmdletBinding()]
param([switch]$ProblemsOnly,[switch]$AsObject)
$ErrorActionPreference='Stop'
$files = 'Assembly','Win32','Inventory','PropertyReader','Scanner' | ForEach-Object {
    Join-Path $PSScriptRoot "Core/$_.cs"
}
if (-not ('Core.Scanner' -as [type])) { Add-Type -Path $files -CompilerOptions '/nullable:enable' }
$scan=[Core.Scanner]::Scan([Threading.CancellationToken]::None,$null)
if ($AsObject) { return $scan }
$rows=$scan.Devices
if ($ProblemsOnly) { $rows=@($rows | Where-Object { $null -ne $_.ActiveProblem }) }
"Windows $($scan.Host.Version) $($scan.Host.Architecture) | $($scan.Devices.Count) instâncias | $($scan.ErrorCount) ocorrências de leitura"
$rows | Select-Object Name,Diagnosis,InfPath,DriverVersion,DriverDate | Format-Table -AutoSize -Wrap
