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

function Test-Descriptor([string]$Sddl,[bool]$Expected){
    $acl=[Security.AccessControl.FileSecurity]::new()
    $acl.SetSecurityDescriptorSddlForm($Sddl)
    $accepted=$true
    try{Assert-InstallDescriptor $acl 'teste.dll'}catch{
        if($_.Exception.Message -notmatch '^(Proprietario inesperado|Permissao excessiva|Permissoes ausentes)'){throw}
        $accepted=$false
    }
    if($accepted -ne $Expected){throw "Resultado inesperado para $Sddl"}
}
Test-Descriptor 'O:BAD:(A;;FA;;;BA)(A;;FA;;;SY)(A;;FRFX;;;BU)' $true
Test-Descriptor 'O:SYD:(A;;FA;;;SY)(A;;FR;;;WD)' $true
Test-Descriptor 'O:BUD:(A;;FR;;;BU)' $false
Test-Descriptor 'O:BAD:(A;;FW;;;BU)' $false
Test-Descriptor 'O:BAD:(A;;WD;;;AU)' $false
Test-Descriptor 'O:BAD:(A;;SD;;;WD)' $false
Test-Descriptor 'O:BAD:(A;;GA;;;WD)' $false
Write-Host 'Sete cenarios de permissoes OK.'
