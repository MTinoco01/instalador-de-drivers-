$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot '..\Publicar-Gerenciado.ps1')
$root=Join-Path $env:TEMP ('publicacao-'+[guid]::NewGuid().ToString('N'))
$src=[IO.Directory]::CreateDirectory((Join-Path $root 'nova')).FullName
$dst=[IO.Directory]::CreateDirectory((Join-Path $root 'atual')).FullName
$dados=[IO.Directory]::CreateDirectory((Join-Path $dst 'Dados')).FullName
Set-Content "$dados\teste.db" 'preservar'
Set-Content "$dst\a.dll" 'original'
Set-Content "$dst\z.dll" 'original'
foreach($name in 'a.dll','b.dll','z.dll'){Set-Content (Join-Path $src $name) 'nova'}
$lock=[IO.File]::Open("$dst\z.dll",'Open','Read','None')
$failed=$false
try{Install-ManagedFiles $src $dst "$root\falha"}catch{$failed=$_.Exception.Message -like '*revertidas*'}finally{$lock.Dispose()}
if(!$failed -or (Get-Content "$dst\a.dll") -ne 'original' -or (Test-Path "$dst\b.dll")){throw 'A reversão falhou.'}
Install-ManagedFiles $src $dst "$root\backup"
if((Get-Content "$dst\a.dll") -ne 'nova' -or (Get-Content "$root\backup\a.dll") -ne 'original' -or (Get-Content "$dados\teste.db") -ne 'preservar'){throw 'A publicação falhou.'}
Write-Host 'Publicação, cópia anterior, reversão e preservação de Dados OK.'
