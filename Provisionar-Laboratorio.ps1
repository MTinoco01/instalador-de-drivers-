#requires -RunAsAdministrator
$ErrorActionPreference='Stop'
$source=Join-Path $PSScriptRoot 'dist'
$target=Join-Path $env:ProgramFiles 'Atualizador'
if(Test-Path -LiteralPath $target){throw 'O destino já existe. Não foi sobrescrito.'}
foreach($name in 'Ui.exe','InstallerWorker.exe','NativeBridge.dll','Extractor.exe'){
    if(!(Test-Path -LiteralPath (Join-Path $source $name) -PathType Leaf)){throw "Compile primeiro. Falta $name"}
}
if((Get-Item -LiteralPath $source).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Origem redirecionada'}
if(Get-ChildItem -LiteralPath $source -Recurse -Force | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }){throw 'Redirecionamento na distribuição'}
New-Item -ItemType Directory -Path $target | Out-Null
Get-ChildItem -LiteralPath $source -Force | Copy-Item -Destination $target -Recurse
Write-Host "Feche este terminal elevado. Abra $target\Ui.exe em uma sessão comum."
