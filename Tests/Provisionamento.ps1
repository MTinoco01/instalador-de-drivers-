$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot '..\Arquivos-Nativos.ps1')
$folder=Join-Path $env:TEMP ('teste-auxiliar-'+[guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($folder)|Out-Null
foreach($name in Get-RuntimeNames){[IO.File]::WriteAllText((Join-Path $folder $name),$name)}
$expected=@(Get-ReleaseHashes $folder)
Assert-Release $folder $expected
$digest='a'*64
$marker=Join-Path $folder 'installed.flag'
[IO.File]::WriteAllText($marker,$digest)
Assert-InstalledRelease $folder $expected $digest
$rejected=$false
try{Assert-InstalledRelease $folder $expected ('b'*64)}catch{$rejected=$_.Exception.Message -like '*Marcador*'}
if(!$rejected){throw 'Marcador divergente aceito.'}
[IO.File]::WriteAllText((Join-Path $folder 'extra.dll'),'ignorado')
if((Get-RuntimeNames) -contains 'extra.dll'){throw 'Arquivo fora da lista.'}
$rejected=$false
try{Assert-InstalledRelease $folder $expected $digest}catch{$rejected=$_.Exception.Message -like '*Item inesperado*'}
if(!$rejected){throw 'Arquivo extra aceito na instalacao.'}
[IO.File]::AppendAllText((Join-Path $folder 'InstallerWorker.dll'),'alterado')
$rejected=$false
try{Assert-Release $folder $expected}catch{$rejected=$_.Exception.Message -like '*divergentes*'}
if(!$rejected){throw 'Alteração aceita.'}
Write-Host 'Manifesto local OK · alteração rejeitada e arquivo extra excluído da lista.'
