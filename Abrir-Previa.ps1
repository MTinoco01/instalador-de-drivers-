[CmdletBinding()]
param([switch]$CheckOnly)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'Arquivos-Nativos.ps1')
$principal=[Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
if($principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)){throw 'Abra como usuario comum.'}
$root=Join-Path $PSScriptRoot 'artifacts\preview'
$pointer=Join-Path $root 'atual.txt'
if(!(Test-Path -LiteralPath $pointer -PathType Leaf)){throw 'Crie a previa com .\build.ps1 -Preview -Offline no PowerShell 7.'}
$id=[IO.File]::ReadAllText($pointer).Trim()
if($id -cnotmatch '^[a-f0-9]{32}$'){throw 'Identificador da previa invalido.'}
$dir=Join-Path $root $id
foreach($name in 'portable.flag','native-tested.flag','release.sha256'){
    if(!(Test-Path -LiteralPath (Join-Path $dir $name) -PathType Leaf)){throw "Previa incompleta. Falta $name"}
}
Assert-Release $dir ([IO.File]::ReadAllLines((Join-Path $dir 'release.sha256')))
Write-Host "Previa conferida. Dados separados em $dir\Dados"
if(!$CheckOnly){Start-Process -FilePath (Join-Path $dir 'Ui.exe') -WorkingDirectory $dir -WindowStyle Normal}
